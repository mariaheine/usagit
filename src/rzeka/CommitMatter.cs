namespace Usagit;

/// <summary>The commit highlighted in the graph.</summary>
[HasState]
public sealed class CommitSelected (string hash) : Matter
{
    public string Hash { get; } = hash;
}

/// <summary>The user asked to open a commit (Enter in the graph).</summary>
public sealed class CommitOpenRequested (string hash) : Matter
{
    public string Hash { get; } = hash;
}

/// <summary>The user asked to go back to the graph (Esc or ← in the file list).</summary>
public sealed class CommitCloseRequested : Matter { }

/// <summary>
///     The commit whose files are listed. Null means the graph is showing.
///     Single writer: only the reducer Loom in Main.cs produces it, from the two requests above.
/// </summary>
[HasState]
public sealed class CommitOpened (string? hash) : Matter
{
    public string? Hash { get; } = hash;
}

public sealed class CommitFilesRequest (string hash) : Request
{
    public string Hash { get; } = hash;
}

public sealed class CommitFilesResponse (CommitFilesRequest request, bool wasSuccessful, List<ChangedFile> files)
    : Response<CommitFilesRequest> (request, wasSuccessful)
{
    public List<ChangedFile> Files { get; } = files;
}

/// <summary>The file highlighted in an opened commit.</summary>
[HasState]
public sealed class CommitFileSelected (ChangedFile file) : Matter
{
    public ChangedFile File { get; } = file;
}

/// <summary>Reload the git-graph output, e.g. after a commit.</summary>
public sealed class GraphRequest : Request { }

public sealed class GraphResponse (GraphRequest request, bool wasSuccessful, string ansi)
    : Response<GraphRequest> (request, wasSuccessful)
{
    public string Ansi { get; } = ansi;
}
