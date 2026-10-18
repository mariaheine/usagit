using System.Text.RegularExpressions;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.Text;

namespace Usagit;

/// <summary>
///     The ? popup: for the view you're in, the git commands usagit runs, both the automatic ones that fill the view
///     and the ones behind each key. ←/→ flips through the other views. Keep this in step with the code when changing
///     a command.
/// </summary>
public static class GitHelp
{
    private sealed record Page (
        Shortcuts.Area Area,
        string Title,
        (string Command, string Note)[] Shows,
        (string Key, string Command, string? Note)[] Keys);

    private static readonly Page[] Pages =
    [
        new (Shortcuts.Area.Menu, "usagit",
            [
                ("git branch --show-current", "the ⎇ branch in the title line (empty when HEAD is detached: then the commit is shown)"),
                ("git rev-parse, git config, git remote …", "small questions usagit asks along the way"),
                ("GIT_TERMINAL_PROMPT=0", "set for every git command, so git fails with a message instead of stopping for a password"),
                ("GIT_OPTIONAL_LOCKS=0", "set too: read-only commands like git status never lock the index, so they can't block a git add"),
                ("", "(if another program holds .git/index.lock, actions retry for about a second before showing an error)"),
                ("delta, git-graph, chafa", "not git, but the tools drawing diffs, the log and Usagi")
            ],
            [
                ("↑↓", "(choose a view)", null),
                ("? F1", "(this page, ←/→ for the other views)", null),
                ("F6", "(next panel)", null),
                ("Ctrl+D", "(quit, from anywhere)", null)
            ]),

        new (Shortcuts.Area.Status, "status",
            [
                ("git status --porcelain=v1 -z -uall", "the list: every changed file, -uall also lists files inside new folders"),
                ("git diff -- <file> | delta", "preview of an unstaged file"),
                ("git diff --cached -- <file> | delta", "preview of a staged file (--cached = the index)"),
                ("git diff --no-index -- /dev/null <file> | delta", "preview of an untracked file: compared with nothing, so all of it is new")
            ],
            [
                ("Space", "git add -- <file>", "stage an unstaged or untracked file"),
                ("Space", "git restore --staged -- <file>", "unstage a staged file (the changes stay in the file)"),
                ("a", "git add -A", "stage everything: changes, new files and deletions (also Shift+Space, where the terminal sends it)"),
                ("u", "git restore --staged -- :/", "unstage everything; :/ means the whole repo"),
                ("r", "git restore -- <file>", "throw away unstaged changes"),
                ("r", "git clean -f -- <file>", "delete an untracked file"),
                ("c", "(to the commit view)", null),
                ("s", "git stash push --include-untracked [-m \"<name>\"] [-- <file>]", "this file or everything; untracked files go along")
            ]),

        new (Shortcuts.Area.Commit, "commit",
            [
                ("git config --get-regexp ^alias\\.c", "at startup: your c… aliases become the commit types"),
                ("git diff --cached | delta", "preview: everything staged, i.e. what the commit will contain"),
                ("git show --stat HEAD", "preview of the amend entries: the last commit"),
                ("git diff --cached --quiet", "before the dialog: is anything staged? (exit code 1 = yes)"),
                ("git branch -r --contains HEAD", "before amending: is the last commit already pushed?"),
                ("git symbolic-ref --quiet HEAD", "before any commit: on a branch? If not (detached), usagit warns and offers:"),
                ("", "(git switch -c <name>: a branch right here, so the commit lands on it)")
            ],
            [
                ("Enter", "git cwork \"<message>\"", "your alias, i.e. git commit -m \"📐 <message>\""),
                ("Enter", "git camend", "amend (no edit), i.e. git commit --amend --no-edit"),
                ("Enter", "git commit --amend --only -m \"<message>\"", "amend (reword): --only leaves anything staged out")
            ]),

        new (Shortcuts.Area.Log, "log",
            [
                ("git-graph --style double --format \"%h%d %s\"", "the graph (git-graph, not git); %d adds branch and tag names"),
                ("git show --stat --diff-merges=first-parent --format=fuller <commit>", "preview: the commit's header and which files changed"),
                ("git remote -v", "matches pull merges (\"Merge branch 'main' of <url>\") to origin/main in junction labels")
            ],
            [
                ("Enter", "git diff-tree -r --root --diff-merges=first-parent --name-status <commit>", "the commit's files; --root: also the first commit, first-parent: merges too"),
                ("t", "git tag <name> <commit>", "tag the selected commit"),
                ("h", "git switch --detach <commit>", "look at it: your files show that commit, no branch (detached HEAD)"),
                ("h", "git switch -c <name> <commit>", "a new branch starting there"),
                ("h", "git revert --no-edit <commit>", "a new commit undoing it (merges: -m 1); safe for pushed commits"),
                ("h", "git revert --abort", "if the revert stops with conflicts and you choose Abort revert"),
                ("h", "git reset --soft | --mixed | --hard <commit>", "move your branch there: changes kept staged / kept unstaged / ⚠ thrown away")
            ]),

        new (Shortcuts.Area.Files, "commit files",
            [
                ("git show --format= --diff-merges=first-parent <commit> -- <file> | delta", "preview: that file's change (a merge: compared with the branch it went into)"),
                ("git show --format= -M <commit> -- <old> <new> | delta", "for a renamed file: both names, so git sees the rename")
            ],
            []),

        new (Shortcuts.Area.Tags, "tags",
            [
                ("git for-each-ref --sort=-creatordate refs/tags", "the list, newest first"),
                ("git describe --tags --abbrev=0 <tag>^", "preview: the tag before this one"),
                ("git log <previous>..<tag>", "preview: every commit since the previous tag, the release notes"),
                ("git tag --list --sort=-v:refname", "the newest vX.Y.Z, for the patch / minor / major suggestions"),
                ("git log --first-parent --format=%s <last tag>..HEAD", "release notes: a merged branch counts as its one merge commit, under its type's heading"),
                ("git remote get-url origin", "release: the base of the compare links in CHANGELOG.md")
            ],
            [
                ("Enter", "git tag <name> HEAD", "a new lightweight tag"),
                ("Enter", "git tag -a <name> -m \"<message>\" HEAD", "with a message: an annotated tag"),
                ("Enter", "(🌒 release: the notes go into CHANGELOG.md, then)", null),
                ("Enter", "git add -- CHANGELOG.md", null),
                ("Enter", "git crelease \"Release <version>\"", "your alias: the 🌒 commit"),
                ("Enter", "git tag -a --cleanup=verbatim <version> -m \"<notes>\"", "after the commit succeeded; verbatim keeps the ### lines"),
                ("p", "git push origin refs/tags/<tag>", "tags don't go along with a normal push"),
                ("d", "git tag -d <tag>", "delete here"),
                ("d", "git push origin :refs/tags/<tag>", "… and on the remote (\":\" = push nothing to it)"),
                ("d", "git ls-remote --tags origin refs/tags/<tag>", "first: is the tag on the remote too?")
            ]),

        new (Shortcuts.Area.Branches, "branches",
            [
                ("git for-each-ref --sort=-committerdate refs/heads refs/remotes", "the list; its %(upstream:track) field gives ↑ not pushed / ↓ not pulled"),
                ("", "(the arrows compare with the remote as of the last fetch, f updates them)"),
                ("git branch --merged HEAD", "which branches get ✓ merged"),
                ("gh pr list --state all --json number,state,headRefName,headRefOid,url", "PR badges; a squash-merged PR whose branch is unchanged also counts as ✓ merged"),
                ("git log HEAD..<branch>", "preview: what merging the branch would bring (A..B = in B, not in A)"),
                ("git log <upstream>..HEAD", "preview of your branch: not pushed yet (and the other way round: not pulled)")
            ],
            [
                ("Enter", "git switch <branch>", null),
                ("Enter", "git switch --track origin/<branch>", "on a remote branch: a local copy that tracks it"),
                ("n", "git switch -c <name> <start>", "create and switch (\"Create only\": git branch <name> <start>)"),
                ("R", "git branch -m <old> <new>", null),
                ("d", "git branch -d <branch>", "-d refuses unmerged work, -D (\"Delete anyway\") doesn't"),
                ("d", "git push origin --delete <branch>", "on a remote branch"),
                ("m", "git merge --no-ff --no-edit -m \"<type emoji> <message>\" <branch>", "any other branch: the merge commit is its line in the release notes (📐: none); --no-ff: always a merge commit"),
                ("m", "git merge --no-edit <branch>", "merging main: git's default message; --no-edit keeps git from opening an editor"),
                ("m", "git merge --abort", "after conflicts, if you choose Abort merge"),
                ("r", "git push -u origin <branch>", "first, when GitHub doesn't have the branch or all of it"),
                ("r", "gh pr create --base main --head <branch> --title \"<type emoji> <title>\" --body-file -", "the title is the release-notes line once merged"),
                ("r", "gh pr view <url> --web", "Open in browser"),
                ("u", "git merge --ff-only <branch>", "catch up without a merge commit, when possible"),
                ("u", "git merge-base --is-ancestor HEAD <branch>", "first: can it simply catch up?"),
                ("p", "git push -u origin <branch>", "-u remembers origin/<branch> as its upstream"),
                ("f", "git fetch --all --prune", "--prune forgets remote branches that were deleted there"),
                ("c", "git branch -d <branch>", "for each ticked branch (-D for squash-merged ones: git doesn't see them as merged)")
            ]),

        new (Shortcuts.Area.Stash, "stash",
            [
                ("git stash list", "the stack: stash@{0} is the newest; the numbers shift when one is dropped"),
                ("git stash show -p --include-untracked <stash> | delta", "preview: everything in the stash"),
                ("", "(usagit uses each stash's commit hash for previews and restores, so a shifting number can't hit the wrong one)")
            ],
            [
                ("a", "git stash apply stash@{n}", "bring it back, it stays on the list"),
                ("p", "git stash pop stash@{n}", "bring it back and remove it (kept if it conflicts)"),
                ("d", "git stash drop stash@{n}", "throw it away"),
                ("b", "git stash branch <name> stash@{n}", "a new branch from where it was made, with the stash applied")
            ]),

        new (Shortcuts.Area.StashFiles, "stash files",
            [
                ("git stash show --name-status <stash>", "the tracked files in it"),
                ("git ls-tree -r --name-only <stash>^3", "untracked files: a stash keeps them in its third parent (^3)"),
                ("git diff <stash>^1 <stash> -- <file> | delta", "preview: ^1 is where the stash was made"),
                ("git show --format= <stash>^3 -- <file> | delta", "preview of an untracked file")
            ],
            [
                ("Enter r", "git restore --source=<stash> --worktree -- <file>", "back as an unstaged change; the stash keeps it too"),
                ("Enter r", "git restore --source=<stash>^3 --worktree -- <file>", "for a file that was untracked")
            ]),

        new (Shortcuts.Area.RepoFiles, "files",
            [
                ("git ls-files", "every tracked file"),
                ("git ls-files --others --exclude-standard", "untracked files that aren't ignored"),
                ("git ls-files --others --ignored --exclude-standard --directory", "ignored files; --directory shows an ignored folder as one entry"),
                ("git ls-files --cached --ignored --exclude-standard", "tracked files a .gitignore rule matches: the rule does nothing until they're untracked"),
                ("git check-ignore -v --no-index -- <path>", "preview: which rule matches (file:line:pattern)"),
                ("git log --follow -- <file>", "preview: when it was added and which commits touched it")
            ],
            [
                ("u", "git rm --cached -r -q -- <path>", "untrack: --cached keeps the file on your disk"),
                ("i", "(append the pattern to .gitignore)", null),
                ("i", "git rm --cached -r -q -- <path>", "… untrack it, if it's tracked"),
                ("i", "git add -- .gitignore", "… and stage the new rule"),
                ("a", "git add -f -- <path>", "track an ignored file anyway (-f), or git add for an untracked one"),
                ("U", "git rm --cached -q -- <every tracked but ignored file>", null),
                ("Enter", "(the file's history)", null)
            ]),

        new (Shortcuts.Area.FileHistory, "file history",
            [
                ("git log --follow --name-status -- <file>", "every commit that changed it; --follow keeps going across renames"),
                ("", "(--name-status gives the file's name at each commit, so commits from before a rename still work)"),
                ("git log -- <folder>", "for a folder: every commit touching anything in it"),
                ("git show --format= --diff-merges=first-parent <commit> -- <file> | delta", "preview: what that commit changed in the file")
            ],
            [
                ("Enter", "(show the commit in the log)", null)
            ]),

        new (Shortcuts.Area.Preview, "preview",
            [
                ("delta --paging=never --width=<w> --syntax-theme=DarkNeon …", "every diff goes through delta, with the colors from Theme.cs"),
                ("chafa --format=symbols --size=<w>x<h> …", "Usagi in the corner (not git, but it runs all the time)")
            ],
            [])
    ];

    private const string Reset = "\x1b[0m", Faint = "\x1b[2m", Bold = "\x1b[1m";

    /// <summary>The popup for <paramref name="area"/>; ←/→ flips through the other views, Esc closes.</summary>
    public static void Show (IApplication app, Shortcuts.Area area)
    {
        List<List<string>> rendered = Pages.Select (Render).ToList ();
        int page = Math.Max (0, Array.FindIndex (Pages, p => p.Area == area));

        using Dialog dialog = new () { Title = "what git runs" };
        AnsiView text = new ()
        {
            Width = rendered.Max (lines => lines.Max (Visible)) + 1,
            Height = rendered.Max (lines => lines.Count),
            CanFocus = true
        };

        void ShowPage ()
        {
            text.SetAnsi (string.Join ('\n', rendered[page]));
        }

        text.KeyDown += (_, key) =>
        {
            if (key == Key.CursorRight || key == Key.CursorLeft)
            {
                key.Handled = true;
                page = (page + (key == Key.CursorRight ? 1 : -1) + Pages.Length) % Pages.Length;
                ShowPage ();
            }
        };

        ShowPage ();
        dialog.Add (text);
        dialog.AddButton (new Button { Title = "Close" });
        text.SetFocus ();
        app.Run (dialog);
    }

    private static List<string> Render (Page page)
    {
        List<string> lines =
        [
            $"{Bold}{page.Title}{Reset}{Faint}  ·  what usagit runs here  ·  ←/→ other views{Reset}",
            ""
        ];

        if (page.Shows.Length > 0)
        {
            lines.Add ($"{Bold}to show this view{Reset}");
            foreach ((string command, string note) in page.Shows)
            {
                if (command.Length > 0)
                {
                    lines.Add ($"  {Command (command)}");
                }
                lines.Add ($"      {Faint}{note}{Reset}");
            }
        }

        if (page.Keys.Length > 0)
        {
            lines.Add ("");
            lines.Add ($"{Bold}keys{Reset}");
            int width = page.Keys.Max (k => k.Key.GetColumns ());
            string previousKey = "";
            foreach ((string key, string command, string? note) in page.Keys)
            {
                // A key with several commands is only named once
                string shown = key == previousKey ? new string (' ', width) : key + new string (' ', width - key.GetColumns ());
                previousKey = key;
                lines.Add ($"  {Theme.Sgr (Theme.Header)}{shown}{Reset}  {Command (command)}");
                if (note is not null)
                {
                    lines.Add ($"  {new string (' ', width)}      {Faint}{note}{Reset}");
                }
            }
        }
        return lines;
    }

    /// <summary>A command with its &lt;placeholders&gt; in the soft yellow; "(…)" entries aren't commands, so they're dimmed.</summary>
    private static string Command (string command) =>
        command.StartsWith ('(')
            ? $"{Faint}{command}{Reset}"
            : Regex.Replace (command, "<[^>]+>", m => $"{Theme.Sgr (Theme.UnstagedColor)}{m.Value}{Reset}");

    private static int Visible (string ansi) => AnsiParser.Strip (ansi).GetColumns ();
}
