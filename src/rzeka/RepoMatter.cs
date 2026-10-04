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
