using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     The spells behind the files view: every file and folder in the repo with whether git tracks it, a fuzzy search,
///     and untrack (u), ignore + untrack (i), track anyway (a) and untrack every tracked-but-ignored file (U).
/// </summary>
public static class FilesPanel
{
    private const int MaxRows = 1000;
    private const string Reset = "\x1b[0m", Faint = "\x1b[2m", Bold = "\x1b[1m";

    public static IDisposable Bind (IRzeka rzeka, TextField search, AnsiListView list, IApplication app, Action focusMenu)
    {
        CollectibleDisposable Q = new ();
        List<RepoFile> files = [];
        List<RepoFile?> rowFile = [];

        list.IsSelectable = i => i < rowFile.Count && rowFile[i] is not null;
        RepoFile? FileAt (int? row) => row is int i && i < rowFile.Count ? rowFile[i] : null;
        List<RepoFile> Problems () => files.Where (f => f.State == TrackState.TrackedButIgnored).ToList ();

        // ── Loading ─────────────────────────────────────────────────────────

        // Entering the view, any git action, or an outside change → reload
        Q += rzeka.Loom<ViewSelected, FilesRequest> (
            list,
            views => views.Where (v => v.View == AppView.Files).Select (_ => new FilesRequest ())
        );
        Q += rzeka.Loom<GitActionResponse, FilesRequest> (list, done => done.Select (_ => new FilesRequest ()));
        Q += rzeka.Loom<RepoChanged, FilesRequest> (list, changes => changes.Select (_ => new FilesRequest ()));

        // FilesRequest → four git ls-files → FilesResponse
        Q += rzeka.Shuttle<FilesRequest, FilesResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    async Task<string> LsFiles (params string[] args) =>
                        (await ProcessRunner.RunAsync ("git", ["ls-files", "-z", .. args], ct: ct)).Text;

                    string tracked = await LsFiles ();
                    string untracked = await LsFiles ("--others", "--exclude-standard");
                    string ignored = await LsFiles ("--others", "--ignored", "--exclude-standard", "--directory");
                    string trackedIgnored = await LsFiles ("--cached", "--ignored", "--exclude-standard");
                    return new FilesResponse (req, true, RepoFile.Build (tracked, untracked, ignored, trackedIgnored));
                }))
                .Switch ()
        );

        // FilesResponse → list (with the current search)
        Q += rzeka.Weave<FilesResponse> (
            list,
            responses => responses.Subscribe (r =>
            {
                files = r.Files;
                Render ();
            })
        );

        // Typing in the search field → filter right away (no git involved)
        search.TextChanged += (_, _) => Render ();

        void Render ()
        {
            string query = search.Text.Trim ();
            string? selectedPath = FileAt (list.SelectedItem)?.Path;

            List<string> rows = [];
            rowFile = [];

            // The problem group first: tracked files a .gitignore rule matches
            List<(RepoFile File, int[] Positions)> problems = Matches (Problems (), query);
            if (problems.Count > 0)
            {
                Heading ($"{Theme.Sgr (Theme.UnstagedColor)}tracked, but .gitignore matches ({problems.Count}){Reset}{Faint}  · U untracks all{Reset}");
                foreach ((RepoFile f, int[] p) in problems)
                {
                    Row (f, p);
                }
            }

            List<(RepoFile File, int[] Positions)> matches = Matches (files.Where (f => f.State != TrackState.TrackedButIgnored), query);
            Heading ($"{Faint}{(query.Length == 0 ? "all files" : "matches")} ({matches.Count}){Reset}");
            foreach ((RepoFile f, int[] p) in matches.Take (MaxRows))
            {
                Row (f, p);
            }
            if (matches.Count > MaxRows)
            {
                Heading ($"{Faint}… {matches.Count - MaxRows} more, type to narrow down{Reset}");
            }
            if (matches.Count == 0 && problems.Count == 0)
            {
                Heading ($"{Faint}  no matches{Reset}");
            }

            list.SetAnsi (string.Join ('\n', rows));
            int same = selectedPath is null ? -1 : rowFile.FindIndex (f => f?.Path == selectedPath);
            list.SelectedItem = null;                                          // so the next line always raises ValueChanged
            list.SelectedItem = same >= 0 ? same : list.NearestSelectable (0);

            void Heading (string text)
            {
                rows.Add ($" {text}");
                rowFile.Add (null);
            }

            void Row (RepoFile f, int[] positions)
            {
                rows.Add (RenderRow (f, positions));
                rowFile.Add (f);
            }
        }

        // ── Moving between the search field and the list ───────────────────

        search.KeyDown += (_, key) =>
        {
            if (key == Key.CursorDown || key == Key.Enter || key == Key.PageDown)
            {
                key.Handled = true;
                list.SetFocus ();
            }
            else if (key == Key.Esc)
            {
                key.Handled = true;
                if (search.Text.Length > 0)
                {
                    search.Text = "";          // first Esc clears the search, the next one goes to the menu
                }
                else
                {
                    focusMenu ();
                }
            }
        };
        list.KeyDown += (_, key) =>
        {
            if (key == Key.Esc || key == new Key ('/'))
            {
                key.Handled = true;
                search.SetFocus ();
            }
            else if (key == Key.CursorLeft)
            {
                key.Handled = true;
                focusMenu ();
            }
        };

        // ── Preview ─────────────────────────────────────────────────────────

        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
                    h => list.ValueChanged += h,
                    h => list.ValueChanged -= h)
                .Select (e => new RepoFileSelected (FileAt (e.EventArgs.NewValue)))
        );

        // While the files list is showing (not a file's history)
        Q += rzeka.Loom<RepoFileSelected, ViewSelected, FileHistoryOpened, PreviewRequest> (
            list,
            (selected, views, history) => selected
                .CombineLatestMatter (views, history)
                .Where (t => t.Item2.View == AppView.Files && t.Item3.Path is null)
                .Select (t => new PreviewRequest (t.Item1.File is { } f
                    ? new PreviewTarget.RepoFileInfo (f.Path, f.State)
                    : new PreviewTarget.Message ("no file selected: type to search")))
        );

        // ── Actions ─────────────────────────────────────────────────────────

        // Enter on a tracked file or folder → its history
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<CommandEventArgs> (h => list.Accepting += h, h => list.Accepting -= h)
                .Do (e => e.EventArgs.Handled = true)
                .Select (_ => FileAt (list.SelectedItem))
                .Where (f => f is not null && HasHistory (app, f))
                .Select (f => new FileHistoryOpenRequested (f!.Path))
        );

        Key[] actionKeys = [Key.U, Key.I, Key.A, Key.U.WithShift];
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
                .Select (e => e.EventArgs)
                .Where (k => actionKeys.Contains (k))
                .Do (k => k.Handled = true)
                .Select (k => k == Key.U.WithShift
                    ? UntrackAll (app, Problems ())
                    : FileAt (list.SelectedItem) is { } f ? Action (app, k, f) : null)
                .Where (confirmed => confirmed is not null)
                .Select (confirmed => confirmed!)
        );

        Q += rzeka.Loom<FilesConfirmed, GitActionRequest> (
            list,
            confirmed => confirmed.SelectMany (c => c.Commands.Select (args => new GitActionRequest (c.Description, args)))
        );

        return Q;
    }

    private static bool HasHistory (IApplication app, RepoFile file)
    {
        if (file.State is TrackState.Tracked or TrackState.TrackedButIgnored)
        {
            return true;
        }
        MessageBox.Query (app, "history", $"{file.Path} isn't tracked, so git has no history for it.", "OK");
        return false;
    }

    /// <summary>The files matching the query, best first (in path order when there's no query).</summary>
    private static List<(RepoFile File, int[] Positions)> Matches (IEnumerable<RepoFile> files, string query)
    {
        var scored = files
            .Select (f => (File: f, Match: RepoFile.Fuzzy (f.Path, query)))
            .Where (x => x.Match is not null)
            .Select (x => (x.File, x.Match!.Value.Score, x.Match.Value.Positions));
        return (query.Length == 0 ? scored : scored.OrderByDescending (x => x.Score))
            .Select (x => (x.File, x.Positions))
            .ToList ();
    }

    /// <summary>"✓ src/Main.cs" with the matched letters highlighted; ignored files dimmed.</summary>
    private static string RenderRow (RepoFile f, int[] positions)
    {
        (string marker, string color) = f.State switch
        {
            TrackState.Tracked => ("✓", Theme.Sgr (Theme.StagedColor)),
            TrackState.TrackedButIgnored => ("⚠", Theme.Sgr (Theme.UnstagedColor)),
            TrackState.Untracked => ("·", Theme.Sgr (Theme.UnstagedColor)),
            _ => (" ", Faint)
        };
        string normal = f.State == TrackState.Ignored ? Faint : "";
        string highlight = Bold + Theme.Sgr (Theme.Header);

        System.Text.StringBuilder sb = new ($"   {color}{marker}{Reset} {normal}");
        HashSet<int> matched = [.. positions];
        for (int i = 0; i < f.Path.Length; i++)
        {
            sb.Append (matched.Contains (i) ? $"{highlight}{f.Path[i]}{Reset}{normal}" : f.Path[i].ToString ());
        }
        sb.Append (Reset);
        if (f.State is TrackState.Untracked or TrackState.Ignored)
        {
            sb.Append ($"  {Faint}{(f.State == TrackState.Untracked ? "untracked" : "ignored")}{Reset}");
        }
        return sb.ToString ();
    }

    private const string UntrackWarning =
        "It stays on your disk; git stops tracking it (a staged change, commit it as usual).\n\n" +
        "⚠ When others pull that commit, git deletes it from their disk.\n" +
        "⚠ If it ever contained a secret, it's still in the history.";

    // Terminal.Gui makes the last button the default (Enter), so the safe "No" always comes last
    private static FilesConfirmed? Action (IApplication app, Key key, RepoFile file)
    {
        string path = file.Path.TrimEnd ('/');
        bool tracked = file.State is TrackState.Tracked or TrackState.TrackedButIgnored;

        if (key == Key.U)
        {
            if (!tracked)
            {
                MessageBox.Query (app, "untrack", $"{file.Path} isn't tracked, there's nothing to untrack.", "OK");
                return null;
            }
            return MessageBox.Query (app, "untrack", $"Untrack {file.Path}?\n\n{UntrackWarning}", "Untrack", "No") == 0
                ? new FilesConfirmed ("untrack", [["rm", "--cached", "-r", "-q", "--", path]])
                : null;
        }

        if (key == Key.I)
        {
            if (file.State is TrackState.Ignored or TrackState.TrackedButIgnored)
            {
                string rule = GitSync.Run ("check-ignore", "-v", "--no-index", "--", path).Output.Split ('\t')[0];
                if (file.State == TrackState.Ignored)
                {
                    MessageBox.Query (app, "ignore", $"{file.Path} is already ignored by {rule}.", "OK");
                    return null;
                }
                // Already matched by a rule: untracking is all that's missing
                return MessageBox.Query (app, "ignore", $"{rule} already matches {file.Path}.\nUntrack it so the rule takes over?\n\n{UntrackWarning}", "Untrack", "No") == 0
                    ? new FilesConfirmed ("untrack", [["rm", "--cached", "-r", "-q", "--", path]])
                    : null;
            }
            return Ignore (app, file, tracked);
        }

        if (key == Key.A)
        {
            if (tracked)
            {
                MessageBox.Query (app, "track", $"{file.Path} is already tracked.", "OK");
                return null;
            }
            if (file.State == TrackState.Untracked)
            {
                return new FilesConfirmed ("track", [["add", "--", path]]);
            }
            string rule = GitSync.Run ("check-ignore", "-v", "--", path).Output.Split ('\t')[0];
            return MessageBox.Query (app, "track anyway",
                $"{file.Path} is ignored by {rule}.\nTrack it anyway (git add -f)?\n\nThe rule stays, but git will track this one from now on.", "Track", "No") == 0
                ? new FilesConfirmed ("track", [["add", "-f", "--", path]])
                : null;
        }

        return null;
    }

    /// <summary>i: a .gitignore pattern (editable), appended to the repo's .gitignore, then untrack if tracked.</summary>
    private static FilesConfirmed? Ignore (IApplication app, RepoFile file, bool tracked)
    {
        string? pattern = null;
        using Dialog dialog = new () { Title = "ignore" };
        Label info = new ()
        {
            Text = $"Add this pattern to .gitignore{(tracked ? " and untrack it" : "")}:\n" +
                   "  /path   only this exact path (from the repo root)\n" +
                   "  name/   every folder with that name, anywhere",
            X = 0, Y = 0
        };
        TextField field = new () { Text = "/" + file.Path, X = 0, Y = 4, Width = 56 };
        Label warning = new () { Text = tracked ? UntrackWarning : "", X = 0, Y = 6 };
        dialog.Add (info, field, warning);

        Button cancel = new () { Title = "Cancel" };
        Button ignore = new () { Title = "Ignore" };
        dialog.AddButton (cancel);
        dialog.AddButton (ignore);
        void Confirm ()
        {
            if (field.Text.Trim ().Length == 0)
            {
                return;
            }
            pattern = field.Text.Trim ();
            app.RequestStop (dialog);
        }
        ignore.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        field.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        field.SetFocus ();
        app.Run (dialog);

        if (pattern is null)
        {
            return null;
        }

        // Append the pattern to the root .gitignore (written here, at the moment you confirm), then stage it
        string root = GitSync.Run ("rev-parse", "--show-toplevel").Output.Trim ();
        string gitignore = Path.Combine (root, ".gitignore");
        string existing = File.Exists (gitignore) ? File.ReadAllText (gitignore) : "";
        File.AppendAllText (gitignore, (existing.Length > 0 && !existing.EndsWith ('\n') ? "\n" : "") + pattern + "\n");

        List<string[]> commands = [];
        if (tracked)
        {
            commands.Add (["rm", "--cached", "-r", "-q", "--", file.Path.TrimEnd ('/')]);
        }
        commands.Add (["add", "--", ".gitignore"]);
        return new FilesConfirmed ("ignore", commands);
    }

    /// <summary>U: untrack every tracked file a .gitignore rule matches.</summary>
    private static FilesConfirmed? UntrackAll (IApplication app, List<RepoFile> problems)
    {
        if (problems.Count == 0)
        {
            MessageBox.Query (app, "untrack all", "No tracked file matches a .gitignore rule. 🎉", "OK");
            return null;
        }

        string list = string.Join ("\n", problems.Take (8).Select (f => "  " + f.Path)) + (problems.Count > 8 ? $"\n  … and {problems.Count - 8} more" : "");
        return MessageBox.Query (app, "untrack all",
            $"Untrack {(problems.Count == 1 ? "this file" : $"these {problems.Count} files")} that .gitignore already matches?\n\n{list}\n\n{UntrackWarning}", "Untrack all", "No") == 0
            ? new FilesConfirmed ("untrack", [["rm", "--cached", "-q", "--", .. problems.Select (f => f.Path)]])
            : null;
    }
}
