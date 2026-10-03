using System.Diagnostics;

namespace Usagit;

/// <summary>
///     Quick git queries that run synchronously, e.g. "is anything staged?" right before opening a dialog.
///     Deliberately not built on the async <see cref="ProcessRunner"/>: blocking the UI thread on async code is how
///     deadlocks happen. Only for commands that finish in milliseconds.
/// </summary>
public static class GitSync
{
    public static (int ExitCode, string Output, string Error) Run (params string[] args)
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

        using Process proc = Process.Start (psi)!;
        Task<string> error = proc.StandardError.ReadToEndAsync ();    // read both at once, so neither pipe fills up
        string output = proc.StandardOutput.ReadToEnd ();
        proc.WaitForExit ();
        return (proc.ExitCode, output, error.Result);
    }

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
