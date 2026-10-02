using Terminal.Gui.App;
using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Usagit;
#if DEBUG
using Rzeka.Dev;
#endif
using IApplication app = Application.Create ();

List<string> graphLines = RunGitGraph ().TrimEnd ('\n').Split ('\n').ToList ();
app.Init ();

var mainThread = new SynchronizationContextScheduler (new TuiMainThreadContext (app));
var spring = new Spring();

#if DEBUG
IDisposable devServer = spring.EnableDevServer();
#endif

IRzeka rzeka = spring.Create ("usagit", mainThread);
CollectibleDisposable Q = new ();

using Window window = new () { Title = "° usagit °" };

Label label = new ()
{
    Text = "Hello, Terminal.Gui v2!",
    X = Pos.Center (),
    Y = Pos.Center ()
};

FrameView left = new ()
{
    Title = "menu",
    X = 0,
    Y = 0,
    Width = Dim.Percent (20),
    Height = Dim.Fill ()
};

FrameView middle = new ()
{
    Title = "files",
    X = Pos.Right (left),
    Y = 0,
    Width = Dim.Percent (30),
    Height = Dim.Fill ()
};

FrameView right = new ()
{
    Title = "preview",
    X = Pos.Right (middle),
    Y = 0,
    Width = Dim.Fill (),      // the remaining ~50%
    Height = Dim.Fill ()
};

ListView graphList = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill ()
};
graphList.SetSource (new ObservableCollection<string> (graphLines));
middle.Add (graphList);

AnsiView preview = new ()
{
    Width = Dim.Fill (),
    Height = Dim.Fill ()
};
right.Add (preview);

window.Add (left, middle, right);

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

// CommitSelected → CommitInfoRequest
Q += rzeka.Loom<CommitSelected, CommitInfoRequest> (
    graphList,
    selected => selected.Select (s => new CommitInfoRequest (s.Hash))
);

// CommitInfoRequest → git show → CommitInfoResponse
Q += rzeka.Shuttle<CommitInfoRequest, CommitInfoResponse> (
    preview,
    reqs => reqs
        .Select (req => Observable.FromAsync (async ct =>
        {
            var (ok, text) = await RunAsync ("git", ["show", "--stat", "--format=fuller", "--color=always", req.Hash], ct);
            return new CommitInfoResponse (req, ok, text);
        }))
        .Switch ()      // a newer request cancels the stale one → kills its process
);

// CommitInfoResponse → preview panel
Q += rzeka.Weave<CommitInfoResponse> (
    preview,
    responses => responses.Subscribe (r => preview.SetAnsi (r.Text))
);

graphList.SetFocus ();        // otherwise the empty menu panel takes focus and eats the arrow keys
graphList.SelectedItem = 0;   // after the spells are wired, so the first commit shows right away
app.Run (window);

Q.Dispose ();
rzeka.Dispose ();
#if DEBUG
devServer.Dispose ();
#endif

static string? HashOf (string line)
{
    Match m = Regex.Match (line, @"\b[0-9a-f]{7,40}\b");
    return m.Success ? m.Value : null;
}

static async Task<(bool Ok, string Text)> RunAsync (string file, string[] args, CancellationToken ct)
{
    ProcessStartInfo psi = new (file)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
    foreach (string a in args)
    {
        psi.ArgumentList.Add (a);
    }

    using Process proc = Process.Start (psi)!;
    using var _ = ct.Register (() => { try { proc.Kill (true); } catch { } });

    Task<string> stdout = proc.StandardOutput.ReadToEndAsync (ct);
    Task<string> stderr = proc.StandardError.ReadToEndAsync (ct);
    await proc.WaitForExitAsync (ct);
    return proc.ExitCode == 0 ? (true, await stdout) : (false, await stderr);
}

static string RunGitGraph ()
{
    ProcessStartInfo psi = new ("git-graph")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
    foreach (string arg in new[] { "--no-color", "--style", "round", "--wrap", "none", "--format", "%h %s" })
    {
        psi.ArgumentList.Add (arg);
    }

    using Process proc = Process.Start (psi)!;
    string output = proc.StandardOutput.ReadToEnd ();
    string error = proc.StandardError.ReadToEnd ();
    proc.WaitForExit ();

    return proc.ExitCode == 0 ? output : $"git-graph failed:\n{error}";
}
