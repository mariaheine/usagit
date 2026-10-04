using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace Usagit;

/// <summary>
///     An <see cref="AnsiView"/> with a selectable row, like a <see cref="ListView"/> that keeps ANSI colors.
///     Same names as ListView (<see cref="SelectedItem"/>, <see cref="ValueChanged"/>, Accepting on Enter or double click).
/// </summary>
public class AnsiListView : AnsiView
{
    private int? _selected;

    public AnsiListView ()
    {
        // The arrows move the selection; the mouse wheel still just scrolls
        AddCommand (Command.Down, () => MoveSelection (1));
        AddCommand (Command.Up, () => MoveSelection (-1));
        AddCommand (Command.PageDown, () => MoveSelection (Viewport.Height));
        AddCommand (Command.PageUp, () => MoveSelection (-Viewport.Height));
        AddCommand (Command.Start, () => MoveSelection (-Lines.Count));
        AddCommand (Command.End, () => MoveSelection (Lines.Count));

        KeyBindings.ReplaceCommands (Key.CursorDown, Command.Down);
        KeyBindings.ReplaceCommands (Key.CursorUp, Command.Up);
        KeyBindings.ReplaceCommands (Key.PageDown, Command.PageDown);
        KeyBindings.ReplaceCommands (Key.PageUp, Command.PageUp);
        KeyBindings.ReplaceCommands (Key.Home, Command.Start);
        KeyBindings.ReplaceCommands (Key.End, Command.End);
        KeyBindings.ReplaceCommands (Key.Enter, Command.Accept);
    }

    /// <summary>Raised when the selected row changes.</summary>
    public event EventHandler<ValueChangedEventArgs<int?>>? ValueChanged;

    /// <summary>Rows the selection may land on, e.g. not group headings. Null means every row.</summary>
    public Func<int, bool>? IsSelectable { get; set; }

    /// <summary>Index of the selected row, or null when nothing is selected.</summary>
    public int? SelectedItem
    {
        get => _selected;
        set
        {
            int? clamped = value is int v && Lines.Count > 0 ? Math.Clamp (v, 0, Lines.Count - 1) : null;
            if (clamped == _selected)
            {
                return;
            }

            int? old = _selected;
            _selected = clamped;
            EnsureSelectedVisible ();
            SetNeedsDraw ();
            ValueChanged?.Invoke (this, new ValueChangedEventArgs<int?> (old, _selected));
        }
    }

    private bool MoveSelection (int delta)
    {
        int target = Math.Clamp ((SelectedItem ?? 0) + delta, 0, Math.Max (Lines.Count - 1, 0));
        SelectedItem = NearestSelectable (target, Math.Sign (delta)) ?? SelectedItem;
        return true;
    }

    /// <summary>
    ///     The selectable row closest to <paramref name="index"/>, looking in <paramref name="direction"/> first
    ///     (1 = down, -1 = up), then the other way. Null when no row is selectable.
    /// </summary>
    public int? NearestSelectable (int index, int direction = 1)
    {
        if (Lines.Count == 0)
        {
            return null;
        }

        index = Math.Clamp (index, 0, Lines.Count - 1);
        int step = direction < 0 ? -1 : 1;
        for (int i = index; i >= 0 && i < Lines.Count; i += step)
        {
            if (IsSelectable?.Invoke (i) ?? true)
            {
                return i;
            }
        }
        for (int i = index - step; i >= 0 && i < Lines.Count; i -= step)
        {
            if (IsSelectable?.Invoke (i) ?? true)
            {
                return i;
            }
        }
        return null;
    }

    private void EnsureSelectedVisible ()
    {
        if (_selected is not int row || Viewport.Height <= 0)     // no height yet before the first layout
        {
            return;
        }
        if (row < Viewport.Y)
        {
            Viewport = Viewport with { Y = row };
        }
        else if (row >= Viewport.Y + Viewport.Height)
        {
            Viewport = Viewport with { Y = row - Viewport.Height + 1 };
        }
    }

    protected override bool OnMouseEvent (Mouse mouse)
    {
        bool click = mouse.Flags.HasFlag (MouseFlags.LeftButtonClicked);
        bool doubleClick = mouse.Flags.HasFlag (MouseFlags.LeftButtonDoubleClicked);
        if (!click && !doubleClick)
        {
            return base.OnMouseEvent (mouse);
        }

        SetFocus ();
        if (mouse.Position is { } position)
        {
            int row = Viewport.Y + position.Y;
            if (row < Lines.Count && (IsSelectable?.Invoke (row) ?? true))
            {
                SelectedItem = row;
                if (doubleClick)
                {
                    InvokeCommand (Command.Accept);
                }
            }
        }
        return true;
    }

    /// <summary>The selected row gets the selection colors; spans with their own colors keep them.</summary>
    protected override Attribute RowBase (int index, Attribute normal) =>
        index == _selected
            ? GetAttributeForRole (HasFocus ? VisualRole.Focus : VisualRole.Active)
            : normal;
}
