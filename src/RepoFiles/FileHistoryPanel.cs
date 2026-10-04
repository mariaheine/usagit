using System.Reactive.Linq;
using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     A file's history inside the files view: every commit that changed it (across renames), with that commit's change
///     to the file as the preview. Enter jumps to the commit in the log, Esc / ← goes back to the files list.
/// </summary>
public static class FileHistoryPanel
{
    private const string Reset = "\x1b[0m", Faint = "\x1b[2m";

    /// <param name="filesViews">The files list's views (search field, list…), hidden while a history is shown.</param>
    /// <param name="setTitle">The middle panel's title while a history is shown; null = back to the files list.</param>
    /// <param name="focusFiles">Puts the focus back on the files list when the history closes.</param>
    public static IDisposable Bind (IRzeka rzeka, AnsiListView list, View[] filesViews, Action<string?> setTitle, Action focusFiles)
    {
        CollectibleDisposable Q = new ();
        List<HistoryEntry> entries = [];
        string? shownPath = null;

        // ── Open / close ────────────────────────────────────────────────────

        // The single writer of FileHistoryOpened: open/close requests → whose history is shown
        rzeka.Pluck (list, new FileHistoryOpened (null));          // seed: the files list (must come before the writer)
        Q += rzeka.Loom<FileHistoryOpenRequested, FileHistoryCloseRequested, FileHistoryOpened> (
            list,
            (open, close) => Observable.Merge (
                open.Select (o => new FileHistoryOpened (o.Path)),
                close.Select (_ => new FileHistoryOpened (null)))
        );

        // FileHistoryOpened → swap the files list and the history
        Q += rzeka.Weave<FileHistoryOpened> (
            list,
            opened => opened.Subscribe (o =>
            {
                bool history = o.Path is not null;
                list.Visible = history;
                foreach (View view in filesViews)
                {
                    view.Visible = !history;
                }

                if (history)
                {
                    setTitle ($"history · {o.Path}");
                    list.SetFocus ();
                }
                else
                {
                    setTitle (null);
                    focusFiles ();
                }
            })
        );

        // Esc or ← in the history → back to the files list
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<Key> (h => list.KeyDown += h, h => list.KeyDown -= h)
                .Where (e => e.EventArgs == Key.Esc || e.EventArgs == Key.CursorLeft)
                .Do (e => e.EventArgs.Handled = true)
                .Select (_ => new FileHistoryCloseRequested ())
        );

        // ── Loading ─────────────────────────────────────────────────────────

        // A history opened, or new commits arrived from outside while it's open → (re)load it
        Q += rzeka.Loom<FileHistoryOpened, FileHistoryRequest> (
            list,
            opened => opened.Where (o => o.Path is not null).Select (o => new FileHistoryRequest (o.Path!))
        );
        Q += rzeka.Loom<RepoChanged, FileHistoryOpened, FileHistoryRequest> (
            list,
            (changes, opened) => changes
                .Where (c => c.History)
                .WithLatestFromMatter (opened)
                .Where (t => t.Item2.Path is not null)
                .Select (t => new FileHistoryRequest (t.Item2.Path!))
        );

        // FileHistoryRequest → git log → FileHistoryResponse
        Q += rzeka.Shuttle<FileHistoryRequest, FileHistoryResponse> (
            list,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    // A file: --follow keeps going across renames, --name-status gives its name at each commit.
                    // A folder: every commit touching anything in it (--follow only works for single files)
                    string path = req.Path.TrimEnd ('/');
                    string[] args = req.Path.EndsWith ('/')
                        ? ["log", $"--format={HistoryEntry.Format}", "--", path]
                        : ["log", "--follow", "--name-status", $"--format={HistoryEntry.Format}", "--", path];
                    ProcessResult r = await ProcessRunner.RunAsync ("git", args, ct: ct);
                    return new FileHistoryResponse (req, r.Ok, r.Ok ? HistoryEntry.Parse (r.Text, path) : []);
                }))
                .Switch ()
        );

        // FileHistoryResponse → the list, unless the history was closed (or another one opened) in the meantime
        Q += rzeka.Weave<FileHistoryResponse, FileHistoryOpened> (
            list,
            (responses, opened) => responses
                .WithLatestFromMatter (opened)
                .Where (t => t.Item1.Request.Path == t.Item2.Path)
                .Subscribe (t =>
                {
                    string path = t.Item1.Request.Path;
                    int keep = path == shownPath ? list.SelectedItem ?? 0 : 0;      // a reload keeps the place
                    shownPath = path;
                    entries = t.Item1.Entries;

                    list.SetAnsi (entries.Count == 0
                        ? $" {Faint}no commits yet{Reset}"
                        : string.Join ('\n', entries.Select (Render)));
                    setTitle ($"history · {path} ({entries.Count})");
                    list.SelectedItem = null;                                      // so the next line always raises ValueChanged
                    list.SelectedItem = entries.Count > 0 ? Math.Min (keep, entries.Count - 1) : null;
                })
        );

        // ── Preview and jumping ─────────────────────────────────────────────

        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<ValueChangedEventArgs<int?>> (
                    h => list.ValueChanged += h,
                    h => list.ValueChanged -= h)
                .Where (e => e.EventArgs.NewValue is int i && i < entries.Count)
                .Select (e => new HistoryEntrySelected (entries[e.EventArgs.NewValue!.Value]))
        );

        // While a history is shown: what that commit changed in the file (its name at that commit)
        Q += rzeka.Loom<HistoryEntrySelected, FileHistoryOpened, ViewSelected, PreviewRequest> (
            list,
            (selected, opened, views) => selected
                .CombineLatestMatter (opened, views)
                .Where (t => t.Item3.View == AppView.Files && t.Item2.Path is not null)
                .Select (t => new PreviewRequest (new PreviewTarget.CommitFile (t.Item1.Entry.Hash, t.Item1.Entry.Path, t.Item1.Entry.OrigPath)))
        );

        // Enter on a commit → show it in the log
        Q += rzeka.Strand (
            list,
            Observable.FromEventPattern<CommandEventArgs> (h => list.Accepting += h, h => list.Accepting -= h)
                .Do (e => e.EventArgs.Handled = true)
                .Where (_ => list.SelectedItem is int i && i < entries.Count)
                .Select (_ => new CommitJumpRequested (entries[list.SelectedItem!.Value].Hash))
        );

        return Q;
    }

    /// <summary>"21bba6c 🛠️ File Tracking view.  66 minutes ago · kimja", plus the old name if it was renamed there.</summary>
    private static string Render (HistoryEntry e)
    {
        string renamed = e.OrigPath is { } orig ? $" · renamed from {orig}" : "";
        return $" {Theme.Sgr (Theme.Hash)}{e.Hash}{Reset} {e.Subject}  {Faint}{e.Date} · {e.Author}{renamed}{Reset}";
    }
}
