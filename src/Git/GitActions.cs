using System.Reactive.Linq;
using Terminal.Gui.App;

namespace Usagit;

/// <summary>
///     Runs git commands that change the repo (stage, restore, commit, …) for every view, one after another,
///     and shows an error dialog when one fails.
/// </summary>
public static class GitActions
{
    private const int LockRetries = 10;
    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds (100);

    /// <summary>git's "unable to create '.git/index.lock': File exists" (or another lock file, e.g. a ref's).</summary>
    private static bool HoldsLock (ProcessResult r) => r.StdErr.Contains (".lock") && r.StdErr.Contains ("File exists");

    public static IDisposable Bind (IRzeka rzeka, object who, IApplication app)
    {
        CollectibleDisposable Q = new ();

        // GitActionRequest → git → GitActionResponse. Concat, not Switch: actions run one after another, never cancelled
        Q += rzeka.Shuttle<GitActionRequest, GitActionResponse> (
            who,
            reqs => reqs
                .Select (req => Observable.FromAsync (async ct =>
                {
                    ProcessResult r = await ProcessRunner.RunAsync ("git", req.Args, ct: ct);

                    // Another git process (an editor's git integration, a terminal) holds .git/index.lock for a moment:
                    // wait and retry for about a second before calling it a failure
                    for (int attempt = 1; attempt < LockRetries && !r.Ok && HoldsLock (r); attempt++)
                    {
                        await Task.Delay (LockRetryDelay, ct);
                        r = await ProcessRunner.RunAsync ("git", req.Args, ct: ct);
                    }

                    // Some failures (e.g. "nothing to commit") are explained on stdout, hooks may use either
                    string message = r.StdErr.Trim ().Length > 0 ? r.StdErr : r.Text;
                    return new GitActionResponse (req, r.Ok, message);
                }))
                .Concat ()
        );

        // Failed actions → error dialog
        Q += rzeka.Weave<GitActionResponse> (
            who,
            done => done
                .Where (r => !r.WasSuccessful)
                .Subscribe (r => MessageBox.ErrorQuery (app, $"git {r.Request.Description} failed", r.Error.Trim (), "OK"))
        );

        return Q;
    }
}
