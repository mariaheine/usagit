using System.Reactive.Linq;
using Terminal.Gui.App;

namespace Usagit;

/// <summary>
///     The spells behind the preview panel. Any view can show something here by emitting a <see cref="PreviewRequest"/>;
///     the panel picks the size, runs git/delta, cancels stale work and re-renders on resize.
/// </summary>
public static class PreviewPanel
{
    public static IDisposable Bind (IRzeka rzeka, AnsiView preview)
    {
        CollectibleDisposable Q = new ();

        // What the panel should show: the latest request that isn't just a re-render. A resize re-render can be built
        // from an older response (e.g. the commit summary still on screen while a file's diff is already on its way),
        // so it renders this instead of its own, possibly outdated, target.
        PreviewTarget? current = null;

        // PreviewRequest → git (+ delta) → PreviewResponse
        Q += rzeka.Shuttle<PreviewRequest, PreviewResponse> (
            preview,
            reqs => reqs
                .Select (req =>
                {
                    if (!req.IsRefresh)
                    {
                        current = req.Target;
                    }
                    PreviewTarget target = req.IsRefresh && current is not null ? current : req.Target;

                    // Read the size here, on the UI thread. One column is left free for the scrollbar.
                    int width = Math.Max (preview.Viewport.Width - 1, 20);
                    int height = preview.Viewport.Height;

                    return Observable.FromAsync (async ct =>
                    {
                        try
                        {
                            string ansi = await PreviewRenderer.RenderAsync (target, width, height, ct);
                            return new PreviewResponse (req, true, ansi);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            return new PreviewResponse (req, false, $"preview failed: {ex.Message}");
                        }
                    });
                })
                .Switch ()      // a newer request cancels the stale one → kills its processes
        );

        // PreviewResponse → panel
        Q += rzeka.Weave<PreviewResponse> (
            preview,
            responses => responses.Subscribe (r => preview.SetAnsi (r.Ansi, keepScroll: r.Request.IsRefresh))
        );

        // Panel size changes → PreviewResized
        Q += rzeka.Strand (
            preview,
            Observable.FromEventPattern<EventArgs<System.Drawing.Rectangle>> (
                    h => preview.FrameChanged += h,
                    h => preview.FrameChanged -= h)
                .Select (e => e.EventArgs.Value.Size)
                .DistinctUntilChanged ()
                .Throttle (TimeSpan.FromMilliseconds (150))
                .Select (size => new PreviewResized (size.Width, size.Height))
        );

        // PreviewResized → render whatever is shown again, at the new width
        Q += rzeka.Loom<PreviewResized, PreviewResponse, PreviewRequest> (
            preview,
            (resized, responses) => resized
                .WithLatestFromMatter (responses)
                .Select (t => new PreviewRequest (t.Item2.Request.Target, isRefresh: true))
        );

        return Q;
    }
}
