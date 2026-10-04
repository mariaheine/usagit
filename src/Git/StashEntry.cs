using System.Text.RegularExpressions;

namespace Usagit;

/// <summary>
///     A stash. Ref is "stash@{n}" (shifts when other stashes are dropped, so only for apply/pop/drop right after
///     loading); Hash is the stash commit itself, stable, for previews and restoring files.
/// </summary>
public sealed record StashEntry (string Ref, string Hash, string Branch, string Message, string Date)
{
    /// <summary>The git-stash-list format <see cref="Parse"/> reads: fields separated by NUL, one stash per line.</summary>
    public const string Format = "%gd%x00%H%x00%s%x00%cr";

    /// <summary>
    ///     Parses `git stash list --format=Format`. git's subject is "On menu: your name" for a named stash, or
    ///     "WIP on menu: 9960261 last commit" for an unnamed one.
    /// </summary>
    public static List<StashEntry> Parse (string raw)
    {
        List<StashEntry> stashes = [];
        foreach (string line in raw.Split ('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = line.Split ('\0');
            if (f.Length < 4)
            {
                continue;
            }

            Match m = Regex.Match (f[2], @"^(WIP on|On) ([^:]+): (.*)$");
            (string branch, string message) = m.Success
                ? (m.Groups[2].Value, m.Groups[1].Value == "WIP on" ? $"WIP · {m.Groups[3].Value}" : m.Groups[3].Value)
                : ("", f[2]);
            stashes.Add (new StashEntry (f[0], f[1], branch, message, f[3]));
        }
        return stashes;
    }
}

/// <summary>A file in a stash. Untracked files are stored in the stash's third parent (hash^3), so they're restored from there.</summary>
public sealed record StashFile (string Status, string Path, bool Untracked)
{
    public string Display => Untracked ? $"?  {Path}" : $"{Status[0]}  {Path}";

    /// <summary>
    ///     From `git stash show --name-status -z hash` (the tracked changes) and `git ls-tree -r -z --name-only hash^3`
    ///     (the untracked files, when the stash has them).
    /// </summary>
    public static List<StashFile> Build (string trackedNameStatus, string untrackedNames)
    {
        List<StashFile> files = [];
        string[] parts = trackedNameStatus.Split ('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 1 < parts.Length; i++)
        {
            string status = parts[i];
            if (status[0] is 'R' or 'C' && i + 2 < parts.Length)
            {
                files.Add (new StashFile (status, parts[i + 2], false));
                i += 2;
            }
            else
            {
                files.Add (new StashFile (status, parts[i + 1], false));
                i += 1;
            }
        }
        files.AddRange (untrackedNames.Split ('\0', StringSplitOptions.RemoveEmptyEntries).Select (p => new StashFile ("?", p, true)));
        return files;
    }
}
