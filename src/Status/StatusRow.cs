namespace Usagit;

public enum StatusGroup { Staged, Unstaged, Untracked }

/// <summary>A row of the status list: a group heading (Entry is null) or a file in that group.</summary>
public sealed record StatusRow (StatusGroup Group, StatusEntry? Entry)
{
    public bool IsHeading => Entry is null;

    /// <summary>
    ///     Groups the entries under staged / unstaged / untracked headings. A partly staged file is in both of the
    ///     first two groups, since it has changes in each.
    /// </summary>
    public static List<StatusRow> Build (IReadOnlyList<StatusEntry> entries)
    {
        List<StatusRow> rows = [];
        AddGroup (StatusGroup.Staged, entries.Where (e => e.HasStaged));
        AddGroup (StatusGroup.Unstaged, entries.Where (e => e.HasUnstaged));
        AddGroup (StatusGroup.Untracked, entries.Where (e => e.IsUntracked));
        return rows;

        void AddGroup (StatusGroup group, IEnumerable<StatusEntry> files)
        {
            List<StatusEntry> list = files.ToList ();
            if (list.Count == 0)
            {
                return;
            }
            rows.Add (new StatusRow (group, null));
            rows.AddRange (list.Select (e => new StatusRow (group, e)));
        }
    }

    /// <summary>The row as ANSI text: a green heading with a count, or the file's status letter and path.</summary>
    public string Render (IReadOnlyList<StatusRow> allRows)
    {
        const string reset = "\x1b[0m";
        if (Entry is not { } e)
        {
            int count = allRows.Count (r => r.Group == Group && !r.IsHeading);
            string name = Group.ToString ().ToLowerInvariant ();
            return $"\x1b[1m{Theme.Sgr (Theme.Header)}{name} ({count}){reset}";
        }

        (char letter, string color) = Group switch
        {
            StatusGroup.Staged => (e.X, Theme.StagedColor),
            StatusGroup.Unstaged => (e.Y, Theme.UnstagedColor),
            _ => ('?', Theme.UnstagedColor)
        };
        string path = e.OrigPath is { } orig ? $"{orig} → {e.Path}" : e.Path;
        return $"  {Theme.Sgr (color)}{letter}{reset}  {path}";
    }
}
