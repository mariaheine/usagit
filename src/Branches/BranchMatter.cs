namespace Usagit;

/// <summary>Load the branches for the branch list.</summary>
public sealed class BranchesRequest : Request { }

public sealed class BranchesResponse (BranchesRequest request, bool wasSuccessful, List<BranchEntry> branches, string? detachedAt = null)
    : Response<BranchesRequest> (request, wasSuccessful)
{
    public List<BranchEntry> Branches { get; } = branches;

    /// <summary>When HEAD isn't on a branch (after "look at it"): the commit it's at.</summary>
    public string? DetachedAt { get; } = detachedAt;
}

/// <summary>The row under the cursor in the branch list: a branch, or null for the "+ new branch" row.</summary>
[HasState]
public sealed class BranchRowSelected (BranchEntry? branch) : Matter
{
    public BranchEntry? Branch { get; } = branch;
}

/// <summary>
///     The user confirmed a branch change (switch, create, rename, delete, merge, push, fetch). One or more git commands,
///     run in order; ChangesHistory reloads the graph, so its branch names stay current.
/// </summary>
public sealed class BranchConfirmed (string description, IReadOnlyList<string[]> commands, bool changesHistory = true) : Matter
{
    public string Description { get; } = description;
    public IReadOnlyList<string[]> Commands { get; } = commands;
    public bool ChangesHistory { get; } = changesHistory;
}

/// <summary>
///     Create a pull request for a branch (r): push it first when GitHub doesn't have it yet, or not all of it, then
///     gh pr create. The title starts with the type's emoji, like a merge message, for the release notes.
/// </summary>
public sealed class PullRequestRequest (string branch, string? baseBranch, string remote, bool push, string title, string body) : Request
{
    public string Branch { get; } = branch;
    public string? Base { get; } = baseBranch;
    public string Remote { get; } = remote;
    public bool Push { get; } = push;
    public string Title { get; } = title;
    public string Body { get; } = body;
}

/// <summary>The new pull request's URL, or what went wrong.</summary>
public sealed class PullRequestResponse (PullRequestRequest request, bool wasSuccessful, string message)
    : Response<PullRequestRequest> (request, wasSuccessful)
{
    public string Message { get; } = message;
}

/// <summary>Load the repo's pull requests from GitHub: the PR badges in the branch list, and squash-merged branches.</summary>
public sealed class PullRequestsRequest : Request { }

public sealed class PullRequestsResponse (PullRequestsRequest request, bool wasSuccessful, Dictionary<string, PullRequestInfo> byBranch)
    : Response<PullRequestsRequest> (request, wasSuccessful)
{
    public Dictionary<string, PullRequestInfo> ByBranch { get; } = byBranch;
}
