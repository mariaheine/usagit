using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

using IApplication app = Application.Create ();
app.Init ();

using Window window = new () { Title = "° usagit °" };
Label label = new ()
{
    Text = "Hello, Terminal.Gui v2!",
    X = Pos.Center (),
    Y = Pos.Center ()
};

FrameView left = new ()
{
    Title = "menu",
    X = 0,
    Y = 0,
    Width = Dim.Percent (20),
    Height = Dim.Fill ()
};

FrameView middle = new ()
{
    Title = "files",
    X = Pos.Right (left),
    Y = 0,
    Width = Dim.Percent (30),
    Height = Dim.Fill ()
};

FrameView right = new ()
{
    Title = "preview",
    X = Pos.Right (middle),
    Y = 0,
    Width = Dim.Fill (),      // the remaining ~50%
    Height = Dim.Fill ()
};

window.Add (left, middle, right);

app.Run (window);
