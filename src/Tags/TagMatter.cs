namespace Usagit;

/// <summary>Load the tags for the tag list.</summary>
public sealed class TagsRequest : Request { }

public sealed class TagsResponse (TagsRequest request, bool wasSuccessful, List<TagEntry> tags)
    : Response<TagsRequest> (request, wasSuccessful)
{
    public List<TagEntry> Tags { get; } = tags;
}

/// <summary>The row under the cursor in the tag list: a tag, or null for the "+ new tag" / "release" rows.</summary>
[HasState]
public sealed class TagRowSelected (TagEntry? tag, bool releaseRow = false) : Matter
{
    public TagEntry? Tag { get; } = tag;
    public bool ReleaseRow { get; } = releaseRow;
}

/// <summary>
///     The user confirmed a tag change (create, delete, push). One or more git commands, run in order;
///     ChangesHistory makes the graph reload, so the tag names next to the commits stay current.
/// </summary>
public sealed class TagConfirmed (string description, IReadOnlyList<string[]> commands, bool changesHistory = true) : Matter
{
    public string Description { get; } = description;
    public IReadOnlyList<string[]> Commands { get; } = commands;
    public bool ChangesHistory { get; } = changesHistory;
}

/// <summary>Show this commit in the log (Enter on a tag).</summary>
public sealed class CommitJumpRequested (string hash) : Matter
{
    public string Hash { get; } = hash;
}

/// <summary>
///     The user confirmed a release: CHANGELOG.md is already written; stage + commit it, then tag that commit.
///     The tag waits for the commit's success, so a failed commit (e.g. a hook) never leaves a tag on the wrong commit.
/// </summary>
public sealed class ReleaseConfirmed (string version, string[] commitArgs, string[] tagArgs) : Matter
{
    public string Version { get; } = version;
    public string[] CommitArgs { get; } = commitArgs;
    public string[] TagArgs { get; } = tagArgs;
}
