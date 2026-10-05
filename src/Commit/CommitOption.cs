using System.Text.RegularExpressions;
using Terminal.Gui.Text;

namespace Usagit;

public enum CommitKind
{
    /// <summary>One of your `c…` aliases, e.g. `git cwork "message"` → "🛠️ message".</summary>
    Alias,

    /// <summary>Add the staged changes to the last commit, keeping its message.</summary>
    AmendNoEdit,

    /// <summary>Change the last commit's message only.</summary>
    AmendReword
}

/// <summary>An entry of the commit list. Prefix is what the alias puts in front of the message, e.g. "🛠️ ".</summary>
public sealed record CommitOption (CommitKind Kind, string Icon, string Label, string? Alias, string Prefix)
{
    public string Render ()
    {
        // Icons are 1 or 2 columns wide (🛠 is narrow once its variation selector is gone), pad them so labels line up
        string icon = Icon + new string (' ', Math.Max (0, 2 - TerminalText.NormalizeEmoji (Icon).GetColumns ()));
        return Kind == CommitKind.Alias
            ? $" {icon}  {Label}"
            : $" {icon}  {Label}  \x1b[2m{(Kind == CommitKind.AmendNoEdit ? "(no edit)" : "(reword)")}\x1b[0m";
    }

    /// <summary>
    ///     Your `c…` aliases from git config that commit with an emoji prefix, like
    ///     `alias.cwork = !f() { git commit -m "🛠️ $*"; }; f`, then the two amend entries.
    ///     The aliases are run as they are, so your .gitconfig stays the source of truth.
    /// </summary>
    public static List<CommitOption> Load ()
    {
        List<CommitOption> options = [];
        string config = GitSync.Run ("config", "--get-regexp", @"^alias\.c").Output;

        foreach (Match m in Regex.Matches (config, @"^alias\.(c\S+) .*git commit -m ""(\S+) \$\*""", RegexOptions.Multiline))
        {
            string alias = m.Groups[1].Value;
            string emoji = m.Groups[2].Value;
            options.Add (new CommitOption (CommitKind.Alias, emoji, alias[1..], alias, emoji + " "));
        }

        // Your camend alias if it's there, plain git otherwise
        bool hasCamend = Regex.IsMatch (config, @"^alias\.camend ", RegexOptions.Multiline);
        options.Add (new CommitOption (CommitKind.AmendNoEdit, "↺", "amend", hasCamend ? "camend" : null, ""));
        options.Add (new CommitOption (CommitKind.AmendReword, "✎", "amend", null, ""));
        return options;
    }
}

/// <summary>
///     What each of your commit types is for, for the reminder table in the commit view, and an alias's emoji
///     (read from your .gitconfig, so renaming an emoji there changes it everywhere in usagit).
/// </summary>
public static class CommitTypes
{
    /// <summary>Alias → its emoji if the alias is missing, what it's for, and its release-notes heading (null: stays out).</summary>
    public static readonly IReadOnlyDictionary<string, (string Emoji, string Does, string? Notes)> Known = new Dictionary<string, (string, string, string?)>
    {
        ["cwork"] = ("📐", "daily progress, not finished yet", null),
        ["cfeature"] = ("🌲", "a finished feature (its merge)", "Added"),
        ["cremove"] = ("🪦", "a feature or option taken out", "Removed"),
        ["cfix"] = ("🪱", "a bug a released version had", "Fixed"),
        ["cchange"] = ("🪄", "works differently now", "Changed"),
        ["cpolish"] = ("✨", "visible: UI, colors, wording", "Changed"),
        ["casset"] = ("🃏", "art, sound, fonts", "Assets"),
        ["cclean"] = ("🧼", "refactor, rename: nothing visible", null),
        ["cdocs"] = ("📜", "README, wiki, comments", null),
        ["cpackage"] = ("📦", "dependencies, build, CI", null),
        ["crelease"] = ("🌒", "a release's changelog (usagit)", null)
    };

    /// <summary>Release-notes headings in changelog order; a heading not listed here goes after these.</summary>
    public static readonly string[] HeadingOrder = ["Added", "Removed", "Fixed", "Changed", "Assets"];

    /// <summary>
    ///     The reminder table under the commit list: each commit type, what it's for, and whether it goes into release
    ///     notes. Two lines per type, so it fits the narrow middle panel.
    /// </summary>
    public static string Legend (IEnumerable<CommitOption> options)
    {
        const string reset = "\x1b[0m", faint = "\x1b[2m";
        List<string> lines = [$" {faint}what each type is for{reset}"];
        foreach (CommitOption o in options.Where (o => o.Kind == CommitKind.Alias))
        {
            (_, string does, string? notes) = Known.TryGetValue (o.Alias!, out var known) ? known : ("", "", null);
            string icon = o.Icon + new string (' ', Math.Max (0, 2 - TerminalText.NormalizeEmoji (o.Icon).GetColumns ()));
            string inNotes = notes is null ? "" : $"  {Theme.Sgr (Theme.Header)}→ notes: {notes}{reset}";
            lines.Add ("");                                  // a blank line between the types, easier to scan
            lines.Add ($" {icon} {o.Label}{inNotes}");
            if (does.Length > 0)
            {
                lines.Add ($"    {faint}{does}{reset}");
            }
        }
        return string.Join ('\n', lines);
    }

    /// <summary>The emoji your alias puts in front of the message, e.g. EmojiOf ("crelease", "🌒").</summary>
    public static string EmojiOf (string alias, string fallback) =>
        CommitOption.Load ().FirstOrDefault (o => o.Alias == alias)?.Icon ?? fallback;
}
