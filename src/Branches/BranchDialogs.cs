using System.Text;
using Terminal.Gui.App;

namespace Usagit;

/// <summary>The branch view's popups: a name prompt (new branch, rename) and the merged-branches cleanup list.</summary>
public static class BranchDialogs
{
    private const int FieldWidth = 52;

    /// <summary>
    ///     Asks for a branch name. Returns the name and which button was pressed (0, 1, … in the order given), or null
    ///     when cancelled. The last button is the default (Enter).
    /// </summary>
    public static (string Name, int Button)? AskName (IApplication app, string title, string info, string initial, params string[] buttons)
    {
        (string Name, int Button)? result = null;

        using Dialog dialog = new () { Title = TerminalText.NormalizeEmoji (title) };
        Label infoLabel = new () { Text = TerminalText.NormalizeEmoji (info), X = 0, Y = 0, Width = FieldWidth };
        Label nameLabel = new () { Text = "name", X = 0, Y = 2 };
        TextField nameField = new () { Text = initial, X = 0, Y = 3, Width = FieldWidth };
        Label hint = new () { Text = "Enter confirm · Esc cancel", X = 0, Y = 5 };
        dialog.Add (infoLabel, nameLabel, nameField, hint);

        Button cancel = new () { Title = "Cancel" };
        dialog.AddButton (cancel);

        void Confirm (int button)
        {
            string name = nameField.Text.Trim ();
            string? problem = name.Length == 0 ? "The name is empty."
                : name == initial && initial.Length > 0 ? "That's the current name."
                : GitSync.Run ("check-ref-format", "--branch", name).ExitCode != 0 ? $"\"{name}\" isn't a valid branch name."
                : GitSync.Run ("rev-parse", "--verify", "--quiet", $"refs/heads/{name}").ExitCode == 0 ? $"The branch {name} already exists."
                : null;
            if (problem is not null)
            {
                MessageBox.Query (app, title, problem, "OK");
                nameField.SetFocus ();
                return;
            }
            result = (name, button);
            app.RequestStop (dialog);
        }

        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button button = new () { Title = buttons[i] };
            button.Accepting += (_, e) =>
            {
                e.Handled = true;
                Confirm (index);
            };
            dialog.AddButton (button);
        }

        // Enter in the name field = the default (last) button
        nameField.Accepting += (_, e) =>
        {
            e.Handled = true;
            Confirm (buttons.Length - 1);
        };

        nameField.SetFocus ();
        app.Run (dialog);
        return result;
    }

    /// <summary>Asks for a line of text (e.g. a merge message), pre-filled. Null when cancelled.</summary>
    public static string? AskMessage (IApplication app, string title, string info, string initial, string button)
    {
        string? result = null;
        using Dialog dialog = new () { Title = TerminalText.NormalizeEmoji (title) };
        Label infoLabel = new () { Text = info, X = 0, Y = 0 };
        TextField field = new () { Text = initial, X = 0, Y = 3, Width = FieldWidth + 12 };
        Label hint = new () { Text = "Enter confirm · Esc cancel", X = 0, Y = 5 };
        dialog.Add (infoLabel, field, hint);
        dialog.AddButton (new Button { Title = "Cancel" });
        Button ok = new () { Title = button };
        dialog.AddButton (ok);

        void Confirm ()
        {
            if (field.Text.Trim ().Length == 0)
            {
                return;
            }
            result = field.Text.Trim ();
            app.RequestStop (dialog);
        }
        ok.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        field.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        field.SetFocus ();
        app.Run (dialog);
        return result;
    }

    /// <summary>The merged branches with checkboxes (all ticked). Returns the ones to delete, or null when cancelled.</summary>
    public static List<string>? ChooseMerged (IApplication app, string current, IReadOnlyList<BranchEntry> merged)
    {
        bool confirmed = false;

        using Dialog dialog = new () { Title = "clean up merged branches" };
        Label info = new () { Text = $"Everything in these is already in {current}:", X = 0, Y = 0 };
        dialog.Add (info);

        List<CheckBox> boxes = [];
        for (int i = 0; i < merged.Count; i++)
        {
            CheckBox box = new ()
            {
                Text = $"{merged[i].Name}   ({merged[i].Date})",
                Value = CheckState.Checked,
                X = 1,
                Y = 2 + i,
                HotKeySpecifier = new Rune (0xFFFF)     // an _ in a branch name is just an _, not a hotkey marker
            };
            boxes.Add (box);
            dialog.Add (box);
        }

        Label hint = new () { Text = "Space toggle · Enter delete the ticked ones · Esc cancel", X = 0, Y = 3 + merged.Count };
        dialog.Add (hint);

        Button cancel = new () { Title = "Cancel" };
        Button delete = new () { Title = "Delete" };
        dialog.AddButton (cancel);
        dialog.AddButton (delete);
        delete.Accepting += (_, e) =>
        {
            e.Handled = true;
            confirmed = true;
            app.RequestStop (dialog);
        };

        boxes.FirstOrDefault ()?.SetFocus ();
        app.Run (dialog);

        return confirmed
            ? merged.Where ((_, i) => boxes[i].Value == CheckState.Checked).Select (b => b.Name).ToList ()
            : null;
    }
}
