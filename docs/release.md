# Releasing with 🌒 *release from HEAD*

The second row of the **tag view**, `🌒 release from HEAD`, makes a **release** in one go: the three steps that belong together.

1. update `CHANGELOG.md`
2. commit it
3. tag that commit with the new version

Its emoji comes from your `crelease` alias.

## The preview: release notes so far

With the cursor on the row, the preview shows the release notes generated from everything since your last tag, grouped by commit type:

```
🌒 release from HEAD
since v1.0.0 · Enter edits these notes, adds them to CHANGELOG.md, commits and tags

### 🐛 Fixed
- Running usagit from a subfolder
```

- **Only three types go in:**

  | Commit type | Alias | Heading |
  |---|---|---|
  | 🌲 | `cfeature` | **New** |
  | ✨ | `cpolish` | **Improved** |
  | 🐛 | `cfix` | **Fixed** |

- **📐 work, 🧹 cleanups, 📜 docs, 📦 packages and 🌒 releases stay out.** They're internal and not interesting for someone using the release.
- **A merged feature branch counts once.** The history is read with `git log --first-parent`, so on `main` a merged branch is its single `🌲 Feature name` merge commit, not every 📐 step inside it.
- **Older history still works.** Plain `Merge branch 'feature/x'` and GitHub `Merge pull request #… from user/x` merges count as features, with the branch name turned into a title (`feature/tag-view` → `Tag view`). Merges of `main`/`master`/`trunk` itself (catching up) are skipped.
- **Order:** entries are listed oldest first, which reads more naturally in a changelog.

The code is in `src/Tags/ReleaseNotes.cs`.

## Enter: the release dialog

- **Version:** pre-filled with the next patch version. Three buttons offer **patch / minor / major**, based on the newest `vX.Y.Z` tag: from `v1.0.0` that's `v1.0.1`, `v1.1.0` or `v2.0.0`. You can also type any version.
- **Release notes:** the generated notes, editable. You can reword lines, delete ones that don't matter, or add your own. If nothing qualified, the field starts empty, so you can write the notes yourself.
- **Confirm:** Enter in the version field, Ctrl+S, or the **Release** button. **Esc** cancels and nothing is changed.

Before going on, the version is checked. It can't be empty, it must be a valid tag name (`git check-ref-format`), and the tag must not exist yet.

The code is in `src/Tags/ReleaseDialog.cs`.

## What happens on confirm

1. **The changelog.** The notes go to the top of `CHANGELOG.md`, below its `# Changelog` title, under a heading like `## v1.0.1 · 2026-10-04`. If the file doesn't exist, it's created.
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
   `--cleanup=verbatim` matters here. Without it, git would treat the `### 🌲 New` lines as comments (they start with `#`) and drop them from the tag message.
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
