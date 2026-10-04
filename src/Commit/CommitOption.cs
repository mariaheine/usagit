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
