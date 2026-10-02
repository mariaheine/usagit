namespace Usagit;

[HasState]
public sealed class CommitSelected (string hash) : Matter
{
    public string Hash { get; } = hash;
}

public sealed class CommitInfoRequest (string hash) : Request
{
    public string Hash { get; } = hash;
}

public sealed class CommitInfoResponse (CommitInfoRequest request, bool wasSuccessful, string text)
    : Response<CommitInfoRequest> (request, wasSuccessful)
{
    public string Text { get; } = text;
}
