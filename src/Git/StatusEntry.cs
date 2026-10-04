namespace Usagit;

/// <summary>
///     One line of `git status --porcelain=v1`: X is the staged (index) state, Y the unstaged (work tree) state.
///     OrigPath is set for renames and copies.
/// </summary>
public sealed record StatusEntry (char X, char Y, string Path, string? OrigPath)
{
    public bool IsUntracked => X == '?' && Y == '?';
    public bool HasStaged => X is not (' ' or '?' or '!');
    public bool HasUnstaged => !IsUntracked && Y is not (' ' or '!');

    /// <summary>Parses `git status --porcelain=v1 -z -uall`: NUL separated, renames add the old path as a second field.</summary>
    public static List<StatusEntry> Parse (string raw)
    {
        List<StatusEntry> entries = [];
        string[] parts = raw.Split ('\0', StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i];
            if (p.Length < 4)
            {
                continue;
            }

            char x = p[0], y = p[1];
            string? orig = x is 'R' or 'C' && i + 1 < parts.Length ? parts[++i] : null;
            entries.Add (new StatusEntry (x, y, p[3..], orig));
        }
        return entries;
    }
}
