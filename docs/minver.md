# MinVer notes

[MinVer](https://github.com/adamralph/minver) gives a .NET project its version number from **git tags**, while it builds. No file holds the version: tagging a commit *is* setting the version.

Both **usagit** and **rzeka** use it.

## Where it lives

MinVer is a dependency of the **project being built**, not of anything that uses it.

- **usagit** has it in `src/usagit.csproj` and reads **usagit's own** tags. The repos you open *with* usagit are unaffected: they don't need MinVer, or even tags.
- **rzeka** has it in `Directory.Build.props`, so every project in the solution (Core, Dev, Reporting) gets the same version.

```xml
<!-- usagit.csproj (rzeka: the same, in Directory.Build.props) -->
<PropertyGroup>
  <MinVerTagPrefix>v</MinVerTagPrefix>   <!-- tags look like v0.1.1, not 0.1.1 -->
</PropertyGroup>

<ItemGroup>
  <PackageReference Include="MinVer" Version="8.0.0" PrivateAssets="all" />
</ItemGroup>
```

`PrivateAssets="all"`: MinVer is only needed while building, so it doesn't become a dependency of the NuGet package (rzeka) or the published app.

## How the version is worked out

| Built on | Version |
|---|---|
| exactly the commit tagged `v0.1.1` | `0.1.1` |
| 3 commits after `v0.1.1` | `0.1.2-alpha.0.3`: "on the way to the next version, 3 commits in" |
| a repo with no tags at all | `0.0.0-alpha.0.<commits>` |

- The `-alpha.0.3` part is added by MinVer itself, you never write it: a build that isn't exactly on a tag can't call
  itself the tagged version, and the next version doesn't exist yet, so it's "on the way to" the next patch version.
  Version sorting understands it: `0.1.2-alpha.0.3` counts as older than `0.1.2`.
- `alpha.0` is only MinVer's default label. To change it, e.g. to `-dev.0.3`:
  `<MinVerDefaultPreReleaseIdentifiers>dev.0</MinVerDefaultPreReleaseIdentifiers>`.
- The number after `alpha.0.` is the **height**: the distance from the tag. MinVer takes the shortest path through the history, so with merge commits it can be smaller than `git rev-list --count v0.1.1..HEAD`.
- A release is simply: tag the commit, build it. usagit's 🌒 *release from HEAD* (tag view) does the tagging part: changelog, release commit, then the tag on exactly that commit (see [release.md](release.md)).

## Locally and in CI: the same thing

MinVer runs on **every** build, on your machine too. CI is just the place where the build that *matters* happens:

- **rzeka**: `.github/workflows/release.yml` starts when a `v*` tag is pushed, builds and runs `dotnet pack`. MinVer turns the tag into the package version, so pushing `v1.2.0` publishes `EternalGarden.Rzeka 1.2.0` to NuGet.
- Local builds of rzeka get a version from your local tags too; you just never look at them.

### `fetch-depth: 0` (important)

By default GitHub Actions checks out **only the latest commit**: no history, **no tags**. MinVer then finds no tag and every build calls itself `0.0.0-alpha…`. So every workflow that builds needs:

```yaml
- uses: actions/checkout@v4
  with:
    fetch-depth: 0 # full history + tags, needed by MinVer
```

rzeka has this in both `ci.yml` and `release.yml`. If usagit ever gets a CI pipeline (e.g. to publish it as a `dotnet tool`), it needs it too.

## What usagit does with its version

- `usagit --version` prints it and exits, without starting the TUI.
- The title line shows it next to the current branch: `° usagit 0.1.1 · ⎇ main °`.
- It's read at runtime from the assembly's informational version. The .NET SDK appends `+<commit hash>` to it; usagit cuts that off (`AppVersion ()` in `Main.cs`).

## Quick checks

```sh
dotnet run --project src -- --version   # usagit's version as MinVer sees it right now
git describe --tags                     # the nearest tag and how far HEAD is from it
git tag                                 # all tags (MinVer only counts the ones starting with v)
```
