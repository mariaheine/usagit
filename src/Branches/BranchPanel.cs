using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.Text;

namespace Usagit;

/// <summary>
///     The spells behind the branch view: list local and remote branches, preview what a branch has, and switch (Enter),
///     create (n), rename (R), delete (d), merge into the current branch (m), push (p), fetch (f), clean up merged
///     branches (c) and show a branch in the log (g).
/// </summary>
public static class BranchPanel
{
    private const string Reset = "\x1b[0m", Faint = "\x1b[2m";

    public static IDisposable Bind (IRzeka rzeka, AnsiListView list, IApplication app)
    {
        CollectibleDisposable Q = new ();
        List<BranchEntry> branches = [];
        string? detachedAt = null;
        Dictionary<string, PullRequestInfo> pullRequests = [];   // by branch name, from GitHub (empty without gh)
        List<BranchEntry?> rowBranch = [];        // per row: its branch, null for the new-branch row and the headings
        List<bool> rowSelectable = [];

        list.IsSelectable = i => i < rowSelectable.Count && rowSelectable[i];
        BranchEntry? BranchAt (int? row) => row is int i && i < rowBranch.Count ? rowBranch[i] : null;
        bool OnNewRow () => list.SelectedItem == 0;
        string Current () => branches.FirstOrDefault (b => b.IsCurrent)?.Name ?? "HEAD";

        // ── Loading ─────────────────────────────────────────────────────────

        // Entering the branch view, or any git action → reload
        Q += rzeka.Loom<ViewSelected, BranchesRequest> (
            list,
            views => views
                .Where (v => v.View == AppView.Branches)
                .Select (_ => new BranchesRequest ())
        );
        Q += rzeka.Loom<RepoChanged, BranchesRequest> (
            list,
            changes => changes.Where (c => c.History).Select (_ => new BranchesRequest ())
        );
        Q += rzeka.Loom<GitActionResponse, BranchesRequest> (
            list,
            done => done.Select (_ => new BranchesRequest ())
        );

        // BranchesRequest → git for-each-ref + git branch --merged → BranchesResponse
        Q += rzeka.Shuttle<BranchesRequest, BranchesResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    ProcessResult refs = await ProcessRunner.RunAsync (
                        "git", ["for-each-ref", "--sort=-committerdate", $"--format={BranchEntry.Format}", "refs/heads", "refs/remotes"], ct: ct);
                    ProcessResult merged = await ProcessRunner.RunAsync (
                        "git", ["branch", "--merged", "HEAD", "--format=%(refname:short)"], ct: ct);
                    HashSet<string> mergedNames = [.. merged.Text.Split ('\n', StringSplitOptions.RemoveEmptyEntries)];
                    // symbolic-ref fails when HEAD points at a commit instead of a branch: a detached HEAD
                    bool detached = !(await ProcessRunner.RunAsync ("git", ["symbolic-ref", "--quiet", "HEAD"], ct: ct)).Ok;
                    string? detachedAt = detached ? (await ProcessRunner.RunAsync ("git", ["log", "-1", "--format=%h %s"], ct: ct)).Text.Trim () : null;
                    return new BranchesResponse (req, refs.Ok, refs.Ok ? BranchEntry.Parse (refs.Text, mergedNames) : [], detachedAt);
                }))
                .Switch ()
        );

        // BranchesResponse → list; the cursor stays on the same branch if it's still there
        Q += rzeka.Weave<BranchesResponse> (
            list,
            responses => responses.Subscribe (r =>
            {
                branches = MarkSquashMerged (r.Branches, pullRequests);
                detachedAt = r.DetachedAt;
                ShowRows ();
            })
        );

        // The rows from branches (+ PR badges), keeping the cursor on the same branch
        void ShowRows ()
        {
            string? selectedName = BranchAt (list.SelectedItem)?.Name;
            int keep = list.SelectedItem ?? 0;

            List<string> rows = [$" {Theme.Sgr (Theme.Header)}+ new branch from HEAD{Reset}"];
            rowBranch = [null];
            rowSelectable = [true];
            if (detachedAt is { } at)
            {
                rows.Add ($" {Theme.Sgr (Theme.Header)}●{Reset} {Theme.Sgr (Theme.UnstagedColor)}HEAD detached at {TerminalText.NormalizeEmoji (at)}{Reset}");
                rowBranch.Add (null);
                rowSelectable.Add (false);
                rows.Add ($"   {Faint}you're on no branch: Enter on a branch takes you back{Reset}");
                rowBranch.Add (null);
                rowSelectable.Add (false);
            }
            AddGroup ("local", branches.Where (b => !b.IsRemote).ToList ());
            AddGroup ("remote", branches.Where (b => b.IsRemote).ToList ());

            list.SetAnsi (string.Join ('\n', rows), keepScroll: true);
            int sameBranch = selectedName is null ? -1 : rowBranch.FindIndex (b => b?.Name == selectedName);
            list.SelectedItem = null;                                          // so the next line always raises ValueChanged
            list.SelectedItem = sameBranch >= 0 ? sameBranch : list.NearestSelectable (keep);

            void AddGroup (string title, List<BranchEntry> group)
            {
                if (group.Count == 0)
                {
                    return;
                }
                rows.Add ($" {Faint}{title}{Reset}");
                rowBranch.Add (null);
                rowSelectable.Add (false);

                int width = group.Max (b => b.Name.GetColumns ());
                foreach (BranchEntry b in group)
                {
                    rows.Add (Render (b, width, b.IsRemote ? null : pullRequests.GetValueOrDefault (b.Name)));
                    rowBranch.Add (b);
                    rowSelectable.Add (true);
                }
            }
        }

        // ── Pull requests ───────────────────────────────────────────────────

        // Entering the branch view, a fetch, or a new PR → ask GitHub for the PRs (a network call, so not on every reload)
        Q += rzeka.Loom<ViewSelected, PullRequestsRequest> (
            list,
            views => views.Where (v => v.View == AppView.Branches).Select (_ => new PullRequestsRequest ())
        );
        Q += rzeka.Loom<GitActionResponse, PullRequestsRequest> (
            list,
            done => done.Where (r => r.Request.Description == "fetch").Select (_ => new PullRequestsRequest ())
        );
        Q += rzeka.Loom<PullRequestResponse, PullRequestsRequest> (list, created => created.Select (_ => new PullRequestsRequest ()));

        // PullRequestsRequest → gh pr list → PullRequestsResponse (given up after a while: offline shouldn't hang anything)
        Q += rzeka.Shuttle<PullRequestsRequest, PullRequestsResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource (ct);
                    timeout.CancelAfter (TimeSpan.FromSeconds (15));
                    try
                    {
                        return new PullRequestsResponse (req, true, await PullRequests.ListAsync (timeout.Token));
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        return new PullRequestsResponse (req, false, []);
                    }
                }))
                .Switch ()
        );

        // PullRequestsResponse → badges and squash-merged branches
        Q += rzeka.Weave<PullRequestsResponse> (
            list,
            responses => responses
                .Where (r => r.WasSuccessful)
                .Subscribe (r =>
                {
                    pullRequests = r.ByBranch;
                    branches = MarkSquashMerged (branches, pullRequests);
                    ShowRows ();
                })
        );

        // PullRequestRequest → git push (if needed) + gh pr create → PullRequestResponse. Concat: never cancelled halfway
        Q += rzeka.Shuttle<PullRequestRequest, PullRequestResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    (bool ok, string message) = await PullRequests.CreateAsync (req, ct);
                    return new PullRequestResponse (req, ok, message);
                }))
                .Concat ()
        );

        // PullRequestResponse → its link (or the error); a push changed the branch's upstream → reload the list
        Q += rzeka.Weave<PullRequestResponse> (
            list,
            responses => responses.Subscribe (r =>
            {
                if (!r.WasSuccessful)
                {
                    MessageBox.ErrorQuery (app, "pull request failed", r.Message, "OK");
                }
                else if (MessageBox.Query (app, "pull request", $"Created:\n{r.Message}", "Open in browser", "OK") == 0)
                {
                    PullRequests.OpenInBrowser (r.Message);
                }
            })
        );
        Q += rzeka.Loom<PullRequestResponse, BranchesRequest> (
            list,
            done => done.Where (r => r.Request.Push).Select (_ => new BranchesRequest ())
        );

        // ── Preview ─────────────────────────────────────────────────────────

        // Cursor moves → BranchRowSelected
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
                    h => list.ValueChanged += h,
                    h => list.ValueChanged -= h)
                .Where (e => e.EventArgs.NewValue is int)
                .Select (e => new BranchRowSelected (BranchAt (e.EventArgs.NewValue)))
        );

        // While the branch view is showing: a branch → its summary, the new-branch row → what HEAD is
        Q += rzeka.Loom<BranchRowSelected, ViewSelected, PreviewRequest> (
            list,
            (selected, views) => selected
                .CombineLatestMatter (views)
                .Where (t => t.Item2.View == AppView.Branches)
                .Select (t => new PreviewRequest (t.Item1.Branch is { } b
                    ? new PreviewTarget.BranchSummary (b.Name, b.IsCurrent, b.Upstream)
                    : new PreviewTarget.CommitSummary ("HEAD")))
        );

        // ── Actions ─────────────────────────────────────────────────────────

        IObservable<Key> keys = Observable
            .FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
            .Select (e => e.EventArgs);
        IObservable<CommandEventArgs> enter = Observable
            .FromEventPattern<CommandEventArgs> (h => list.Accepting += h, h => list.Accepting -= h)
            .Select (e => e.EventArgs)
            .Do (e => e.Handled = true);

        // g → show the branch's newest commit in the log
        Q += rzeka.Strand (
            list,
            keys.Where (k => k == Key.G && BranchAt (list.SelectedItem) is not null)
                .Do (k => k.Handled = true)
                .Select (_ => new CommitJumpRequested (BranchAt (list.SelectedItem)!.Commit))
        );

        // r → the pull request dialog → PullRequestRequest
        Q += rzeka.Strand (
            list,
            keys.Where (k => k == Key.R)
                .Do (k => k.Handled = true)
                .Select (_ => AskPullRequest (app, BranchAt (list.SelectedItem), branches, pullRequests))
                .Where (req => req is not null)
                .Select (req => req!)
        );

        // Enter / n / R / d / m / p / f / c → a dialog or confirmation → BranchConfirmed
        Key[] actionKeys = [Key.N, Key.R.WithShift, Key.D, Key.M, Key.U, Key.P, Key.F, Key.C];
        Q += rzeka.Strand (
            list,
            Observable.Merge (
                    enter.Select (_ => Enter (app, OnNewRow (), BranchAt (list.SelectedItem), branches)),
                    keys.Where (k => actionKeys.Contains (k))
                        .Do (k => k.Handled = true)
                        .Select (k => Action (app, k, OnNewRow (), BranchAt (list.SelectedItem), branches, Current ())))
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        // A merge stopped with conflicts → offer to abort it (the conflicted files are in the status view)
        Q += rzeka.Loom<GitActionResponse, BranchConfirmed> (
            list,
            done => done
                .Where (r => !r.WasSuccessful && r.Request.Description == "merge"
                             && GitSync.Run ("rev-parse", "--quiet", "--verify", "MERGE_HEAD").ExitCode == 0)
                .Select (_ => MessageBox.Query (app, "merge conflicts",
                    "The merge stopped with conflicts.\nResolve them (the files are in the status view, then commit),\nor abort to go back to how it was before.",
                    "Abort merge", "Keep and resolve") == 0
                    ? new BranchConfirmed ("merge --abort", [["merge", "--abort"]])
                    : null)
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        // BranchConfirmed → its git commands, in order
        Q += rzeka.Loom<BranchConfirmed, GitActionRequest> (
            list,
            confirmed => confirmed.SelectMany (c => c.Commands.Select (args =>
                new GitActionRequest (c.Description, args, c.ChangesHistory)))
        );

        return Q;
    }

    /// <summary>"● name   ↑2 ↓1  ✓ merged  PR #12   3 days ago": current marker, name, upstream status, merged, PR, date.</summary>
    private static string Render (BranchEntry b, int width, PullRequestInfo? pr)
    {
        string marker = b.IsCurrent ? $"{Theme.Sgr (Theme.Header)}●{Reset}" : " ";
        string name = $"{Theme.Sgr (b.IsMain ? Theme.MainBranchColor : Theme.BranchColor)}{b.Name}{Reset}{new string (' ', width - b.Name.GetColumns ())}";

        List<string> status = [];
        if (b.Ahead > 0)
        {
            status.Add ($"{Theme.Sgr (Theme.StagedColor)}↑{b.Ahead}{Reset}");
        }
        if (b.Behind > 0)
        {
            status.Add ($"{Theme.Sgr (Theme.UnstagedColor)}↓{b.Behind}{Reset}");
        }
        if (b.UpstreamGone)
        {
            status.Add ($"{Faint}upstream gone{Reset}");
        }
        if (b.IsDone)
        {
            status.Add ($"{Faint}✓ merged{Reset}");
        }
        if (pr is { IsOpen: true })
        {
            status.Add ($"{Theme.Sgr (Theme.StagedColor)}PR #{pr.Number}{Reset}");
        }
        else if (pr is not null)
        {
            status.Add ($"{Faint}PR #{pr.Number} {(pr.IsMerged ? "merged" : "closed")}{Reset}");
        }

        return $" {marker} {name}  {string.Join (" ", status)}{(status.Count > 0 ? "  " : "")}{Faint}{b.Date}{Reset}";
    }

    private static string? Remote ()
    {
        string[] remotes = GitSync.Run ("remote").Output.Split ('\n', StringSplitOptions.RemoveEmptyEntries);
        return remotes.Contains ("origin") ? "origin" : remotes.FirstOrDefault ();
    }

    // Terminal.Gui makes the last button the default (Enter); risky actions keep the safe "No" last

    /// <summary>Enter: new branch on the first row, switch to a local branch, or a tracking branch for a remote one.</summary>
    private static BranchConfirmed? Enter (IApplication app, bool newRow, BranchEntry? branch, List<BranchEntry> all)
    {
        if (newRow)
        {
            return NewBranch (app, "HEAD");
        }
        if (branch is null)
        {
            return null;
        }
        if (branch.IsCurrent)
        {
            MessageBox.Query (app, "switch", $"You're already on {branch.Name}.", "OK");
            return null;
        }
        if (!branch.IsRemote)
        {
            return new BranchConfirmed ("switch", [["switch", branch.Name]]);
        }

        // A remote branch: switch to the local one with the same name, or create it, tracking the remote
        string local = branch.RemoteParts.Branch;
        return all.Any (b => !b.IsRemote && b.Name == local)
            ? new BranchConfirmed ("switch", [["switch", local]])
            : new BranchConfirmed ("switch", [["switch", "--track", branch.Name]]);
    }

    private static BranchConfirmed? Action (IApplication app, Key key, bool newRow, BranchEntry? branch, List<BranchEntry> all, string current)
    {
        if (key == Key.F)
        {
            return new BranchConfirmed ("fetch", [["fetch", "--all", "--prune"]]);
        }
        if (key == Key.C)
        {
            return CleanUp (app, all, current);
        }
        if (key == Key.N)
        {
            return NewBranch (app, newRow || branch is null ? "HEAD" : branch.Name);
        }
        if (branch is null)
        {
            return null;
        }

        if (key == Key.R.WithShift)
        {
            if (branch.IsRemote)
            {
                MessageBox.Query (app, "rename", "Remote branches can't be renamed from here.", "OK");
                return null;
            }
            (string Name, int Button)? renamed = BranchDialogs.AskName (app, $"rename {branch.Name}", $"New name for {branch.Name}:", branch.Name, "Rename");
            return renamed is { } r ? new BranchConfirmed ("rename", [["branch", "-m", branch.Name, r.Name]]) : null;
        }

        if (key == Key.D)
        {
            return Delete (app, branch, current);
        }

        if (key == Key.M)
        {
            if (branch.IsCurrent)
            {
                MessageBox.Query (app, "merge", "That's the branch you're on. Select the branch to merge into it.", "OK");
                return null;
            }
            string count = GitSync.Run ("rev-list", "--count", $"HEAD..{branch.Name}").Output.Trim ();
            if (count == "0")
            {
                MessageBox.Query (app, "merge", $"Everything in {branch.Name} is already in {current}.", "OK");
                return null;
            }
            string commits = count == "1" ? "1 commit comes" : $"{count} commits come";

            // Catching up with main isn't a feature: git's default message ("Merge branch 'main' into …")
            // --no-edit: git would open an editor for the merge message, which can't work inside the TUI
            if (branch.IsMain)
            {
                return MessageBox.Query (app, "merge", $"Merge {branch.Name} into {current}?\n\n{commits} along.", "Merge", "No") == 0
                    ? new BranchConfirmed ("merge", [["merge", "--no-edit", branch.Name]])
                    : null;
            }

            // Any other branch: the merge commit is the branch's one line in the release notes (or none, for internal work)
            string? message = BranchDialogs.AskMerge (app, $"merge {branch.Name} into {current}",
                $"{commits} along. The merge commit is the line release notes show for it,\nunder the heading of its type.",
                branch.Name.Contains ('/') && branch.IsRemote ? branch.RemoteParts.Branch : branch.Name);
            // --no-ff: always a merge commit, even when git could just move the branch forward; without one the line is lost
            return message is null ? null : new BranchConfirmed ("merge", [["merge", "--no-ff", "--no-edit", "-m", message, branch.Name]]);
        }

        if (key == Key.U)
        {
            return UpdateFrom (app, branch, current);
        }

        if (key == Key.P)
        {
            if (branch.IsRemote)
            {
                MessageBox.Query (app, "push", "Select a local branch to push.", "OK");
                return null;
            }
            if (Remote () is not { } remote)
            {
                MessageBox.Query (app, "push", "This repo has no remote to push to.", "OK");
                return null;
            }
            string what = branch.Upstream is null ? $"Push {branch.Name} to {remote} and track it there?" : $"Push {branch.Name} to {branch.Upstream}?";
            return MessageBox.Query (app, "push", what, "Push", "No") == 0
                ? new BranchConfirmed ("push", [["push", "-u", remote, branch.Name]])
                : null;
        }

        return null;
    }

    /// <summary>
    ///     u: catch the current branch up with the selected one. A fast-forward when the current branch hasn't moved on
    ///     (no merge commit, it just moves forward); otherwise a normal merge is offered.
    /// </summary>
    private static BranchConfirmed? UpdateFrom (IApplication app, BranchEntry branch, string current)
    {
        if (branch.IsCurrent)
        {
            MessageBox.Query (app, "update", "Select the branch to update from (e.g. main), not the one you're on.", "OK");
            return null;
        }
        if (GitSync.Run ("merge-base", "--is-ancestor", branch.Name, "HEAD").ExitCode == 0)
        {
            MessageBox.Query (app, "update", $"{current} already has everything from {branch.Name}.", "OK");
            return null;
        }

        string count = GitSync.Run ("rev-list", "--count", $"HEAD..{branch.Name}").Output.Trim ();
        string commits = count == "1" ? "1 commit" : $"{count} commits";

        if (GitSync.Run ("merge-base", "--is-ancestor", "HEAD", branch.Name).ExitCode == 0)
        {
            return MessageBox.Query (app, "update",
                $"Move {current} forward to {branch.Name}?\n\n{commits}, and no merge commit:\n{current} hasn't moved on, so it can simply catch up (a fast-forward).",
                "Update", "No") == 0
                ? new BranchConfirmed ("update", [["merge", "--ff-only", branch.Name]])
                : null;
        }

        return MessageBox.Query (app, "update",
            $"{current} and {branch.Name} have both moved on,\nso {current} can't simply catch up.\n\nMerge {branch.Name} into {current} instead ({commits}, with a merge commit)?",
            "Merge", "No") == 0
            ? new BranchConfirmed ("merge", [["merge", "--no-edit", branch.Name]])
            : null;
    }

    private static BranchConfirmed? NewBranch (IApplication app, string start)
    {
        string startLabel = GitSync.Run ("log", "-1", "--format=%h %s", start).Output.Trim ();
        (string Name, int Button)? created = BranchDialogs.AskName (
            app, $"new branch from {start}", $"Starts at {startLabel}", "", "Create only", "Create and switch");
        if (created is not { } c)
        {
            return null;
        }
        return c.Button == 1
            ? new BranchConfirmed ("new branch", [["switch", "-c", c.Name, start]])
            : new BranchConfirmed ("new branch", [["branch", c.Name, start]]);
    }

    private static BranchConfirmed? Delete (IApplication app, BranchEntry branch, string current)
    {
        if (branch.IsCurrent)
        {
            MessageBox.Query (app, "delete", "You can't delete the branch you're on. Switch to another one first.", "OK");
            return null;
        }

        if (branch.IsRemote)
        {
            (string remote, string name) = branch.RemoteParts;
            return MessageBox.Query (app, "delete remote branch",
                $"Delete {name} on {remote}?\n\nThis removes it for everyone using {remote}.", "Delete on " + remote, "No") == 0
                ? new BranchConfirmed ("delete remote branch", [["push", remote, "--delete", name]])
                : null;
        }

        if (branch.Merged)
        {
            return MessageBox.Query (app, "delete", $"Delete {branch.Name}?\n\nEverything in it is already in {current}.", "Delete", "No") == 0
                ? new BranchConfirmed ("delete branch", [["branch", "-d", branch.Name]])
                : null;
        }

        string count = GitSync.Run ("rev-list", "--count", $"HEAD..{branch.Name}").Output.Trim ();
        return MessageBox.Query (app, "delete unmerged branch",
            $"{branch.Name} isn't merged into {current}.\n{(count == "1" ? "Its 1 commit" : $"{count} of its commits")} would only be findable through the reflog.\n\nDelete it anyway?",
            "Delete anyway", "No") == 0
            ? new BranchConfirmed ("delete branch", [["branch", "-D", branch.Name]])
            : null;
    }

    private static BranchConfirmed? CleanUp (IApplication app, List<BranchEntry> all, string current)
    {
        // Never offer main/master/trunk, even when they're behind the current branch
        List<BranchEntry> merged = all.Where (b => b.IsDone && !b.IsMain).ToList ();
        if (merged.Count == 0)
        {
            MessageBox.Query (app, "clean up", $"No merged branches: every other branch has something {current} doesn't.", "OK");
            return null;
        }

        List<string>? chosen = BranchDialogs.ChooseMerged (app, current, merged);
        // -D for squash-merged ones: git doesn't see them as merged, but their PR's merge has exactly this work
        HashSet<string> squashed = [.. merged.Where (b => !b.Merged).Select (b => b.Name)];
        return chosen is { Count: > 0 }
            ? new BranchConfirmed ("delete branches", chosen.Select (name => new[] { "branch", squashed.Contains (name) ? "-D" : "-d", name }).ToList ())
            : null;
    }

    /// <summary>
    ///     Marks local branches whose pull request was merged on GitHub while git doesn't count them as merged (a squash
    ///     merge makes a new commit). Only when the branch is still exactly what the PR had: later commits aren't merged.
    /// </summary>
    private static List<BranchEntry> MarkSquashMerged (List<BranchEntry> all, Dictionary<string, PullRequestInfo> pullRequests) =>
        all.Select (b => b with
            {
                SquashMerged = !b.IsRemote && !b.IsCurrent && !b.Merged
                               && pullRequests.TryGetValue (b.Name, out PullRequestInfo? pr)
                               && pr.IsMerged && pr.HeadCommit.StartsWith (b.Commit, StringComparison.Ordinal)
            })
            .ToList ();

    /// <summary>
    ///     r: a pull request for the branch into main. Pushes it first when GitHub doesn't have it, or not all of it.
    ///     The title gets the type's emoji like a merge message, so the merge lands under the right release-notes heading.
    /// </summary>
    private static PullRequestRequest? AskPullRequest (IApplication app, BranchEntry? branch, List<BranchEntry> all,
        Dictionary<string, PullRequestInfo> pullRequests)
    {
        if (branch is null || branch.IsRemote)
        {
            MessageBox.Query (app, "pull request", "Select a local branch to open a pull request for.", "OK");
            return null;
        }
        if (branch.IsMain)
        {
            MessageBox.Query (app, "pull request", $"{branch.Name} is where pull requests go: select the branch with the work.", "OK");
            return null;
        }
        string? remote = Remote ();
        if (PullRequests.WhyNot (remote) is { } why)
        {
            MessageBox.Query (app, "pull request", why, "OK");
            return null;
        }
        if (pullRequests.TryGetValue (branch.Name, out PullRequestInfo? open) && open.IsOpen)
        {
            if (MessageBox.Query (app, "pull request", $"PR #{open.Number} is already open for {branch.Name}.\nNew commits go into it with a push (p).",
                    "Open in browser", "OK") == 0)
            {
                PullRequests.OpenInBrowser (open.Url);
            }
            return null;
        }

        string? target = all.FirstOrDefault (b => !b.IsRemote && b.IsMain)?.Name;
        string range = target is null ? branch.Name : $"{target}..{branch.Name}";
        string[] commits = GitSync.Run ("log", "--reverse", "--format=%s", range).Output.Split ('\n', StringSplitOptions.RemoveEmptyEntries);
        if (commits.Length == 0)
        {
            MessageBox.Query (app, "pull request", $"{branch.Name} has nothing that {target} doesn't.", "OK");
            return null;
        }

        bool push = branch.Upstream is null || branch.Ahead > 0;
        string pushing = branch.Upstream is null ? $"It's pushed to {remote} first." : branch.Ahead > 0 ? $"Its {branch.Ahead} new commit(s) are pushed first." : "";
        string count = commits.Length == 1 ? "1 commit" : $"{commits.Length} commits";
        (string Title, string Body)? answer = BranchDialogs.AskPullRequest (app,
            $"pull request {branch.Name} → {target ?? "the default branch"}",
            $"{count}. {pushing}\nThe title is the line release notes show for it, once merged.",
            branch.Name,
            string.Join ('\n', commits.Select (c => $"- {TerminalText.NormalizeEmoji (c)}")));
        return answer is { } a ? new PullRequestRequest (branch.Name, target, remote!, push, a.Title, a.Body) : null;
    }
}
