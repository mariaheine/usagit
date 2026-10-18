using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Usagit;

/// <summary>
///     Release notes from your emoji commits since the last tag, grouped under the headings in CommitTypes.Known
///     (Added, Removed, Fixed, Changed, Assets), with the emoji of your aliases. The rest (work in progress, cleanups,
///     docs, packages, releases) is internal and left out.
///     Reads the history with --first-parent: on main, a merged feature branch is its single merge commit
///     (ideally "🌲 Feature name"), not every step inside it.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>Each commit type that goes into the notes: its emoji (from your alias) and its heading.</summary>
    private static List<(string Emoji, string Heading)> Types ()
    {
        List<CommitOption> aliases = CommitOption.Load ();      // load once, not once per type
        return CommitTypes.Known.Where (k => k.Value.Notes is not null)
            .Select (k => (aliases.FirstOrDefault (o => o.Alias == k.Key)?.Icon ?? k.Value.Emoji, k.Value.Notes!))
            .ToList ();
    }

    /// <summary>The previous tag (null for the first release) and the notes as Markdown, without the version heading.</summary>
    public static (string? PreviousTag, string Body, int Entries) Build ()
    {
        string previous = GitSync.Run ("describe", "--tags", "--abbrev=0", "HEAD").Output.Trim ();
        string range = previous.Length > 0 ? $"{previous}..HEAD" : "HEAD";
        // Subject and body (a GitHub merge commit keeps the PR title in its body), commits split by \x1e
        (string Subject, string Body)[] commits = GitSync.Run ("log", "--first-parent", "--format=%s%x1f%b%x1e", range).Output
            .Split ('\x1e', StringSplitOptions.RemoveEmptyEntries)
            .Select (c => c.Trim ('\n').Split ('\x1f'))
            .Where (f => f[0].Length > 0)
            .Select (f => (f[0], f.Length > 1 ? f[1] : ""))
            .ToArray ();

        List<(string Emoji, string Heading)> types = Types ();
        Dictionary<string, List<string>> sections = [];

        // What you wrote by hand under [Unreleased] comes first, then the commits; the same line never appears twice
        if (Changelog.IsKeepAChangelog ())
        {
            foreach ((string heading, string text) in Changelog.Unreleased ())
            {
                Add (sections, heading, text);
            }
        }
        foreach ((string subject, string body) in commits.Reverse ())       // oldest first reads more naturally in a changelog
        {
            if (Classify (subject, body, types) is { } entry)
            {
                Add (sections, entry.Heading, entry.Text);
            }
        }

        StringBuilder sb = new ();
        foreach (string heading in sections.Keys.OrderBy (h => Array.IndexOf (CommitTypes.HeadingOrder, h) is var i and >= 0 ? i : int.MaxValue))
        {
            sb.AppendLine ($"### {heading}");
            sections[heading].ForEach (text => sb.AppendLine ($"- {text}"));
            sb.AppendLine ();
        }
        return (previous.Length > 0 ? previous : null, sb.ToString ().TrimEnd (), sections.Values.Sum (s => s.Count));
    }

    private static void Add (Dictionary<string, List<string>> sections, string heading, string text)
    {
        if (!sections.TryGetValue (heading, out List<string>? list))
        {
            sections[heading] = list = [];
        }
        if (!list.Contains (text, StringComparer.OrdinalIgnoreCase))
        {
            list.Add (text);
        }
    }

    /// <summary>Which heading a commit subject goes under, and its text without the emoji. Null = not in the notes.</summary>
    private static (string Heading, string Text)? Classify (string subject, string body, List<(string Emoji, string Heading)> types)
    {
        // A pull request merged on GitHub with a merge commit: its title (usagit's r gives it a type emoji) is the
        // body's first line. A squash merge needs nothing special: the title is the subject, "🪱 Title (#12)"
        Match pr = Regex.Match (subject, @"^Merge pull request #(\d+) from ");
        if (pr.Success && body.Split ('\n').Select (l => l.Trim ()).FirstOrDefault (l => l.Length > 0) is { } prTitle)
        {
            if (Classify (prTitle, "", types) is { } typed)
            {
                return (typed.Heading, $"{typed.Text} (#{pr.Groups[1].Value})");
            }
            if (Rune.GetUnicodeCategory (Rune.GetRuneAt (prTitle, 0)) == UnicodeCategory.OtherSymbol)
            {
                return null;                                // another type (📐 internal, …): stays out like its commits
            }
        }

        foreach ((string emoji, string heading) in types)
        {
            if (subject.StartsWith (emoji))
            {
                return (heading, subject[emoji.Length..].Trim ().TrimStart ('️').Trim ());
            }
        }

        // Older history: plain merges of feature branches, and GitHub pull requests without a type, count as features
        Match m;
        if ((m = Regex.Match (subject, @"Merge pull request #\d+ from [^/\s]+/(\S+)")).Success
            || (m = Regex.Match (subject, @"^Merge branch '([^']+)'(?: into \S+)?$")).Success)
        {
            string branch = m.Groups[1].Value;
            if (!Regex.IsMatch (branch, @"^(?:[^/]+/)?(main|master|trunk)$"))      // catching up with main isn't a feature
            {
                return ("Added", Humanize (branch));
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
