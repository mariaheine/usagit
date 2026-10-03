namespace Usagit;

/// <summary>Show something in the preview panel. IsRefresh re-renders the current content, e.g. after a resize.</summary>
public sealed class PreviewRequest (PreviewTarget target, bool isRefresh = false) : Request
{
    public PreviewTarget Target { get; } = target;
    public bool IsRefresh { get; } = isRefresh;
}

public sealed class PreviewResponse (PreviewRequest request, bool wasSuccessful, string ansi)
    : Response<PreviewRequest> (request, wasSuccessful)
{
    public string Ansi { get; } = ansi;
}

[HasState]
public sealed class PreviewResized (int width, int height) : Matter
{
    public int Width { get; } = width;
    public int Height { get; } = height;
}
