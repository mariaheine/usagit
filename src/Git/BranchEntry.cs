using System.Text.RegularExpressions;

namespace Usagit;

/// <summary>
///     A local or remote branch. Ahead/Behind compare a local branch with its upstream (↑ not pushed, ↓ not pulled);
///     Merged means everything in it is already in the current branch, so deleting it loses nothing.
/// </summary>
public sealed record BranchEntry (
    string Name,
    bool IsRemote,
    bool IsCurrent,
    string Commit,
    string Date,
    string? Upstream,
    int Ahead,
    int Behind,
    bool UpstreamGone,
    bool Merged)
{
    /// <summary>The git-for-each-ref format <see cref="Parse"/> reads: fields separated by NUL, one branch per line.</summary>
    public const string Format =
        "%(refname)%00%(refname:short)%00%(objectname:short)%00%(committerdate:relative)%00%(upstream:short)%00%(upstream:track,nobracket)%00%(HEAD)";

    public bool IsMain => Regex.IsMatch (Name, @"^(?:[^/]+/)?(main|master|trunk)$");

    /// <summary>
    ///     Its pull request was squash-merged on GitHub: the work is in main, but as a new commit, so git doesn't see the
    ///     branch as merged (and git branch -d refuses it). Set from the PR list, only while the branch is exactly
    ///     what was merged.
    /// </summary>
    public bool SquashMerged { get; init; }

    /// <summary>Safe to delete: merged by git's measure, or squash-merged on GitHub.</summary>
    public bool IsDone => Merged || SquashMerged;

    /// <summary>For origin/feature: the remote ("origin") and the branch name on it ("feature").</summary>
    public (string Remote, string Branch) RemoteParts
    {
        get
        {
            int slash = Name.IndexOf ('/');
            return slash < 0 ? ("", Name) : (Name[..slash], Name[(slash + 1)..]);
        }
    }

    /// <summary>
    ///     Parses `git for-each-ref --sort=-committerdate --format=Format refs/heads refs/remotes` (newest first).
    ///     <paramref name="merged"/> is `git branch --merged HEAD`.
    /// </summary>
    public static List<BranchEntry> Parse (string raw, IReadOnlySet<string> merged)
    {
        List<BranchEntry> branches = [];
        foreach (string line in raw.Split ('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = line.Split ('\0');
            if (f.Length < 7 || f[0].EndsWith ("/HEAD"))     // origin/HEAD is only a pointer to the remote's default branch
            {
                continue;
            }

            bool remote = f[0].StartsWith ("refs/remotes/");
            string track = f[5];
            int ahead = Regex.Match (track, @"ahead (\d+)") is { Success: true } a ? int.Parse (a.Groups[1].Value) : 0;
            int behind = Regex.Match (track, @"behind (\d+)") is { Success: true } b ? int.Parse (b.Groups[1].Value) : 0;

            branches.Add (new BranchEntry (
                f[1], remote, f[6] == "*", f[2], f[3],
                f[4].Length > 0 ? f[4] : null, ahead, behind, track == "gone",
                !remote && f[6] != "*" && merged.Contains (f[1])));
        }
        return branches;
    }
}
