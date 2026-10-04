namespace Usagit;

/// <summary>Load every file in the repo with its tracking state.</summary>
public sealed class FilesRequest : Request { }

public sealed class FilesResponse (FilesRequest request, bool wasSuccessful, List<RepoFile> files)
    : Response<FilesRequest> (request, wasSuccessful)
{
    public List<RepoFile> Files { get; } = files;
}

/// <summary>The file or folder under the cursor in the files view; null when there's no match.</summary>
[HasState]
public sealed class RepoFileSelected (RepoFile? file) : Matter
{
    public RepoFile? File { get; } = file;
}

/// <summary>The user confirmed a tracking change (untrack, ignore, track): git commands to run in order.</summary>
public sealed class FilesConfirmed (string description, IReadOnlyList<string[]> commands) : Matter
{
    public string Description { get; } = description;
    public IReadOnlyList<string[]> Commands { get; } = commands;
}
