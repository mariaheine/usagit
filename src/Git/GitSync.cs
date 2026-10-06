using System.Diagnostics;

namespace Usagit;

/// <summary>
///     Quick git queries that run synchronously, e.g. "is anything staged?" right before opening a dialog.
///     Deliberately not built on the async <see cref="ProcessRunner"/>: blocking the UI thread on async code is how
///     deadlocks happen. Only for commands that finish in milliseconds.
/// </summary>
public static class GitSync
{
    public static (int ExitCode, string Output, string Error) Run (params string[] args) => Run (TimeSpan.FromSeconds (10), args);

    /// <summary>Like <see cref="Run(string[])"/>, but gives up after <paramref name="timeout"/> (exit code -1).</summary>
    public static (int ExitCode, string Output, string Error) Run (TimeSpan timeout, params string[] args)
    {
        ProcessStartInfo psi = new ("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (string a in args)
        {
            psi.ArgumentList.Add (a);
        }
        GitEnvironment.Apply (psi);

        using Process proc = Process.Start (psi)!;

        // Both pipes are read at once, so neither fills up, each on a thread of its own. Not ReadToEndAsync: that needs
        // the thread pool, and this usually runs on the UI thread while Terminal.Gui holds its timer lock. Async work
        // finishing then posts back to the UI and waits for that lock, a burst of it (deleting several branches) can
        // take every pool thread, and the read only finished once .NET slowly added threads: seconds of frozen UI.
        string output = "", error = "";
        Thread outReader = new (() => output = proc.StandardOutput.ReadToEnd ()) { IsBackground = true };
        Thread errReader = new (() => error = proc.StandardError.ReadToEnd ()) { IsBackground = true };
        outReader.Start ();
        errReader.Start ();
        if (!proc.WaitForExit (timeout) || !outReader.Join (timeout) || !errReader.Join (timeout))
        {
            try { proc.Kill (); } catch { }
            return (-1, "", $"git {string.Join (' ', args)} took longer than {timeout.TotalSeconds:0} s");
        }
        return (proc.ExitCode, output, error);
    }

    /// <summary>True when HEAD points straight at a commit instead of a branch (symbolic-ref fails then).</summary>
    public static bool IsDetached () => Run ("symbolic-ref", "--quiet", "HEAD").ExitCode != 0;

    /// <summary>True when the index has changes to commit.</summary>
    public static bool HasStagedChanges () => Run ("diff", "--cached", "--quiet").ExitCode == 1;

    /// <summary>True when the last commit is already on a remote branch, so amending it means a force-push later.</summary>
    public static bool HeadIsPushed () => Run ("branch", "-r", "--contains", "HEAD").Output.Trim ().Length > 0;

    /// <summary>The last commit's full message, or null in a repo without commits.</summary>
    public static string? LastCommitMessage ()
    {
        (int exit, string output, _) = Run ("log", "-1", "--format=%B");
        return exit == 0 ? output.TrimEnd () : null;
    }
}
