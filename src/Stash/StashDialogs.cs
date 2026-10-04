using Terminal.Gui.App;

namespace Usagit;

/// <summary>The stash popup from the status view: an optional name, then "this file" or "everything".</summary>
public static class StashDialogs
{
    /// <summary>
    ///     Asks what to stash. <paramref name="row"/> is the status row under the cursor (null or a heading: only
    ///     "everything" is offered). Untracked files always go along (-u), unlike a plain git stash.
    /// </summary>
    public static StashConfirmed? Push (IApplication app, StatusRow? row)
    {
        StatusEntry? file = row?.Entry;
        int choice = -1;

        using Dialog dialog = new () { Title = "stash" };
        Label info = new ()
        {
            Text = file is null
                ? "Stash all your changes, untracked files included."
                : $"Stash {file.Path}, or all your changes?\n(untracked files go along too)",
            X = 0, Y = 0
        };
        Label nameLabel = new () { Text = "name (optional)", X = 0, Y = 3 };
        TextField nameField = new () { X = 0, Y = 4, Width = 52 };
        dialog.Add (info, nameLabel, nameField);

        dialog.AddButton (new Button { Title = "Cancel" });
        string[] choices = file is null ? ["Everything"] : ["Everything", "This file"];
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            Button button = new () { Title = choices[i] };
            button.Accepting += (_, e) =>
            {
                e.Handled = true;
                choice = index;
                app.RequestStop (dialog);
            };
            dialog.AddButton (button);
        }

        // Enter in the name field = the default (last) button
        nameField.Accepting += (_, e) =>
        {
            e.Handled = true;
            choice = choices.Length - 1;
            app.RequestStop (dialog);
        };

        nameField.SetFocus ();
        app.Run (dialog);
        if (choice < 0)
        {
            return null;
        }

        string name = nameField.Text.Trim ();
        List<string> args = ["stash", "push", "--include-untracked"];
        if (name.Length > 0)
        {
            args.AddRange (["-m", name]);
        }

        if (choices[choice] == "This file")
        {
            args.Add ("--");
            if (file!.OrigPath is { } orig)
            {
                args.Add (orig);              // a staged rename: both names, or git stashes only half of it
            }
            args.Add (file.Path);
        }
        return new StashConfirmed ("stash", [args.ToArray ()]);
    }
}
