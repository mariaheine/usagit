using Terminal.Gui.App;
using Terminal.Gui.Text;

namespace Usagit;

/// <summary>
///     Every keyboard shortcut in one table. The hint bar at the bottom shows the ones for the focused panel,
///     and ? (or F1) opens the full overview.
/// </summary>
public static class Shortcuts
{
    public enum Area { Menu, Status, Commit, Log, Files, Tags, Branches, Preview }

    private static readonly (Area Area, string Title, (string Key, string Does)[] Keys)[] Table =
    [
        (Area.Menu, "menu", [("↑↓", "choose view"), ("→ Enter", "into the list"), ("Esc", "quit")]),
        (Area.Status, "status", [("Space", "stage / unstage"), ("r", "restore / delete"), ("c", "commit"), ("⇧↑↓", "scroll diff"), ("← Esc", "menu")]),
        (Area.Commit, "commit", [("Enter", "commit / amend"), ("⇧↑↓", "scroll diff"), ("← Esc", "menu")]),
        (Area.Log, "log", [("Enter", "open commit / follow junction"), ("t", "tag commit"), ("⇧↑↓", "scroll summary"), ("← Esc", "menu")]),
        (Area.Files, "commit files", [("↑↓", "choose file"), ("⇧↑↓", "scroll diff"), ("← Esc", "back to log")]),
        (Area.Tags, "tags", [("Enter", "new tag / show in log"), ("p", "push"), ("d", "delete"), ("⇧↑↓", "scroll"), ("← Esc", "menu")]),
        (Area.Branches, "branches", [("Enter", "switch"), ("n", "new"), ("R", "rename"), ("d", "delete"), ("m", "merge into current"),
            ("p", "push"), ("f", "fetch"), ("c", "clean up merged"), ("g", "show in log"), ("← Esc", "menu")]),
        (Area.Preview, "preview", [("↑↓ PgUp PgDn", "scroll"), ("Home End", "top / bottom"), ("mouse wheel", "scroll")])
    ];

    // Shown in the overview only
    private static readonly (string Key, string Does)[] Everywhere =
    [
        ("F6", "next panel"), ("⇧↑↓ ⇧PgUp ⇧PgDn", "scroll the preview from a list"), ("? F1", "this overview"), ("Ctrl+D", "quit, from anywhere")
    ];

    private const string Reset = "\x1b[0m", Faint = "\x1b[2m", Bold = "\x1b[1m";
    private static string Key (string key) => $"{Theme.Sgr (Theme.Header)}{key}{Reset}";
    private static int Visible (string ansi) => AnsiParser.Strip (ansi).GetColumns ();

    /// <summary>One line for the hint bar: the focused panel's keys, then "? help".</summary>
    public static string Hint (Area area)
    {
        (string Key, string Does)[] keys = Table.First (t => t.Area == area).Keys;
        IEnumerable<string> parts = keys.Append ((Key: "?", Does: "all shortcuts")).Select (k => $"{Key (k.Key)} {Faint}{k.Does}{Reset}");
        return " " + string.Join ($"  {Faint}·{Reset}  ", parts);
    }

    /// <summary>The overview popup: every area with its keys, in two columns. Esc or Enter closes it.</summary>
    public static void ShowOverview (IApplication app)
    {
        List<List<string>> sections = [];
        foreach ((string title, (string Key, string Does)[] keys) in Table.Select (t => (t.Title, t.Keys)).Append (("everywhere", Everywhere)))
        {
            int width = keys.Max (k => k.Key.GetColumns ());
            sections.Add ([$"{Bold}{title}{Reset}", .. keys.Select (k => $"  {Key (k.Key)}{new string (' ', width - k.Key.GetColumns ())}  {k.Does}")]);
        }

        // Fill the left column until it holds about half of all lines, the rest goes right
        int total = sections.Sum (sec => sec.Count + 1);
        List<string> left = [], right = [];
        foreach (List<string> section in sections)
        {
            List<string> column = left.Count < total / 2 ? left : right;
            if (column.Count > 0)
            {
                column.Add ("");
            }
            column.AddRange (section);
        }

        int leftWidth = left.Max (Visible) + 4;
        List<string> lines = [];
        for (int i = 0; i < Math.Max (left.Count, right.Count); i++)
        {
            string l = i < left.Count ? left[i] : "";
            string r = i < right.Count ? right[i] : "";
            lines.Add (l + new string (' ', leftWidth - Visible (l)) + r);
        }

        using Dialog dialog = new () { Title = "shortcuts" };
        AnsiView text = new ()
        {
            Width = lines.Max (Visible) + 1,
            Height = lines.Count,
            CanFocus = true
        };
        text.SetAnsi (string.Join ('\n', lines));
        dialog.Add (text);
        dialog.AddButton (new Button { Title = "Close" });
        text.SetFocus ();
        app.Run (dialog);
    }
}
