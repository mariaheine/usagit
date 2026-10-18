using System.Text;
using Terminal.Gui.App;
using Terminal.Gui.Input;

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

    /// <summary>
    ///     The merge of a feature branch: what kind of change it was, and the message. The type's emoji starts the message,
    ///     and the release notes go by it: 🪱 lands under Fixed, 📐 (internal: work on something not released yet) stays
    ///     out. Returns the whole message, or null when cancelled.
    /// </summary>
    public static string? AskMerge (IApplication app, string title, string info, string branch) =>
        AskTyped (app, title, info, branch, "Merge", null)?.Message;

    /// <summary>
    ///     A pull request: the type and title like a merge (its title becomes the merge's line in the release notes),
    ///     plus its description. Null when cancelled.
    /// </summary>
    public static (string Title, string Body)? AskPullRequest (IApplication app, string title, string info, string branch, string body) =>
        AskTyped (app, title, info, branch, "Create", body) is { } r ? (r.Message, r.Body ?? "") : null;

    /// <summary>The type list and a message field (↑↓ in it pick the type), and a multi-line body when one is given.</summary>
    private static (string Message, string? Body)? AskTyped (IApplication app, string title, string info, string branch, string button, string? body)
    {
        List<(string Emoji, string Name, string? Notes)> types = MergeTypes ();
        (string Message, string? Body)? result = null;

        using Dialog dialog = new () { Title = TerminalText.NormalizeEmoji (title) };
        Label infoLabel = new () { Text = info, X = 0, Y = 0 };
        Label typeLabel = new () { Text = "what was it", X = 0, Y = 3 };
        int nameWidth = types.Max (t => t.Name.Length);
        OptionSelector typeSelector = new ()
        {
            X = 0, Y = 4,
            Labels = types.Select (t => TerminalText.NormalizeEmoji (
                    $"{t.Emoji} {t.Name.PadRight (nameWidth)}  {(t.Notes is null ? "stays out of release notes" : $"→ {t.Notes}")}"))
                .ToList (),
            Value = DefaultType (branch, types)
        };
        Label messageLabel = new () { Text = body is null ? "message" : "title", X = 0, Y = Pos.Bottom (typeSelector) + 1 };
        Label emojiLabel = new () { X = 0, Y = Pos.Bottom (messageLabel), Width = 3 };
        TextField field = new () { Text = ReleaseNotes.Humanize (branch), X = 3, Y = Pos.Top (emojiLabel), Width = FieldWidth + 9 };
        dialog.Add (infoLabel, typeLabel, typeSelector, messageLabel, emojiLabel, field);

#pragma warning disable CS0618 // TextView is obsolete in 2.5, but it's still the multi-line editor that ships with Terminal.Gui
        TextView? bodyView = null;
        if (body is not null)
        {
            Label bodyLabel = new () { Text = "description", X = 0, Y = Pos.Bottom (field) + 1 };
            bodyView = new TextView { Text = body, X = 0, Y = Pos.Bottom (bodyLabel), Width = FieldWidth + 12, Height = 8, WordWrap = true };
            dialog.Add (bodyLabel, bodyView);
        }
#pragma warning restore CS0618
        string confirmKeys = body is null ? "Enter" : "Enter (in the title) or Ctrl+S";
        Label hint = new ()
        {
            Text = $"↑↓ pick the type · {confirmKeys} {button.ToLowerInvariant ()} · Esc cancel",
            X = 0, Y = Pos.Bottom ((View?) bodyView ?? field) + 1
        };
        dialog.Add (hint);
        dialog.AddButton (new Button { Title = "Cancel" });
        Button ok = new () { Title = button };
        dialog.AddButton (ok);

        string Emoji () => types[typeSelector.Value ?? 0].Emoji;
        void ShowEmoji () => emojiLabel.Text = TerminalText.NormalizeEmoji (Emoji ());
        ShowEmoji ();
        typeSelector.ValueChanged += (_, _) => ShowEmoji ();

        // ↑↓ in the message field pick the type, so the whole dialog works without leaving the field
        field.KeyDown += (_, key) =>
        {
            if (key == Key.CursorUp || key == Key.CursorDown)
            {
                key.Handled = true;
                int step = key == Key.CursorUp ? -1 : 1;
                typeSelector.Value = ((typeSelector.Value ?? 0) + step + types.Count) % types.Count;
            }
        };

        void Confirm ()
        {
            if (field.Text.Trim ().Length == 0)
            {
                field.SetFocus ();
                return;
            }
            result = ($"{Emoji ()} {field.Text.Trim ()}", bodyView?.Text?.Replace ("\r\n", "\n").Trim ());
            app.RequestStop (dialog);
        }
        ok.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        field.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        dialog.KeyDown += (_, key) =>
        {
            if (key == Key.S.WithCtrl)
            {
                key.Handled = true;
                Confirm ();
            }
        };
        field.SetFocus ();
        app.Run (dialog);
        return result;
    }

    /// <summary>Every commit type that has a release-notes heading, then 📐 internal (your cwork) that stays out.</summary>
    private static List<(string Emoji, string Name, string? Notes)> MergeTypes ()
    {
        List<CommitOption> aliases = CommitOption.Load ();
        string EmojiOf (string alias, string fallback) => aliases.FirstOrDefault (o => o.Alias == alias)?.Icon ?? fallback;

        List<(string, string, string?)> types = CommitTypes.Known
            .Where (k => k.Value.Notes is not null)
            .Select (k => (EmojiOf (k.Key, k.Value.Emoji), k.Key[1..], k.Value.Notes))
            .ToList ();
        types.Add ((EmojiOf ("cwork", "📐"), "internal", null));
        return types;
    }

    /// <summary>
    ///     The type the branch name says: fix/… → fix, assets/… → asset, feature/… → feature, and so on. Anything else is
    ///     internal, so nothing lands in the release notes by accident.
    /// </summary>
    private static int DefaultType (string branch, List<(string Emoji, string Name, string? Notes)> types)
    {
        string prefix = branch.Contains ('/') ? branch[..branch.IndexOf ('/')].ToLowerInvariant () : "";
        prefix = prefix switch
        {
            "bugfix" or "hotfix" or "fixes" or "bug" => "fix",
            "feat" or "features" => "feature",
            _ => prefix.TrimEnd ('s')                      // assets → asset, changes → change
        };
        int match = types.FindIndex (t => t.Name == prefix && t.Notes is not null);
        return match >= 0 ? match : types.Count - 1;      // the last one is internal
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
