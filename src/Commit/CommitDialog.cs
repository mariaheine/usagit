using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     The commit message popup: a one-line subject and an optional multi-line body.
///     Enter in the subject commits, Tab moves to the body, Ctrl+S commits from anywhere, Esc cancels.
/// </summary>
public static class CommitDialog
{
    private const int FieldWidth = 64;
    private const int SubjectLimit = 50;     // the usual limit for a subject line

    /// <summary>The message as git wants it (subject, blank line, body), or null when cancelled.</summary>
    public static string? Show (IApplication app, string title, string prefix, string subject = "", string body = "", string? note = null)
    {
        bool committed = false;

        using Dialog dialog = new () { Title = TerminalText.NormalizeEmoji (title) };

        Label subjectLabel = new () { Text = "subject", X = 0, Y = 0 };
        TextField subjectField = new () { Text = subject, X = 0, Y = 1, Width = FieldWidth };
        Label summary = new () { X = 0, Y = 2, Width = FieldWidth };

        Label bodyLabel = new () { Text = "body (optional)", X = 0, Y = 4 };
#pragma warning disable CS0618 // TextView is obsolete in 2.5, but it's still the multi-line editor that ships with Terminal.Gui
        TextView bodyView = new () { Text = body, X = 0, Y = 5, Width = FieldWidth, Height = 8, WordWrap = false };
#pragma warning restore CS0618

        Label hint = new () { Text = "Enter commit · Tab body · Ctrl+S commit · Esc cancel", X = 0, Y = 14 };
        dialog.Add (subjectLabel, subjectField, summary, bodyLabel, bodyView, hint);

        if (note is not null)
        {
            Label noteLabel = new () { Text = note, X = 0, Y = 15, Width = FieldWidth };
            noteLabel.SetScheme (Theme.Accent);
            dialog.Add (noteLabel);
        }

        Button cancel = new () { Title = "Cancel" };
        Button commit = new () { Title = "Commit" };
        dialog.AddButton (cancel);
        dialog.AddButton (commit);

        // Live preview of the final subject line, with a length counter
        void UpdateSummary ()
        {
            string text = subjectField.Text ?? "";
            string warning = text.Length > SubjectLimit ? "  ⚠ long subject" : "";
            summary.Text = TerminalText.NormalizeEmoji ($"→ {prefix}{text}   {text.Length}/{SubjectLimit}{warning}");
        }
        subjectField.TextChanged += (_, _) => UpdateSummary ();
        UpdateSummary ();

        void Commit ()
        {
            if (string.IsNullOrWhiteSpace (subjectField.Text))
            {
                MessageBox.Query (app, "commit", "The subject is empty.", "OK");
                subjectField.SetFocus ();
                return;
            }
            committed = true;
            app.RequestStop (dialog);
        }

        subjectField.Accepting += (_, e) =>
        {
            e.Handled = true;
            Commit ();
        };
        commit.Accepting += (_, e) =>
        {
            e.Handled = true;
            Commit ();
        };
        void CtrlS (object? _, Key key)
        {
            if (key == Key.S.WithCtrl)
            {
                key.Handled = true;
                Commit ();
            }
        }
        bodyView.KeyDown += CtrlS;
        dialog.KeyDown += CtrlS;

        subjectField.SetFocus ();
        app.Run (dialog);

        if (!committed)
        {
            return null;
        }

        string finalSubject = subjectField.Text!.Trim ();
        string finalBody = (bodyView.Text ?? "").Replace ("\r\n", "\n").Trim ('\n').TrimEnd ();
        return finalBody.Length == 0 ? finalSubject : $"{finalSubject}\n\n{finalBody}";
    }
}
