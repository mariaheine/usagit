/*
      |\      _,,,---,,_
ZZZzz /,`.-'`'    -.  ;-;;,_
     |,4-  ) )-,_. ,\ (  `'-'
    '---''(_/--'  `-'\_)
*/
using System.Collections.Concurrent;
using Terminal.Gui.App;

namespace Usagit;

/// <summary>
///     Runs posted work on Terminal.Gui's UI thread.
///     Post only drops the work into a lock-free queue, and a repeating timer on the UI thread runs it. Post must never
///     wait on a Terminal.Gui lock: a background thread can call it while holding an Rx lock (e.g. inside Switch), and
///     the UI thread holds Terminal.Gui's timer lock while running callbacks that may need that same Rx lock. With
///     app.Invoke here, the two threads deadlocked.
/// </summary>
public sealed class TuiMainThreadContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new ();

    public TuiMainThreadContext (IApplication app)
    {
        app.AddTimeout (TimeSpan.FromMilliseconds (10), () =>
        {
            while (_queue.TryDequeue (out var work))
            {
                work.Callback (work.State);
            }
            return true;    // keep the timer running
        });
    }

    public override void Post (SendOrPostCallback d, object? state) => _queue.Enqueue ((d, state));
}

/* created at 2026-10-02, Fri, 19:31 🌊 */
/* dreamy guardian ASCII kitty by Felix Lee, found at asciiart.eu 🐱‍👤 */
