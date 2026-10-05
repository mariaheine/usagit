# Todo

## Changelog generation in the rzeka style

Make the 🌒 *release from HEAD* changelog (see [docs/release.md](docs/release.md)) follow the standards I use in **rzeka**
(`rzeka/CHANGELOG.md`). It looks very possible to automate the whole thing with usagit, and it would be amazing.

### rzeka's standards

- **The header:** a `# Changelog` title followed by an intro saying the format follows
  [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).
  After that comes a short release checklist.
- **An `## [Unreleased]` section** at the top, with empty `### Added / Removed / Fixed / Changed` headings ready for the
  next edits.
- **Release sections:** `## [1.2.0] – 2026-10-02`, with the version in brackets. Each section uses the same four
  headings: **Added**, **Removed**, **Fixed** and **Changed**.
- **Compare links** at the bottom, for example
  `[1.1.3]: https://github.com/eternalgarden/rzeka/compare/v1.1.2...v1.1.3`. The `[Unreleased]` link compares the last tag
  with `HEAD`.
- **After releasing on GitHub:** paste the release's changelog section into the GitHub release, and add the
  full-changelog compare link.

### Done

- **The style is detected:** Keep a Changelog mentioned or an `## [Unreleased]` block → the rzeka style, new files too.
- **Commit types map to headings:** 🌲 Added, 🪦 Removed, 🪱 Fixed, 🪄 ✨ Changed, 🃏 Assets (`CommitTypes.Known`).
- **An existing `[Unreleased]` is merged** into the notes without duplicates, then replaced by the release. No empty
  `[Unreleased]` block is written any more: own lines are added in the dialog.
- **Compare links** are added from the `origin` remote.
- **Empty headings** are left out of release sections.

### Still open

- [ ] **The rest of the checklist.** After the tag is pushed, maybe create the GitHub release with the section as its body,
      for example with `gh release create vX.Y.Z --notes-file -`. That would also make the "paste it on GitHub" step
      automatic.
- [ ] **Rzeka's PR workflow.** Rzeka's history has GitHub PR merges (`Merge pull request #17 from eternalgarden/…`) and
      `Closes #12 – …` prefixes. Check that `ReleaseNotes` picks these up nicely, maybe linking the PR or issue
      numbers.
- [ ] **Multi-line bullets under `[Unreleased]`:** only the `- …` line is read, a wrapped second line is lost.
