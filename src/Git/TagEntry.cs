using System.Text.RegularExpressions;

namespace Usagit;

/// <summary>A tag: its name, the commit it points to, and when it was made. Annotated tags carry their own message.</summary>
public sealed record TagEntry (string Name, string Commit, string Date, bool Annotated)
{
    /// <summary>The git-for-each-ref format that <see cref="Parse"/> reads: fields separated by NUL, one tag per line.</summary>
    public const string Format = "%(refname:short)%00%(objecttype)%00%(creatordate:relative)%00%(*objectname:short)%00%(objectname:short)";

    /// <summary>Parses `git for-each-ref --sort=-creatordate --format=Format refs/tags`, newest first.</summary>
    public static List<TagEntry> Parse (string raw)
    {
        List<TagEntry> tags = [];
        foreach (string line in raw.Split ('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = line.Split ('\0');
            if (f.Length < 5)
            {
                continue;
            }

            bool annotated = f[1] == "tag";
            // An annotated tag is its own object, the commit is behind it (*objectname); a lightweight tag is the commit
            string commit = annotated && f[3].Length > 0 ? f[3] : f[4];
            tags.Add (new TagEntry (f[0], commit, f[2], annotated));
        }
        return tags;
    }

    /// <summary>
    ///     The next patch / minor / major versions after the newest vX.Y.Z tag (the v is kept if your tags have it).
    ///     Without version tags yet: v0.0.1, v0.1.0, v1.0.0.
    /// </summary>
    public static (string Patch, string Minor, string Major) SuggestNextVersions ()
    {
        string[] names = GitSync.Run ("tag", "--list", "--sort=-v:refname").Output.Split ('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in names)
        {
            Match m = Regex.Match (name, @"^(v?)(\d+)\.(\d+)\.(\d+)$");
            if (!m.Success)
            {
                continue;
            }

            string v = m.Groups[1].Value;
            int major = int.Parse (m.Groups[2].Value), minor = int.Parse (m.Groups[3].Value), patch = int.Parse (m.Groups[4].Value);
            return ($"{v}{major}.{minor}.{patch + 1}", $"{v}{major}.{minor + 1}.0", $"{v}{major + 1}.0.0");
        }
        return ("v0.0.1", "v0.1.0", "v1.0.0");
    }
}
