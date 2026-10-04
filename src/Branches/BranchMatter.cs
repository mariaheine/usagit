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
