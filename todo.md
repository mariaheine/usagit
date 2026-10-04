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

### What usagit could do

- [ ] **Detect the style.** If `CHANGELOG.md` mentions Keep a Changelog, or has an `## [Unreleased]` section, use the rzeka
      style. Otherwise keep today's simple `## vX · date` sections.
- [ ] **Map commit types to Keep a Changelog headings.**

      | Commit type | Heading |
      |---|---|
      | 🌲 feature | **Added** |
      | ✨ polish | **Changed** |
      | 🐛 fix | **Fixed** |
      | anything else | **Removed** has no commit type of its own, so it's filled in by hand in the dialog |

      Should this mapping be configurable?
- [ ] **Merge with `[Unreleased]`.** On release, take what I already wrote by hand under `[Unreleased]` and combine it with
      the generated entries, so nothing is duplicated and nothing is lost. Then rename the section to
      `## [X.Y.Z] – date`, and put a fresh, empty `[Unreleased]` block above it.
- [ ] **Keep the compare links up to date.**
  - Add `[X.Y.Z]: …/compare/v<previous>...vX.Y.Z`.
  - Point `[Unreleased]` at `vX.Y.Z...HEAD`.
  - Take the base URL from the `origin` remote. Rzeka's list is already missing the `[1.2.0]` link and still has
    `[Unreleased]` comparing from `v1.1.3`, which shows why this is worth automating.
- [ ] **Leave empty headings out of release sections,** or keep them, matching what rzeka does. Decide which.
- [ ] **The rest of the checklist.** After the tag is pushed, maybe create the GitHub release with the section as its body,
      for example with `gh release create vX.Y.Z --notes-file -`. That would also make the "paste it on GitHub" step
      automatic.
- [ ] **Rzeka's PR workflow.** Rzeka's history has GitHub PR merges (`Merge pull request #17 from eternalgarden/…`) and
      `Closes #12 – …` prefixes. Check that `ReleaseNotes` picks these up nicely, maybe linking the PR or issue
      numbers.
