using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Usagit;

/// <summary>Turns a <see cref="PreviewTarget"/> into ANSI text. Knows nothing about rzeka or Terminal.Gui.</summary>
public static class PreviewRenderer
{
    public static async Task<string> RenderAsync (PreviewTarget target, int width, int height, CancellationToken ct)
    {
        if (target is PreviewTarget.Message message)
        {
            return message.Text;
        }

        if (target is PreviewTarget.CommitSummary summary)
        {
            // Same color as the hashes in the log
            ProcessResult r = await ProcessRunner.RunAsync (
                "git",
                ["-c", $"color.diff.commit={Theme.Hash}", "show", "--stat", "--format=fuller", "--color=always", summary.Hash],
                ct: ct);
            return r.Ok ? r.Text : r.StdErr;
        }

        // `git diff --no-index` exits with 1 when the files differ, so judge by output, not exit code
        ProcessResult diff = await ProcessRunner.RunAsync ("git", DiffArgs (target), ct: ct);
        if (diff.StdOut.Length == 0)
        {
            return diff.StdErr.Length > 0 ? diff.StdErr
                : target is PreviewTarget.StagedAll ? "nothing staged yet: stage files in the status view with Space"
                : "(no changes)";
        }
        return await DeltaAsync (diff.StdOut, width, ct);
    }

    private static string[] DiffArgs (PreviewTarget target) => target switch
    {
        PreviewTarget.CommitFile { OrigPath: { } orig } c => ["show", "--format=", "-M", c.Hash, "--", orig, c.Path],
        PreviewTarget.CommitFile c => ["show", "--format=", c.Hash, "--", c.Path],
        PreviewTarget.Unstaged u => ["diff", "--", u.Path],
        PreviewTarget.StagedAll => ["diff", "--cached"],
        PreviewTarget.Staged { OrigPath: { } orig } s => ["diff", "--cached", "-M", "--", orig, s.Path],
        PreviewTarget.Staged s => ["diff", "--cached", "--", s.Path],
        PreviewTarget.Untracked n => ["diff", "--no-index", "--", "/dev/null", n.Path],
        _ => throw new UnreachableException ($"no diff for {target}")
    };

    private static async Task<string> DeltaAsync (byte[] diff, int width, CancellationToken ct)
    {
        try
        {
            ProcessResult r = await ProcessRunner.RunAsync (
                "delta", ["--paging=never", $"--width={width}", "--true-color=always", .. Theme.DeltaStyleArgs], diff, ct);
            if (r.Ok)
            {
                return r.Text;
            }
        }
        catch (Win32Exception)
        {
            // delta isn't installed
        }
        return Encoding.UTF8.GetString (diff);
    }
}
