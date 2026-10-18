namespace Usagit;

/// <summary>
///     Something changed outside usagit. History: commits, branches, tags. Index: staging. WorkTree: your files
///     (ignored ones don't count).
/// </summary>
public sealed class RepoChanged (bool history, bool index, bool workTree) : Matter
{
    public bool History { get; } = history;
    public bool Index { get; } = index;
    public bool WorkTree { get; } = workTree;
}

/// <summary>Find out where HEAD is, for the title line.</summary>
public sealed class CurrentBranchRequest : Request { }

/// <summary>The branch HEAD is on, or "detached at &lt;commit&gt;" when it points straight at a commit.</summary>
public sealed class CurrentBranchResponse (CurrentBranchRequest request, bool wasSuccessful, string branch)
    : Response<CurrentBranchRequest> (request, wasSuccessful)
{
    public string Branch { get; } = branch;
}
