using Avalonia.Controls;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// The window hooks (#109, #232): the window's size, state, position, activity and displays, read as values that
/// re-render the page when they change; a strip that moves the window; a check box that keeps the window's shape; and one
/// that opens a second window for as long as it is checked. Every page stays mounted, so the hooks that act on the
/// window only act while their check box says so.
/// </summary>
public static class WindowsPage
{
    public static Element Render(RenderContext ctx)
    {
        var (width, height) = ctx.UseWindowSize();
        var wide = ctx.UseBreakpoint(900);
        var state = ctx.UseWindowState();
        var (x, y) = ctx.UseWindowPosition();
        var active = ctx.UseIsActive();
        var covered = ctx.UseIsCovered();
        var displays = ctx.UseDisplays();
        var dpi = ctx.UseDpi();
        var drag = ctx.UseWindowDragMove();
        var (keepShape, setKeepShape) = ctx.UseState(false);
        var (second, setSecond) = ctx.UseState(false);
        // Nobody sees the page while it's covered, so it counts the times, to read after.
        var (timesCovered, setTimesCovered) = ctx.UseState(0);
        ctx.UseEffect(() => { if (covered) setTimesCovered(timesCovered + 1); }, covered); // this render's count
        ctx.UseWindowAspectRatio(keepShape ? 4.0 / 3.0 : null); // null: no rule

        return VStack(10,
            TextBlock("Resize, move, minimize and switch away from the window: these lines follow it."),
            TextBlock($"Size {width:0} × {height:0} ({(wide ? "900 or wider" : "narrower than 900")})"),
            TextBlock($"State {state}, at {x:0}, {y:0}, {(active ? "active" : "not active")}"),
            TextBlock((covered ? "Covered: minimized or hidden" : "Not covered") + $", covered {timesCovered} times so far"),
            TextBlock($"{displays.Count} display(s), the window's at {dpi} DPI"),
            VStack(2, displays.Select(d => (Element)TextBlock(
                $"{(d.IsPrimary ? "Primary" : "Other")}: {d.BoundsDip.Width:0} × {d.BoundsDip.Height:0} at {d.Dpi} DPI")).ToArray()),
            Border(TextBlock("Drag this strip to move the window"))
                .Padding(10)
                .Background(Theme.CardBackground)
                .OnPointerPressed((_, _) => drag()),
            CheckBox(keepShape, setKeepShape, "Keep the window 4:3 while resizing"),
            CheckBox(second, setSecond, "Open a second window"),
            second ? Component(c => SecondWindow(c, () => setSecond(false))) : null)
            .Margin(12);
    }

    // Mounted while its check box is checked: the window stays open while it is, and closes when it goes. A window the
    // user closes would open again at this component's next render (UseOpenWindow's rule), so closing it unchecks the
    // box instead: the box follows the window.
    public static Element SecondWindow(RenderContext ctx, Action closedByUser)
    {
        var window = ctx.UseOpenWindow("sample-second", "Second window", Inside, width: 320, height: 200);
        ctx.UseEffect(() =>
        {
            if (window is null) return () => { };
            void Closed(object? sender, EventArgs e) => closedByUser();
            window.Closed += Closed;
            return () =>
            {
                window.Closed -= Closed; // its own close, below, isn't the user's
                window.Close();
            };
        }, window);
        return TextBlock(window is null ? "No second window here (no desktop)" : $"\"{window.Title}\" is open");
    }

    public static Element Inside(RenderContext ctx)
    {
        var (clicks, setClicks) = ctx.UseState(0);
        return VStack(8,
            TextBlock("A second window, rendered by its own root"),
            Button($"Clicked {clicks} times", () => setClicks(clicks + 1)))
            .Margin(12);
    }
}
