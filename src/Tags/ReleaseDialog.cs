using System.Text.RegularExpressions;
using Terminal.Gui.App;
using Terminal.Gui.Input;

namespace Usagit;

/// <summary>
///     Release from HEAD: a version (patch / minor / major suggestions) and the generated release notes to edit.
///     On confirm: the notes go into CHANGELOG.md under the new version, then a release commit (your crelease alias) and an
///     annotated tag with the same notes.
/// </summary>
public static class ReleaseDialog
{
    private const int Width = 72;

    public static ReleaseConfirmed? Show (IApplication app)
    {
        if (GitSync.HasStagedChanges ())
        {
            MessageBox.Query (app, "release", "Something is staged already, and it would end up in the release commit.\nCommit or unstage it first.", "OK");
            return null;
        }

        (string? previous, string body, int entries) = ReleaseNotes.Build ();
        string emoji = CommitTypes.EmojiOf ("crelease", "🌒");
        (string patch, string minor, string major) = TagEntry.SuggestNextVersions ();
        bool confirmed = false;

        using Dialog dialog = new () { Title = $"{emoji} release" };
        Label versionLabel = new () { Text = "version", X = 0, Y = 0 };
        TextField versionField = new () { Text = patch, X = 0, Y = 1, Width = 24 };
        Button patchButton = new () { Title = $"patch {patch}", X = 0, Y = 2 };
        Button minorButton = new () { Title = $"minor {minor}", X = Pos.Right (patchButton) + 1, Y = 2 };
        Button majorButton = new () { Title = $"major {major}", X = Pos.Right (minorButton) + 1, Y = 2 };
        foreach ((Button button, string version) in new[] { (patchButton, patch), (minorButton, minor), (majorButton, major) })
        {
            button.Accepting += (_, e) =>
            {
                e.Handled = true;
                versionField.Text = version;
                versionField.SetFocus ();
            };
        }

        string since = previous is null ? "since the first commit" : $"since {previous}";
        Label notesLabel = new ()
        {
            Text = entries == 0
                ? $"release notes ({since}: nothing for them yet, write your own)"
                : $"release notes ({since}, generated from your commits: edit freely)",
            X = 0, Y = 4
        };
#pragma warning disable CS0618 // TextView is obsolete in 2.5, but it's still the multi-line editor that ships with Terminal.Gui
        // Room for all five headings, but the dialog (version, buttons, hint) must still fit a short terminal
        int notesHeight = Math.Clamp (app.Screen.Height - 20, 6, 20);
        TextView notes = new () { Text = body, X = 0, Y = 5, Width = Width, Height = notesHeight, WordWrap = false };
#pragma warning restore CS0618
        Label hint = new ()
        {
            Text = $"goes into CHANGELOG.md, then a {emoji} commit and the tag · Ctrl+S release · Esc cancel",
            X = 0, Y = Pos.Bottom (notes) + 1
        };
        dialog.Add (versionLabel, versionField, patchButton, minorButton, majorButton, notesLabel, notes, hint);

        Button cancel = new () { Title = "Cancel" };
        Button release = new () { Title = "Release" };
        dialog.AddButton (cancel);
        dialog.AddButton (release);

        void Confirm ()
        {
            string version = versionField.Text.Trim ();
            string? problem = version.Length == 0 ? "The version is empty."
                : GitSync.Run ("check-ref-format", $"refs/tags/{version}").ExitCode != 0 ? $"\"{version}\" isn't a valid tag name."
                : GitSync.Run ("rev-parse", "--verify", "--quiet", $"refs/tags/{version}").ExitCode == 0 ? $"The tag {version} already exists."
                : null;
            if (problem is not null)
            {
                MessageBox.Query (app, "release", problem, "OK");
                versionField.SetFocus ();
                return;
            }
            confirmed = true;
            app.RequestStop (dialog);
        }

        versionField.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        release.Accepting += (_, e) => { e.Handled = true; Confirm (); };
        void CtrlS (object? _, Key key)
        {
            if (key == Key.S.WithCtrl)
            {
                key.Handled = true;
                Confirm ();
            }
        }
        notes.KeyDown += CtrlS;
        dialog.KeyDown += CtrlS;

        versionField.SetFocus ();
        app.Run (dialog);
        if (!confirmed)
        {
            return null;
        }

        string v = versionField.Text.Trim ();
        string text = (notes.Text ?? "").Replace ("\r\n", "\n").Trim ();
        if (Changelog.IsKeepAChangelog ())
        {
            Changelog.WriteRelease (v, text, previous);
        }
        else
        {
            WriteChangelog (v, text);       // today's simple style
        }

        // Your crelease alias if it's there (it adds its emoji), plain git otherwise
        bool hasAlias = GitSync.Run ("config", "--get", "alias.crelease").ExitCode == 0;
        string[] commit = hasAlias ? ["crelease", $"Release {v}"] : ["commit", "-m", $"{emoji} Release {v}"];
        // --cleanup=verbatim: git would drop the "### 🌲 New" lines as comments (they start with #)
        string[] tag = ["tag", "-a", "--cleanup=verbatim", v, "-m", text.Length > 0 ? $"{v}\n\n{text}" : v];
        return new ReleaseConfirmed (v, commit, tag);
    }

    /// <summary>
    ///     Puts "## v0.2.0 · 2026-10-04" and the notes at the top of CHANGELOG.md (below its "# …" title, if it has one),
    ///     creating the file if needed. Written right away; the release commit then contains it.
    /// </summary>
    private static void WriteChangelog (string version, string notes)
    {
        string root = GitSync.Run ("rev-parse", "--show-toplevel").Output.Trim ();
        string path = Path.Combine (root, "CHANGELOG.md");
        string section = $"## {version} · {DateTime.Now:yyyy-MM-dd}\n\n{(notes.Length > 0 ? notes : "- (no notes)")}\n\n";

        if (!File.Exists (path))
        {
            File.WriteAllText (path, $"# Changelog\n\n{section}");
            return;
        }

        string existing = File.ReadAllText (path).Replace ("\r\n", "\n");
        Match title = Regex.Match (existing, @"\A# .*\n+");
        File.WriteAllText (path, title.Success
            ? existing[..title.Length] + section + existing[title.Length..]
            : section + existing);
    }
}
