using System.Diagnostics;

namespace Usagit;

/// <summary>
///     Environment for the processes usagit starts. git must never ask for a password or passphrase: the prompt would
///     land in the middle of the TUI and hang it. With these settings git fails with an error message instead.
/// </summary>
public static class GitEnvironment
{
    // Only add BatchMode when you haven't set up your own ssh command, so your setting always wins
    private static readonly Lazy<bool> UseBatchSsh = new (() =>
        Environment.GetEnvironmentVariable ("GIT_SSH_COMMAND") is null && ReadConfig ("core.sshCommand").Length == 0);

    public static void Apply (ProcessStartInfo psi)
    {
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";       // https: no username/password prompt
        if (UseBatchSsh.Value)
        {
            psi.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";   // ssh: no passphrase prompt
        }
    }

    private static string ReadConfig (string key)
    {
        ProcessStartInfo psi = new ("git", ["config", "--get", key])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        using Process proc = Process.Start (psi)!;
        string value = proc.StandardOutput.ReadToEnd ().Trim ();
        proc.WaitForExit ();
        return value;
    }
}
