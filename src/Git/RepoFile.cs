namespace Usagit;

public enum TrackState
{
    /// <summary>git tracks it.</summary>
    Tracked,

    /// <summary>Tracked, but a .gitignore rule matches it: the rule has no effect until it's untracked.</summary>
    TrackedButIgnored,

    /// <summary>Not tracked yet, and not ignored.</summary>
    Untracked,

    /// <summary>Not tracked, and a .gitignore rule matches it.</summary>
    Ignored
}

/// <summary>A file or folder in the repo (folders end with /), with whether and how git tracks it.</summary>
public sealed record RepoFile (string Path, TrackState State)
{
    public bool IsDirectory => Path.EndsWith ('/');

    /// <summary>
    ///     Builds the list from four git ls-files outputs (all -z): tracked, untracked, ignored (--directory, so an
    ///     ignored folder is one entry) and tracked-but-ignored. Folders containing tracked or untracked files are added
    ///     as entries too, so a whole folder can be untracked or ignored at once.
    /// </summary>
    public static List<RepoFile> Build (string tracked, string untracked, string ignored, string trackedIgnored)
    {
        static IEnumerable<string> Split (string raw) => raw.Split ('\0', StringSplitOptions.RemoveEmptyEntries);

        HashSet<string> problem = [.. Split (trackedIgnored)];
        Dictionary<string, TrackState> entries = [];

        foreach (string path in Split (tracked))
        {
            entries[path] = problem.Contains (path) ? TrackState.TrackedButIgnored : TrackState.Tracked;
            AddFolders (path, TrackState.Tracked);
        }
        foreach (string path in Split (untracked))
        {
            entries.TryAdd (path, TrackState.Untracked);
            AddFolders (path, TrackState.Untracked);
        }
        foreach (string path in Split (ignored))
        {
            entries.TryAdd (path, TrackState.Ignored);
        }

        return entries.Select (e => new RepoFile (e.Key, e.Value)).OrderBy (f => f.Path, StringComparer.Ordinal).ToList ();

        // "src/Views/AnsiView.cs" → "src/" and "src/Views/"; a folder with anything tracked in it counts as tracked
        void AddFolders (string path, TrackState state)
        {
            for (int slash = path.IndexOf ('/'); slash >= 0; slash = path.IndexOf ('/', slash + 1))
            {
                string folder = path[..(slash + 1)];
                if (!entries.TryGetValue (folder, out TrackState existing) || (existing == TrackState.Untracked && state == TrackState.Tracked))
                {
                    entries[folder] = state;
                }
            }
        }
    }

    /// <summary>
    ///     fzf-like fuzzy match: the query's letters in order, not necessarily next to each other ("mcs" → "src/Main.cs").
    ///     A higher score for letters next to each other, at the start of a word and in the file name, and for shorter
    ///     paths. Null when it doesn't match; Positions are the matched characters, for highlighting.
    /// </summary>
    public static (int Score, int[] Positions)? Fuzzy (string text, string query)
    {
        if (query.Length == 0)
        {
            return (0, []);
        }

        int[] positions = new int[query.Length];
        int q = 0, score = 0, last = -2;
        int nameStart = text.TrimEnd ('/').LastIndexOf ('/') + 1;

        for (int i = 0; i < text.Length && q < query.Length; i++)
        {
            if (char.ToLowerInvariant (text[i]) != char.ToLowerInvariant (query[q]))
            {
                continue;
            }

            positions[q++] = i;
            score += 1;
            if (i == last + 1)
            {
                score += 5;                                           // next to the previous match
            }
            if (i == 0 || "/-_. ".Contains (text[i - 1]))
            {
                score += 3;                                           // start of a word
            }
            if (i >= nameStart)
            {
                score += 2;                                           // in the file name, not just the folders
            }
            last = i;
        }

        return q < query.Length ? null : (score - text.Length / 10, positions);
    }
}

/// <summary>One commit in a file's history, with the file's name at that commit (it may have been renamed since).</summary>
public sealed record HistoryEntry (string Hash, string Subject, string Date, string Author, string Path, string? OrigPath)
{
    /// <summary>The git log format <see cref="Parse"/> reads: each commit starts with \x01, fields separated by NUL.</summary>
    public const string Format = "%x01%h%x00%s%x00%cr%x00%an";

    /// <summary>
    ///     Parses `git log --follow --name-status --format=Format -- path`: the commit line, then the file's status line
    ///     ("M\tpath", or "R100\told\tnew" for a rename). Without a status line (a folder), the path stays as asked.
    /// </summary>
    public static List<HistoryEntry> Parse (string raw, string path)
    {
        List<HistoryEntry> entries = [];
        foreach (string chunk in raw.Split ('\x01', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] lines = chunk.Split ('\n');
            string[] f = lines[0].Split ('\0');
            if (f.Length < 4)
            {
                continue;
            }

            string at = path;
            string? orig = null;
            string? status = lines.Skip (1).FirstOrDefault (l => l.Contains ('\t'));
            if (status is not null)
            {
                string[] s = status.Split ('\t');
                (at, orig) = s[0].StartsWith ('R') || s[0].StartsWith ('C') ? (s[^1], s[1]) : (s[^1], null);
            }
            entries.Add (new HistoryEntry (f[0], f[1], f[2], f[3], at, orig));
        }
        return entries;
    }
}
