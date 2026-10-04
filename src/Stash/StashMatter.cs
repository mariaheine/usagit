namespace Usagit;

/// <summary>Load the stash list.</summary>
public sealed class StashesRequest : Request { }

public sealed class StashesResponse (StashesRequest request, bool wasSuccessful, List<StashEntry> stashes)
    : Response<StashesRequest> (request, wasSuccessful)
{
    public List<StashEntry> Stashes { get; } = stashes;
}

/// <summary>The stash under the cursor; null when there are none.</summary>
[HasState]
public sealed class StashSelected (StashEntry? stash) : Matter
{
    public StashEntry? Stash { get; } = stash;
}

/// <summary>Enter on a stash: show its files.</summary>
public sealed class StashOpenRequested (StashEntry stash) : Matter
{
    public StashEntry Stash { get; } = stash;
}

/// <summary>Esc / ← in a stash's files: back to the stash list.</summary>
public sealed class StashCloseRequested : Matter { }

/// <summary>Whose files are shown; null = the stash list. Single writer: the reducer Loom in StashPanel.</summary>
[HasState]
public sealed class StashOpened (StashEntry? stash) : Matter
{
    public StashEntry? Stash { get; } = stash;
}

public sealed class StashFilesRequest (StashEntry stash) : Request
{
    public StashEntry Stash { get; } = stash;
}

public sealed class StashFilesResponse (StashFilesRequest request, bool wasSuccessful, List<StashFile> files)
    : Response<StashFilesRequest> (request, wasSuccessful)
{
    public List<StashFile> Files { get; } = files;
}

/// <summary>The file under the cursor in an opened stash.</summary>
[HasState]
public sealed class StashFileSelected (StashEntry stash, StashFile file) : Matter
{
    public StashEntry Stash { get; } = stash;
    public StashFile File { get; } = file;
}

/// <summary>The user confirmed a stash change (push, apply, pop, drop, branch, restore a file): git commands to run in order.</summary>
public sealed class StashConfirmed (string description, IReadOnlyList<string[]> commands, bool changesHistory = false) : Matter
{
    public string Description { get; } = description;
    public IReadOnlyList<string[]> Commands { get; } = commands;
    public bool ChangesHistory { get; } = changesHistory;
}
