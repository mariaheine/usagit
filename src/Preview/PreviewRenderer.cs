using System.Text.RegularExpressions;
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

        if (target is PreviewTarget.ReleasePreview)
        {
            const string reset = "\x1b[0m", bold = "\x1b[1m", dim = "\x1b[2m";
            (string? previous, string body, int entries) = await Task.Run (ReleaseNotes.Build, ct);
            string release = CommitTypes.EmojiOf ("crelease", "🌒"), work = CommitTypes.EmojiOf ("cwork", "📐");
            string since = previous is null ? "since the first commit" : $"since {previous}";
            return entries == 0
                ? $"{bold}{release} release from HEAD{reset}\n{dim}{since}{reset}\n\nNothing for the notes yet: only {work} work, cleanups and such {since}.\nThey stay out of release notes; added, removed, fixed, changed and assets go in."
                : $"{bold}{release} release from HEAD{reset}\n{dim}{since} · Enter edits these notes, adds them to CHANGELOG.md, commits and tags{reset}\n\n{body}";
        }

        if (target is PreviewTarget.StashSummary stash)
        {
            const string reset = "\x1b[0m", bold = "\x1b[1m", dim = "\x1b[2m";
            string header = $"{bold}{stash.Title}{reset}\n{dim}stashed on {stash.Branch}{reset}\n";
            ProcessResult patch = await ProcessRunner.RunAsync ("git", ["stash", "show", "-p", "--include-untracked", stash.Hash], ct: ct);
            return header + (patch.StdOut.Length == 0 ? $"\n{dim}(empty){reset}" : await DeltaAsync (patch.StdOut, width, ct));
        }

        if (target is PreviewTarget.RepoFileInfo file)
        {
            return await RepoFileInfoAsync (file, ct);
        }

        if (target is PreviewTarget.BranchSummary branch)
        {
            return await BranchSummaryAsync (branch, ct);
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
                ["-c", $"color.diff.commit={Theme.Hash}", "show", "--stat", "--diff-merges=first-parent", "--format=fuller", "--color=always", summary.Hash],
                ct: ct);
            return r.Ok ? r.Text : r.StdErr;
        }

        // An image: the picture itself instead of "Binary files differ" (the diff is still shown if chafa can't draw it)
        if (ImagePreview.ImagePath (target) is { } image && await ImagePreview.RenderAsync (target, image, width, height, ct) is { } picture)
        {
            return picture;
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

    private static async Task<string> RepoFileInfoAsync (PreviewTarget.RepoFileInfo file, CancellationToken ct)
    {
        const string reset = "\x1b[0m", bold = "\x1b[1m", dim = "\x1b[2m";
        string hash = Theme.Sgr (Theme.Hash), green = Theme.Sgr (Theme.StagedColor), yellow = Theme.Sgr (Theme.UnstagedColor);
        string path = file.Path.TrimEnd ('/');
        StringBuilder sb = new ();
        sb.AppendLine ($"{bold}{file.Path}{reset}");

        // Which rule matches (also for tracked files: --no-index looks at the rules only)
        string rule = (await Git (["check-ignore", "-v", "--no-index", "--", path])).Trim ();
        string ruleText = rule.Length > 0 ? rule.Split ('\t')[0] : "";      // ".gitignore:21:[Bb]in/"

        switch (file.State)
        {
            case TrackState.Tracked:
                sb.AppendLine ($"{green}✓ tracked{reset}");
                break;
            case TrackState.TrackedButIgnored:
                sb.AppendLine ($"{yellow}⚠ tracked, but {ruleText} matches it{reset}");
                sb.AppendLine ($"{dim}A .gitignore rule only affects files git doesn't track yet.{reset}");
                sb.AppendLine ($"{dim}u untracks it (it stays on your disk), then the rule takes over.{reset}");
                break;
            case TrackState.Untracked:
                sb.AppendLine ($"{yellow}· untracked{reset} {dim}(not ignored: Space in the status view stages it){reset}");
                break;
            case TrackState.Ignored:
                sb.AppendLine ($"{dim}ignored by {ruleText}{reset}");
                sb.AppendLine ($"{dim}a tracks it anyway (git add -f).{reset}");
                break;
        }

        if (file.State is TrackState.Tracked or TrackState.TrackedButIgnored)
        {
            // When it came in: the oldest commit that added it (for a folder: the oldest commit touching it)
            string[] history = (await Git (file.IsDirectory
                    ? ["log", "--format=%h%x00%s%x00%cr", "--", path]
                    : ["log", "--follow", "--format=%h%x00%s%x00%cr", "--", path]))
                .Split ('\n', StringSplitOptions.RemoveEmptyEntries);

            if (history.Length > 0)
            {
                string[] first = history[^1].Split ('\0');
                string[] latest = history[0].Split ('\0');
                sb.AppendLine ();
                sb.AppendLine ($"added in {hash}{first[0]}{reset} {first[1]} {dim}· {first[2]}{reset}");
                sb.AppendLine ($"last changed in {hash}{latest[0]}{reset} {latest[1]} {dim}· {latest[2]}{reset}");
                sb.AppendLine ().AppendLine ($"{history.Length} {(history.Length == 1 ? "commit" : "commits")} touched {(file.IsDirectory ? "this folder" : "this file")}:");
                foreach (string line in history.Take (40))
                {
                    string[] c = line.Split ('\0');
                    sb.AppendLine ($"  {hash}{c[0]}{reset} {c[1]}");
                }
                if (history.Length > 40)
                {
                    sb.AppendLine ($"  {dim}… {history.Length - 40} more{reset}");
                }
            }
        }
        return sb.ToString ();

        async Task<string> Git (string[] args)
        {
            ProcessResult r = await ProcessRunner.RunAsync ("git", args, ct: ct);
            return r.Ok ? r.Text : "";
        }
    }

    private static async Task<string> BranchSummaryAsync (PreviewTarget.BranchSummary branch, CancellationToken ct)
    {
        const string reset = "\x1b[0m", bold = "\x1b[1m", dim = "\x1b[2m";
        string hash = Theme.Sgr (Theme.Hash);
        string color = Theme.Sgr (Regex.IsMatch (branch.Name, @"^(?:[^/]+/)?(main|master|trunk)$") ? Theme.MainBranchColor : Theme.BranchColor);
        StringBuilder sb = new ();

        string[] last = (await Git (["log", "-1", "--format=%h%x00%s%x00%cr", branch.Name])).Trim ().Split ('\0');
        sb.AppendLine ($"{bold}{color}{branch.Name}{reset}{(branch.IsCurrent ? $" {dim}(you're on it){reset}" : "")}");
        if (last.Length == 3)
        {
            sb.AppendLine ($"newest {hash}{last[0]}{reset} {last[1]} {dim}· {last[2]}{reset}");
        }

        if (branch.IsCurrent)
        {
            if (branch.Upstream is { } upstream)
            {
                await AppendCommits ($"not pushed to {upstream}", $"{upstream}..{branch.Name}");
                await AppendCommits ($"not pulled from {upstream}", $"{branch.Name}..{upstream}");
            }
            else
            {
                sb.AppendLine ().AppendLine ($"{dim}no upstream yet: p pushes it and sets one{reset}");
                await AppendCommits ("latest commits", branch.Name, limit: 15);
            }
        }
        else
        {
            string current = (await Git (["branch", "--show-current"])).Trim ();
            current = current.Length > 0 ? current : "HEAD";
            await AppendCommits ($"merging into {current} would bring", $"{current}..{branch.Name}");
            string behind = (await Git (["rev-list", "--count", $"{branch.Name}..{current}"])).Trim ();
            if (behind is not ("" or "0"))
            {
                sb.AppendLine ().AppendLine ($"{dim}{current} has {behind} {(behind == "1" ? "commit" : "commits")} this branch doesn't{reset}");
            }
        }
        return sb.ToString ();

        async Task AppendCommits (string title, string range, int limit = 200)
        {
            string[] commits = (await Git (["log", "--format=%h%x00%s", "-n", limit.ToString (), range]))
                .Split ('\n', StringSplitOptions.RemoveEmptyEntries);
            sb.AppendLine ().AppendLine (commits.Length == 0 ? $"{title}: {dim}nothing{reset}" : $"{title} ({commits.Length}):");
            foreach (string line in commits)
            {
                string[] c = line.Split ('\0');
                sb.AppendLine ($"  {hash}{c[0]}{reset} {(c.Length > 1 ? c[1] : "")}");
            }
        }

        async Task<string> Git (string[] args)
        {
            ProcessResult r = await ProcessRunner.RunAsync ("git", args, ct: ct);
            return r.Ok ? r.Text : "";
        }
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
        // --diff-merges=first-parent: for a merge commit, the change compared with the branch it was merged into
        PreviewTarget.CommitFile { OrigPath: { } orig } c => ["show", "--format=", "--diff-merges=first-parent", "-M", c.Hash, "--", orig, c.Path],
        PreviewTarget.CommitFile c => ["show", "--format=", "--diff-merges=first-parent", c.Hash, "--", c.Path],
        PreviewTarget.Unstaged u => ["diff", "--", u.Path],
        PreviewTarget.StagedAll => ["diff", "--cached"],
        // A stash commit's first parent is where it was made; untracked files sit in the third parent as an added commit
        PreviewTarget.StashFileDiff { IsUntracked: true } f => ["show", "--format=", $"{f.Hash}^3", "--", f.Path],
        PreviewTarget.StashFileDiff f => ["diff", $"{f.Hash}^1", f.Hash, "--", f.Path],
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
