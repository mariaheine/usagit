using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.Text;

namespace Usagit;

/// <summary>
///     The spells behind the tag view: list the tags, preview the commits since the previous tag, create (Enter on the
///     first row), jump to the log (Enter on a tag), delete (d) and push (p).
/// </summary>
public static class TagPanel
{
    public static IDisposable Bind (IRzeka rzeka, AnsiListView list, IApplication app)
    {
        CollectibleDisposable Q = new ();
        List<TagEntry> tags = [];

        // Row 0 is "+ new tag on HEAD", the tags come after it
        // Row 0 is "+ new tag on HEAD", row 1 "🌒 release from HEAD", the tags come after them
        const int FirstTagRow = 2;
        TagEntry? TagAt (int? row) => row is int i && i >= FirstTagRow && i - FirstTagRow < tags.Count ? tags[i - FirstTagRow] : null;
        string[]? pendingReleaseTag = null;       // the tag of a release, waiting for its commit to succeed

        // ── Loading ─────────────────────────────────────────────────────────

        // Entering the tag view, or any git action (a new tag, a commit…) → reload
        Q += rzeka.Loom<ViewSelected, TagsRequest> (
            list,
            views => views
                .Where (v => v.View == AppView.Tags)
                .Select (_ => new TagsRequest ())
        );
        Q += rzeka.Loom<RepoChanged, TagsRequest> (
            list,
            changes => changes.Where (c => c.History).Select (_ => new TagsRequest ())
        );
        Q += rzeka.Loom<GitActionResponse, TagsRequest> (
            list,
            done => done.Select (_ => new TagsRequest ())
        );

        // TagsRequest → git for-each-ref → TagsResponse (newest first; the last --sort wins, ties go by version number)
        Q += rzeka.Shuttle<TagsRequest, TagsResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    ProcessResult r = await ProcessRunner.RunAsync (
                        "git", ["for-each-ref", "--sort=-v:refname", "--sort=-creatordate", $"--format={TagEntry.Format}", "refs/tags"], ct: ct);
                    return new TagsResponse (req, r.Ok, r.Ok ? TagEntry.Parse (r.Text) : []);
                }))
                .Switch ()
        );

        // TagsResponse → list, the cursor stays where it was
        Q += rzeka.Weave<TagsResponse> (
            list,
            responses => responses.Subscribe (r =>
            {
                tags = r.Tags;
                int width = tags.Count == 0 ? 0 : tags.Max (t => t.Name.GetColumns ());
                IEnumerable<string> rows = tags.Select (t => $" {t.Name.PadRight (width)}  \x1b[2m{t.Date}\x1b[0m");
                string newRow = $" {Theme.Sgr (Theme.Header)}+ new tag on HEAD\x1b[0m";

                int keep = list.SelectedItem ?? 0;
                string releaseRow = $" {CommitTypes.EmojiOf ("crelease", "🌒")} release from HEAD \x1b[2m(changelog, commit, tag)\x1b[0m";
                list.SetAnsi (string.Join ('\n', rows.Prepend (releaseRow).Prepend (newRow)), keepScroll: true);
                list.SelectedItem = null;                                    // so the next line always raises ValueChanged
                list.SelectedItem = Math.Min (keep, tags.Count + FirstTagRow - 1);
            })
        );

        // ── Preview ─────────────────────────────────────────────────────────

        // Cursor moves → TagRowSelected
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
                    h => list.ValueChanged += h,
                    h => list.ValueChanged -= h)
                .Where (e => e.EventArgs.NewValue is int)
                .Select (e => new TagRowSelected (TagAt (e.EventArgs.NewValue), releaseRow: e.EventArgs.NewValue == 1))
        );

        // While the tag view is showing: a tag → its summary, the new-tag row → what HEAD is
        Q += rzeka.Loom<TagRowSelected, ViewSelected, PreviewRequest> (
            list,
            (selected, views) => selected
                .CombineLatestMatter (views)
                .Where (t => t.Item2.View == AppView.Tags)
                .Select (t => new PreviewRequest (
                    t.Item1.Tag is { } tag ? new PreviewTarget.TagSummary (tag.Name)
                    : t.Item1.ReleaseRow ? new PreviewTarget.ReleasePreview ()
                    : new PreviewTarget.CommitSummary ("HEAD")))
        );

        // ── Actions ─────────────────────────────────────────────────────────

        // Enter on a tag → show its commit in the log
        IObservable<CommandEventArgs> enter = Observable
            .FromEventPattern<CommandEventArgs> (h => list.Accepting += h, h => list.Accepting -= h)
            .Select (e => e.EventArgs)
            .Do (e => e.Handled = true);

        Q += rzeka.Strand (
            list,
            enter
                .Select (_ => TagAt (list.SelectedItem))
                .Where (tag => tag is not null)
                .Select (tag => new CommitJumpRequested (tag!.Commit))
        );

        // Enter on the first row → new tag on HEAD; d / p on a tag → delete / push
        Q += rzeka.Strand (
            list,
            Observable.Merge (
                    enter
                        .Where (_ => list.SelectedItem == 0)
                        .Select (_ => NewTag (app, "HEAD")),
                    Observable.FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
                        .Select (e => (Key: e.EventArgs, Tag: TagAt (list.SelectedItem)))
                        .Where (k => k.Tag is not null && (k.Key == Key.D || k.Key == Key.P))
                        .Do (k => k.Key.Handled = true)
                        .Select (k => k.Key == Key.D ? ConfirmDelete (app, k.Tag!) : ConfirmPush (app, k.Tag!)))
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        // Enter on the release row → the release dialog (it writes CHANGELOG.md when you confirm)
        Q += rzeka.Strand (
            list,
            enter
                .Where (_ => list.SelectedItem == 1)
                .Select (_ => ReleaseDialog.Show (app))
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        // ReleaseConfirmed → stage CHANGELOG.md and commit it; the tag waits for the commit (below)
        Q += rzeka.Loom<ReleaseConfirmed, GitActionRequest> (
            list,
            releases => releases
                .Do (r => pendingReleaseTag = r.TagArgs)
                .SelectMany (r => new[]
                {
                    new GitActionRequest ("release changelog", ["add", "--", "CHANGELOG.md"]),
                    new GitActionRequest ("release commit", r.CommitArgs, changesHistory: true)
                })
        );

        // The release commit went through → tag it. If it failed (e.g. a hook), no tag: it would land on the wrong commit
        Q += rzeka.Loom<GitActionResponse, GitActionRequest> (
            list,
            done => done
                .Where (r => r.Request.Description == "release commit")
                .Select (r =>
                {
                    string[]? tag = r.WasSuccessful ? pendingReleaseTag : null;
                    pendingReleaseTag = null;
                    return tag;
                })
                .Where (tag => tag is not null)
                .Select (tag => new GitActionRequest ("release tag", tag!, changesHistory: true))
        );

        // TagConfirmed → its git commands, in order (GitActions runs them one after another)
        Q += rzeka.Loom<TagConfirmed, GitActionRequest> (
            list,
            confirmed => confirmed.SelectMany (c => c.Commands.Select (args =>
                new GitActionRequest (c.Description, args, c.ChangesHistory)))
        );

        return Q;
    }

    /// <summary>The new-tag dialog for <paramref name="target"/> (HEAD, or a commit picked in the log).</summary>
    public static TagConfirmed? NewTag (IApplication app, string target)
    {
        string label = GitSync.Run ("log", "-1", "--format=%h %s", target).Output.Trim ();
        string[]? command = TagDialog.Show (app, target, label);
        return command is null ? null : new TagConfirmed ("tag", [command]);
    }

    private static string? Remote ()
    {
        string[] remotes = GitSync.Run ("remote").Output.Split ('\n', StringSplitOptions.RemoveEmptyEntries);
        return remotes.Contains ("origin") ? "origin" : remotes.FirstOrDefault ();
    }

    /// <summary>True when the remote has this tag. Asks the remote (network), so it gives up after a few seconds.</summary>
    private static bool IsOnRemote (string remote, string tag) =>
        GitSync.Run (TimeSpan.FromSeconds (5), "ls-remote", "--tags", remote, $"refs/tags/{tag}").Output.Trim ().Length > 0;

    // Terminal.Gui makes the last button the default (Enter), so the safe "No" always comes last
    private static TagConfirmed? ConfirmDelete (IApplication app, TagEntry tag)
    {
        string[] deleteLocal = ["tag", "-d", tag.Name];

        if (Remote () is { } remote && IsOnRemote (remote, tag.Name))
        {
            int? choice = MessageBox.Query (app, "delete tag",
                $"Delete the tag {tag.Name}?\n\nIt's also on {remote}. Deleting it only here\nwould leave it there.",
                "Here and on " + remote, "Only here", "No");
            return choice switch
            {
                0 => new TagConfirmed ("delete tag", [deleteLocal, ["push", remote, $":refs/tags/{tag.Name}"]]),
                1 => new TagConfirmed ("delete tag", [deleteLocal]),
                _ => null
            };
        }

        return MessageBox.Query (app, "delete tag", $"Delete the tag {tag.Name}?", "Delete", "No") == 0
            ? new TagConfirmed ("delete tag", [deleteLocal])
            : null;
    }

    private static TagConfirmed? ConfirmPush (IApplication app, TagEntry tag)
    {
        if (Remote () is not { } remote)
        {
            MessageBox.Query (app, "push tag", "This repo has no remote to push to.", "OK");
            return null;
        }

        return MessageBox.Query (app, "push tag", $"Push the tag {tag.Name} to {remote}?", "Push", "No") == 0
            ? new TagConfirmed ("push tag", [["push", remote, $"refs/tags/{tag.Name}"]], changesHistory: false)
            : null;
    }
}
