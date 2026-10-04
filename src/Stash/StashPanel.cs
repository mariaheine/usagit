using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     The spells behind the stash view: the stash list (apply a, pop p, drop d, branch b), and Enter on a stash for
///     its files, where Enter / r restores a single file.
/// </summary>
public static class StashPanel
{
    private const string Reset = "\x1b[0m", Faint = "\x1b[2m";

    /// <param name="setTitle">The middle panel's title while a stash's files are shown; null = back to the stash list.</param>
    public static IDisposable Bind (IRzeka rzeka, AnsiListView list, AnsiListView fileList, IApplication app, Action<string?> setTitle)
    {
        CollectibleDisposable Q = new ();
        List<StashEntry> stashes = [];
        List<StashFile> files = [];
        StashEntry? openStash = null;                     // kept in step with StashOpened by the Weave below

        StashEntry? StashAt (int? row) => row is int i && i < stashes.Count ? stashes[i] : null;
        StashFile? FileAt (int? row) => row is int i && i < files.Count ? files[i] : null;

        // ── The stash list ──────────────────────────────────────────────────

        // Entering the view, any git action, or new commits / stashes from outside → reload
        Q += rzeka.Loom<ViewSelected, StashesRequest> (
            list,
            views => views.Where (v => v.View == AppView.Stash).Select (_ => new StashesRequest ())
        );
        Q += rzeka.Loom<GitActionResponse, StashesRequest> (list, done => done.Select (_ => new StashesRequest ()));
        Q += rzeka.Loom<RepoChanged, StashesRequest> (
            list,
            changes => changes.Where (c => c.History).Select (_ => new StashesRequest ())
        );

        Q += rzeka.Shuttle<StashesRequest, StashesResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    ProcessResult r = await ProcessRunner.RunAsync ("git", ["stash", "list", $"--format={StashEntry.Format}"], ct: ct);
                    return new StashesResponse (req, r.Ok, r.Ok ? StashEntry.Parse (r.Text) : []);
                }))
                .Switch ()
        );

        // StashesResponse → list; the cursor stays on the same stash (by hash: stash@{n} shifts when one is dropped)
        Q += rzeka.Weave<StashesResponse> (
            list,
            responses => responses.Subscribe (r =>
            {
                string? selected = StashAt (list.SelectedItem)?.Hash;
                int keep = list.SelectedItem ?? 0;
                stashes = r.Stashes;

                list.SetAnsi (stashes.Count == 0
                    ? $" {Faint}nothing stashed (s in the status view stashes){Reset}"
                    : string.Join ('\n', stashes.Select (s =>
                        $" {Faint}{s.Ref}{Reset} {TerminalText.NormalizeEmoji (s.Message)}  {Faint}{s.Branch} · {s.Date}{Reset}")));

                int same = selected is null ? -1 : stashes.FindIndex (s => s.Hash == selected);
                list.SelectedItem = null;                                          // so the next line always raises ValueChanged
                list.SelectedItem = stashes.Count == 0 ? null : same >= 0 ? same : Math.Min (keep, stashes.Count - 1);
                if (stashes.Count == 0)
                {
                    list.SelectedItem = 0;                                         // still raise one event: the preview says "nothing"
                }
            })
        );

        // A stash that was opened is gone (popped or dropped elsewhere) → back to the list
        Q += rzeka.Loom<StashesResponse, StashOpened, StashCloseRequested> (
            list,
            (responses, opened) => responses
                .WithLatestFromMatter (opened)
                .Where (t => t.Item2.Stash is { } o && t.Item1.Stashes.All (s => s.Hash != o.Hash))
                .Select (_ => new StashCloseRequested ())
        );

        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (h => list.ValueChanged += h, h => list.ValueChanged -= h)
                .Where (e => e.EventArgs.NewValue is int)
                .Select (e => new StashSelected (StashAt (e.EventArgs.NewValue)))
        );

        // While the stash list is showing: everything in the stash under the cursor
        Q += rzeka.Loom<StashSelected, ViewSelected, StashOpened, PreviewRequest> (
            list,
            (selected, views, opened) => selected
                .CombineLatestMatter (views, opened)
                .Where (t => t.Item2.View == AppView.Stash && t.Item3.Stash is null)
                .Select (t => new PreviewRequest (t.Item1.Stash is { } s
                    ? new PreviewTarget.StashSummary (s.Hash, s.Message, s.Branch)
                    : new PreviewTarget.Message ("nothing stashed: s in the status view stashes a file or everything")))
        );

        // ── Opening a stash ─────────────────────────────────────────────────

        // Enter on a stash → StashOpenRequested; Esc / ← in its files → StashCloseRequested
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<CommandEventArgs> (h => list.Accepting += h, h => list.Accepting -= h)
                .Do (e => e.EventArgs.Handled = true)
                .Select (_ => StashAt (list.SelectedItem))
                .Where (s => s is not null)
                .Select (s => new StashOpenRequested (s!))
        );
        Q += rzeka.Strand (
            fileList,
            Observable.FromEventPattern<Key> (h => fileList.KeyDown += h, h => fileList.KeyDown -= h)
                .Where (e => e.EventArgs == Key.Esc || e.EventArgs == Key.CursorLeft)
                .Do (e => e.EventArgs.Handled = true)
                .Select (_ => new StashCloseRequested ())
        );

        // The single writer of StashOpened
        rzeka.Pluck (list, new StashOpened (null));                         // seed: the stash list (before the writer)
        Q += rzeka.Loom<StashOpenRequested, StashCloseRequested, StashOpened> (
            list,
            (open, close) => Observable.Merge (
                open.Select (o => new StashOpened (o.Stash)),
                close.Select (_ => new StashOpened (null)))
        );

        // StashOpened → swap the stash list and its files
        Q += rzeka.Weave<StashOpened> (
            list,
            opened => opened.Subscribe (o =>
            {
                openStash = o.Stash;
                bool showFiles = o.Stash is not null;
                fileList.Visible = showFiles;
                list.Visible = !showFiles;
                setTitle (o.Stash is { } s ? $"stash · {TerminalText.NormalizeEmoji (s.Message)}" : null);
                if (showFiles)
                {
                    fileList.SetFocus ();
                }
                else if (fileList.SuperView?.Visible == true)
                {
                    list.SetFocus ();
                }
            })
        );

        // StashOpened → load its files: tracked changes, plus untracked ones from ^3 when there are any
        Q += rzeka.Loom<StashOpened, StashFilesRequest> (
            fileList,
            opened => opened.Where (o => o.Stash is not null).Select (o => new StashFilesRequest (o.Stash!))
        );
        Q += rzeka.Shuttle<StashFilesRequest, StashFilesResponse> (
            fileList,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    string hash = req.Stash.Hash;
                    ProcessResult tracked = await ProcessRunner.RunAsync ("git", ["stash", "show", "--name-status", "-z", hash], ct: ct);
                    ProcessResult hasUntracked = await ProcessRunner.RunAsync ("git", ["rev-parse", "--verify", "--quiet", $"{hash}^3"], ct: ct);
                    string untracked = hasUntracked.Ok
                        ? (await ProcessRunner.RunAsync ("git", ["ls-tree", "-r", "-z", "--name-only", $"{hash}^3"], ct: ct)).Text
                        : "";
                    return new StashFilesResponse (req, tracked.Ok, StashFile.Build (tracked.Text, untracked));
                }))
                .Switch ()
        );

        Q += rzeka.Weave<StashFilesResponse, StashOpened> (
            fileList,
            (responses, opened) => responses
                .WithLatestFromMatter (opened)
                .Where (t => t.Item1.Request.Stash.Hash == t.Item2.Stash?.Hash)
                .Subscribe (t =>
                {
                    files = t.Item1.Files;
                    fileList.SetAnsi (files.Count == 0
                        ? $" {Faint}(no files){Reset}"
                        : string.Join ('\n', files.Select (f =>
                            $" {Theme.Sgr (f.Untracked ? Theme.UnstagedColor : Theme.StagedColor)}{(f.Untracked ? '?' : f.Status[0])}{Reset}  {f.Path}{(f.Untracked ? $"  {Faint}untracked{Reset}" : "")}")));
                    setTitle ($"stash · {TerminalText.NormalizeEmoji (t.Item2.Stash!.Message)} ({files.Count})");
                    fileList.SelectedItem = null;
                    fileList.SelectedItem = files.Count > 0 ? 0 : null;
                })
        );

        Q += rzeka.Strand (
            fileList,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (h => fileList.ValueChanged += h, h => fileList.ValueChanged -= h)
                .Select (e => FileAt (e.EventArgs.NewValue))
                .Where (f => f is not null && openStash is not null)
                .Select (f => new StashFileSelected (openStash!, f!))
        );

        // While a stash's files are showing: that file's change
        Q += rzeka.Loom<StashFileSelected, ViewSelected, StashOpened, PreviewRequest> (
            fileList,
            (selected, views, opened) => selected
                .CombineLatestMatter (views, opened)
                .Where (t => t.Item2.View == AppView.Stash && t.Item3.Stash?.Hash == t.Item1.Stash.Hash)
                .Select (t => new PreviewRequest (new PreviewTarget.StashFileDiff (t.Item1.Stash.Hash, t.Item1.File.Path, t.Item1.File.Untracked)))
        );

        // ── Actions ─────────────────────────────────────────────────────────

        // On a stash: a apply, p pop, d drop, b branch.  On a file: Enter / r restore it
        Key[] stashKeys = [Key.A, Key.P, Key.D, Key.B];
        Q += rzeka.Strand (
            list,
            Observable.Merge (
                    Observable.FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
                        .Select (e => e.EventArgs)
                        .Where (k => stashKeys.Contains (k) && StashAt (list.SelectedItem) is not null)
                        .Do (k => k.Handled = true)
                        .Select (k => StashAction (app, k, StashAt (list.SelectedItem)!)),
                    Observable.Merge (
                            Observable.FromEventPattern<CommandEventArgs> (h => fileList.Accepting += h, h => fileList.Accepting -= h)
                                .Do (e => e.EventArgs.Handled = true)
                                .Select (_ => true),
                            Observable.FromEventPattern<Key> (h => fileList.KeyDown += h, h => fileList.KeyDown -= h)
                                .Where (e => e.EventArgs == Key.R)
                                .Do (e => e.EventArgs.Handled = true)
                                .Select (_ => true))
                        .Select (_ => openStash is { } stash && FileAt (fileList.SelectedItem) is { } f ? Restore (app, stash, f) : null))
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        Q += rzeka.Loom<StashConfirmed, GitActionRequest> (
            list,
            confirmed => confirmed.SelectMany (c => c.Commands.Select (args => new GitActionRequest (c.Description, args, c.ChangesHistory)))
        );

        return Q;
    }

    // Terminal.Gui makes the last button the default (Enter), so the safe "No" comes last for anything risky
    private static StashConfirmed? StashAction (IApplication app, Key key, StashEntry stash)
    {
        string name = TerminalText.NormalizeEmoji (stash.Message);

        if (key == Key.A)
        {
            return MessageBox.Query (app, "apply", $"Apply \"{name}\" to your files?\n\nIt stays on the stash list.", "Apply", "No") == 0
                ? new StashConfirmed ("stash apply", [["stash", "apply", stash.Ref]])
                : null;
        }
        if (key == Key.P)
        {
            return MessageBox.Query (app, "pop", $"Apply \"{name}\" and remove it from the list?\n\n(If it conflicts, git keeps it on the list.)", "Pop", "No") == 0
                ? new StashConfirmed ("stash pop", [["stash", "pop", stash.Ref]])
                : null;
        }
        if (key == Key.D)
        {
            return MessageBox.Query (app, "drop", $"Throw away \"{name}\"?\n\nIts changes are gone for good.", "Drop", "No") == 0
                ? new StashConfirmed ("stash drop", [["stash", "drop", stash.Ref]])
                : null;
        }
        if (key == Key.B)
        {
            (string Name, int Button)? branch = BranchDialogs.AskName (
                app, "branch from stash", $"A new branch from where \"{name}\" was made,\nwith the stash applied (it can't conflict there):", "", "Create");
            return branch is { } b ? new StashConfirmed ("stash branch", [["stash", "branch", b.Name, stash.Ref]], changesHistory: true) : null;
        }
        return null;
    }

    /// <summary>
    ///     Brings back one file as an unstaged change (git restore --worktree, so nothing is staged behind your back).
    ///     Untracked files come from the stash's third parent. Warns when it would overwrite current changes.
    /// </summary>
    private static StashConfirmed? Restore (IApplication app, StashEntry stash, StashFile file)
    {
        if (!file.Untracked && file.Status.StartsWith ('D'))
        {
            MessageBox.Query (app, "restore", $"The stash deleted {file.Path}, there's no content to bring back.", "OK");
            return null;
        }

        string source = file.Untracked ? $"{stash.Hash}^3" : stash.Hash;
        StashConfirmed restore = new ("restore from stash", [["restore", $"--source={source}", "--worktree", "--", file.Path]]);
        bool changedNow = GitSync.Run ("status", "--porcelain", "--", file.Path).Output.Trim ().Length > 0;

        if (changedNow)
        {
            return MessageBox.Query (app, "restore",
                $"{file.Path} has changes right now.\nRestoring overwrites them with the stashed version.", "Overwrite", "No") == 0
                ? restore
                : null;
        }
        return MessageBox.Query (app, "restore",
            $"Bring back {file.Path} from \"{TerminalText.NormalizeEmoji (stash.Message)}\"?\n\nIt comes back as an unstaged change; the stash keeps it too.", "No", "Restore") == 1
            ? restore
            : null;
    }
}
