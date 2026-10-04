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
        Task<string> output = proc.StandardOutput.ReadToEndAsync ();  // read both at once, so neither pipe fills up
        Task<string> error = proc.StandardError.ReadToEndAsync ();
        if (!proc.WaitForExit (timeout))
        {
            try { proc.Kill (); } catch { }
            return (-1, "", $"git {string.Join (' ', args)} took longer than {timeout.TotalSeconds:0} s");
        }
        return (proc.ExitCode, output.Result, error.Result);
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
