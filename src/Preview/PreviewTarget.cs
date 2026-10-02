namespace Usagit;

/// <summary>What the preview panel should show. Views describe the what, <see cref="PreviewRenderer"/> knows the how.</summary>
public abstract record PreviewTarget
{
    /// <summary>Commit header and changed-file stats.</summary>
    public sealed record CommitSummary (string Hash) : PreviewTarget;

    /// <summary>One file's diff inside a commit. OrigPath is set for renames and copies.</summary>
    public sealed record CommitFile (string Hash, string Path, string? OrigPath) : PreviewTarget;

    /// <summary>Work tree changes not yet staged.</summary>
    public sealed record Unstaged (string Path) : PreviewTarget;

    /// <summary>Changes staged in the index.</summary>
    public sealed record Staged (string Path) : PreviewTarget;

    /// <summary>A new file git doesn't track yet, shown as an all-added diff.</summary>
    public sealed record Untracked (string Path) : PreviewTarget;
}
