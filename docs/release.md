# Releasing with 🌒 *release from HEAD*

The second row of the **tag view**, `🌒 release from HEAD`, makes a **release** in one go: the three steps that belong together.

1. update `CHANGELOG.md`
2. commit it
3. tag that commit with the new version

Its emoji comes from your `crelease` alias. That alias isn't in the commit view's list: a release commit is always made here, together with its changelog section and tag.

## The preview: release notes so far

With the cursor on the row, the preview shows the release notes generated from everything since your last tag, grouped by commit type:

```
🌒 release from HEAD
since v1.0.0 · Enter edits these notes, adds them to CHANGELOG.md, commits and tags

### Fixed
- Running usagit from a subfolder
```

- **These types go in,** under the [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) headings (plus **Assets**):

  | Commit type | Alias | Heading |
  |---|---|---|
  | 🌲 | `cfeature` | **Added** |
  | 🪦 | `cremove` | **Removed** |
  | 🪱 | `cfix` | **Fixed** |
  | 🪄 ✨ | `cchange`, `cpolish` | **Changed** |
  | 🃏 | `casset` | **Assets** |

  The headings always come in this order. Adding a type is one line in `CommitTypes.Known` (`src/Commit/CommitOption.cs`):
  its fallback emoji, what it's for, and its heading. The emoji itself comes from your alias.
- **📐 work, 🧼 cleanups, 📜 docs, 📦 packages and 🌒 releases stay out.** They're internal and not interesting for someone using the release.
- **A merged branch counts once.** The history is read with `git log --first-parent`, so on `main` a merged branch is
  its single merge commit. Nothing inside the branch counts, whatever its type.
- **The merge picks the heading.** Merging a branch (`m` in the branch view) asks what it was. You pick a type, and
  its emoji starts the merge message, so the merge lands under that heading:

  ```
  ○ 🌲 feature   → Added
  ○ 🪦 remove    → Removed
  ◉ 🪱 fix       → Fixed
  ○ 🪄 change    → Changed
  ○ ✨ polish    → Changed
  ○ 🃏 asset     → Assets
  ○ 📐 internal  stays out of release notes
  ```

  - **↑↓ in the message field** change the type, so you never leave the field.
  - **The branch name picks the first choice:** `fix/…` (or `bugfix/`, `hotfix/`) → fix, `feature/…` → feature,
    `assets/…` → asset, `change/…`, `remove/…`, `polish/…` likewise. Any other name starts on 📐 internal, so nothing
    lands in the notes by accident.
  - **📐 internal** is for work on something that isn't released yet, like polishing a feature merged after the
    last tag.
  - **Every such merge makes a merge commit** (`--no-ff`), even when git could just move `main` forward. Otherwise
    the line would be lost.
- **A pull request works the same way.** `r` in the branch view opens the same dialog: the type and the title (it
  becomes the PR title), plus a description pre-filled with the branch's commits. usagit pushes the branch first if
  GitHub doesn't have all of it, then runs `gh pr create` (the [GitHub CLI](https://cli.github.com/), logged in).
  How the PR is merged on GitHub decides what lands on `main`:

  | GitHub's merge button | On `main` | Release notes |
  |---|---|---|
  | Create a merge commit | `Merge pull request #12 from …`, with the PR title in the body | the title's type and text, plus `(#12)` |
  | Squash and merge | `🪱 Gif preview plays its first frame (#12)` | the subject, as for any commit |
  | Rebase and merge | every commit of the branch | not supported: use one of the other two |

  A PR title without a type emoji counts as **Added**, named after the branch, as for old merges.
- **PRs in the branch list.** Branches show their PR: `PR #12` while it's open, `PR #12 merged` or `closed` after.
  A squash-merged branch also gets `✓ merged`, since git can't tell (the squash is a new commit), as long as the
  branch is still exactly what the PR had. `c` then deletes it with `git branch -D`.
- **Older history still works.** Plain `Merge branch 'feature/x'` and GitHub `Merge pull request #… from user/x` merges count as features, with the branch name turned into a title (`feature/tag-view` → `Tag view`). Merges of `main`/`master`/`trunk` itself (catching up) are skipped.
- **Order:** entries are listed oldest first, which reads more naturally in a changelog.
- **An `## [Unreleased]` block** already in `CHANGELOG.md` (as rzeka has) is read too: its lines come first, and a line
  that a commit repeats is listed only once. usagit doesn't write such a block itself; add your own lines in the dialog.

The code is in `src/Tags/ReleaseNotes.cs`.

## Enter: the release dialog

- **Version:** pre-filled with the next patch version. Three buttons offer **patch / minor / major**, based on the newest `vX.Y.Z` tag: from `v1.0.0` that's `v1.0.1`, `v1.1.0` or `v2.0.0`. You can also type any version.
- **Release notes:** the generated notes, editable. You can reword lines, delete ones that don't matter, or add your own. If nothing qualified, the field starts empty, so you can write the notes yourself.
- **Confirm:** Enter in the version field, Ctrl+S, or the **Release** button. **Esc** cancels and nothing is changed.

Before going on, the version is checked. It can't be empty, it must be a valid tag name (`git check-ref-format`), and the tag must not exist yet.

The code is in `src/Tags/ReleaseDialog.cs`.

## What happens on confirm

1. **The changelog**, in the [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) style (as in rzeka):
   - The notes go above the newest release, under a heading like `## [1.0.1] – 2026-10-04` (the version without its `v`).
     An `## [Unreleased]` block is replaced by them.
   - Headings without entries are left out.
   - At the bottom, a compare link is added: `[1.0.1]: https://github.com/<you>/<repo>/compare/v1.0.0...v1.0.1`, or
     `…/releases/tag/v1.0.0` for the first release. The base comes from the `origin` remote; without one, no link. An old
     `[Unreleased]: …` link is removed.
   - If the file doesn't exist, it's created with the Keep a Changelog header.
   - **Older changelogs:** a `CHANGELOG.md` that doesn't mention Keep a Changelog and has no `[Unreleased]` block keeps the
     simple style: `## v1.0.1 · 2026-10-04` below its `# …` title.
2. **The release commit.**
   ```sh
   git add -- CHANGELOG.md
   git crelease "Release v1.0.1"        # → "🌒 Release v1.0.1"
   ```
   Without a `crelease` alias, plain `git commit -m "🌒 Release v1.0.1"` is used.
3. **The tag.** It's created only if the commit succeeded, so it lands on exactly the release commit:
   ```sh
   git tag -a --cleanup=verbatim v1.0.1 -m "v1.0.1

   <the notes>"
   ```
   `--cleanup=verbatim` matters here. Without it, git would treat the `### Added` lines as comments (they start with `#`) and drop them from the tag message.
4. **The log.** usagit jumps to the log, where the new commit shows up with its tag.

## Safety rules

- **If something is already staged,** the release refuses to start. Otherwise unrelated changes would end up in the release commit. Commit or unstage them first.
- **The tag waits for the commit.** If the commit fails (for example, a hook rejects it), no tag is created.
- **The tag stays local until you push it:** press `p` on the new tag in the tag view. Pushing the branch doesn't push tags.

## How it fits with MinVer

usagit takes its own version from its tags (see [minver.md](minver.md)), so a release also **sets usagit's version**:

```sh
# right after the release, on the tagged commit
./install.sh
usagit --version        # 1.0.1
```

Builds made after more commits are called `1.0.2-alpha.0.<n>` until the next release.
