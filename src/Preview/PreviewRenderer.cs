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

        if (target is PreviewTarget.TagSummary tag)
        {
            return await TagSummaryAsync (tag.Name, ct);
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

    /// <summary>The tag line, its message if annotated, the commit it's on, then every commit since the previous tag.</summary>
    private static async Task<string> TagSummaryAsync (string name, CancellationToken ct)
    {
        const string reset = "\x1b[0m", bold = "\x1b[1m", dim = "\x1b[2m";
        string green = Theme.Sgr (Theme.Header), hash = Theme.Sgr (Theme.Hash);
        string commit = $"{name}^{{commit}}";
        StringBuilder sb = new ();

        string[] info = (await Git (["for-each-ref", "--format=%(objecttype)%00%(creatordate:short)%00%(contents)", $"refs/tags/{name}"])).Split ('\0');
        bool annotated = info[0] == "tag";
        sb.AppendLine ($"{bold}{green}{name}{reset} · {(info.Length > 1 ? info[1] : "")}{(annotated ? $" {dim}annotated{reset}" : "")}");
        if (annotated && info.Length > 2 && info[2].Trim ().Length > 0)
        {
            sb.AppendLine ().AppendLine (info[2].TrimEnd ());
        }

        string[] on = (await Git (["log", "-1", "--format=%h%x00%s", commit])).Trim ().Split ('\0');
        if (on.Length == 2)
        {
            sb.AppendLine ().AppendLine ($"on {hash}{on[0]}{reset} {on[1]}");
        }

        // The previous tag reachable from this one; the very first tag lists everything up to it
        string previous = (await Git (["describe", "--tags", "--abbrev=0", $"{commit}^"])).Trim ();
        string range = previous.Length > 0 ? $"{previous}..{name}" : name;
        string[] commits = (await Git (["log", "--format=%h%x00%s", "-n", "300", range])).Split ('\n', StringSplitOptions.RemoveEmptyEntries);

        sb.AppendLine ().AppendLine (previous.Length > 0
            ? $"since {bold}{previous}{reset} ({commits.Length} commits):"
            : $"all {commits.Length} commits up to this tag:");
        foreach (string line in commits)
        {
            string[] c = line.Split ('\0');
            sb.AppendLine ($"  {hash}{c[0]}{reset} {(c.Length > 1 ? c[1] : "")}");
        }
        return sb.ToString ();

        async Task<string> Git (string[] args)
        {
            ProcessResult r = await ProcessRunner.RunAsync ("git", args, ct: ct);
            return r.Ok ? r.Text : "";
        }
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
