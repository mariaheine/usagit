using System.Text;
using System.Text.RegularExpressions;

namespace Usagit;

/// <summary>
///     Release notes from your emoji commits since the last tag, grouped: features (New), polish (Improved) and fixes
///     (Fixed), with the emoji of your cfeature / cpolish / cfix aliases. The rest (work in progress, cleanups, docs,
///     packages, releases) is internal and left out.
///     Reads the history with --first-parent: on main, a merged feature branch is its single merge commit
///     (ideally "🌲 Feature name"), not every step inside it.
/// </summary>
public static class ReleaseNotes
{
    private static (string Emoji, string Heading)[] Groups =>
    [
        (CommitTypes.EmojiOf ("cfeature", "🌲"), "New"),
        (CommitTypes.EmojiOf ("cpolish", "✨"), "Improved"),
        (CommitTypes.EmojiOf ("cfix", "🐛"), "Fixed")
    ];

    /// <summary>The previous tag (null for the first release) and the notes as Markdown, without the version heading.</summary>
    public static (string? PreviousTag, string Body, int Entries) Build ()
    {
        string previous = GitSync.Run ("describe", "--tags", "--abbrev=0", "HEAD").Output.Trim ();
        string range = previous.Length > 0 ? $"{previous}..HEAD" : "HEAD";
        string[] subjects = GitSync.Run ("log", "--first-parent", "--format=%s", range).Output
            .Split ('\n', StringSplitOptions.RemoveEmptyEntries);

        (string Emoji, string Heading)[] groups = Groups;
        Dictionary<string, List<string>> grouped = groups.ToDictionary (g => g.Emoji, _ => new List<string> ());
        foreach (string subject in subjects.Reverse ())       // oldest first reads more naturally in a changelog
        {
            if (Classify (subject, groups) is { } entry)
            {
                grouped[entry.Emoji].Add (entry.Text);
            }
        }

        StringBuilder sb = new ();
        foreach ((string emoji, string heading) in groups)
        {
            if (grouped[emoji].Count == 0)
            {
                continue;
            }
            sb.AppendLine ($"### {emoji} {heading}");
            foreach (string text in grouped[emoji])
            {
                sb.AppendLine ($"- {text}");
            }
            sb.AppendLine ();
        }

        int entries = grouped.Values.Sum (g => g.Count);
        return (previous.Length > 0 ? previous : null, sb.ToString ().TrimEnd (), entries);
    }

    /// <summary>Which group a commit subject belongs to, and its text without the emoji. Null = not in the notes.</summary>
    private static (string Emoji, string Text)? Classify (string subject, (string Emoji, string Heading)[] groups)
    {
        foreach ((string emoji, _) in groups)
        {
            if (subject.StartsWith (emoji))
            {
                return (emoji, subject[emoji.Length..].Trim ().TrimStart ('️').Trim ());
            }
        }

        // Older history: plain merges of feature branches and GitHub pull requests count as features
        Match m;
        if ((m = Regex.Match (subject, @"Merge pull request #\d+ from [^/\s]+/(\S+)")).Success
            || (m = Regex.Match (subject, @"^Merge branch '([^']+)'(?: into \S+)?$")).Success)
        {
            string branch = m.Groups[1].Value;
            if (!Regex.IsMatch (branch, @"^(?:[^/]+/)?(main|master|trunk)$"))      // catching up with main isn't a feature
            {
                return (groups[0].Emoji, Humanize (branch));
            }
        }
        return null;
    }

    /// <summary>"feature/tag-view" → "Tag view": how a branch name reads as a feature title.</summary>
    public static string Humanize (string branch)
    {
        string name = branch.Contains ('/') ? branch[(branch.LastIndexOf ('/') + 1)..] : branch;
        name = name.Replace ('-', ' ').Replace ('_', ' ').Trim ();
        return name.Length == 0 ? branch : char.ToUpper (name[0]) + name[1..];
    }
}
