using System.Diagnostics;
using System.Text;

namespace Usagit;

public sealed record ProcessResult (int ExitCode, byte[] StdOut, string StdErr)
{
    public bool Ok => ExitCode == 0;
    public string Text => Encoding.UTF8.GetString (StdOut);
}

public static class ProcessRunner
{
    /// <summary>
    ///     Runs a process and collects its output. stdout stays as bytes, since `git show rev:image.png` isn't text.
    ///     Cancelling kills the process.
    /// </summary>
    public static async Task<ProcessResult> RunAsync (
        string file,
        IEnumerable<string> args,
        byte[]? stdin = null,
        CancellationToken ct = default)
    {
        ProcessStartInfo psi = new (file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin is not null,
            UseShellExecute = false
        };
        foreach (string a in args)
        {
            psi.ArgumentList.Add (a);
        }
        GitEnvironment.Apply (psi);

        using Process proc = Process.Start (psi) ?? throw new InvalidOperationException ($"could not start {file}");
        // Cancelling can happen on the UI thread (a newer preview replaces this one), so the kill runs in the background.
        // Plain Kill(), not Kill(true): killing the whole tree makes .NET read /proc, which can block.
        using var _ = ct.Register (() => Task.Run (() =>
        {
            try { proc.Kill (); } catch { }
        }));

        // ConfigureAwait (false) throughout: this is often started on the UI thread, and without it every step of reading
        // the pipes would post back to the UI through Terminal.Gui, which waits for its timer lock while the UI is busy

        // Start reading before writing stdin, otherwise both sides can wait on full pipes forever
        Task<byte[]> stdout = ReadAllAsync (proc.StandardOutput.BaseStream, ct);
        Task<string> stderr = proc.StandardError.ReadToEndAsync (ct);

        if (stdin is not null)
        {
            try
            {
                await proc.StandardInput.BaseStream.WriteAsync (stdin, ct).ConfigureAwait (false);
            }
            catch (IOException)
            {
                // the process exited before reading everything (broken pipe)
            }
            proc.StandardInput.Close ();
        }

        await proc.WaitForExitAsync (ct).ConfigureAwait (false);
        return new ProcessResult (proc.ExitCode, await stdout.ConfigureAwait (false), await stderr.ConfigureAwait (false));
    }

    private static async Task<byte[]> ReadAllAsync (Stream stream, CancellationToken ct)
    {
        using MemoryStream ms = new ();
        await stream.CopyToAsync (ms, ct).ConfigureAwait (false);
        return ms.ToArray ();
    }
}
