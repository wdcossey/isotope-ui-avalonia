using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Input;
using Xunit;
using static Isotope.UI.Factories;
using AvBorder = Avalonia.Controls.Border;
using AvButton = Avalonia.Controls.Button;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The gesture modifiers (#180): a pan from a pointer's own moves (mouse and touch), a pinch and a rotation from Avalonia's
/// recognizer on two touch contacts, key preview in the tunnelling phase, and a mouse hold, through the headless platform's
/// real input.
/// </summary>
public sealed class GestureTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // The target: a 200×200 transparent border at (10, 10), so (60, 60) is on it.
    private static readonly Point On = new(60, 60);

    private static T Target<T>(T el) where T : Element =>
        el.Width(200).Height(200).Margin(10).HorizontalAlignment(HorizontalAlignment.Left)
            .VerticalAlignment(VerticalAlignment.Top).Background(Brushes.Transparent);

    private Window Show(TestHost host)
    {
        var window = new Window { Width = 400, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static InputEventHandlers? Events(Control control) =>
        control.GetValue(Reconciler.ReactorAttached.StateProperty)?.InputEvents;

    private static string Pan(PanGesture g) =>
        $"{g.Phase} {g.Translation.X},{g.Translation.Y} d{g.Delta.X},{g.Delta.Y} at {g.Position.X},{g.Position.Y} from {g.StartPosition.X},{g.StartPosition.Y}";

    // ── Pan ───────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_mouse_pan_begins_past_the_tap_distance_then_changes_and_ends()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPan(onChanged: g => log.Add(Pan(g)), onEnded: g => log.Add(Pan(g)), onBegan: g => log.Add(Pan(g)),
                onCancelled: g => log.Add(Pan(g))));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(62, 60), RawInputModifiers.LeftMouseButton); // inside the tap distance: still a tap
        Assert.Empty(log);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(300, 70), RawInputModifiers.LeftMouseButton); // outside the element: the pan has the pointer
        window.MouseUp(new Point(300, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([
            "Began 20,0 d0,0 at 70,50 from 50,50",
            "Changed 20,0 d18,0 at 70,50 from 50,50",
            "Changed 240,10 d220,10 at 290,60 from 50,50",
            "Ended 240,10 d0,0 at 290,60 from 50,50",
        ], log);
    }

    [AvaloniaFact]
    public void A_pan_keeps_to_its_axis_and_waits_for_its_minimum_distance()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPan(onChanged: g => log.Add(Pan(g)), onBegan: g => log.Add(Pan(g)), minimumDistance: 30, axis: PanAxis.Vertical));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(120, 80), RawInputModifiers.LeftMouseButton); // 60 across, 20 down: the vertical part is under 30
        Assert.Empty(log);
        window.MouseMove(new Point(120, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(120, 100), MouseButton.Left);

        Assert.Equal(["Began 0,40 d0,0 at 110,90 from 50,50", "Changed 0,40 d0,20 at 110,90 from 50,50"], log);
    }

    [AvaloniaFact]
    public void A_click_is_no_pan_and_a_touch_pans()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPan(onChanged: g => log.Add(g.Phase.ToString()), onEnded: g => log.Add(g.Phase.ToString()),
                onBegan: g => log.Add(g.Phase.ToString())));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Assert.Empty(log);

        var touch = window.TouchBegin(On);
        window.TouchMove(touch, new Point(60, 100));
        window.TouchEnd(touch, new Point(60, 100));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Began", "Changed", "Ended"], log);
    }

    [AvaloniaFact]
    public void A_pan_whose_capture_is_taken_is_cancelled()
    {
        var log = new List<string>();
        IPointer? pointer = null;
        // Pressed on a control inside, which the press captures: the pan takes the capture when it begins, so another
        // control taking it from the pan cancels it.
        var host = new TestHost(() => HStack(
            Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)))
                .OnPointerPressed((_, e) => pointer = e.Pointer)
                .OnPan(onChanged: g => log.Add(g.Phase.ToString()), onBegan: g => log.Add(g.Phase.ToString()),
                    onCancelled: g => log.Add(g.Phase.ToString()), onEnded: g => log.Add(g.Phase.ToString())),
            Border(TextBlock("other")).Background(Brushes.Gray)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        pointer!.Capture(host.All<AvBorder>().Last()); // the "other" border
        window.MouseUp(new Point(80, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Began", "Changed", "Cancelled"], log);
    }

    [AvaloniaFact]
    public void A_pan_goes_on_when_a_render_replaces_the_control_it_was_pressed_on()
    {
        // The press captured the control inside; the pan's render replaces it (another kind of element), which takes that
        // capture with it. The pan holds the pointer itself, so its moves outside the element still come.
        var log = new List<string>();
        var moved = false;
        var host = new TestHost(() => Target(Border(moved
                ? Border(TextBlock("moving")).Background(Brushes.White)
                : Rectangle().Fill(Brushes.Gray)))
            .OnPan(onChanged: g => { log.Add($"{g.Phase} {g.Translation.X}"); moved = true; },
                onEnded: g => log.Add($"{g.Phase} {g.Translation.X}")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        host.Render();
        window.MouseMove(new Point(350, 60), RawInputModifiers.LeftMouseButton); // outside the element
        window.MouseUp(new Point(350, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Changed 20", "Changed 290", "Ended 290"], log);
    }

    [AvaloniaFact]
    public void The_latest_render_s_pan_handlers_are_called_and_a_dropped_pan_stops()
    {
        var log = new List<string>();
        var n = 0;
        var on = true;
        var host = new TestHost(() =>
        {
            var current = n;
            var el = Target(Border(TextBlock("x")));
            return on ? el.OnPan(onChanged: g => log.Add($"{current} {g.Phase}")) : el;
        });
        var window = Show(host);
        var border = (AvBorder)host.Root.Child!;
        var subscribed = Events(border)!.SubscribeCount;

        n = 1;
        host.Render();
        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        on = false;
        host.Render();
        window.MouseMove(new Point(100, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(100, 60), MouseButton.Left);

        Assert.Equal(["1 Changed"], log);
        Assert.Equal(4, subscribed);
        Assert.Null(Events(border));
    }

    [AvaloniaFact]
    public void A_press_whose_capture_went_elsewhere_doesn_t_pan_on_hover_or_block_the_next_pan()
    {
        // The press's capture is taken before the pan begins, so its release goes to the other control (#180 review).
        var log = new List<string>();
        IPointer? pointer = null;
        var host = new TestHost(() => HStack(
            Target(Border(TextBlock("x")))
                .OnPointerPressed((_, e) => pointer = e.Pointer)
                .OnPan(onChanged: g => log.Add($"{g.Phase} {g.Translation.X}"), onBegan: g => log.Add(g.Phase.ToString())),
            Border(TextBlock("other")).Background(Brushes.Gray)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        pointer!.Capture(host.All<AvBorder>().Last());
        window.MouseUp(On, MouseButton.Left);
        window.MouseMove(new Point(100, 60)); // hovering, no button
        Assert.Empty(log);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(80, 60), MouseButton.Left);
        Assert.Equal(["Began", "Changed 20"], log);
    }

    [AvaloniaFact]
    public void Another_mouse_button_going_up_doesn_t_end_a_pan()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPan(onChanged: g => log.Add($"{g.Phase} {g.Translation.X}"), onEnded: g => log.Add($"{g.Phase} {g.Translation.X}")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        window.MouseDown(new Point(80, 60), MouseButton.Right, RawInputModifiers.LeftMouseButton); // the left still held
        window.MouseUp(new Point(80, 60), MouseButton.Right, RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(100, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(100, 60), MouseButton.Left);

        // The right button's press and release are moves of the held mouse to Avalonia (Changed with no translation).
        Assert.Equal(["Changed 40", "Ended 40"], log.TakeLast(2));
        Assert.Equal(["Ended 40"], log.Where(l => l.StartsWith("Ended", StringComparison.Ordinal)));
    }

    [AvaloniaFact]
    public void A_move_inside_the_tap_rectangle_is_a_tap_not_a_pan()
    {
        // Diagonally 3.5 px each way: about 4.9 px, but inside Avalonia's tap rectangle, as its taps are measured.
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPan(onChanged: g => log.Add("pan"))
            .OnTapped((_, _) => log.Add("tap")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(63.5, 63.5), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(63.5, 63.5), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["tap"], log);
    }

    [AvaloniaFact]
    public void A_touch_whose_capture_went_from_a_control_inside_doesn_t_block_the_next_pan()
    {
        // The touch lands on a control inside, which the press captures; another control takes that capture, and
        // PointerCaptureLost (direct) never reaches the element, nor the release. A new touch still pans (#180 review).
        var log = new List<string>();
        IPointer? first = null;
        var host = new TestHost(() => HStack(
            Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)))
                .OnPointerPressed((_, e) => first ??= e.Pointer)
                .OnPan(onChanged: g => log.Add(Pan(g))),
            Border(TextBlock("other")).Background(Brushes.Gray)));
        var window = Show(host);

        var touch = window.TouchBegin(On);
        first!.Capture(host.All<AvBorder>().Last());
        window.TouchEnd(touch, On);
        Assert.Empty(log);

        // Elsewhere: the pan is the new touch's, from where it went down.
        var next = window.TouchBegin(new Point(100, 100));
        window.TouchMove(next, new Point(100, 140));
        window.TouchEnd(next, new Point(100, 140));
        Assert.Equal(["Changed 0,40 d0,40 at 90,130 from 90,90"], log);
    }

    [AvaloniaFact]
    public void A_pan_inside_a_pan_keeps_its_moves()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("card")).Background(Brushes.Gray).Width(80).Height(80)
                .HorizontalAlignment(HorizontalAlignment.Left).VerticalAlignment(VerticalAlignment.Top)
                .OnPan(onChanged: g => log.Add($"card {g.Phase}"), onCancelled: g => log.Add($"card {g.Phase}"),
                    onEnded: g => log.Add($"card {g.Phase}"))))
            .OnPan(onChanged: g => log.Add($"canvas {g.Phase}")));
        var window = Show(host);

        window.MouseDown(new Point(30, 30), MouseButton.Left);
        window.MouseMove(new Point(50, 30), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(70, 30), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(70, 30), MouseButton.Left);

        Assert.Equal(["card Changed", "card Changed", "card Ended"], log);
    }

    [AvaloniaFact]
    public void A_horizontal_pan_doesn_t_begin_on_a_vertical_move()
    {
        // A vertical scroll with a pixel of drift across: no pan, so a list around would scroll (#180 review).
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("row"))).OnPan(onChanged: g => log.Add(g.Phase.ToString()), axis: PanAxis.Horizontal));
        var window = Show(host);

        var touch = window.TouchBegin(On);
        window.TouchMove(touch, new Point(61, 90));
        window.TouchEnd(touch, new Point(61, 90));

        Assert.Empty(log);
    }

    [AvaloniaFact]
    public void A_pan_whose_ended_handler_throws_still_gives_the_pointer_back()
    {
        IPointer? pointer = null;
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPointerPressed((_, e) => pointer = e.Pointer)
            .OnPan(onChanged: _ => { }, onEnded: _ => throw new InvalidOperationException("boom")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        Assert.Throws<InvalidOperationException>(() => window.MouseUp(new Point(80, 60), MouseButton.Left));

        Assert.Null(pointer!.Captured);
    }

    [AvaloniaFact]
    public void A_shape_with_a_pan_and_no_fill_is_hit_inside()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Ellipse().Stroke("Black")).OnPan(onChanged: g => log.Add(g.Phase.ToString())));
        var window = Show(host);

        window.MouseDown(new Point(110, 110), MouseButton.Left); // the ellipse's middle
        window.MouseMove(new Point(130, 110), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(130, 110), MouseButton.Left);

        Assert.Equal(["Changed"], log);
        Assert.Same(Brushes.Transparent, host.All<global::Avalonia.Controls.Shapes.Ellipse>().Single().Fill);
    }

    // ── Pinch and rotate ──────────────────────────────────────────────────

    [AvaloniaFact]
    public void Two_touches_pinch_and_rotate()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPinch(onChanged: g => log.Add($"pinch {g.Phase} {g.Scale:F2} x{g.ScaleDelta:F2} at {g.Center}"),
                onBegan: g => log.Add($"pinch {g.Phase}"), onEnded: g => log.Add($"pinch {g.Phase} {g.Scale:F2}"))
            .OnRotate(onChanged: g => log.Add($"rotate {g.Phase} {g.Angle:F0} d{g.AngleDelta:F0}"),
                onBegan: g => log.Add($"rotate {g.Phase}"), onEnded: g => log.Add($"rotate {g.Phase} {g.Angle:F0}")));
        var window = Show(host);

        var first = window.TouchBegin(new Point(60, 60));
        var second = window.TouchBegin(new Point(100, 60)); // 40 apart, along X
        window.TouchMove(second, new Point(140, 60)); // 80 apart: twice the scale
        window.TouchMove(second, new Point(60, 140)); // 80 apart, a quarter turn clockwise
        window.TouchEnd(second, new Point(60, 140));
        window.TouchEnd(first, new Point(60, 60));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([
            "pinch Began", "rotate Began",
            "pinch Changed 2.00 x2.00 at 70, 50",
            "rotate Changed 0 d0",
            "pinch Changed 2.00 x1.00 at 70, 50",
            "rotate Changed 90 d90",
            "pinch Ended 2.00", "rotate Ended 90",
        ], log);
    }

    [AvaloniaFact]
    public void One_touch_neither_pinches_nor_ends_a_pinch_and_a_dropped_pinch_takes_its_recognizer()
    {
        var log = new List<string>();
        var on = true;
        var host = new TestHost(() =>
        {
            var el = Target(Border(TextBlock("x")));
            return on ? el.OnPinch(onChanged: g => log.Add(g.Phase.ToString()), onEnded: g => log.Add(g.Phase.ToString())) : el;
        });
        var window = Show(host);
        var border = (AvBorder)host.Root.Child!;
        Assert.Single(border.GestureRecognizers);

        var touch = window.TouchBegin(On);
        window.TouchMove(touch, new Point(90, 90));
        window.TouchEnd(touch, new Point(90, 90));
        Assert.Empty(log);

        on = false;
        host.Render();
        Assert.Empty(border.GestureRecognizers);
    }

    [AvaloniaFact]
    public void The_guide_s_card_follows_a_pan_and_stays_where_it_ends()
    {
        var host = new TestHost(() => Component(InputEventExamples.DraggableCard));
        var window = Show(host);
        var card = host.All<AvBorder>().Single(b => b.Width == 120);

        var at = card.TranslatePoint(new Point(10, 10), window)!.Value;

        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Vector(40, 30), RawInputModifiers.LeftMouseButton);
        host.Flush();
        Assert.Equal(new Thickness(40, 30, 0, 0), card.Margin);
        // The card moved under the pointer; the pan's translation is still from where it went down.
        window.MouseMove(at + new Vector(60, 30), RawInputModifiers.LeftMouseButton);
        host.Flush();
        Assert.Equal(new Thickness(60, 30, 0, 0), card.Margin);
        window.MouseUp(at + new Vector(60, 30), MouseButton.Left);
        host.Flush();
        Assert.Equal(new Thickness(60, 30, 0, 0), card.Margin);
    }

    // ── Key preview ───────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Key_preview_comes_before_the_focused_control_and_can_keep_the_key_from_it()
    {
        var log = new List<string>();
        var swallow = false;
        var host = new TestHost(() => VStack(Button("b").OnKeyDown((_, e) => log.Add($"button {e.Key}")))
            .OnPreviewKeyDown((_, e) => { log.Add($"preview {e.Key} {e.Route}"); e.Handled = swallow; })
            .OnPreviewKeyUp((_, e) => log.Add($"preview up {e.Key}")));
        var window = Show(host);
        host.All<AvButton>().Single().Focus();

        window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        window.KeyRelease(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        Assert.Equal(["preview A Tunnel", "button A", "preview up A"], log);

        log.Clear();
        swallow = true;
        host.Render();
        window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
        Assert.Equal(["preview B Tunnel"], log);
    }

    // ── A mouse hold ──────────────────────────────────────────────────────

    // Waits past the platform's hold time in the dispatcher's loop, which runs its timers (RunJobs doesn't).
    private static void WaitForHold(Control control)
    {
        var hold = global::Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(control)?.HoldWaitDuration
            ?? throw new InvalidOperationException("no platform settings: no hold timer");
        using var wait = new CancellationTokenSource(hold + TimeSpan.FromMilliseconds(300));
        Dispatcher.UIThread.MainLoop(wait.Token);
    }

    [AvaloniaFact]
    public void IsHoldWithMouseEnabled_lets_a_mouse_hold_on_any_control_inside()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("x")).Background(Brushes.Gray).Width(40).Height(40)
                .HorizontalAlignment(HorizontalAlignment.Left).VerticalAlignment(VerticalAlignment.Top)))
            .IsHoldWithMouseEnabled()
            .OnHolding((_, e) => log.Add($"{e.HoldingState} {e.PointerType}")));
        var window = Show(host);
        var inner = host.All<AvBorder>()[1];

        window.MouseDown(new Point(30, 30), MouseButton.Left); // on the inner border
        WaitForHold(inner);
        window.MouseUp(new Point(30, 30), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Started Mouse", "Completed Mouse"], log);
        Assert.False(inner.IsSet(InputElement.IsHoldWithMouseEnabledProperty)); // given back after the press
    }

    [AvaloniaFact]
    public void IsHoldWithMouseEnabled_false_keeps_an_element_inside_out_of_an_outer_mouse_hold()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("x")).Background(Brushes.Gray).Width(40).Height(40)
                .HorizontalAlignment(HorizontalAlignment.Left).VerticalAlignment(VerticalAlignment.Top)
                .IsHoldWithMouseEnabled(false)))
            .IsHoldWithMouseEnabled()
            .OnHolding((_, e) => log.Add($"{e.HoldingState} {e.PointerType}")));
        var window = Show(host);
        var inner = host.All<AvBorder>()[1];

        window.MouseDown(new Point(30, 30), MouseButton.Left); // on the inner border
        WaitForHold(inner);
        window.MouseUp(new Point(30, 30), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(log);
    }
}
