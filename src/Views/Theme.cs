using Terminal.Gui.Drawing;
using Attribute = Terminal.Gui.Drawing.Attribute;
using Color = Terminal.Gui.Drawing.Color;

namespace Usagit;

/// <summary>usagit's colors: the terminal's own background for the whole app, and diff tints mixed to sit on top of it.</summary>
public static class Theme
{
    // Color.None draws nothing behind the text, so the terminal's background (and its transparency) shows through
    public static readonly Color Background = Color.None;
    // public static readonly Color Background = new (0x26, 0x26, 0x26);   // the old solid dark grey

    // What Background roughly looks like, for color math: Color.None has no RGB to fade towards
    public static readonly Color BackgroundTone = new (0x26, 0x26, 0x26);
    public static readonly Color Foreground = new (0xd0, 0xd0, 0xd0);
    public static readonly Color SelectionBackground = new (0x44, 0x44, 0x4c);
    public static readonly Color SelectionForeground = new (0xff, 0xff, 0xff);

    // Code colors in diffs; `delta --list-syntax-themes` shows the others
    public const string SyntaxTheme = "DarkNeon";

    // delta's file names, the line under them and the hunk boxes (blue by default)
    public const string Header = "#00ff41";      // matrix green
    // public const string Header = "#39ff14";   // neon green, a bit more yellow
    // public const string Header = "#0aff99";   // mint
    // public const string Header = "#ff2a6d";   // hot pink

    // Commit hashes in the log and the preview's "commit …" line ("brightyellow" works for git too, but not for Sgr)
    public const string Hash = Header;

    // main/master/trunk in junction labels: the blue git-graph gives them in the log
    public const string MainBranchColor = "#5c5cff";

    // Branch names in the log other than main/master/trunk: the same soft yellow as the unstaged letters
    public const string BranchColor = UnstagedColor;

    // Tag names in the log, e.g. [tags/v1.2.0]
    public const string TagColor = "#ffafd7";      // soft pink

    // Status letters in the status view: staged in green, unstaged and untracked in yellow
    public const string StagedColor = "#5fd75f";
    public const string UnstagedColor = "#ffd75f";      // warm yellow
    // public const string UnstagedColor = "#ffff00";   // the bright yellow git-graph used for hashes
    // public const string UnstagedColor = "#ff5f87";   // red, like `git status`

    /// <summary>"#00ff41" → the ANSI code that sets that text color, "\e[38;2;0;255;65m".</summary>
    public static string Sgr (string hex) => Sgr (new Color (hex));

    public static string Sgr (Color c) => $"\x1b[38;2;{c.R};{c.G};{c.B}m";

    // How far the junction labels in the log fade towards the background (0 = full color, 1 = invisible)
    public const double JunctionDim = 0.45;

    /// <summary>A quieter version of a color: mixed with the app background by <paramref name="amount"/>.</summary>
    public static Color Dimmed (Color c, double amount)
    {
        int Mix (int from, int to) => (int)Math.Round (from + (to - from) * amount);
        return new Color (Mix (c.R, BackgroundTone.R), Mix (c.G, BackgroundTone.G), Mix (c.B, BackgroundTone.B));
    }

    public static Color Dimmed (string hex, double amount) => Dimmed (new Color (hex), amount);

    // delta line backgrounds: a soft tint of Background, stronger for the changed words
    // Added leans towards the neon green, removed is a dimmed version of the soft yellow (UnstagedColor),
    // so diffs match the rest of the palette
    // public const string Added = "#26442f";
    // public const string AddedEmph = "#2f6a40";
    // public const string Removed = "#433b24";
    // public const string RemovedEmph = "#6e5e2c";

    // removed in rose, towards the tag pink:
    // public const string Removed = "#452a38";
    // public const string RemovedEmph = "#6b3a54";

    // the first, quieter tints (green and brick red):
    public const string Added = "#2d3a2d";
    public const string AddedEmph = "#3d5a3d";
    public const string Removed = "#3d2b2b";
    public const string RemovedEmph = "#7f7f2e";

    // plain green and red, stronger:
    // public const string Added = "#28452D";
    // public const string AddedEmph = "#518A5B";
    // public const string Removed = "#575331";
    // public const string RemovedEmph = "#8A8451";

    /// <summary>Set on the window; every panel and list inside inherits it.</summary>
    public static Scheme App => new (new Attribute (Foreground, Background))
    {
        Focus = new Attribute (SelectionForeground, SelectionBackground)
    };

    /// <summary>The Header green on the app background, for small highlights like Usagi's heart.</summary>
    public static Scheme Accent => new (new Attribute (new Color (Header), Background, TextStyle.Bold));

    /// <summary>delta flags that swap its near-black line backgrounds for the tints above.</summary>
    public static string[] DeltaStyleArgs =>
    [
        $"--plus-style=syntax {Added}",
        $"--plus-emph-style=syntax {AddedEmph}",
        $"--minus-style=normal {Removed}",
        $"--minus-emph-style=normal {RemovedEmph}",
        $"--syntax-theme={SyntaxTheme}",
        $"--file-style={Header}",
        $"--file-decoration-style={Header} ul",
        $"--hunk-header-decoration-style={Header} box",
        $"--hunk-header-file-style={Header}",
        $"--hunk-header-line-number-style={Header}"
    ];
}
