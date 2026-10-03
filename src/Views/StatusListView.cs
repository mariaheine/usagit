namespace Usagit;

/// <summary>The status list: group headings can't be selected, and a refresh keeps the cursor near where it was.</summary>
public sealed class StatusListView : AnsiListView
{
    private List<StatusRow> _rows = [];
    private bool _refreshing;

    public StatusListView ()
    {
        IsSelectable = i => i < _rows.Count && !_rows[i].IsHeading;
        ValueChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                SelectedRowChanged?.Invoke (this, SelectedRow);
            }
        };
    }

    /// <summary>Raised when the cursor moves, and after every refresh (the file under the cursor may be different).</summary>
    public event EventHandler<StatusRow?>? SelectedRowChanged;

    public StatusRow? SelectedRow => SelectedItem is int i && i < _rows.Count ? _rows[i] : null;

    /// <summary>
    ///     Replaces the rows. The cursor keeps its group and its position inside the group, so after staging a file it
    ///     lands on the one that was below it, even when a new group appeared above.
    /// </summary>
    public void SetRows (List<StatusRow> rows, string emptyText = "  nothing to commit ✨")
    {
        (StatusGroup Group, int Offset)? place = SelectedRow is { IsHeading: false } row
            ? (row.Group, FilesIn (_rows, row.Group).IndexOf (SelectedItem!.Value))
            : null;
        int keep = SelectedItem ?? 0;
        _rows = rows;

        _refreshing = true;
        SetAnsi (rows.Count == 0 ? emptyText : string.Join ('\n', rows.Select (r => r.Render (rows))), keepScroll: true);
        SelectedItem = place is { } p ? PlaceIn (rows, p.Group, p.Offset) : NearestSelectable (keep);
        _refreshing = false;

        SelectedRowChanged?.Invoke (this, SelectedRow);
    }

    /// <summary>Row indices of the files in <paramref name="group"/>.</summary>
    private static List<int> FilesIn (List<StatusRow> rows, StatusGroup group) =>
        Enumerable.Range (0, rows.Count).Where (i => rows[i].Group == group && !rows[i].IsHeading).ToList ();

    /// <summary>
    ///     The same position in the same group (or its new last file). If the group is gone: the first file of the next
    ///     group, otherwise the last file of the previous one.
    /// </summary>
    private static int? PlaceIn (List<StatusRow> rows, StatusGroup group, int offset)
    {
        List<int> files = FilesIn (rows, group);
        if (files.Count > 0)
        {
            return files[Math.Min (offset, files.Count - 1)];
        }

        StatusGroup[] all = Enum.GetValues<StatusGroup> ();
        foreach (StatusGroup next in all.Where (g => g > group))
        {
            if (FilesIn (rows, next) is [var first, ..])
            {
                return first;
            }
        }
        foreach (StatusGroup previous in all.Where (g => g < group).Reverse ())
        {
            if (FilesIn (rows, previous) is [.., var last])
            {
                return last;
            }
        }
        return null;
    }
}
