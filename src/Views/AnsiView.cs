using System.Drawing;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.Text;
using Attribute = Terminal.Gui.Drawing.Attribute;
using Color = Terminal.Gui.Drawing.Color;

namespace Usagit;

/// <summary>A read-only, scrollable view that draws text containing ANSI color codes.</summary>
public class AnsiView : View
{
    protected List<List<AnsiSpan>> Lines = [];

    public AnsiView ()
    {
        CanFocus = true;

        ViewportSettings |= ViewportSettingsFlags.HasVerticalScrollBar | ViewportSettingsFlags.HasHorizontalScrollBar;
        VerticalScrollBar.VisibilityMode = ScrollBarVisibilityMode.Auto;
        HorizontalScrollBar.VisibilityMode = ScrollBarVisibilityMode.Auto;

        AddCommand (Command.ScrollDown, () => ScrollVertical (1));
        AddCommand (Command.ScrollUp, () => ScrollVertical (-1));
        AddCommand (Command.ScrollRight, () => ScrollHorizontal (1));
        AddCommand (Command.ScrollLeft, () => ScrollHorizontal (-1));
        AddCommand (Command.PageDown, () => ScrollVertical (Viewport.Height));
        AddCommand (Command.PageUp, () => ScrollVertical (-Viewport.Height));
        AddCommand (Command.Start, () => ScrollVertical (-Lines.Count));
        AddCommand (Command.End, () => ScrollVertical (Lines.Count));

        KeyBindings.Add (Key.CursorDown, Command.ScrollDown);
        KeyBindings.Add (Key.CursorUp, Command.ScrollUp);
        KeyBindings.Add (Key.CursorRight, Command.ScrollRight);
        KeyBindings.Add (Key.CursorLeft, Command.ScrollLeft);
        KeyBindings.Add (Key.PageDown, Command.PageDown);
        KeyBindings.Add (Key.PageUp, Command.PageUp);
        KeyBindings.Add (Key.Home, Command.Start);
        KeyBindings.Add (Key.End, Command.End);

        // Mouse wheel and touchpad (terminals send both as wheel events); works without focus
        MouseBindings.Add (MouseFlags.WheeledDown, Command.ScrollDown);
        MouseBindings.Add (MouseFlags.WheeledUp, Command.ScrollUp);
        MouseBindings.Add (MouseFlags.WheeledRight, Command.ScrollRight);
        MouseBindings.Add (MouseFlags.WheeledLeft, Command.ScrollLeft);
    }

    /// <summary>How many lines Shift+↑/↓ scroll, see <see cref="ScrollFrom"/>.</summary>
    public int ShiftScrollStep { get; set; } = 5;

    /// <summary>
    ///     Lets <paramref name="source"/> scroll this view while keeping focus: Shift+↑/↓ by <see cref="ShiftScrollStep"/> lines,
    ///     Shift+PgUp/PgDn by a page.
    ///     Same keys as fzf's preview window.
    /// </summary>
    public void ScrollFrom (View source)
    {
        source.KeyDown += (_, key) =>
        {
            int? delta = key == Key.CursorDown.WithShift ? ShiftScrollStep
                : key == Key.CursorUp.WithShift ? -ShiftScrollStep
                : key == Key.PageDown.WithShift ? Viewport.Height
                : key == Key.PageUp.WithShift ? -Viewport.Height
                : null;

            if (delta is int lines)
            {
                ScrollVertical (lines);
                key.Handled = true;     // so the list doesn't also move
            }
        };
    }

    /// <summary>Replaces the content. Scrolls back to the top unless <paramref name="keepScroll"/> is set.</summary>
    public void SetAnsi (string ansi, bool keepScroll = false)
    {
        Lines = AnsiParser.Parse (ansi);

        int width = Lines.Count == 0 ? 0 : Lines.Max (l => l.Sum (s => s.Text.GetColumns ()));
        SetContentSize (new Size (width, Lines.Count));
        if (!keepScroll)
        {
            Viewport = Viewport with { Location = Point.Empty };
        }
        SetNeedsDraw ();
    }

    protected override bool OnDrawingContent (DrawContext? context)
    {
        Attribute normal = GetAttributeForRole (VisualRole.Normal);

        for (int row = 0; row < Viewport.Height; row++)
        {
            int index = Viewport.Y + row;
            if (index >= Lines.Count)
            {
                break;
            }

            Attribute rowBase = RowBase (index, normal);

            // Content coordinates: the view clips to the viewport and handles horizontal scrolling
            Move (-Viewport.X, row);
            int columns = 0;
            foreach (AnsiSpan span in Lines[index])
            {
                SetAttribute (ToAttribute (span.Attr, rowBase));
                AddStr (span.Text);
                columns += span.Text.GetColumns ();
            }

            // Paint the rest of the row, so a highlighted row spans the full width
            int rest = Viewport.X + Viewport.Width - columns;
            if (rest > 0)
            {
                SetAttribute (rowBase);
                AddStr (new string (' ', rest));
            }
        }
        return true;
    }

    /// <summary>The colors a row falls back to where its text has none. Subclasses use it to highlight rows.</summary>
    protected virtual Attribute RowBase (int index, Attribute normal) => normal;

    private static Attribute ToAttribute (AnsiAttr a, Attribute normal)
    {
        Color fg = a.Fg is { } f ? new Color (f.R, f.G, f.B) : normal.Foreground;
        Color bg = a.Bg is { } b ? new Color (b.R, b.G, b.B) : normal.Background;
        if (a.Style.HasFlag (AnsiStyle.Reverse))
        {
            (fg, bg) = (bg, fg);
        }

        TextStyle style = TextStyle.None;
        if (a.Style.HasFlag (AnsiStyle.Bold)) style |= TextStyle.Bold;
        if (a.Style.HasFlag (AnsiStyle.Dim)) style |= TextStyle.Faint;
        if (a.Style.HasFlag (AnsiStyle.Italic)) style |= TextStyle.Italic;
        if (a.Style.HasFlag (AnsiStyle.Underline)) style |= TextStyle.Underline;
        if (a.Style.HasFlag (AnsiStyle.Strike)) style |= TextStyle.Strikethrough;

        return new Attribute (fg, bg, style);
    }
}
