namespace Usagit;

public enum AppView { Status, Commit, Log, Tags, Branches, Stash, Files }

/// <summary>Which view the middle panel shows. Single writer: the menu.</summary>
[HasState]
public sealed class ViewSelected (AppView view) : Matter
{
    public AppView View { get; } = view;
}

/// <summary>Run `git status` and show the result in the status list.</summary>
public sealed class StatusRequest : Request { }

public sealed class StatusResponse (StatusRequest request, bool wasSuccessful, List<StatusEntry> entries, string error)
    : Response<StatusRequest> (request, wasSuccessful)
{
    public List<StatusEntry> Entries { get; } = entries;
    public string Error { get; } = error;
}

/// <summary>The row under the cursor in the status list; null when the list has no files.</summary>
[HasState]
public sealed class StatusRowSelected (StatusRow? row) : Matter
{
    public StatusRow? Row { get; } = row;
}

public enum StatusAction
{
    /// <summary>Space: stage an unstaged or untracked file, unstage a staged one.</summary>
    Toggle,

    /// <summary>r: throw away unstaged changes, or delete an untracked file (after confirming).</summary>
    Restore
}

/// <summary>a (or Shift+Space, where the terminal tells it apart): stage everything; u: unstage everything.</summary>
public sealed class StatusAllRequested (bool stage) : Matter
{
    public bool Stage { get; } = stage;
}

/// <summary>The user pressed an action key on a file row (already confirmed, where needed).</summary>
public sealed class StatusActionRequested (StatusAction action, StatusRow row) : Matter
{
    public StatusAction Action { get; } = action;
    public StatusRow Row { get; } = row;
}

/// <summary>Run a git command that changes the repo, e.g. `git add -- path`. ChangesHistory: commits, amends (the graph reloads).</summary>
public sealed class GitActionRequest (string description, string[] args, bool changesHistory = false) : Request
{
    public string Description { get; } = description;
    public string[] Args { get; } = args;
    public bool ChangesHistory { get; } = changesHistory;
}

public sealed class GitActionResponse (GitActionRequest request, bool wasSuccessful, string error)
    : Response<GitActionRequest> (request, wasSuccessful)
{
    public string Error { get; } = error;
}
