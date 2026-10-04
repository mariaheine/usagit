using System.Reactive.Disposables;
using System.Reactive.Linq;

namespace Usagit;

/// <summary>
///     Notices changes made outside usagit (another terminal, your editor saving a file, an IDE's git integration).
///     Changes are collected until things are quiet for a moment, then sorted into history (commits, branches, tags),
///     index (staging) and work tree (your files). Ignored files (bin/, obj/, …) don't count.
/// </summary>
public static class RepoWatcher
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds (300);
    private const string Overflow = "\0overflow";      // the watcher lost events: treat it as "everything changed"

    /// <summary>One RepoChanged per burst of changes. Empty if watching isn't possible (e.g. the inotify limit is reached).</summary>
    public static IObservable<RepoChanged> Changes ()
    {
        string root = GitSync.Run ("rev-parse", "--show-toplevel").Output.Trim ();
        string gitDir = GitSync.Run ("rev-parse", "--absolute-git-dir").Output.Trim ();
        if (root.Length == 0 || gitDir.Length == 0)
        {
            return Observable.Empty<RepoChanged> ();
        }

        IObservable<string> paths = Watch (root);
        if (!IsInside (gitDir, root))
        {
            paths = paths.Merge (Watch (gitDir));      // a linked worktree keeps its .git elsewhere
        }

        return paths
            .Publish (shared => shared.Buffer (() => shared.Throttle (Quiet)))
            .Where (batch => batch.Count > 0)
            .SelectMany (batch => Observable.FromAsync (() => ClassifyAsync (batch, root, gitDir)))
            .Where (change => change is not null)
            .Select (change => change!);
    }

    private static IObservable<string> Watch (string directory) => Observable.Create<string> (observer =>
    {
        FileSystemWatcher watcher;
        try
        {
            watcher = new FileSystemWatcher (directory)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024
            };

            void Report (string path)
            {
                // git's object store and reflogs churn on every command and never matter on their own
                if (!path.Contains ($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}objects")
                    && !path.Contains ($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}logs"))
                {
                    observer.OnNext (path);
                }
            }

            watcher.Changed += (_, e) => Report (e.FullPath);
            watcher.Created += (_, e) => Report (e.FullPath);
            watcher.Deleted += (_, e) => Report (e.FullPath);
            watcher.Renamed += (_, e) =>
            {
                Report (e.OldFullPath);
                Report (e.FullPath);
            };
            watcher.Error += (_, _) => observer.OnNext (Overflow);
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // e.g. too many folders for the inotify limit: usagit still works, it just doesn't notice outside changes
            observer.OnCompleted ();
            return Disposable.Empty;
        }

        return (IDisposable) watcher;
    });

    private static async Task<RepoChanged?> ClassifyAsync (IList<string> batch, string root, string gitDir)
    {
        if (batch.Contains (Overflow))
        {
            return new RepoChanged (history: true, index: true, workTree: true);
        }

        bool history = false, index = false;
        List<string> workTree = [];

        foreach (string path in batch.Distinct ())
        {
            if (IsInside (path, gitDir))
            {
                string inGit = Path.GetRelativePath (gitDir, path).Replace ('\\', '/');
                if (inGit == "index")
                {
                    index = true;
                }
                else if (inGit is "HEAD" or "packed-refs" or "MERGE_HEAD" or "ORIG_HEAD" || inGit.StartsWith ("refs/"))
                {
                    history = true;
                }
            }
            else if (IsInside (path, root))
            {
                workTree.Add (Path.GetRelativePath (root, path));
            }
        }

        // Only work tree changes git cares about: one check-ignore for the whole batch
        bool workTreeChanged = false;
        if (workTree.Count > 0)
        {
            byte[] stdin = System.Text.Encoding.UTF8.GetBytes (string.Join ('\n', workTree) + "\n");
            ProcessResult ignored = await ProcessRunner.RunAsync ("git", ["-C", root, "check-ignore", "--stdin"], stdin);
            HashSet<string> ignoredPaths = [.. ignored.Text.Split ('\n', StringSplitOptions.RemoveEmptyEntries)];
            workTreeChanged = workTree.Any (p => !ignoredPaths.Contains (p));
        }

        return history || index || workTreeChanged
            ? new RepoChanged (history, index, workTreeChanged)
            : null;
    }

    private static bool IsInside (string path, string directory) =>
        path == directory || path.StartsWith (directory.TrimEnd (Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
}
