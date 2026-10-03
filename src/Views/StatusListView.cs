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

    /// <summary>Replaces the rows. The cursor stays at the same position, moving to the nearest file if needed.</summary>
    public void SetRows (List<StatusRow> rows, string emptyText = "  nothing to commit ✨")
    {
        int keep = SelectedItem ?? 0;
        _rows = rows;

        _refreshing = true;
        SetAnsi (rows.Count == 0 ? emptyText : string.Join ('\n', rows.Select (r => r.Render (rows))), keepScroll: true);
        SelectedItem = NearestSelectable (keep);
        _refreshing = false;

        SelectedRowChanged?.Invoke (this, SelectedRow);
    }
}
