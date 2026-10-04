using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     The spells behind the commit view: preview what will be committed, and on Enter ask for the message (or confirm
///     the amend), then run your alias through <see cref="GitActions"/>.
/// </summary>
public static class CommitPanel
{
    public static IDisposable Bind (IRzeka rzeka, AnsiListView list, IReadOnlyList<CommitOption> options, IApplication app)
    {
        CollectibleDisposable Q = new ();

        // Cursor moves → CommitOptionSelected
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
                    h => list.ValueChanged += h,
                    h => list.ValueChanged -= h)
                .Where (e => e.EventArgs.NewValue is int i && i < options.Count)
                .Select (e => new CommitOptionSelected (options[e.EventArgs.NewValue!.Value]))
        );

        // While the commit view is showing, preview what the entry would commit. StatusResponse comes in after every
        // git action, so the preview catches up after staging or committing
        Q += rzeka.Loom<CommitOptionSelected, ViewSelected, StatusResponse, PreviewRequest> (
            list,
            (selected, views, statuses) => selected
                .CombineLatestMatter (views, statuses)
                .Where (t => t.Item2.View == AppView.Commit)
                .Select (t => new PreviewRequest (t.Item1.Option.Kind == CommitKind.Alias
                    ? new PreviewTarget.StagedAll ()
                    : new PreviewTarget.CommitSummary ("HEAD")))
        );

        // Enter → dialog / confirmation → CommitConfirmed
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<CommandEventArgs> (
                    h => list.Accepting += h,
                    h => list.Accepting -= h)
                .Do (e => e.EventArgs.Handled = true)
                .Where (_ => list.SelectedItem is int i && i < options.Count)
                .Select (_ => Confirm (options[list.SelectedItem!.Value], options, app))
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        // CommitConfirmed → GitActionRequest (marked as changing history, so the graph reloads)
        Q += rzeka.Loom<CommitConfirmed, GitActionRequest> (
            list,
            confirmed => confirmed.Select (c => new GitActionRequest (c.Description, c.Args, changesHistory: true))
        );

        return Q;
    }

    /// <summary>
    ///     The detached-HEAD warning before a commit. Returns true to go on with the commit: either on a branch just
    ///     created here ("Create a branch first"), or deliberately detached ("Commit anyway"). Cancel is the default.
    /// </summary>
    // Terminal.Gui makes the last button the default (Enter), so Cancel comes last
    private static bool ConfirmDetachedCommit (IApplication app)
    {
        string at = GitSync.Run ("rev-parse", "--short", "HEAD").Output.Trim ();
        int? choice = MessageBox.Query (app, "detached HEAD",
            $"You're on a detached HEAD (at {at}), not on a branch.\n" +
            "A commit here belongs to no branch: once you switch away,\n" +
            "nothing points at it anymore and it's easy to lose.",
            "Commit anyway", "Create a branch first", "Cancel");

        if (choice == 0)
        {
            return true;
        }
        if (choice != 1)
        {
            return false;                     // Cancel, Enter or Esc
        }

        (string Name, int Button)? branch = BranchDialogs.AskName (app, "branch for this commit", $"A new branch at {at}, then the commit goes onto it:", "", "Create");
        if (branch is not { } b)
        {
            return false;
        }
        (int exit, _, string error) = GitSync.Run ("switch", "-c", b.Name);
        if (exit != 0)
        {
            MessageBox.ErrorQuery (app, "git switch failed", error.Trim (), "OK");
            return false;
        }
        return true;
    }

    private const string PushedWarning = "⚠ This commit is already pushed. Amending rewrites it,\nso you'd need to force-push afterwards.";

    private static CommitConfirmed? Confirm (CommitOption option, IReadOnlyList<CommitOption> options, IApplication app)
    {
        // Committing on a detached HEAD is almost never meant: warn first, and offer a branch to commit on
        if (GitSync.IsDetached () && !ConfirmDetachedCommit (app))
        {
            return null;
        }

        switch (option.Kind)
        {
            case CommitKind.Alias:
            {
                if (!GitSync.HasStagedChanges ())
                {
                    MessageBox.Query (app, "commit", "Nothing is staged yet.\nStage files in the status view with Space.", "OK");
                    return null;
                }

                string? message = CommitDialog.Show (app, $"{option.Icon} {option.Label}", option.Prefix);
                return message is null ? null : new CommitConfirmed ("commit", [option.Alias!, message]);
            }

            case CommitKind.AmendNoEdit:
            {
                if (GitSync.LastCommitMessage () is not { } last)
                {
                    MessageBox.Query (app, "amend", "There's no commit to amend yet.", "OK");
                    return null;
                }
                if (!GitSync.HasStagedChanges ())
                {
                    MessageBox.Query (app, "amend", "Nothing is staged, so there's nothing to add to the last commit.\nTo change its message, use amend (reword).", "OK");
                    return null;
                }

                string subject = TerminalText.NormalizeEmoji (last.Split ('\n')[0]);
                string warning = GitSync.HeadIsPushed () ? $"\n\n{PushedWarning}" : "";
                // The last button is the default (Enter), so the safe "No" comes last
                bool amend = MessageBox.Query (app, "amend", $"Add the staged changes to the last commit?\n\n{subject}{warning}", "Amend", "No") == 0;
                return amend ? new CommitConfirmed ("amend", option.Alias is { } alias ? [alias] : ["commit", "--amend", "--no-edit"]) : null;
            }

            case CommitKind.AmendReword:
            {
                if (GitSync.LastCommitMessage () is not { } last)
                {
                    MessageBox.Query (app, "reword", "There's no commit to reword yet.", "OK");
                    return null;
                }

                int newline = last.IndexOf ('\n');
                string subject = newline < 0 ? last : last[..newline];
                string body = newline < 0 ? "" : last[newline..].TrimStart ('\n');
                string? note = GitSync.HeadIsPushed () ? PushedWarning.Replace ("\n", " ") : null;

                // Keep an alias emoji (e.g. "🛠️ ") as a fixed prefix: it can't be damaged by accident, and the text field
                // doesn't have to show it (Terminal.Gui draws emoji with a variation selector one column too narrow)
                string prefix = options.FirstOrDefault (o => o.Kind == CommitKind.Alias && subject.StartsWith (o.Prefix))?.Prefix ?? "";

                string? message = CommitDialog.Show (app, "reword the last commit", prefix, subject[prefix.Length..], body, note);
                // --only: change just the message, even when something is staged
                return message is null ? null : new CommitConfirmed ("reword", ["commit", "--amend", "--only", "-m", prefix + message]);
            }

            default:
                return null;
        }
    }
}
