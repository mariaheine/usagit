namespace Usagit;

/// <summary>What the preview panel should show. Views describe the what, <see cref="PreviewRenderer"/> knows the how.</summary>
public abstract record PreviewTarget
{
    /// <summary>Just a line of text, e.g. when there's no file to show.</summary>
    public sealed record Message (string Text) : PreviewTarget;

    /// <summary>
    ///     A branch: its newest commit, then for the current branch what isn't pushed / pulled yet, for any other branch
    ///     the commits merging it would bring in.
    /// </summary>
    public sealed record BranchSummary (string Name, bool IsCurrent, string? Upstream) : PreviewTarget;

    /// <summary>
    ///     A file or folder in the files view: whether git tracks it, which .gitignore rule matches it, when it was added,
    ///     and the commits that touched it.
    /// </summary>
    public sealed record RepoFileInfo (string Path, TrackState State) : PreviewTarget
    {
        public bool IsDirectory => Path.EndsWith ('/');
    }

    /// <summary>The release notes a release from HEAD would get (Added, Removed, Fixed, Changed, Assets since the last tag).</summary>
    public sealed record ReleasePreview : PreviewTarget;

    /// <summary>A tag: its commit, its message if annotated, and the commits since the previous tag.</summary>
    public sealed record TagSummary (string Name) : PreviewTarget;

    /// <summary>A whole stash: its name and branch, then everything in it (untracked files included) as a diff.</summary>
    public sealed record StashSummary (string Hash, string Title, string Branch) : PreviewTarget;

    /// <summary>One file in a stash: tracked ones against where the stash was made, untracked ones from hash^3.</summary>
    public sealed record StashFileDiff (string Hash, string Path, bool IsUntracked) : PreviewTarget;

    /// <summary>Commit header and changed-file stats.</summary>
    public sealed record CommitSummary (string Hash) : PreviewTarget;

    /// <summary>One file's diff inside a commit. OrigPath is set for renames and copies.</summary>
    public sealed record CommitFile (string Hash, string Path, string? OrigPath) : PreviewTarget;

    /// <summary>Work tree changes not yet staged.</summary>
    public sealed record Unstaged (string Path) : PreviewTarget;

    /// <summary>Everything staged, i.e. what the next commit will contain.</summary>
    public sealed record StagedAll : PreviewTarget;

    /// <summary>Changes staged in the index. OrigPath is set for staged renames.</summary>
    public sealed record Staged (string Path, string? OrigPath = null) : PreviewTarget;

    /// <summary>A new file git doesn't track yet, shown as an all-added diff.</summary>
    public sealed record Untracked (string Path) : PreviewTarget;
}
