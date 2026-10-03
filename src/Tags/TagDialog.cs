using Terminal.Gui.App;

namespace Usagit;

/// <summary>
///     The new-tag popup: a name (with patch / minor / major suggestions) and an optional message.
///     Without a message the tag is lightweight; with one it's annotated.
/// </summary>
public static class TagDialog
{
    private const int FieldWidth = 56;

    /// <summary>The git command that creates the tag, or null when cancelled.</summary>
    public static string[]? Show (IApplication app, string target, string targetLabel)
    {
        (string patch, string minor, string major) = TagEntry.SuggestNextVersions ();
        bool created = false;

        using Dialog dialog = new () { Title = TerminalText.NormalizeEmoji ($"new tag on {targetLabel}") };

        Label nameLabel = new () { Text = "name", X = 0, Y = 0 };
        TextField nameField = new () { Text = patch, X = 0, Y = 1, Width = FieldWidth };

        // Version suggestions: each button fills in the name
        Button patchButton = new () { Title = $"patch {patch}", X = 0, Y = 2 };
        Button minorButton = new () { Title = $"minor {minor}", X = Pos.Right (patchButton) + 1, Y = 2 };
        Button majorButton = new () { Title = $"major {major}", X = Pos.Right (minorButton) + 1, Y = 2 };
        foreach ((Button button, string version) in new[] { (patchButton, patch), (minorButton, minor), (majorButton, major) })
        {
            button.Accepting += (_, e) =>
            {
                e.Handled = true;          // don't close the dialog
                nameField.Text = version;
                nameField.SetFocus ();
            };
        }

        Label messageLabel = new () { Text = "message (optional, makes an annotated tag)", X = 0, Y = 4 };
        TextField messageField = new () { X = 0, Y = 5, Width = FieldWidth };
        Label hint = new () { Text = "Enter create · Tab next field · Esc cancel", X = 0, Y = 7 };
        dialog.Add (nameLabel, nameField, patchButton, minorButton, majorButton, messageLabel, messageField, hint);

        Button cancel = new () { Title = "Cancel" };
        Button create = new () { Title = "Create" };
        dialog.AddButton (cancel);
        dialog.AddButton (create);

        void Create ()
        {
            string name = nameField.Text.Trim ();
            string? problem = name.Length == 0 ? "The name is empty."
                : GitSync.Run ("check-ref-format", $"refs/tags/{name}").ExitCode != 0 ? $"\"{name}\" isn't a valid tag name."
                : GitSync.Run ("rev-parse", "--verify", "--quiet", $"refs/tags/{name}").ExitCode == 0 ? $"The tag {name} already exists."
                : null;
            if (problem is not null)
            {
                MessageBox.Query (app, "new tag", problem, "OK");
                nameField.SetFocus ();
                return;
            }
            created = true;
            app.RequestStop (dialog);
        }

        foreach (View view in new View[] { nameField, messageField, create })
        {
            view.Accepting += (_, e) =>
            {
                e.Handled = true;
                Create ();
            };
        }

        nameField.SetFocus ();
        app.Run (dialog);

        if (!created)
        {
            return null;
        }

        string tagName = nameField.Text.Trim ();
        string message = messageField.Text.Trim ();
        return message.Length == 0
            ? ["tag", tagName, target]
            : ["tag", "-a", tagName, "-m", message, target];
    }
}
