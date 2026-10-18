using Terminal.Gui.App;
using Terminal.Gui.Input;
using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Usagit;
#if DEBUG
using Rzeka.Dev;
#endif

// usagit --version: print it and stop, before the TUI starts
string version = AppVersion ();
if (args.Contains ("--version"))
{
    Console.WriteLine ($"usagit {version}");
    return;
}

// usagit works on the whole repo: run every git command from its root, wherever usagit was started.
// (git status reports paths from the root, but git add / git diff read them from the current folder.)
string repoRoot = GitSync.Run ("rev-parse", "--show-toplevel").Output.Trim ();
if (repoRoot.Length == 0)
{
    Console.Error.WriteLine ("usagit: not inside a git repository");
    Environment.ExitCode = 1;
    return;
}
Directory.SetCurrentDirectory (repoRoot);

using IApplication app = Application.Create ();

string graphAnsi = ColorGraph (RunGitGraph ().TrimEnd ('\n'));
List<string> graphLines = AnsiParser.Strip (graphAnsi).Split ('\n').ToList ();   // plain text, for finding the hashes
// Your c… aliases from git config; crelease stays out: it's tags → 🌒 release that makes the release commit
List<CommitOption> commitOptions = CommitOption.Load ().Where (o => o.Alias != "crelease").ToList ();
app.Init ();

var mainThread = new SynchronizationContextScheduler (new TuiMainThreadContext (app));
var spring = new Spring();

#if DEBUG
IDisposable devServer = spring.EnableDevServer();
#endif

IRzeka rzeka = spring.Create ("usagit", mainThread);
CollectibleDisposable Q = new ();

using Window window = new () { Title = $"° usagit {version} °" };
window.SetScheme (Theme.App);

// The title in the neon green, drawn over the window's own title (title and border share one color, like the heart)
Label titleLabel = new () { Text = window.Title, X = 2, Y = 0 };     // column 2 in "┌┤° usagit …"
titleLabel.SetScheme (Theme.Accent);
window.Border.GetOrCreateView ().Add (titleLabel);

Label label = new ()
{
    Text = "Hello, Terminal.Gui v2!",
    X = Pos.Center (),
    Y = Pos.Center ()
};

const int MascotHeight = 13;   // 11 rows of image + the frame's border
const int HintHeight = 1;      // the shortcut hint bar at the bottom

FrameView left = new ()
{
    Title = "menu",
    X = 0,
    Y = 0,
    Width = Dim.Percent (20),
    Height = Dim.Fill (MascotHeight + HintHeight)     // leave room for Usagi and the hint bar below
};

FrameView mascot = new ()
{
    Title = "♥",
    X = 0,
    Y = Pos.Bottom (left),
    Width = Dim.Width (left),
    Height = MascotHeight
};
mascot.Add (new ChafaView (Path.Combine (AppContext.BaseDirectory, "usagihappy.gif"))
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    // chafa playground: uncomment to try, `chafa --help` lists everything
    Options =
    [
        // Characters to draw with
        // "--symbols=block",           // solid blocks only, chunky
        // "--symbols=half",            // half blocks, soft and classic
        "--symbols=sextant",            // 2x3 mosaic blocks, finer detail
        // "--symbols=braille",         // braille dots, tiny and sparkly
        // "--symbols=ascii",           // plain ASCII art
        // "--symbols=all",             // everything chafa knows
        // "--fill=block",              // characters used for gradients

        // Dithering: only works together with a smaller palette (--colors=256 or less), no effect in full color
        "--dither=bayer",          // regular pattern
        // "--dither=diffusion",        // noisy, more natural
        "--dither-grain=1x1",        // grain size in 1/8ths of a cell (1, 2, 4 or 8)
        "--dither-intensity=0.5",
        "--work=9",

        // Colors
        "--colors=240",
        // "--colors=256",              // fewer colors: 256, 16, 8, 2
        // "--colors=2",                // black and white
        // "--color-space=din99d",      // perceptual color matching, often nicer
        // "--color-extractor=median",     // light smoothing: stray pixels don't muddy a cell's color
        // "--fg-only",                 // only color the characters, keep the panel background
        // "--invert",

        // Fit and quality
        "--align=center",               // center her in the box
        // "--stretch",                 // fill the box, ignore proportions
        // "--font-ratio=1/2",          // width/height of your font's cells
        // "--work=9",                  // 1-9, more CPU for a better picture
        // "--preprocess=off",
    ]
});

FrameView middle = new ()
{
    Title = "status",
    X = Pos.Right (left),
    Y = 0,
    Width = Dim.Percent (30),
    Height = Dim.Fill (HintHeight)
};

FrameView right = new ()
{
    Title = "preview",
    X = Pos.Right (middle),
    Y = 0,
    Width = Dim.Fill (),      // the remaining ~50%
    Height = Dim.Fill (HintHeight)
};

AppView[] menuViews = [AppView.Status, AppView.Commit, AppView.Log, AppView.Tags, AppView.Branches, AppView.Stash, AppView.Files];
AnsiListView menu = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill ()
};
menu.SetAnsi (string.Join ('\n', menuViews.Select (v => $" {v.ToString ().ToLowerInvariant ()}")));
left.Add (menu);

StatusListView statusList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill ()
};

AnsiListView graphList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false
};
graphList.SetAnsi (graphAnsi);

List<ChangedFile> commitFiles = [];
ListView fileList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false
};
// The commit view: the commit types on top, and below them a small reminder of what each one is for
View commitView = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false,
    CanFocus = true
};
AnsiListView commitList = new ()
{
    Width = Dim.Fill (),
    Height = commitOptions.Count
};
commitList.SetAnsi (string.Join ('\n', commitOptions.Select (o => o.Render ())));
AnsiView commitLegend = new ()
{
    Y = Pos.Bottom (commitList) + 1,
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    CanFocus = false
};
commitLegend.SetAnsi (CommitTypes.Legend (commitOptions));
commitView.Add (commitList, commitLegend);

AnsiListView tagList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false
};

AnsiListView branchList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false
};

// The files view: a search field above the list of every file in the repo
View filesPanel = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false,
    CanFocus = true
};
Label searchLabel = new () { Text = " search ", X = 0, Y = 0 };
TextField searchField = new () { X = Pos.Right (searchLabel), Y = 0, Width = Dim.Fill () };
AnsiListView repoFilesList = new ()
{
    Y = 1,
    Width = Dim.Fill (),
    Height = Dim.Fill ()
};
// A file's history takes the list's place (Enter on a file)
AnsiListView historyList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false
};
filesPanel.Add (searchLabel, searchField, repoFilesList, historyList);
string? historyTitle = null;

// The stash view: the stash list, or an opened stash's files in its place
View stashView = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill (),
    Visible = false,
    CanFocus = true
};
AnsiListView stashList = new () { Width = Dim.Fill (), Height = Dim.Fill () };
AnsiListView stashFileList = new () { Width = Dim.Fill (), Height = Dim.Fill (), Visible = false };
stashView.Add (stashList, stashFileList);
string? stashTitle = null;

middle.Add (statusList, commitView, graphList, fileList, tagList, branchList, stashView, filesPanel);

AnsiView preview = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill ()
};
right.Add (preview);

// A green heart drawn over the frame's title; the title and border lines share one color, so it needs its own label
Label heart = new () { Text = mascot.Title, X = 2, Y = 0 };     // column 2 in "╭┤♥├"
heart.SetScheme (Theme.Accent);
mascot.Border.GetOrCreateView ().Add (heart);

// The bottom line: the shortcuts for whichever panel has focus
AnsiView hintBar = new ()
{
    X = 0,
    Y = Pos.AnchorEnd (HintHeight),
    Width = Dim.Fill (),
    Height = HintHeight,
    CanFocus = false
};
hintBar.VerticalScrollBar.VisibilityMode = ScrollBarVisibilityMode.None;
hintBar.HorizontalScrollBar.VisibilityMode = ScrollBarVisibilityMode.None;

window.Add (left, mascot, middle, right, hintBar);

Q += PreviewPanel.Bind (rzeka, preview);
preview.ScrollFrom (statusList);  // Shift+arrows / Shift+PgUp/PgDn scroll the preview from the lists
preview.ScrollFrom (graphList);
preview.ScrollFrom (fileList);
preview.ScrollFrom (commitList);
preview.ScrollFrom (tagList);
preview.ScrollFrom (branchList);
preview.ScrollFrom (repoFilesList);
preview.ScrollFrom (historyList);
preview.ScrollFrom (stashList);
preview.ScrollFrom (stashFileList);

Q += GitActions.Bind (rzeka, window, app);
Q += StatusPanel.Bind (rzeka, statusList, app);
Q += CommitPanel.Bind (rzeka, commitList, commitOptions, app);
Q += TagPanel.Bind (rzeka, tagList, app);
Q += BranchPanel.Bind (rzeka, branchList, app);
Q += StashPanel.Bind (rzeka, stashList, stashFileList, app, title =>
{
    stashTitle = title;
    if (Shown (stashView))
    {
        middle.Title = title ?? "stash";
    }
});
Q += FilesPanel.Bind (rzeka, searchField, repoFilesList, app, () => menu.SetFocus ());
Q += FileHistoryPanel.Bind (
    rzeka,
    historyList,
    [searchLabel, searchField, repoFilesList],
    title =>
    {
        historyTitle = title;
        if (Shown (filesPanel))
        {
            middle.Title = title ?? "files";
        }
    },
    () =>
    {
        if (Shown (filesPanel))
        {
            repoFilesList.SetFocus ();
        }
    });

// ── Menu and layout ─────────────────────────────────────────────────────────

// Selection in the menu → ViewSelected (its only writer)
Q += rzeka.Strand (
    menu,
    Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
            h => menu.ValueChanged += h,
            h => menu.ValueChanged -= h)
        .Where (e => e.EventArgs.NewValue is int)
        .Select (e => new ViewSelected (menuViews[e.EventArgs.NewValue!.Value]))
);

// Which list the middle panel shows: the status, the graph, or an opened commit's files
string filesTitle = "files";
View? pendingFocus = null;
string? filesHash = null;
Q += rzeka.Weave<ViewSelected, CommitOpened> (
    middle,
    (views, opened) => views
        .CombineLatestMatter (opened)
        .Subscribe (t =>
        {
            AppView view = t.Item1.View;
            string? hash = t.Item2.Hash;

            statusList.Visible = view == AppView.Status;
            commitView.Visible = view == AppView.Commit;
            tagList.Visible = view == AppView.Tags;
            branchList.Visible = view == AppView.Branches;
            filesPanel.Visible = view == AppView.Files;
            stashView.Visible = view == AppView.Stash;
            graphList.Visible = view == AppView.Log && hash is null;
            fileList.Visible = view == AppView.Log && hash is not null;

            // The graph gets half the width (the summary on the right is narrow); delta views keep the room for the diff
            middle.Width = Dim.Percent (graphList.Visible ? 50 : 30);

            if (fileList.Visible && filesHash != hash)
            {
                // A newly opened commit: its files are still loading, don't show the previous commit's
                filesHash = hash;
                commitFiles = [];
                fileList.SetSource (new ObservableCollection<string> ());
                filesTitle = $"files · {hash}";
            }

            middle.Title = view switch
            {
                AppView.Status => "status",
                AppView.Commit => "commit",
                AppView.Tags => "tags",
                AppView.Branches => "branches",
                AppView.Files => historyTitle ?? "files",
                AppView.Stash => stashTitle ?? "stash",
                _ => hash is null ? "log" : filesTitle
            };

            // A shortcut (like c in the status view) asked to land in the new view's list
            if (pendingFocus is not null && Shown (pendingFocus))
            {
                pendingFocus.SetFocus ();
                pendingFocus = null;
            }
        })
);

// Moving between the panels: Enter or → from the menu into the list, ← or Esc from the list back to the menu

// A view is only really shown when its containers are too (e.g. the search field inside the files panel)
static bool Shown (View view)
{
    for (View? v = view; v is not null; v = v.SuperView)
    {
        if (!v.Visible)
        {
            return false;
        }
    }
    return true;
}

// The list of the view selected in the menu, not just whichever list is visible: the switch to a newly selected view
// happens a moment later, and a quick ↓ → shouldn't land in the old view
void FocusSelectedList ()
{
    AppView view = menuViews[menu.SelectedItem ?? 0];
    View target = view switch
    {
        AppView.Status => statusList,
        AppView.Commit => commitList,
        AppView.Tags => tagList,
        AppView.Branches => branchList,
        AppView.Files => historyList.Visible ? historyList : searchField,
        AppView.Stash => stashFileList.Visible ? stashFileList : stashList,
        _ => fileList.Visible ? fileList : graphList
    };
    if (Shown (target))
    {
        target.SetFocus ();
    }
    else
    {
        pendingFocus = target;      // the layout Weave focuses it once it's shown
    }
}

menu.Accepting += (_, e) =>
{
    e.Handled = true;
    FocusSelectedList ();
};
menu.KeyDown += (_, key) =>
{
    if (key == Key.CursorRight)
    {
        key.Handled = true;
        FocusSelectedList ();
    }
};
// c in the status view → the commit list, right after staging
statusList.KeyDown += (_, key) =>
{
    if (key == Key.C)
    {
        key.Handled = true;
        pendingFocus = commitList;
        menu.SelectedItem = Array.IndexOf (menuViews, AppView.Commit);
    }
};

foreach (View list in new View[] { statusList, commitList, graphList, tagList, branchList, stashList })
{
    list.KeyDown += (_, key) =>
    {
        if (key == Key.CursorLeft || key == Key.Esc)
        {
            key.Handled = true;
            menu.SetFocus ();
        }
    };
}

// ── Graph ───────────────────────────────────────────────────────────────────

// Selection in the graph → CommitSelected
Q += rzeka.Strand (
    graphList,
    Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
            h => graphList.ValueChanged += h,
            h => graphList.ValueChanged -= h)
        .Select (e => e.EventArgs.NewValue is int i ? HashOf (graphLines[i]) : null)
        .Where (hash => hash is not null)        // graph connector lines have no commit
        .DistinctUntilChanged ()
        .Select (hash => new CommitSelected (hash!))
);

// While the graph is showing, preview the selected commit's summary
Q += rzeka.Loom<CommitSelected, CommitOpened, ViewSelected, PreviewRequest> (
    graphList,
    (selected, opened, views) => selected
        .CombineLatestMatter (opened, views)
        .Where (t => t.Item2.Hash is null && t.Item3.View == AppView.Log)
        .Select (t => new PreviewRequest (new PreviewTarget.CommitSummary (t.Item1.Hash)))
);

// Enter on a commit → CommitOpenRequested
Q += rzeka.Strand (
    graphList,
    Observable.FromEventPattern<CommandEventArgs> (
            h => graphList.Accepting += h,
            h => graphList.Accepting -= h)
        .Do (e => e.EventArgs.Handled = true)
        .Select (_ => graphList.SelectedItem is int i ? HashOf (graphLines[i]) : null)
        .Where (hash => hash is not null)
        .Select (hash => new CommitOpenRequested (hash!))
);

// The single writer of CommitOpened: open/close requests → which commit is open
rzeka.Pluck (window, new CommitOpened (null));   // seed: start on the graph (must come before the writer)
Q += rzeka.Loom<CommitOpenRequested, CommitCloseRequested, CommitOpened> (
    middle,
    (open, close) => Observable.Merge (
        open.Select (o => new CommitOpened (o.Hash)),
        close.Select (_ => new CommitOpened (null)))
);

// Back to the graph (the layout Weave above swaps the lists)
Q += rzeka.Weave<CommitOpened> (
    graphList,
    opened => opened
        .Where (o => o.Hash is null)
        .Subscribe (_ => graphList.SetFocus ())
);

// ── Files of the opened commit ──────────────────────────────────────────────

// CommitOpened → CommitFilesRequest
Q += rzeka.Loom<CommitOpened, CommitFilesRequest> (
    fileList,
    opened => opened
        .Where (o => o.Hash is not null)
        .Select (o => new CommitFilesRequest (o.Hash!))
);

// CommitFilesRequest → git diff-tree → CommitFilesResponse
Q += rzeka.Shuttle<CommitFilesRequest, CommitFilesResponse> (
    fileList,
    reqs => reqs
        .Select (req => Observable.FromAsync (async ct =>
        {
            ProcessResult r = await ProcessRunner.RunAsync (
                // --diff-merges=first-parent: a merge commit lists what it brought into its branch (without it: nothing)
                "git", ["diff-tree", "--no-commit-id", "-r", "--root", "--diff-merges=first-parent", "--name-status", "-z", req.Hash], ct: ct);
            return new CommitFilesResponse (req, r.Ok, r.Ok ? ChangedFile.ParseDiffTree (req.Hash, r.Text) : []);
        }))
        .Switch ()
);

// Files loaded → show them in place of the graph, unless the user already went back
Q += rzeka.Weave<CommitFilesResponse, CommitOpened> (
    fileList,
    (responses, opened) => responses
        .WithLatestFromMatter (opened)
        .Where (t => t.Item1.Request.Hash == t.Item2.Hash)
        .Subscribe (t =>
        {
            commitFiles = t.Item1.Files;
            filesHash = t.Item1.Request.Hash;
            filesTitle = $"files · {filesHash} ({commitFiles.Count})";
            fileList.SetSource (new ObservableCollection<string> (commitFiles.Select (f => f.Display)));
            middle.Title = filesTitle;
            fileList.SetFocus ();
            fileList.SelectedItem = null;                                // make sure the next line raises ValueChanged
            fileList.SelectedItem = commitFiles.Count > 0 ? 0 : null;
        })
);

// Selection in the file list → CommitFileSelected
Q += rzeka.Strand (
    fileList,
    Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
            h => fileList.ValueChanged += h,
            h => fileList.ValueChanged -= h)
        .Select (e => e.EventArgs.NewValue is int i && i < commitFiles.Count ? commitFiles[i] : null)
        .Where (file => file is not null)
        .Select (file => new CommitFileSelected (file!))
);

// CommitFileSelected → preview its diff (only for the open commit, while the log view is showing)
Q += rzeka.Loom<CommitFileSelected, CommitOpened, ViewSelected, PreviewRequest> (
    fileList,
    (selected, opened, views) => selected
        .CombineLatestMatter (opened, views)
        .Where (t => t.Item3.View == AppView.Log && t.Item2.Hash == t.Item1.File.Hash)
        .Select (t => new PreviewRequest (
            new PreviewTarget.CommitFile (t.Item1.File.Hash, t.Item1.File.Path, t.Item1.File.OrigPath)))
);

// Esc or ← in the file list → CommitCloseRequested
Q += rzeka.Strand (
    fileList,
    Observable.FromEventPattern<Key> (
            h => fileList.KeyDown += h,
            h => fileList.KeyDown -= h)
        .Where (e => e.EventArgs == Key.Esc || e.EventArgs == Key.CursorLeft)
        .Do (e => e.EventArgs.Handled = true)
        .Select (_ => new CommitCloseRequested ())
);

// ── Shortcut hints and overview ─────────────────────────────────────────────

Shortcuts.Area FocusedArea () =>
    statusList.HasFocus ? Shortcuts.Area.Status
    : commitList.HasFocus ? Shortcuts.Area.Commit
    : graphList.HasFocus ? Shortcuts.Area.Log
    : fileList.HasFocus ? Shortcuts.Area.Files
    : tagList.HasFocus ? Shortcuts.Area.Tags
    : branchList.HasFocus ? Shortcuts.Area.Branches
    : historyList.HasFocus ? Shortcuts.Area.FileHistory
    : stashList.HasFocus ? Shortcuts.Area.Stash
    : stashFileList.HasFocus ? Shortcuts.Area.StashFiles
    : searchField.HasFocus || repoFilesList.HasFocus ? Shortcuts.Area.RepoFiles
    : preview.HasFocus ? Shortcuts.Area.Preview
    : Shortcuts.Area.Menu;

foreach (View view in new View[] { menu, statusList, commitList, graphList, fileList, tagList, branchList, searchField, repoFilesList, historyList, stashList, stashFileList, preview })
{
    view.HasFocusChanged += (_, _) => hintBar.SetAnsi (Shortcuts.Hint (FocusedArea ()));
}

// Ctrl+D quits from anywhere, even from inside a dialog or a text field
app.Keyboard.KeyDown += (_, key) =>
{
    if (key == Key.D.WithCtrl)
    {
        key.Handled = true;
        app.RequestStop ();          // whatever is on top: a dialog, or the main window
        app.RequestStop (window);    // and the main window behind a dialog
    }
};

// ? or F1 anywhere → the git commands behind the view you're in
window.KeyDown += (_, key) =>
{
    if (key == new Key ('?') || key == Key.F1)
    {
        key.Handled = true;
        GitHelp.Show (app, FocusedArea ());
    }
};

// ── Jumping to a commit, tagging from the log ───────────────────────────────

// Enter on a tag → close an opened commit (if any), then show the tagged commit in the graph
Q += rzeka.Loom<CommitJumpRequested, CommitCloseRequested> (
    graphList,
    jumps => jumps.Select (_ => new CommitCloseRequested ())
);
int RowOf (string hash) => graphLines.FindIndex (line => HashOf (line) is { } h && (h.StartsWith (hash) || hash.StartsWith (h)));
string? pendingJump = null;      // a commit the graph doesn't show yet (it reloads after committing)

Q += rzeka.Weave<CommitJumpRequested> (
    graphList,
    jumps => jumps.Subscribe (j =>
    {
        int row = RowOf (j.Hash);
        if (row >= 0)
        {
            graphList.SelectedItem = row;
        }
        else
        {
            pendingJump = j.Hash;           // the graph reload below selects it once it's there
        }

        if (graphList.Visible)
        {
            graphList.SetFocus ();          // already in the log (e.g. Enter on a junction)
        }
        else
        {
            pendingFocus = graphList;
            menu.SelectedItem = Array.IndexOf (menuViews, AppView.Log);
        }
    })
);

// A commit, amend, reword, merge, revert, reset or detach went through → show where HEAD is now in the log
Q += rzeka.Loom<GitActionResponse, CommitJumpRequested> (
    graphList,
    done => done
        .Where (r => r.WasSuccessful && r.Request.Description is "commit" or "amend" or "reword" or "merge" or "detach" or "reset" or "revert" or "release tag")
        .Select (_ => new CommitJumpRequested (GitSync.Run ("rev-parse", "--short", "HEAD").Output.Trim ()))
);

// Enter on a junction row → the other end of that branch
Q += rzeka.Strand (
    graphList,
    Observable.FromEventPattern<CommandEventArgs> (
            h => graphList.Accepting += h,
            h => graphList.Accepting -= h)
        .Where (_ => graphList.SelectedItem is int i && HashOf (graphLines[i]) is null)
        .Do (e => e.EventArgs.Handled = true)
        .Select (_ => GraphJunctions.OtherEnd (graphLines, graphList.SelectedItem!.Value))
        .Where (row => row is int r && HashOf (graphLines[r]) is not null)
        .Select (row => new CommitJumpRequested (HashOf (graphLines[row!.Value])!))
);

// h on a commit in the graph → the ways to move HEAD there (look at it, branch, revert, reset)
Q += rzeka.Strand (
    graphList,
    Observable.FromEventPattern<Key> (
            h => graphList.KeyDown += h,
            h => graphList.KeyDown -= h)
        .Where (e => e.EventArgs == Key.H && graphList.SelectedItem is int i && HashOf (graphLines[i]) is not null)
        .Do (e => e.EventArgs.Handled = true)
        .Select (_ => HeadDialog.Show (app, HashOf (graphLines[graphList.SelectedItem!.Value])!))
        .Where (confirmed => confirmed is not null)
        .Select (confirmed => confirmed!)
);
// A revert stopped with conflicts → offer to abort it (the conflicted files are in the status view)
Q += rzeka.Loom<GitActionResponse, HeadConfirmed> (
    graphList,
    done => done
        .Where (r => !r.WasSuccessful && r.Request.Description == "revert"
                     && GitSync.Run ("rev-parse", "--quiet", "--verify", "REVERT_HEAD").ExitCode == 0)
        .Select (_ => MessageBox.Query (app, "revert conflicts",
            "The revert stopped with conflicts.\nResolve them (the files are in the status view, then commit),\nor abort to go back to how it was before.",
            "Abort revert", "Keep and resolve") == 0
            ? new HeadConfirmed ("revert --abort", [["revert", "--abort"]])
            : null)
        .Where (confirmed => confirmed is not null)
        .Select (confirmed => confirmed!)
);
Q += rzeka.Loom<HeadConfirmed, GitActionRequest> (
    graphList,
    confirmed => confirmed.SelectMany (c => c.Commands.Select (args => new GitActionRequest (c.Description, args, changesHistory: true)))
);

// t on a commit in the graph → the new-tag dialog for that commit
Q += rzeka.Strand (
    graphList,
    Observable.FromEventPattern<Key> (
            h => graphList.KeyDown += h,
            h => graphList.KeyDown -= h)
        .Where (e => e.EventArgs == Key.T && graphList.SelectedItem is int i && HashOf (graphLines[i]) is not null)
        .Do (e => e.EventArgs.Handled = true)
        .Select (_ => TagPanel.NewTag (app, HashOf (graphLines[graphList.SelectedItem!.Value])!))
        .Where (confirmed => confirmed is not null)
        .Select (confirmed => confirmed!)
);

// ── Graph reload ────────────────────────────────────────────────────────────

// The title line: usagit's version and the branch you're on, kept current after git actions and outside changes.
// Asked asynchronously like everything else: a synchronous git call on the UI thread here, once per git action, was
// what froze usagit after deleting several branches at once
Q += rzeka.Strand (window, Observable.Return (new CurrentBranchRequest ()));      // once at startup
Q += rzeka.Loom<GitActionResponse, CurrentBranchRequest> (window, done => done.Select (_ => new CurrentBranchRequest ()));
Q += rzeka.Loom<RepoChanged, CurrentBranchRequest> (
    window,
    changes => changes.Where (c => c.History).Select (_ => new CurrentBranchRequest ())
);

// CurrentBranchRequest → git branch --show-current (or the commit, when detached) → CurrentBranchResponse
Q += rzeka.Shuttle<CurrentBranchRequest, CurrentBranchResponse> (
    window,
    reqs => reqs
        .Select (req => Observable.FromAsync (async ct =>
        {
            ProcessResult branch = await ProcessRunner.RunAsync ("git", ["branch", "--show-current"], ct: ct);
            string name = branch.Text.Trim ();
            if (branch.Ok && name.Length == 0)
            {
                ProcessResult head = await ProcessRunner.RunAsync ("git", ["rev-parse", "--short", "HEAD"], ct: ct);
                name = $"detached at {head.Text.Trim ()}";
            }
            return new CurrentBranchResponse (req, branch.Ok, name);
        }))
        .Switch ()
);

// CurrentBranchResponse → the title
Q += rzeka.Weave<CurrentBranchResponse> (
    window,
    responses => responses
        .Where (r => r.WasSuccessful)
        .Subscribe (r =>
        {
            window.Title = $"° usagit {version} · ⎇ {r.Branch} °";
            titleLabel.Text = window.Title;   // the green copy on top
        })
);

// Changes made outside usagit (another terminal, your editor, an IDE) → RepoChanged
Q += rzeka.Strand (window, RepoWatcher.Changes ());

// Commits, branches or tags changed outside usagit → reload the graph
Q += rzeka.Loom<RepoChanged, GraphRequest> (
    graphList,
    changes => changes
        .Where (c => c.History)
        .Select (_ => new GraphRequest ())
);

// A commit or amend went through → reload the graph
Q += rzeka.Loom<GitActionResponse, GraphRequest> (
    graphList,
    done => done
        .Where (r => r.WasSuccessful && r.Request.ChangesHistory)
        .Select (_ => new GraphRequest ())
);

// GraphRequest → git-graph → GraphResponse
Q += rzeka.Shuttle<GraphRequest, GraphResponse> (
    graphList,
    reqs => reqs
        .Select (req => Observable.FromAsync (async ct =>
        {
            ProcessResult r = await ProcessRunner.RunAsync ("git-graph", GraphArgs (), ct: ct);
            return new GraphResponse (req, r.Ok, r.Ok ? ColorGraph (r.Text.TrimEnd ('\n')) : $"git-graph failed:\n{r.StdErr}");
        }))
        .Switch ()
);

// GraphResponse → graph list, keeping the selected commit (or selecting a pending jump's commit)
Q += rzeka.Weave<GraphResponse> (
    graphList,
    responses => responses.Subscribe (r =>
    {
        string? selectedHash = graphList.SelectedItem is int old && old < graphLines.Count ? HashOf (graphLines[old]) : null;
        graphAnsi = r.Ansi;
        graphLines = AnsiParser.Strip (graphAnsi).Split ('\n').ToList ();
        graphList.SetAnsi (graphAnsi, keepScroll: true);
        graphList.SelectedItem = null;

        // A jump waiting for this reload (e.g. the commit just made), otherwise stay on the same commit
        // (reloads also happen on their own now, after outside changes), otherwise the newest commit
        int row = pendingJump is { } hash ? RowOf (hash) : -1;
        if (row < 0 && selectedHash is not null)
        {
            row = RowOf (selectedHash);
        }
        pendingJump = null;
        graphList.SelectedItem = row >= 0 ? row : 0;
    })
);

// ── Start ───────────────────────────────────────────────────────────────────

menu.SelectedItem = 0;        // start in the status view (after the spells are wired, so it loads right away)
graphList.SelectedItem = 0;   // so the log has a commit ready when you switch to it
commitList.SelectedItem = 0;
statusList.SetFocus ();
app.Run (window);

Q.Dispose ();
rzeka.Dispose ();
#if DEBUG
devServer.Dispose ();
#endif

// usagit's version from MinVer (its own tags), without the "+commit" the SDK appends
static string AppVersion ()
{
    string? info = typeof (Shortcuts).Assembly
        .GetCustomAttributes (typeof (System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute> ()
        .FirstOrDefault ()?.InformationalVersion;
    return info?.Split ('+')[0] ?? "?";
}

// The hash right after the graph drawing (labels later in the line can contain hex-looking branch names)
static string? HashOf (string line)
{
    Match m = Regex.Match (line, @"^[\u2500-\u257F●○<> ]*([0-9a-f]{7,40})\b");
    return m.Success ? m.Groups[1].Value : null;
}

// Our own colors on top of git-graph's: neon green hashes, soft yellow branches, soft pink tags,
// then "from » to" labels on the junction rows
static string ColorGraph (string graph) => GraphJunctions.Label (RecolorTags (RecolorBranches (RecolorHashes (graph))));

// The (…) right after a hash lists the branches, each name colored by git-graph's model. HEAD -> and the main branches
// (main/master/trunk, also as origin/main) keep their colors, every other branch gets the branch color. Only this group
// is touched, so parentheses in a commit message stay as they are.
static string RecolorBranches (string graph) =>
    Regex.Replace (graph, @"(?<=[0-9a-f]{7,40}\x1b\[0m) \((?:[^()\n]*)\)", group =>
        Regex.Replace (group.Value, @"\x1b\[[0-9;]*m([^\x1b]+)\x1b\[0m", name =>
        {
            string text = name.Groups[1].Value;
            bool keep = text.StartsWith ("HEAD") || Regex.IsMatch (text, @"^(?:[^/]+/)?(main|master|trunk)$");
            return keep ? name.Value : $"{Theme.Sgr (Theme.BranchColor)}{text}\x1b[0m";
        }));

// git-graph colors each tag name like its branch, e.g. [\e[38;5;12mtags/v1.0.0\e[0m, \e[38;5;12mtags/v1.1\e[0m].
// The whole bracket, names and commas included, gets the one tag color instead.
static string RecolorTags (string graph) =>
    Regex.Replace (graph, @"\[(?:\x1b\[[0-9;]*m)?tags/.*?\]", m =>
        $"{Theme.Sgr (Theme.TagColor)}{Regex.Replace (m.Value, @"\x1b\[[0-9;]*m", "")}\x1b[0m");

// git-graph always draws hashes in bright yellow (38;5;11) and has no option for it. Only the code right before
// a hash is swapped, since branch lines can be bright yellow too.
static string RecolorHashes (string graph) =>
    Regex.Replace (graph, @"\x1b\[38;5;11m(?=[0-9a-f]{7,40}\x1b\[0m)", Theme.Sgr (Theme.Hash));

// %d adds the branch and tag names next to the commits
static string[] GraphArgs () => ["--color", "always", "--style", "double", "--wrap", "none", "--format", "%h%d %s"];

static string RunGitGraph ()
{
    ProcessStartInfo psi = new ("git-graph")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
    foreach (string arg in GraphArgs ())
    {
        psi.ArgumentList.Add (arg);
    }

    using Process proc = Process.Start (psi)!;
    string output = proc.StandardOutput.ReadToEnd ();
    string error = proc.StandardError.ReadToEnd ();
    proc.WaitForExit ();

    return proc.ExitCode == 0 ? output : $"git-graph failed:\n{error}";
}
