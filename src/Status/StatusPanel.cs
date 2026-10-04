using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     The spells behind the status view: load `git status`, preview the file under the cursor,
///     and stage / unstage / restore with Space and r.
/// </summary>
public static class StatusPanel
{
    public static IDisposable Bind (IRzeka rzeka, StatusListView list, IApplication app)
    {
        CollectibleDisposable Q = new ();

        // ── Loading ─────────────────────────────────────────────────────────

        // Entering the status view → refresh
        Q += rzeka.Loom<ViewSelected, StatusRequest> (
            list,
            views => views
                .Where (v => v.View == AppView.Status)
                .Select (_ => new StatusRequest ())
        );

        // Something changed outside usagit (a saved file, staging elsewhere, a commit…) → refresh
        Q += rzeka.Loom<RepoChanged, StatusRequest> (
            list,
            changes => changes.Select (_ => new StatusRequest ())
        );

        // A git action finished → refresh
        Q += rzeka.Loom<GitActionResponse, StatusRequest> (
            list,
            done => done.Select (_ => new StatusRequest ())
        );

        // StatusRequest → git status → StatusResponse
        Q += rzeka.Shuttle<StatusRequest, StatusResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    ProcessResult r = await ProcessRunner.RunAsync ("git", ["status", "--porcelain=v1", "-z", "-uall"], ct: ct);
                    return new StatusResponse (req, r.Ok, r.Ok ? StatusEntry.Parse (r.Text) : [], r.StdErr);
                }))
                .Switch ()
        );

        // StatusResponse → list
        Q += rzeka.Weave<StatusResponse> (
            list,
            responses => responses.Subscribe (r =>
            {
                if (r.WasSuccessful)
                {
                    list.SetRows (StatusRow.Build (r.Entries));
                }
                else
                {
                    list.SetRows ([], $"  git status failed: {r.Error.Trim ()}");
                }
            })
        );

        // ── Preview ─────────────────────────────────────────────────────────

        // Cursor moves (or the list refreshes) → StatusRowSelected
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<StatusRow?> (
                    h => list.SelectedRowChanged += h,
                    h => list.SelectedRowChanged -= h)
                .Select (e => new StatusRowSelected (e.EventArgs))
        );

        // While the status view is showing, preview the file under the cursor
        Q += rzeka.Loom<StatusRowSelected, ViewSelected, PreviewRequest> (
            list,
            (selected, views) => selected
                .CombineLatestMatter (views)
                .Where (t => t.Item2.View == AppView.Status)
                .Select (t => new PreviewRequest (PreviewFor (t.Item1.Row)))
        );

        // ── Actions ─────────────────────────────────────────────────────────

        // Space / r on a file → StatusActionRequested (restore asks first, since it can't be undone)
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<Key> (
                    h => list.KeyDown += h,
                    h => list.KeyDown -= h)
                .Select (e => (Key: e.EventArgs, Action: ActionFor (e.EventArgs), Row: list.SelectedRow))
                .Where (k => k.Action is not null && k.Row is { IsHeading: false })
                .Do (k => k.Key.Handled = true)
                .Where (k => k.Action != StatusAction.Restore || ConfirmRestore (app, k.Row!))
                .Select (k => new StatusActionRequested (k.Action!.Value, k.Row!))
        );

        // a / Shift+Space → stage everything, u → unstage everything (no matter where the cursor is)
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
                .Select (e => e.EventArgs)
                .Where (k => k == Key.A || k == Key.Space.WithShift || k == Key.U)
                .Do (k => k.Handled = true)
                .Select (k => new StatusAllRequested (stage: k != Key.U))
        );

        // StatusAllRequested → git add -A / git restore --staged (":/" = the whole repo, wherever usagit was started)
        Q += rzeka.Loom<StatusAllRequested, GitActionRequest> (
            list,
            all => all.Select (a => a.Stage
                ? new GitActionRequest ("stage all", ["add", "-A"])
                : new GitActionRequest ("unstage all", ["restore", "--staged", "--", ":/"]))
        );

        // s → the stash popup (this file, or everything) → StashConfirmed (StashPanel runs it)
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
                .Where (e => e.EventArgs == Key.S)
                .Do (e => e.EventArgs.Handled = true)
                .Select (_ => StashDialogs.Push (app, list.SelectedRow))
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        // StatusActionRequested → the git command for it
        Q += rzeka.Loom<StatusActionRequested, GitActionRequest> (
            list,
            actions => actions.Select (GitCommandFor)
        );

        return Q;
    }

    private static PreviewTarget PreviewFor (StatusRow? row) => row?.Entry is not { } e
        ? new PreviewTarget.Message ("nothing to commit, working tree clean ✨")
        : row.Group switch
        {
            StatusGroup.Staged => new PreviewTarget.Staged (e.Path, e.OrigPath),
            StatusGroup.Unstaged => new PreviewTarget.Unstaged (e.Path),
            _ => new PreviewTarget.Untracked (e.Path)
        };

    private static StatusAction? ActionFor (Key key) =>
        key == Key.Space ? StatusAction.Toggle
        : key == Key.R ? StatusAction.Restore
        : null;

    // Terminal.Gui makes the last button the default (Enter), so the safe "No" always comes last
    private static bool ConfirmRestore (IApplication app, StatusRow row)
    {
        string path = row.Entry!.Path;
        switch (row.Group)
        {
            case StatusGroup.Staged:
                MessageBox.Query (app, "restore", $"{path} is staged.\nUnstage it with Space first, then restore.", "OK");
                return false;
            case StatusGroup.Untracked:
                return MessageBox.Query (app, "delete", $"Delete the untracked file\n{path}?\n\nThis can't be undone.", "Delete", "No") == 0;
            default:
                return MessageBox.Query (app, "restore", $"Throw away all unstaged changes to\n{path}?\n\nThis can't be undone.", "Restore", "No") == 0;
        }
    }

    private static GitActionRequest GitCommandFor (StatusActionRequested a)
    {
        StatusEntry e = a.Row.Entry!;
        string[] paths = e.OrigPath is { } orig ? [orig, e.Path] : [e.Path];

        return (a.Action, a.Row.Group) switch
        {
            (StatusAction.Toggle, StatusGroup.Staged) => new GitActionRequest ("unstage", ["restore", "--staged", "--", .. paths]),
            (StatusAction.Toggle, _) => new GitActionRequest ("stage", ["add", "--", e.Path]),
            (StatusAction.Restore, StatusGroup.Untracked) => new GitActionRequest ("delete", ["clean", "-f", "--", e.Path]),
            (StatusAction.Restore, _) => new GitActionRequest ("restore", ["restore", "--", e.Path]),
            _ => throw new ArgumentOutOfRangeException (nameof (a))
        };
    }
}
