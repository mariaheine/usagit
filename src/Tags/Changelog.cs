using System.Text.RegularExpressions;

namespace Usagit;

/// <summary>
///     CHANGELOG.md in the Keep a Changelog style (as in rzeka): "## [1.2.0] – date" sections, newest first, and compare
///     links at the bottom. There's no [Unreleased] block to fill in by hand: the release dialog is where you add your own
///     lines. An [Unreleased] block that's already there (rzeka has one) is read into the notes, then replaced by the release.
/// </summary>
public static class Changelog
{
    private const string Header = """
        # Changelog

        All notable changes to this project will be documented in this file.

        The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
        and this project adheres to [Semantic Versioning](https://semver.org/).

        """;

    // "## [Unreleased]" up to the next "## " section or the link list ("### " lines are part of it)
    private static readonly Regex UnreleasedBlock =
        new (@"^## \[Unreleased\][^\n]*\n(?:(?!## |\[[^\]]+\]: ).*(?:\n|$))*", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public static string FilePath => Path.Combine (GitSync.Run ("rev-parse", "--show-toplevel").Output.Trim (), "CHANGELOG.md");

    /// <summary>A missing file counts too: new changelogs start in this style.</summary>
    public static bool IsKeepAChangelog ()
    {
        if (!File.Exists (FilePath))
        {
            return true;
        }
        string text = File.ReadAllText (FilePath);
        return text.Contains ("keepachangelog", StringComparison.OrdinalIgnoreCase) || UnreleasedBlock.IsMatch (text);
    }

    /// <summary>The "- …" lines under [Unreleased], with the "### …" heading each one is under.</summary>
    public static IEnumerable<(string Heading, string Text)> Unreleased ()
    {
        if (!File.Exists (FilePath) || UnreleasedBlock.Match (File.ReadAllText (FilePath).Replace ("\r\n", "\n")) is not { Success: true } block)
        {
            yield break;
        }
        string heading = "Added";
        foreach (string line in block.Value.Split ('\n'))
        {
            if (line.StartsWith ("### "))
            {
                heading = line[4..].Trim ();
            }
            else if (line.StartsWith ("- ") && line[2..].Trim () is { Length: > 0 } text)
            {
                yield return (heading, text);
            }
        }
    }

    /// <summary>
    ///     Puts "## [1.0.2] – date" and the notes above the newest release (in place of [Unreleased], if there is one), and
    ///     adds the version's compare link.
    /// </summary>
    public static void WriteRelease (string tag, string notes, string? previousTag)
    {
        string text = File.Exists (FilePath) ? File.ReadAllText (FilePath).Replace ("\r\n", "\n") : Header;
        string version = tag.TrimStart ('v');
        string section = $"## [{version}] – {DateTime.Now:yyyy-MM-dd}\n{(notes.Length > 0 ? notes : "- (no notes)")}\n\n";

        Match block = UnreleasedBlock.Match (text);
        if (block.Success)
        {
            text = text[..block.Index] + section + text[(block.Index + block.Length)..];
        }
        else
        {
            // Above the newest release, or at the end of the header
            Match first = Regex.Match (text, @"^## ", RegexOptions.Multiline);
            int at = first.Success ? first.Index : text.Length;
            text = text[..at].TrimEnd () + "\n\n" + section + text[at..];
        }
        File.WriteAllText (FilePath, UpdateLinks (text, tag, version, previousTag));
    }

    /// <summary>The new version's link compares the previous tag with it; an old [Unreleased] link goes, like its section.</summary>
    private static string UpdateLinks (string text, string tag, string version, string? previousTag)
    {
        if (RepoUrl () is not { } url)
        {
            return text;
        }
        text = Regex.Replace (text, @"^\[Unreleased\]: .*\n?", "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        string link = previousTag is null ? $"[{version}]: {url}/releases/tag/{tag}\n" : $"[{version}]: {url}/compare/{previousTag}...{tag}\n";

        Match first = Regex.Match (text, @"^\[[^\]]+\]: ", RegexOptions.Multiline);
        return first.Success ? text.Insert (first.Index, link) : text.TrimEnd () + "\n\n" + link;
    }

    /// <summary>"git@github.com:me/repo.git" or "https://github.com/me/repo.git" → "https://github.com/me/repo".</summary>
    private static string? RepoUrl ()
    {
        string remote = GitSync.Run ("remote", "get-url", "origin").Output.Trim ();
        Match m = Regex.Match (remote, @"^(?:https?://|ssh://)?(?:[^@/]+@)?([^/:]+)[:/](.+?)(?:\.git)?/?$");
        return m.Success ? $"https://{m.Groups[1].Value}/{m.Groups[2].Value}" : null;
    }
}
