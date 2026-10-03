using System.Text;

namespace Usagit;

public readonly record struct Rgb (byte R, byte G, byte B);

[Flags]
public enum AnsiStyle { None = 0, Bold = 1, Dim = 2, Italic = 4, Underline = 8, Reverse = 16, Strike = 32 }

/// <summary>Colors and style of a run of text. A null color means "use the view's default".</summary>
public readonly record struct AnsiAttr (Rgb? Fg, Rgb? Bg, AnsiStyle Style)
{
    public static readonly AnsiAttr Default = new (null, null, AnsiStyle.None);
}

public readonly record struct AnsiSpan (string Text, AnsiAttr Attr);

/// <summary>
///     Turns text with ANSI escape codes (git --color=always, delta, git-graph, chafa) into lines of styled spans.
///     Knows nothing about Terminal.Gui, so it can be unit tested on its own.
/// </summary>
public static class AnsiParser
{
    private const int TabWidth = 8;

    public static List<List<AnsiSpan>> Parse (string input)
    {
        input = TerminalText.NormalizeEmoji (input);

        List<List<AnsiSpan>> lines = [];
        List<AnsiSpan> line = [];
        StringBuilder sb = new ();
        AnsiAttr attr = AnsiAttr.Default;
        int column = 0;

        void Flush ()
        {
            if (sb.Length == 0)
            {
                return;
            }
            line.Add (new AnsiSpan (sb.ToString (), attr));
            sb.Clear ();
        }

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];

            if (c == '\x1b' && i + 1 < input.Length)
            {
                char kind = input[i + 1];

                if (kind == '[')                                   // CSI: ESC [ params final-byte
                {
                    int j = i + 2;
                    while (j < input.Length && input[j] is < '@' or > '~')
                    {
                        j++;
                    }
                    if (j >= input.Length)
                    {
                        break;
                    }

                    ReadOnlySpan<char> param = input.AsSpan (i + 2, j - i - 2);
                    if (input[j] == 'm')
                    {
                        Flush ();
                        attr = ApplySgr (attr, param);
                    }
                    else if (input[j] == 'C')                      // cursor forward (chafa uses it)
                    {
                        Flush ();
                        int n = int.TryParse (param, out int v) ? v : 1;
                        line.Add (new AnsiSpan (new string (' ', n), AnsiAttr.Default));
                        column += n;
                    }
                    i = j;                                         // all other CSI sequences are ignored
                    continue;
                }

                if (kind == ']')                                   // OSC (hyperlinks): ends in BEL or ESC \
                {
                    int j = i + 2;
                    while (j < input.Length
                           && input[j] != '\a'
                           && !(input[j] == '\x1b' && j + 1 < input.Length && input[j + 1] == '\\'))
                    {
                        j++;
                    }
                    i = j < input.Length && input[j] == '\x1b' ? j + 1 : j;
                    continue;
                }

                i++;                                               // other two-char escapes
                continue;
            }

            switch (c)
            {
                case '\n':
                    Flush ();
                    lines.Add (line);
                    line = [];
                    column = 0;
                    break;
                case '\r':
                    break;
                case '\t':
                    int spaces = TabWidth - column % TabWidth;
                    sb.Append (' ', spaces);
                    column += spaces;
                    break;
                default:
                    sb.Append (c);
                    column++;
                    break;
            }
        }

        Flush ();
        if (line.Count > 0)
        {
            lines.Add (line);
        }
        return lines;
    }

    /// <summary>The text with all escape codes removed, e.g. for finding a commit hash in a git-graph line.</summary>
    public static string Strip (string input) =>
        string.Join ('\n', Parse (input).Select (l => string.Concat (l.Select (s => s.Text))));

    private static AnsiAttr ApplySgr (AnsiAttr a, ReadOnlySpan<char> paramText)
    {
        if (paramText.IsEmpty)
        {
            return AnsiAttr.Default;
        }

        int[] ps = paramText.ToString ().Split (';').Select (s => int.TryParse (s, out int n) ? n : 0).ToArray ();
        (Rgb? fg, Rgb? bg, AnsiStyle st) = (a.Fg, a.Bg, a.Style);

        for (int k = 0; k < ps.Length; k++)
        {
            int p = ps[k];
            switch (p)
            {
                case 0: (fg, bg, st) = (null, null, AnsiStyle.None); break;
                case 1: st |= AnsiStyle.Bold; break;
                case 2: st |= AnsiStyle.Dim; break;
                case 3: st |= AnsiStyle.Italic; break;
                case 4: st |= AnsiStyle.Underline; break;
                case 7: st |= AnsiStyle.Reverse; break;
                case 9: st |= AnsiStyle.Strike; break;
                case 22: st &= ~(AnsiStyle.Bold | AnsiStyle.Dim); break;
                case 23: st &= ~AnsiStyle.Italic; break;
                case 24: st &= ~AnsiStyle.Underline; break;
                case 27: st &= ~AnsiStyle.Reverse; break;
                case 29: st &= ~AnsiStyle.Strike; break;
                case >= 30 and <= 37: fg = Palette16[p - 30]; break;
                case >= 90 and <= 97: fg = Palette16[p - 90 + 8]; break;
                case >= 40 and <= 47: bg = Palette16[p - 40]; break;
                case >= 100 and <= 107: bg = Palette16[p - 100 + 8]; break;
                case 39: fg = null; break;
                case 49: bg = null; break;
                case 38 or 48:
                    Rgb? col = null;
                    if (k + 2 < ps.Length && ps[k + 1] == 5)
                    {
                        col = Xterm256 (ps[k + 2]);
                        k += 2;
                    }
                    else if (k + 4 < ps.Length && ps[k + 1] == 2)
                    {
                        col = new Rgb ((byte)ps[k + 2], (byte)ps[k + 3], (byte)ps[k + 4]);
                        k += 4;
                    }
                    if (p == 38)
                    {
                        fg = col;
                    }
                    else
                    {
                        bg = col;
                    }
                    break;
            }
        }
        return new AnsiAttr (fg, bg, st);
    }

    private static readonly Rgb[] Palette16 =
    [
        new (0, 0, 0), new (205, 0, 0), new (0, 205, 0), new (205, 205, 0),
        new (0, 0, 238), new (205, 0, 205), new (0, 205, 205), new (229, 229, 229),
        new (127, 127, 127), new (255, 0, 0), new (0, 255, 0), new (255, 255, 0),
        new (92, 92, 255), new (255, 0, 255), new (0, 255, 255), new (255, 255, 255)
    ];

    private static Rgb Xterm256 (int n)
    {
        n = Math.Clamp (n, 0, 255);
        if (n < 16)
        {
            return Palette16[n];
        }
        if (n < 232)
        {
            n -= 16;
            return new Rgb (Level (n / 36), Level (n / 6 % 6), Level (n % 6));
        }
        byte g = (byte)(8 + (n - 232) * 10);
        return new Rgb (g, g, g);

        static byte Level (int v) => (byte)(v == 0 ? 0 : 55 + v * 40);
    }
}
