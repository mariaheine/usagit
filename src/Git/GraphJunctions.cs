using System.Text.RegularExpressions;
using Terminal.Gui.Drawing;
using Color = Terminal.Gui.Drawing.Color;

namespace Usagit;

/// <summary>
///     Labels the junction rows of the git-graph output (rows with lines but no commit) with "from » to":
///     a fork `╠═╝` becomes "main » feature" (feature was started from main), a merge drawn on its own row `╠<╣` becomes
///     "feature » main". git-graph doesn't say which branch a line is, so the names are worked out from the drawing:
///     a branch label on a commit in that column, or for deleted branches the merge commit's message. "?" when unknown.
/// </summary>
public sealed class GraphJunctions
{
    // The graph part in front of the hash: box-drawing lines, commit dots and merge arrows
    private static readonly Regex GraphPrefix = new (@"^([─-╿●○<> ]*?)\s*(?=[0-9a-f]{7,40}\b|$)");
    // A horizontal run between two line ends. A ╬ with ═ on both sides is a crossing the line passes through, not an end
    private static readonly Regex Junction = new (@"[╔╠╚╦╩](?:[═<>]|╬(?=[═<>]))+[╗╝╣╩╦╬]");
    private static readonly Regex Decoration = new (@"[0-9a-f]{7,40} \(([^)]*)\)");
    private const string GoesUp = "╚╝╠╣╩╬║●○", GoesDown = "╔╗╠╣╦╬║●○";

    private readonly string[] _lines;
    private readonly string[] _prefixes;
    private readonly List<string> _remotes = [];
    private readonly Dictionary<string, string> _remoteByUrl = [];

    private GraphJunctions (string[] plainLines)
    {
        _lines = plainLines;
        _prefixes = plainLines.Select (l => GraphPrefix.Match (l).Groups[1].Value).ToArray ();

        // "origin\thttps://github.com/you/repo.git (fetch)" → pull merges ("Merge branch 'main' of <url>") become origin/main
        foreach (string line in GitSync.Run ("remote", "-v").Output.Split ('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split ('\t', ' ');
            if (parts.Length >= 2)
            {
                if (!_remotes.Contains (parts[0]))
                {
                    _remotes.Add (parts[0]);
                }
                _remoteByUrl.TryAdd (NormalizeUrl (parts[1]), parts[0]);
            }
        }
    }

    /// <summary>The graph with a "from » to" label at the end of every junction row.</summary>
    public static string Label (string ansiGraph)
    {
        string[] ansi = ansiGraph.Split ('\n');
        GraphJunctions graph = new (ansi.Select (AnsiParser.Strip).ToArray ());

        for (int row = 0; row < ansi.Length; row++)
        {
            List<string> labels = graph.LabelsFor (row);
            if (labels.Count > 0)
            {
                ansi[row] = $"{ansi[row].TrimEnd ()}  {string.Join ("\x1b[2m, \x1b[0m", labels)}";
            }
        }
        return string.Join ('\n', ansi);
    }

    private List<string> LabelsFor (int row)
    {
        List<string> labels = [];
        if (IsCommitRow (row))
        {
            return labels;
        }

        foreach (Match m in Junction.Matches (_prefixes[row]))
        {
            int left = m.Index, right = m.Index + m.Length - 1;
            string text = m.Value;

            if (text.Contains ('<'))           // merge into the left column
            {
                labels.Add (Format (MergeSource (row, left, right), NameAbove (row, left)));
            }
            else if (text.Contains ('>'))      // merge into the right column
            {
                labels.Add (Format (MergeSource (row, right, left), NameAbove (row, right)));
            }
            else
            {
                // A fork: the end that only goes up is the new branch, the end that goes down is where it started from
                bool rightIsBranch = !GoesDown.Contains (text[^1]);
                (int from, char fromChar, int branch) = rightIsBranch ? (left, text[0], right) : (right, text[^1], left);
                string fromName = GoesUp.Contains (fromChar) ? NameAbove (row, from) : NameBelow (row, from);
                labels.Add (Format (fromName, NameAbove (row, branch)));
            }
        }
        return labels;
    }

    private bool IsCommitRow (int row) => _prefixes[row].IndexOfAny (['●', '○']) >= 0;

    private char Cell (int row, int column) => column < _prefixes[row].Length ? _prefixes[row][column] : ' ';

    /// <summary>The branch of a column, looking up from the junction.</summary>
    private string NameAbove (int row, int column)
    {
        for (int i = row - 1; i >= 0; i--)
        {
            char c = Cell (i, column);
            if (c is '●' or '○')
            {
                if (BranchOn (i) is { } name)
                {
                    return name;
                }
            }
            else if (c is '╗' or '╝' && IsCommitRow (i))
            {
                return MergedBranch (i) ?? "?";       // the line ends in the merge commit on that row
            }
            else if (c == ' ')
            {
                return "?";
            }
        }
        return "?";
    }

    /// <summary>The branch of a column that starts at the junction, looking down.</summary>
    private string NameBelow (int row, int column)
    {
        for (int i = row + 1; i < _lines.Length; i++)
        {
            char c = Cell (i, column);
            if (c is '●' or '○' && BranchOn (i) is { } name)
            {
                return name;
            }
            if (c == ' ')
            {
                break;
            }
        }
        return "?";
    }

    /// <summary>For a merge drawn on its own row: the merge commit is the nearest ○ above in the receiving column.</summary>
    private string MergeSource (int row, int receiver, int source)
    {
        for (int i = row - 1; i >= 0; i--)
        {
            if (Cell (i, receiver) == '○')
            {
                if (MergedBranch (i) is { } name)
                {
                    return name;
                }
                break;
            }
        }
        return NameBelow (row, source);
    }

    /// <summary>The branch label on a commit row, local branches before remote ones.</summary>
    private string? BranchOn (int row)
    {
        Match m = Decoration.Match (_lines[row]);
        if (!m.Success)
        {
            return null;
        }

        List<string> names = m.Groups[1].Value.Split (',')
            .Select (n => n.Trim ().Replace ("HEAD -> ", ""))
            .Where (n => n.Length > 0 && n != "HEAD")
            .ToList ();
        return names.FirstOrDefault (n => !_remotes.Any (r => n.StartsWith (r + "/"))) ?? names.FirstOrDefault ();
    }

    /// <summary>The merged branch, read from a merge commit's message.</summary>
    private string? MergedBranch (int row)
    {
        string line = _lines[row];
        Match m;
        if ((m = Regex.Match (line, @"Merge pull request #\d+ from [^/\s]+/(\S+)")).Success)
        {
            return m.Groups[1].Value;
        }
        if ((m = Regex.Match (line, @"Merge branch '([^']+)' of (\S+)")).Success)
        {
            // git pull: the remote's branch
            return _remoteByUrl.TryGetValue (NormalizeUrl (m.Groups[2].Value), out string? remote)
                ? $"{remote}/{m.Groups[1].Value}"
                : $"{m.Groups[1].Value} (remote)";
        }
        if ((m = Regex.Match (line, @"Merge (?:remote-tracking )?branch '([^']+)'")).Success)
        {
            return m.Groups[1].Value;
        }
        return null;
    }

    private static string NormalizeUrl (string url) => url.Trim ().TrimEnd ('/').Replace (".git", "");

    /// <summary>"from » to", each name in its log color: main branches blue, others soft yellow, unknown dimmed.</summary>
    /// <summary>
    ///     "from » to", quieter than the commit rows around it: every color is mixed with the background
    ///     (<see cref="Theme.JunctionDim"/>), the arrow and unknown names a bit more.
    /// </summary>
    private static string Format (string from, string to)
    {
        string arrow = Theme.Sgr (Theme.Dimmed (Theme.Foreground, Theme.JunctionDim + 0.15));
        return $"{Colored (from)} {arrow}»\x1b[0m {Colored (to)}";
    }

    private static string Colored (string name)
    {
        Color color = name == "?" ? Theme.Dimmed (Theme.Foreground, Theme.JunctionDim + 0.15)
            : Regex.IsMatch (name, @"^(?:[^/]+/)?(main|master|trunk)$") ? Theme.Dimmed (Theme.MainBranchColor, Theme.JunctionDim)
            : Theme.Dimmed (Theme.BranchColor, Theme.JunctionDim);
        return $"{Theme.Sgr (color)}{name}\x1b[0m";
    }
}
