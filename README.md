# usagit
🎠 Terminal tool for daily git usage, written by Lanugage.

![usagit](./docs/usagit.png)

A small TUI around the git commands you use every day: staging, committing with emoji commit types, a colored
graph of the history, tags and releases, branches, stashes, and finding out whether (and why) a file is tracked.
Built with [Terminal.Gui](https://github.com/gui-cs/Terminal.Gui) and [rzeka](https://github.com/eternalgarden/rzeka).

## Needs

- the [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [git-graph](https://github.com/mlange-42/git-graph) for the log (`cargo install git-graph`)
- [delta](https://github.com/dandavison/delta) for the diffs
- [chafa](https://hpjansson.org/chafa/) for Usagi in the corner (`sudo apt install chafa`)
- a terminal with 24-bit color (inside tmux: `set -as terminal-features ',xterm-256color:RGB'`)

## Install

```sh
./install.sh
```

Builds usagit and installs it as a global dotnet tool, so `usagit` works from any repository
(`~/.dotnet/tools` needs to be on your PATH). Run it again to update. `usagit --version` shows the installed
version; it comes from the git tags (see [docs/minver.md](docs/minver.md)).

## Use

Start `usagit` inside a git repository. The menu on the left switches between the views:

| view | for |
|---|---|
| status | stage (Space, a = all), unstage (u = all), restore (r), stash (s), commit (c) |
| commit | commit with your `c…` emoji aliases, amend, reword |
| log | the graph; Enter opens a commit, h moves HEAD, t tags |
| tags | tags, and 🌒 release: changelog, release commit and tag in one go |
| branches | switch, create, merge, pull requests (with `gh`), update, push, fetch, clean up merged branches |
| stash | stashes, and bringing back single files from them |
| files | is a file tracked, and why is it ignored; untrack, ignore, a file's history |

The bottom line shows the keys for wherever you are. `?` shows the git commands behind the current view.
Ctrl+D quits from anywhere.
