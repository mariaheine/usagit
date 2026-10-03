using System.ComponentModel;
using Terminal.Gui.App;

namespace Usagit;

/// <summary>
///     Draws an image file with chafa, re-rendering it to fit whenever the view is resized.
///     Animated images (gifs) are rendered once into frames, then played in a loop.
/// </summary>
public sealed class ChafaView : AnsiView
{
    private readonly string _imagePath;
    private CancellationTokenSource? _render;
    private List<string> _frames = [];
    private int _frame;
    private object? _timer;

    public ChafaView (string imagePath)
    {
        _imagePath = imagePath;
        CanFocus = false;
        FrameChanged += (_, _) => Render ();
    }

    /// <summary>Extra chafa options to experiment with, e.g. ["--symbols=braille", "--dither=ordered"].</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>How long each animation frame stays on screen.</summary>
    public TimeSpan FrameDelay { get; init; } = TimeSpan.FromMilliseconds (100);

    private void Render ()
    {
        _render?.Cancel ();
        CancellationTokenSource cts = _render = new ();

        int width = Viewport.Width;
        int height = Viewport.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        _ = Task.Run (async () =>
        {
            List<string> frames;
            try
            {
                await Task.Delay (100, cts.Token);     // let a resize settle before rendering

                // --duration=0 plays an animation exactly once, --speed max renders it without waiting between frames
                ProcessResult r = await ProcessRunner.RunAsync (
                    "chafa",
                    [
                        // --view-size tells chafa the box size, so options like --align work inside it
                        "--format=symbols", "--colors=full", $"--size={width}x{height}", $"--view-size={width}x{height}",
                        "--animate=on", "--duration=0", "--speed", "max",
                        .. Options,
                        _imagePath
                    ],
                    ct: cts.Token);
                frames = r.Ok ? SplitFrames (r.Text).Select (f => CenterVertically (f, height)).ToList () : [r.StdErr];
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Win32Exception)
            {
                frames = ["(install chafa)"];
            }

            App?.Invoke (() =>
            {
                if (!cts.IsCancellationRequested)
                {
                    ShowFrames (frames);
                }
            });
        });
    }

    /// <summary>chafa saves the cursor once (ESC[s), then starts every frame by restoring it (ESC[u).</summary>
    private static List<string> SplitFrames (string output)
    {
        int start = output.IndexOf ("\x1b[s", StringComparison.Ordinal);
        string body = start >= 0 ? output[(start + 3)..] : output;
        return body.Split ("\x1b[u").ToList ();
    }

    /// <summary>chafa only aligns horizontally, so a picture shorter than the box gets empty lines on top.</summary>
    private static string CenterVertically (string frame, int height)
    {
        int lines = frame.Count (c => c == '\n');      // every chafa row ends with a newline
        int padding = Math.Max (0, (height - lines) / 2);
        return new string ('\n', padding) + frame;
    }

    private void ShowFrames (List<string> frames)
    {
        _frames = frames;
        _frame = 0;
        SetAnsi (_frames[0]);

        if (_frames.Count > 1 && _timer is null && App is { } app)
        {
            _timer = app.AddTimeout (FrameDelay, NextFrame);
        }
    }

    private bool NextFrame ()
    {
        if (_frames.Count <= 1)
        {
            _timer = null;
            return false;      // stops the timer
        }

        _frame = (_frame + 1) % _frames.Count;
        SetAnsi (_frames[_frame], keepScroll: true);
        return true;           // keeps it running
    }

    protected override void Dispose (bool disposing)
    {
        if (disposing)
        {
            _render?.Cancel ();
            if (_timer is not null)
            {
                App?.RemoveTimeout (_timer);
                _timer = null;
            }
        }
        base.Dispose (disposing);
    }
}
