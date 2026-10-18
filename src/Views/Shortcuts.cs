
namespace Usagit;

/// <summary>
///     Every keyboard shortcut in one table, for the hint bar at the bottom (the focused panel's keys).
///     ? (or F1) opens <see cref="GitHelp"/>: the git commands behind each view.
/// </summary>
public static class Shortcuts
{
    public enum Area { Menu, Status, Commit, Log, Files, Tags, Branches, Stash, StashFiles, RepoFiles, FileHistory, Preview }

    private static readonly (Area Area, string Title, (string Key, string Does)[] Keys)[] Table =
    [
        (Area.Menu, "menu", [("↑↓", "choose view"), ("→ Enter", "into the list"), ("Esc", "quit")]),
        (Area.Status, "status", [("Space", "stage / unstage"), ("a", "stage all"), ("u", "unstage all"), ("r", "restore / delete"), ("c", "commit"), ("s", "stash"), ("⇧↑↓", "scroll diff"), ("← Esc", "menu")]),
        (Area.Commit, "commit", [("Enter", "commit / amend"), ("⇧↑↓", "scroll diff"), ("← Esc", "menu")]),
        (Area.Log, "log", [("Enter", "open commit / follow junction"), ("h", "HEAD here"), ("t", "tag commit"), ("⇧↑↓", "scroll summary"), ("← Esc", "menu")]),
        (Area.Files, "commit files", [("↑↓", "choose file"), ("⇧↑↓", "scroll diff"), ("← Esc", "back to log")]),
        (Area.Tags, "tags", [("Enter", "new tag / show in log"), ("p", "push"), ("d", "delete"), ("⇧↑↓", "scroll"), ("← Esc", "menu")]),
        (Area.Branches, "branches", [("Enter", "switch"), ("n", "new"), ("R", "rename"), ("d", "delete"), ("m", "merge into current"), ("r", "pull request"), ("u", "update from"),
            ("p", "push"), ("f", "fetch"), ("c", "clean up merged"), ("g", "show in log"), ("← Esc", "menu")]),
        (Area.Stash, "stash", [("Enter", "files"), ("a", "apply"), ("p", "pop"), ("d", "drop"), ("b", "branch"), ("⇧↑↓", "scroll diff"), ("← Esc", "menu")]),
        (Area.StashFiles, "stash files", [("↑↓", "choose file"), ("Enter r", "restore this file"), ("⇧↑↓", "scroll diff"), ("← Esc", "back to stashes")]),
        (Area.RepoFiles, "files", [("type", "search"), ("↓ Enter", "into the list / history"), ("u", "untrack"), ("i", "ignore + untrack"),
            ("a", "track"), ("U", "untrack all ⚠"), ("Esc", "search"), ("←", "menu")]),
        (Area.FileHistory, "file history", [("↑↓", "choose commit"), ("Enter", "show in log"), ("⇧↑↓", "scroll diff"), ("← Esc", "back to files")]),
        (Area.Preview, "preview", [("↑↓ PgUp PgDn", "scroll"), ("Home End", "top / bottom"), ("mouse wheel", "scroll")])
    ];

    private const string Reset = "\x1b[0m", Faint = "\x1b[2m";
    private static string Key (string key) => $"{Theme.Sgr (Theme.Header)}{key}{Reset}";

    /// <summary>One line for the hint bar: the focused panel's keys, then "? help".</summary>
    public static string Hint (Area area)
    {
        (string Key, string Does)[] keys = Table.First (t => t.Area == area).Keys;
        IEnumerable<string> parts = keys.Append ((Key: "?", Does: "what git runs here")).Select (k => $"{Key (k.Key)} {Faint}{k.Does}{Reset}");
        return " " + string.Join ($"  {Faint}·{Reset}  ", parts);
    }
}
