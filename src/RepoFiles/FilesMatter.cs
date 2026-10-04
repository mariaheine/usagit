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

/// <summary>Enter on a file in the files view: show its history.</summary>
public sealed class FileHistoryOpenRequested (string path) : Matter
{
    public string Path { get; } = path;
}

/// <summary>Esc / ← in the history: back to the files list.</summary>
public sealed class FileHistoryCloseRequested : Matter { }

/// <summary>Whose history the files view shows; null = the files list. Single writer: the reducer Loom in FileHistoryPanel.</summary>
[HasState]
public sealed class FileHistoryOpened (string? path) : Matter
{
    public string? Path { get; } = path;
}

public sealed class FileHistoryRequest (string path) : Request
{
    public string Path { get; } = path;
}

public sealed class FileHistoryResponse (FileHistoryRequest request, bool wasSuccessful, List<HistoryEntry> entries)
    : Response<FileHistoryRequest> (request, wasSuccessful)
{
    public List<HistoryEntry> Entries { get; } = entries;
}

/// <summary>The commit under the cursor in a file's history.</summary>
[HasState]
public sealed class HistoryEntrySelected (HistoryEntry entry) : Matter
{
    public HistoryEntry Entry { get; } = entry;
}
