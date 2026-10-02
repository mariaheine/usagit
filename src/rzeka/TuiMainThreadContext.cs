/*
      |\      _,,,---,,_
ZZZzz /,`.-'`'    -.  ;-;;,_
     |,4-  ) )-,_. ,\ (  `'-'
    '---''(_/--'  `-'\_)
*/
using Terminal.Gui.App;

namespace Usagit;
public sealed class TuiMainThreadContext(IApplication app) : SynchronizationContext
{
    public override void Post (SendOrPostCallback d, object? state) => 
        app.Invoke (() => d (state));
}

/* created at 2026-10-02, Fri, 19:31 🌊 */
/* dreamy guardian ASCII kitty by Felix Lee, found at asciiart.eu 🐱‍👤 */
