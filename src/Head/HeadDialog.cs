using Terminal.Gui.App;

namespace Usagit;

/// <summary>The user chose how to move HEAD to a commit: the git commands to run.</summary>
public sealed class HeadConfirmed (string description, IReadOnlyList<string[]> commands) : Matter
{
    public string Description { get; } = description;
    public IReadOnlyList<string[]> Commands { get; } = commands;
}

/// <summary>
///     h on a commit in the log: the ways to "move HEAD" there, safest first. For the highlighted option it shows the
///     exact command that will run and what it does, with the real commit, branch and numbers filled in.
/// </summary>
public static class HeadDialog
{
    private const string Reset = "\x1b[0m", Faint = "\x1b[2m", Bold = "\x1b[1m";
    private const int Width = 74;

    private sealed record Option (string Label, string Description, string[] Args, string Effect);

    public static HeadConfirmed? Show (IApplication app, string commit)
    {
        string label = GitSync.Run ("log", "-1", "--format=%h %s", commit).Output.Trim ();
        string branch = GitSync.Run ("branch", "--show-current").Output.Trim ();
        string on = branch.Length > 0 ? branch : "HEAD";

        // What a reset would undo: the commits after this one on the current line, and how many of them are pushed
        bool behindHead = GitSync.Run ("merge-base", "--is-ancestor", commit, "HEAD").ExitCode == 0;
        int dropped = behindHead ? Count ($"{commit}..HEAD") : 0;
        string mergeBase = GitSync.Run ("merge-base", "HEAD", "@{u}").Output.Trim ();
        int droppedPushed = behindHead && mergeBase.Length > 0 ? Count ($"{commit}..{mergeBase}") : 0;
        bool isMerge = GitSync.Run ("rev-list", "--parents", "-n", "1", commit).Output.Trim ().Split (' ').Length > 2;

        string undo = !behindHead
            ? $"{on} jumps over to this commit (it isn't an older commit on {on}'s line)."
            : dropped == 0 ? $"{on} is already here, nothing changes."
            : $"{on} moves back to this commit. The {Commits (dropped)} after it are undone";

        List<Option> options =
        [
            new ("look at it", "detached HEAD, nothing is lost", ["switch", "--detach", commit],
                "Your files show this commit, and you're on no branch (a \"detached HEAD\"). Nothing is lost or changed. " +
                "To get back: Enter on a branch in the branch view (or git switch -)."),
            new ("new branch here", "start new work from this commit", ["switch", "-c", "<name>", commit],
                "A new branch starting at this commit, and you switch to it. The safest way to go back and continue from here."),
            new ("revert it", "undo it with a new commit", isMerge ? ["revert", "--no-edit", "-m", "1", commit] : ["revert", "--no-edit", commit],
                "A new commit that undoes exactly this commit's changes. Nothing is rewritten, so it's the safe undo for pushed commits." +
                (isMerge ? " It's a merge commit: -m 1 undoes what it brought into its first parent (the branch it was merged into)." : "")),
            new ($"move {on} here, keep staged", "git reset --soft", ["reset", "--soft", commit],
                behindHead && dropped > 0 ? $"{undo}, but all their changes stay staged, e.g. to commit them again as one." : undo),
            new ($"move {on} here, keep unstaged", "git reset --mixed", ["reset", "--mixed", commit],
                behindHead && dropped > 0 ? $"{undo}, their changes stay in your files, unstaged." : undo),
            new ($"move {on} here, throw away ⚠", "git reset --hard", ["reset", "--hard", commit],
                (behindHead && dropped > 0 ? $"{undo}, and their changes are thrown away" : undo) +
                " ⚠ Your uncommitted changes to tracked files are thrown away too. Commits can be rescued through the reflog, uncommitted changes can't.")
        ];

        int chosen = -1;
        using Dialog dialog = new () { Title = TerminalText.NormalizeEmoji ($"HEAD here · {label}") };

        AnsiListView list = new () { X = 0, Y = 0, Width = Width, Height = options.Count };
        list.SetAnsi (string.Join ('\n', options.Select ((o, i) =>
            $" {(i == 5 ? Theme.Sgr (Theme.UnstagedColor) : "")}{o.Label}{Reset}  {Faint}{o.Description}{Reset}")));
        AnsiView detail = new () { X = 0, Y = options.Count + 1, Width = Width, Height = 9, CanFocus = false };
        Label hint = new () { Text = "↑↓ choose · Enter run · Esc cancel", X = 0, Y = options.Count + 11 };
        dialog.Add (list, detail, hint);
        dialog.AddButton (new Button { Title = "Cancel" });

        void ShowDetail ()
        {
            if (list.SelectedItem is not int i)
            {
                return;
            }
            Option o = options[i];
            string command = "git " + string.Join (' ', o.Args.Select (a => a.Contains (' ') ? $"\"{a}\"" : a));
            detail.SetAnsi (
                $"{Bold}command{Reset}\n  {Theme.Sgr (Theme.Header)}{command}{Reset}\n\n{Bold}effect{Reset}\n{Wrap (o.Effect, Width - 2)}" +
                (i >= 3 && droppedPushed > 0 ? $"\n{Theme.Sgr (Theme.UnstagedColor)}  ⚠ {Pushed (droppedPushed)}: you'd need a force-push.{Reset}" : ""));
        }
        list.ValueChanged += (_, _) => ShowDetail ();
        list.Accepting += (_, e) =>
        {
            e.Handled = true;
            chosen = list.SelectedItem ?? -1;
            app.RequestStop (dialog);
        };

        list.SelectedItem = 0;                // "look at it": the safe default
        ShowDetail ();
        list.SetFocus ();
        app.Run (dialog);

        return chosen switch
        {
            0 => new HeadConfirmed ("detach", [options[0].Args]),
            1 => NewBranch (app, commit, label),
            2 => new HeadConfirmed ("revert", [options[2].Args]),
            3 or 4 => ConfirmReset (app, options[chosen], on, dropped, droppedPushed) ? new HeadConfirmed ("reset", [options[chosen].Args]) : null,
            5 => ConfirmHardReset (app, on, dropped, droppedPushed) ? new HeadConfirmed ("reset", [options[5].Args]) : null,
            _ => null
        };
    }

    private static HeadConfirmed? NewBranch (IApplication app, string commit, string label)
    {
        (string Name, int Button)? created = BranchDialogs.AskName (app, "new branch here", $"Starts at {label}", "", "Create and switch");
        return created is { } c ? new HeadConfirmed ("new branch", [["switch", "-c", c.Name, commit]]) : null;
    }

    // Terminal.Gui makes the last button the default (Enter), so the safe "No" comes last
    private static bool ConfirmReset (IApplication app, Option option, string on, int dropped, int droppedPushed)
    {
        if (dropped == 0 && droppedPushed == 0)
        {
            return true;                      // nothing is undone: the menu choice was confirmation enough
        }
        string pushed = droppedPushed > 0 ? $"\n\n⚠ {Pushed (droppedPushed)}: you'd need a force-push." : "";
        return MessageBox.Query (app, "move HEAD",
            $"Move {on} back and undo {Commits (dropped)}?\n(their changes stay, {(option.Args[1] == "--soft" ? "staged" : "unstaged")}){pushed}",
            "Move", "No") == 0;
    }

    private static bool ConfirmHardReset (IApplication app, string on, int dropped, int droppedPushed)
    {
        string[] changed = GitSync.Run ("status", "--porcelain", "--untracked-files=no").Output
            .Split ('\n', StringSplitOptions.RemoveEmptyEntries);
        string lost = changed.Length == 0
            ? "You have no uncommitted changes to lose."
            : $"These uncommitted changes are lost for good:\n{string.Join ("\n", changed.Take (8).Select (c => "  " + c.Trim ()))}" +
              (changed.Length > 8 ? $"\n  … and {changed.Length - 8} more" : "");
        string commits = dropped > 0 ? $"The {Commits (dropped)} after it are undone (rescuable through the reflog).\n\n" : "";
        string pushed = droppedPushed > 0 ? $"\n\n⚠ {Pushed (droppedPushed)}: you'd need a force-push." : "";
        return MessageBox.ErrorQuery (app, "throw away ⚠", $"Move {on} here and throw everything away?\n\n{commits}{lost}{pushed}", "Throw away", "No") == 0;
    }

    private static int Count (string range) =>
        int.TryParse (GitSync.Run ("rev-list", "--count", range).Output.Trim (), out int n) ? n : 0;

    private static string Commits (int n) => n == 1 ? "1 commit" : $"{n} commits";

    private static string Pushed (int n) => n == 1 ? "1 of them is already pushed" : $"{n} of them are already pushed";

    /// <summary>Word-wraps plain text to lines of at most <paramref name="width"/> columns, indented by two spaces.</summary>
    private static string Wrap (string text, int width)
    {
        List<string> lines = [];
        string line = "";
        foreach (string word in text.Split (' '))
        {
            if (line.Length + word.Length + 1 > width && line.Length > 0)
            {
                lines.Add ("  " + line);
                line = word;
            }
            else
            {
                line = line.Length == 0 ? word : $"{line} {word}";
            }
        }
        if (line.Length > 0)
        {
            lines.Add ("  " + line);
        }
        return string.Join ('\n', lines);
    }
}
