namespace Usagit;

/// <summary>The entry under the cursor in the commit list.</summary>
[HasState]
public sealed class CommitOptionSelected (CommitOption option) : Matter
{
    public CommitOption Option { get; } = option;
}

/// <summary>The user went through the commit dialog (or confirmed the amend); these are the git arguments to run.</summary>
public sealed class CommitConfirmed (string description, string[] args) : Matter
{
    public string Description { get; } = description;
    public string[] Args { get; } = args;
}
