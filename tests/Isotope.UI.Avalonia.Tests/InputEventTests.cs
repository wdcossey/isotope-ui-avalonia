using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvBorder = Avalonia.Controls.Border;
using AvButton = Avalonia.Controls.Button;
using AvStackPanel = Avalonia.Controls.StackPanel;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The input-event modifiers (#172): each one is called with Avalonia's args through the headless platform's real pointer and
/// keyboard input; one subscription per control calls the latest render's handler; a dropped handler and an unmounted
/// control are unsubscribed; a fast second right-click is reported; a mouse doesn't hold.
/// </summary>
public sealed class InputEventTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // The target: a 100×100 transparent border at (10, 10), so (60, 60) is on it and (300, 250) is off it.
    private static readonly Point On = new(60, 60), Off = new(300, 250);

    private static T Target<T>(T el) where T : Element =>
        el.Width(100).Height(100).Margin(10).HorizontalAlignment(HorizontalAlignment.Left)
            .VerticalAlignment(VerticalAlignment.Top).Background(Brushes.Transparent);

    private Window Show(TestHost host)
    {
        var window = new Window { Width = 400, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // Past the platform's double-click time, so the next click counts on its own.
    private static void WaitPastDoubleClick(Control control) =>
        Thread.Sleep((global::Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(control)?.GetDoubleTapTime(PointerType.Mouse)
            ?? throw new InvalidOperationException("no platform settings")) + TimeSpan.FromMilliseconds(100));

    private static InputEventHandlers? Events(Control control) =>
        control.GetValue(Reconciler.ReactorAttached.StateProperty)?.InputEvents;

    // ── Each modifier ─────────────────────────────────────────────────────

    [AvaloniaFact]
    public void The_pointer_modifiers_are_called_with_the_control_and_Avalonia_args()
    {
        var log = new List<string>();
        object? sender = null;
        void Log(object s, string what) { sender = s; log.Add(what); }
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPointerEntered((s, e) => Log(s, $"entered {e.GetType().Name}"))
            .OnPointerMoved((s, e) => Log(s, $"moved {e.GetPosition((Visual)s)}"))
            .OnPointerPressed((s, e) => Log(s, $"pressed {e.GetCurrentPoint(null).Properties.PointerUpdateKind} {e.ClickCount}"))
            .OnPointerReleased((s, e) => Log(s, $"released {e.InitialPressMouseButton}"))
            .OnPointerWheelChanged((s, e) => Log(s, $"wheel {e.Delta.Y}"))
            .OnPointerExited((s, e) => Log(s, $"exited {e.GetType().Name}")));
        var window = Show(host);
        var border = (AvBorder)host.Root.Child!;

        window.MouseMove(Off);
        window.MouseMove(On);
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        window.MouseWheel(On, new Vector(0, -1));
        window.MouseMove(Off);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["entered PointerEventArgs", "moved 50, 50", "pressed LeftButtonPressed 1", "released Left", "wheel -1",
            "exited PointerEventArgs"], log);
        Assert.Same(border, sender);
    }

    [AvaloniaFact]
    public void A_double_click_is_a_tap_and_a_double_tap()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnTapped((_, e) => log.Add($"tapped {e.KeyModifiers}"))
            .OnDoubleTapped((_, e) => log.Add($"double {e.GetPosition(null)}")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(On, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        // The second click of a double-click is a double tap, not a tap, as in WinUI and Avalonia.
        Assert.Equal(["tapped Shift", "double 60, 60"], log);
    }

    [AvaloniaFact]
    public void A_fast_second_click_inside_an_element_that_saw_the_first_is_a_double_tap()
    {
        // The first click opens the cell, which replaces the control under the pointer inside the element; the second,
        // inside the double-click time, lands on the new one. Avalonia's own DoubleTapped measures it against the first
        // press, on the control that is gone, and raises nothing; the element saw both presses, so it is a double tap (#181).
        var log = new List<string>();
        int rawTapped = 0, rawDouble = 0;
        var opened = false;
        var host = new TestHost(() => Target(Border(opened
                ? Border(TextBlock("open")).Background(Brushes.White)
                : Rectangle().Fill(Brushes.Gray)))
            .OnTapped((_, _) => { log.Add("tap"); opened = true; })
            .OnDoubleTapped((_, _) => log.Add("double"))
            .OnMount(c =>
            {
                c.AddHandler(InputElement.TappedEvent, (_, _) => rawTapped++);
                c.AddHandler(InputElement.DoubleTappedEvent, (_, _) => rawDouble++);
            }));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        host.Render(); // the state change's render, as the app host runs it
        Dispatcher.UIThread.RunJobs();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["tap", "double"], log);
        Assert.Equal((1, 0), (rawTapped, rawDouble)); // Avalonia's raw events lost the second click: this test covers that case
    }

    [AvaloniaFact]
    public void A_fast_second_click_on_a_control_the_first_replaced_is_a_tap_on_the_new_control()
    {
        // The minesweeper case (#181): the first click opens the cell, which replaces the cell's own control (another kind of
        // element, with its own OnTapped); the second, inside the double-click time, lands on the new control, whose element
        // didn't see the first press, so it is a tap. Avalonia's own Tapped measures it against the gone control: nothing.
        var log = new List<string>();
        var rawTapped = 0;
        var opened = false;
        Element Cell() => (opened ? (Element)Target(Border(TextBlock("open")).Background(Brushes.White)) : Target(Rectangle().Fill(Brushes.Gray)))
            .OnTapped((_, _) => { log.Add(opened ? "tap open" : "tap closed"); opened = true; })
            .OnDoubleTapped((_, _) => log.Add("double"))
            .OnMount(c => c.AddHandler(InputElement.TappedEvent, (_, _) => rawTapped++));
        var host = new TestHost(Cell);
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        host.Render();
        Dispatcher.UIThread.RunJobs();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["tap closed", "tap open"], log);
        Assert.Equal(1, rawTapped); // Avalonia's raw Tapped lost the second click: this test covers that case
    }

    [AvaloniaFact]
    public void A_touch_tap_and_double_tap_are_Avalonia_s()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnTapped((_, e) => log.Add($"tap {e.Pointer.Type}"))
            .OnDoubleTapped((_, e) => log.Add($"double {e.Pointer.Type}")));
        var window = Show(host);

        window.TouchEnd(window.TouchBegin(On), On);
        window.TouchEnd(window.TouchBegin(On), On);
        Dispatcher.UIThread.RunJobs();

        // Avalonia's own order for touch: no tap for the second touch of a double tap.
        Assert.Equal(["tap Touch", "double Touch"], log);
    }

    [AvaloniaFact]
    public void A_handled_tap_stops_the_elements_around_it_and_a_drag_is_no_tap()
    {
        var log = new List<string>();
        var handle = true;
        var host = new TestHost(() => Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)
                .OnTapped((_, e) => { log.Add("inner"); e.Handled = handle; })))
            .OnTapped((_, _) => log.Add("outer")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Assert.Equal(["inner"], log);

        log.Clear();
        handle = false;
        host.Render();
        WaitPastDoubleClick(host.Root.Child!);
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Assert.Equal(["inner", "outer"], log);

        log.Clear();
        WaitPastDoubleClick(host.Root.Child!);
        window.MouseDown(new Point(30, 30), MouseButton.Left);
        window.MouseMove(new Point(90, 90));
        window.MouseUp(new Point(90, 90), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(log);
    }

    [AvaloniaFact]
    public void A_handled_tap_or_double_tap_is_handled_for_Avalonia_s_event_too()
    {
        // A control around the element that handles Avalonia's own Tapped and DoubleTapped (a tree view item expanding on a
        // double tap) doesn't see one the element's handler handled (#181).
        var raw = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)
                .OnTapped((_, e) => e.Handled = true)
                .OnDoubleTapped((_, e) => e.Handled = true)))
            .OnMount(c =>
            {
                c.AddHandler(InputElement.TappedEvent, (_, _) => raw.Add("tapped"));
                c.AddHandler(InputElement.DoubleTappedEvent, (_, _) => raw.Add("double"));
            }));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(raw);
    }

    [AvaloniaFact]
    public void A_double_tap_needs_both_presses_on_the_element_inside_the_double_click_time()
    {
        // A click on the element long ago, then a click just outside it and a fast one just inside: Avalonia counts the last
        // as a second click (its click count is by place), but its first press wasn't on the element (#181 review).
        var log = new List<string>();
        var lastClickCount = 0;
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnTapped((_, _) => log.Add("tap"))
            .OnDoubleTapped((_, _) => log.Add("double"))
            .OnPointerPressed((_, e) => lastClickCount = e.ClickCount));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        WaitPastDoubleClick(host.Root.Child!);
        window.MouseDown(new Point(111, 60), MouseButton.Left);
        window.MouseUp(new Point(111, 60), MouseButton.Left);
        window.MouseDown(new Point(109.5, 60), MouseButton.Left);
        window.MouseUp(new Point(109.5, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["tap", "tap"], log);
        Assert.Equal(2, lastClickCount); // Avalonia counted it as a second click: this test covers that case
    }

    [AvaloniaFact]
    public void A_click_counted_second_after_an_earlier_double_click_is_still_a_tap()
    {
        // A double-click, then later a click just outside and a fast one just inside: the last is a second click to
        // Avalonia but not a double tap here, and the earlier double tap mustn't make it no tap (#181 review).
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnTapped((_, _) => log.Add("tap"))
            .OnDoubleTapped((_, _) => log.Add("double")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        WaitPastDoubleClick(host.Root.Child!);
        window.MouseDown(new Point(111, 60), MouseButton.Left);
        window.MouseUp(new Point(111, 60), MouseButton.Left);
        window.MouseDown(new Point(109.5, 60), MouseButton.Left);
        window.MouseUp(new Point(109.5, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["tap", "double", "tap"], log);
    }

    [AvaloniaFact]
    public void Avalonia_s_double_tap_for_a_press_the_element_didn_t_pair_is_no_tap_too()
    {
        // The handlers arrive with the render after the first click, on the same control: Avalonia's DoubleTapped is the
        // second click, and the element doesn't add a tap for it (#181 review).
        var log = new List<string>();
        var on = false;
        var host = new TestHost(() =>
        {
            var el = Target(Border(TextBlock("x")));
            return on ? el.OnTapped((_, _) => log.Add("tap")).OnDoubleTapped((_, _) => log.Add("double")) : el;
        });
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        on = true;
        host.Render();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["double"], log);
    }

    [AvaloniaFact]
    public void OnTextInput_sees_the_text_a_text_box_in_the_control_s_template_takes()
    {
        var log = new List<string>();
        var host = new TestHost(() => NumericUpDown(1, _ => { }).OnTextInput((_, e) => log.Add($"text {e.Text}")));
        var window = Show(host);
        var inner = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(host.Root).OfType<TextBox>().Single();
        inner.Focus();

        window.KeyTextInput("5");

        Assert.Equal(["text 5"], log);
    }

    [AvaloniaFact]
    public void A_mouse_hold_ends_in_OnHolding_not_a_tap()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnTapped((_, _) => log.Add("tap"))
            .OnHolding((_, e) => log.Add($"hold {e.HoldingState}"))
            .OnMount(c => InputElement.SetIsHoldWithMouseEnabled(c, true)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        WaitForHold(host.Root.Child!);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["hold Started", "hold Completed"], log);
    }

    [AvaloniaFact]
    public void The_latest_render_s_tap_handlers_are_called_through_one_recognizer()
    {
        var log = new List<string>();
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return Target(Border(TextBlock("x")))
                .OnTapped((_, _) => log.Add($"tap {current}"))
                .OnDoubleTapped((_, _) => log.Add($"double {current}"));
        });
        var window = Show(host);
        var border = (AvBorder)host.Root.Child!;
        var subscribed = Events(border)!.SubscribeCount;

        n = 1;
        host.Render();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        n = 2;
        host.Render();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);

        Assert.Equal(["tap 1", "double 2"], log);
        Assert.Equal(subscribed, Events(border)!.SubscribeCount);
    }

    [AvaloniaFact]
    public void A_tap_handler_added_between_the_press_and_the_release_gets_the_tap()
    {
        var log = new List<string>();
        var on = false;
        var host = new TestHost(() =>
        {
            var el = Target(Border(TextBlock("x")));
            return on ? el.OnTapped((_, _) => log.Add("tap")) : el;
        });
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        on = true;
        host.Render();
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["tap"], log);
    }

    [AvaloniaFact]
    public void OnTextInput_sees_the_text_a_text_box_takes()
    {
        // A text box handles its own text input; OnTextInput still sees it, as WinUI's CharacterReceived does (#181).
        var log = new List<string>();
        var host = new TestHost(() => VStack(
                TextBox("", _ => { }).OnTextInput((_, e) => log.Add($"box {e.Text} handled {e.Handled}")),
                Button("b"))
            .OnTextInput((_, e) => log.Add($"around {e.Text}")));
        var window = Show(host);
        var box = host.All<TextBox>().Single();
        box.Focus();

        // The box took it: its own OnTextInput sees it, the elements around it don't (Avalonia's routing).
        window.KeyTextInput("a");
        Assert.Equal(["box a handled True"], log);
        Assert.Equal("a", box.Text);

        // Text no control took reaches the elements around, as before.
        log.Clear();
        host.All<AvButton>().Single().Focus();
        window.KeyTextInput("c");
        Assert.Equal(["around c"], log);
    }

    [AvaloniaFact]
    public void A_handled_tap_Avalonia_raised_nothing_for_stops_the_elements_around_it()
    {
        // A fast second click on elements the first click put there: Avalonia raises no Tapped for it, so the click's own tap
        // goes to the elements, the innermost first, and the inner one's Handled stops the outer one.
        var log = new List<string>();
        var opened = false;
        var host = new TestHost(() => opened
            ? Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)
                    .OnTapped((_, e) => { log.Add("inner"); e.Handled = true; })))
                .OnTapped((_, _) => log.Add("outer"))
            : Target(Rectangle().Fill(Brushes.Gray)).OnTapped((_, _) => { log.Add("first"); opened = true; }));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        host.Render();
        Dispatcher.UIThread.RunJobs();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["first", "inner"], log);
    }

    [AvaloniaFact]
    public void A_control_inside_that_handles_Avalonia_s_tap_stops_the_element_s_OnTapped()
    {
        // As with Avalonia's routed Tapped: a control inside that handles it (a tree view item's double tap) stops the
        // elements around it (#181 review).
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)
                .OnMount(c => c.AddHandler(InputElement.TappedEvent, (_, e) => { log.Add("inner raw"); e.Handled = true; }))))
            .OnTapped((_, _) => log.Add("outer")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["inner raw"], log);
    }

    [AvaloniaFact]
    public void A_cancelled_mouse_hold_released_in_place_is_a_tap()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnTapped((_, _) => log.Add("tap"))
            .OnHolding((_, e) => log.Add($"hold {e.HoldingState}"))
            .OnMount(c => InputElement.SetIsHoldWithMouseEnabled(c, true)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        WaitForHold(host.Root.Child!);
        window.MouseMove(new Point(90, 90));
        window.MouseMove(On);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["hold Started", "hold Canceled", "tap"], log);
    }

    [AvaloniaFact]
    public void OnPointerCaptureLost_is_called_when_the_capture_goes()
    {
        var log = new List<string>();
        IPointer? pointer = null;
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnPointerPressed((s, e) => { pointer = e.Pointer; e.Pointer.Capture((IInputElement)s); })
            .OnPointerCaptureLost((s, e) => log.Add($"lost {ReferenceEquals(e.Pointer, pointer)}")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        Assert.Empty(log);
        pointer!.Capture(null);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(On, MouseButton.Left);

        Assert.Equal(["lost True"], log);
    }

    [AvaloniaFact]
    public void The_key_text_and_focus_modifiers_are_called_from_the_focused_control_inside()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(Button("a"), Button("b"))
            .OnGotFocus((_, e) => log.Add($"got {((AvButton)e.Source!).Content}"))
            .OnLostFocus((_, e) => log.Add($"lost {((AvButton)e.Source!).Content}"))
            .OnKeyDown((_, e) => log.Add($"down {e.Key} {e.KeyModifiers}"))
            .OnKeyUp((_, e) => log.Add($"up {e.Key}"))
            .OnTextInput((_, e) => log.Add($"text {e.Text}")));
        var window = Show(host);
        var buttons = host.All<AvButton>();

        buttons[0].Focus();
        window.KeyPress(Key.A, RawInputModifiers.Shift, PhysicalKey.A, "A");
        window.KeyTextInput("A");
        window.KeyRelease(Key.A, RawInputModifiers.Shift, PhysicalKey.A, "A");
        buttons[1].Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["got a", "down A Shift", "text A", "up A", "lost a", "got b"], log);
    }

    [AvaloniaFact]
    public void OnSizeChanged_is_called_with_the_laid_out_size()
    {
        var log = new List<string>();
        var width = 100;
        var host = new TestHost(() => Border(TextBlock("x")).Width(width).Height(40)
            .HorizontalAlignment(HorizontalAlignment.Left).VerticalAlignment(VerticalAlignment.Top)
            .OnSizeChanged((_, e) => log.Add($"{e.PreviousSize.Width} -> {e.NewSize.Width}")));
        Show(host);

        width = 150;
        host.Render();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["0 -> 100", "100 -> 150"], log);
    }

    [AvaloniaFact]
    public void A_panel_in_a_chrome_border_takes_input_on_its_padding_with_the_panel_as_sender()
    {
        object? sender = null;
        var host = new TestHost(() => Target(VStack(TextBlock("x")).Padding(30))
            .OnPointerPressed((s, _) => sender = s));
        var window = Show(host);

        // (15, 15) is in the padding: on the chrome border, which has the background, outside the panel.
        window.MouseDown(new Point(15, 15), MouseButton.Left);
        window.MouseUp(new Point(15, 15), MouseButton.Left);

        Assert.IsType<AvStackPanel>(sender);
        Assert.Same(host.All<AvStackPanel>().Single(), sender);
    }

    [AvaloniaFact]
    public void A_shape_with_no_fill_and_a_pointer_handler_is_hit_inside()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Ellipse().Stroke("Black")).OnTapped((_, _) => log.Add("tap")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);

        Assert.Equal(["tap"], log);
        Assert.Same(Brushes.Transparent, host.All<global::Avalonia.Controls.Shapes.Ellipse>().Single().Fill);
    }

    [AvaloniaFact]
    public void A_panel_wrapped_in_chrome_after_an_update_mounted_it_afresh_calls_its_handler_once()
    {
        // The handler mounts a panel afresh when the slot holds a control of another type; a wrapper's padding then puts it
        // in a chrome border, which takes the element's handlers: the panel mustn't keep its own subscription too.
        var log = new List<string>();
        var reconciler = new Reconciler();
        Element Panel() => new ModifiedElement(VStack(TextBlock("x")).OnKeyDown((_, _) => log.Add("key")),
            new ElementModifiers { Padding = new Thickness(4) });
        var replaced = reconciler.UpdateChildTracked(Panel(), Panel(), new TextBlock(), () => { }, out _);

        var chrome = Assert.IsAssignableFrom<AvBorder>(replaced);
        var panel = Assert.IsType<AvStackPanel>(chrome.Child);
        panel.Children[0].RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A });

        Assert.Equal(["key"], log);
    }

    // ── One subscription, the latest handler ──────────────────────────────

    [AvaloniaFact]
    public void The_latest_render_s_handler_is_called_through_one_subscription()
    {
        var log = new List<int>();
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return Target(Border(TextBlock("x"))).OnPointerPressed((_, _) => log.Add(current));
        });
        var window = Show(host);
        var border = (AvBorder)host.Root.Child!;
        Assert.Equal(1, Events(border)!.SubscribeCount);

        n = 1;
        host.Render();
        n = 2;
        host.Render();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);

        Assert.Same(border, host.Root.Child);
        Assert.Equal([2], log);
        Assert.Equal(1, Events(border)!.SubscribeCount);
    }

    [AvaloniaFact]
    public void Re_renders_with_every_modifier_subscribe_nothing_again()
    {
        var host = new TestHost(() => Border(TextBlock("x"))
            .OnPointerPressed((_, _) => { }).OnPointerReleased((_, _) => { }).OnPointerMoved((_, _) => { })
            .OnPointerEntered((_, _) => { }).OnPointerExited((_, _) => { }).OnPointerCaptureLost((_, _) => { })
            .OnPointerWheelChanged((_, _) => { }).OnTapped((_, _) => { }).OnDoubleTapped((_, _) => { })
            .OnRightTapped((_, _) => { }).OnHolding((_, _) => { }).OnKeyDown((_, _) => { }).OnKeyUp((_, _) => { })
            .OnTextInput((_, _) => { }).OnGotFocus((_, _) => { }).OnLostFocus((_, _) => { }).OnSizeChanged((_, _) => { }));
        var border = host.Root.Child!;
        // Fourteen events; the taps' press, release, Avalonia tap, double tap and hold; the right tap's press, release
        // and Avalonia right tap.
        Assert.Equal(22, Events(border)!.SubscribeCount);

        host.Render();
        host.Render();

        Assert.Same(border, host.Root.Child);
        Assert.Equal(22, Events(border)!.SubscribeCount);
    }

    [AvaloniaFact]
    public void A_dropped_handler_is_unsubscribed_and_a_returning_one_subscribed_again()
    {
        var log = new List<string>();
        var on = true;
        var host = new TestHost(() =>
        {
            var el = Target(Border(TextBlock("x")));
            return on ? el.OnTapped((_, _) => log.Add("tap")) : el;
        });
        var window = Show(host);
        var border = (AvBorder)host.Root.Child!;

        on = false;
        host.Render();
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Assert.Empty(log);
        Assert.Null(Events(border));

        on = true;
        host.Render();
        WaitPastDoubleClick(border); // so the click is a tap again
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Assert.Equal(["tap"], log);
        Assert.Equal(5, Events(border)!.SubscribeCount); // the tap recognizer's: press, release, Avalonia's tap, double tap and hold
    }

    [AvaloniaFact]
    public void An_unmounted_control_is_unsubscribed()
    {
        var log = new List<string>();
        var host = new TestHost(() => Border(TextBlock("x")).OnKeyDown((_, e) => log.Add($"down {e.Key}")));
        var border = host.Root.Child!;
        border.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A });
        Assert.Equal(["down A"], log);

        host.Unmount();
        border.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.B });

        Assert.Equal(["down A"], log);
        Assert.Null(Events(border));
    }

    [AvaloniaFact]
    public void A_throwing_OnUnmount_still_leaves_the_control_unsubscribed()
    {
        var log = new List<string>();
        var host = new TestHost(() => Border(TextBlock("x"))
            .OnKeyDown((_, _) => log.Add("down"))
            .OnUnmount(_ => throw new InvalidOperationException("boom")));
        var border = host.Root.Child!;

        Assert.Throws<InvalidOperationException>(host.Unmount);
        border.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A });

        Assert.Empty(log);
    }

    [AvaloniaFact]
    public void Another_reconciler_s_unmount_leaves_the_handlers_the_last_one_applied()
    {
        // A control kept by the app and mounted by another reconciler: the first one's unmount of it isn't the second's.
        var log = new List<string>();
        var first = new Reconciler();
        var second = new Reconciler();
        Element With(string name) => Border(TextBlock("x")).OnKeyDown((_, _) => log.Add(name));
        var control = first.Mount(With("first"), () => { })!;
        Assert.Null(second.UpdateChildTracked(With("first"), With("second"), control, () => { }, out _));

        first.UnmountChild(control);
        control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A });

        Assert.Equal(["second"], log);
    }

    [AvaloniaFact]
    public void A_right_tap_handler_added_between_the_press_and_the_release_gets_the_tap()
    {
        var log = new List<string>();
        var on = false;
        var host = new TestHost(() =>
        {
            var el = Target(Border(TextBlock("x")));
            return on ? el.OnRightTapped((_, _) => log.Add("right")) : el;
        });
        var window = Show(host);

        window.MouseDown(On, MouseButton.Right);
        on = true;
        host.Render();
        window.MouseUp(On, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["right"], log);
    }

    [AvaloniaFact]
    public void Handlers_compare_by_reference_and_merge_as_the_other_modifiers()
    {
        Action<object, TappedEventArgs> a = (_, _) => { }, b = (_, _) => { };
        Action<object, KeyEventArgs> key = (_, _) => { };

        Assert.Equal(new ElementModifiers { OnTapped = a }, new ElementModifiers { OnTapped = a });
        Assert.NotEqual(new ElementModifiers { OnTapped = a }, new ElementModifiers { OnTapped = b });
        var merged = new ElementModifiers { OnTapped = a, OnKeyDown = key }.Merge(new ElementModifiers { OnTapped = b });
        Assert.Same(b, merged.OnTapped);
        Assert.Same(key, merged.OnKeyDown);
    }

    // ── Right taps ────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_fast_second_right_click_on_a_control_the_first_re_rendered_is_reported()
    {
        // The minesweeper case (#172): the first right-click flags the cell, which replaces the control under the pointer,
        // and a second right-click inside the double-click time unflags it. Avalonia's own RightTapped measures the second
        // click against the first press, on the control that is gone, and raises nothing.
        var log = new List<string>();
        var raw = 0;
        var flagged = false;
        var host = new TestHost(() => Target(Border(flagged
                ? Border(TextBlock("F")).Background(Brushes.Red)
                : Rectangle().Fill(Brushes.Gray)))
            .OnRightTapped((_, _) => { flagged = !flagged; log.Add(flagged ? "flag" : "unflag"); })
            .OnMount(c => c.AddHandler(InputElement.RightTappedEvent, (_, _) => raw++)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Right);
        window.MouseUp(On, MouseButton.Right);
        host.Render(); // the state change's render, as the app host runs it
        Dispatcher.UIThread.RunJobs();
        window.MouseDown(On, MouseButton.Right);
        window.MouseUp(On, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["flag", "unflag"], log);
        Assert.Equal(1, raw); // Avalonia's raw event lost the second click: this test covers that case
    }

    [AvaloniaFact]
    public void A_right_click_is_reported_once_and_a_handled_one_stops_the_elements_around_it()
    {
        var log = new List<string>();
        var handle = false;
        var host = new TestHost(() => Target(Border(Border(TextBlock("x")).Background(Brushes.Gray)
                .OnRightTapped((_, e) => { log.Add("inner"); e.Handled = handle; })))
            .OnRightTapped((s, e) => log.Add($"outer, from inside: {!ReferenceEquals(e.Source, s)}")));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Right);
        window.MouseUp(On, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["inner", "outer, from inside: True"], log);

        log.Clear();
        handle = true;
        host.Render();
        WaitPastDoubleClick(host.Root.Child!);
        window.MouseDown(On, MouseButton.Right);
        window.MouseUp(On, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["inner"], log);
    }

    [AvaloniaFact]
    public void A_right_drag_and_a_left_click_are_not_right_taps()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x"))).OnRightTapped((_, _) => log.Add("right")));
        var window = Show(host);

        window.MouseDown(new Point(30, 30), MouseButton.Right);
        window.MouseMove(new Point(90, 90));
        window.MouseUp(new Point(90, 90), MouseButton.Right);
        window.MouseDown(On, MouseButton.Left);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(log);
    }

    // ── The guide's examples ──────────────────────────────────────────────

    [AvaloniaFact]
    public void The_guide_s_cell_presses_opens_and_flags_on_every_right_click()
    {
        var host = new TestHost(() => Component(InputEventExamples.Cell));
        var window = Show(host);
        var border = host.All<AvBorder>().Single(b => b.Width == 40);
        var centre = border.TranslatePoint(new Point(20, 20), window)!.Value;

        window.MouseDown(centre, MouseButton.Left);
        host.Flush();
        Assert.Same(Brushes.LightGray, border.Background);
        window.MouseUp(centre, MouseButton.Left, RawInputModifiers.Shift);
        host.Flush();
        Assert.Same(Brushes.Gray, border.Background);
        Assert.Equal(["all"], host.Texts());

        // Two fast right-clicks: flagged, then not, each with the render's own state.
        WaitPastDoubleClick(border);
        window.MouseDown(centre, MouseButton.Right);
        window.MouseUp(centre, MouseButton.Right);
        host.Flush();
        Assert.Equal(["F"], host.Texts());
        window.MouseDown(centre, MouseButton.Right);
        window.MouseUp(centre, MouseButton.Right);
        host.Flush();
        Assert.Equal(["all"], host.Texts());
    }

    [AvaloniaFact]
    public void The_guide_s_composer_sends_the_latest_draft_on_Enter()
    {
        var sent = new List<string>();
        var host = new TestHost(() => Component(ctx => InputEventExamples.Composer(ctx, sent.Add)));
        var window = Show(host);
        var box = host.All<TextBox>().Single();
        box.Focus();

        window.KeyTextInput("hi");
        host.Flush();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        host.Flush();

        Assert.Equal(["hi"], sent);
        Assert.Equal("", box.Text);
    }

    // ── Holding ───────────────────────────────────────────────────────────

    // Waits past the platform's hold time in the dispatcher's loop, which runs its timers (RunJobs doesn't): the hold's.
    private static void WaitForHold(Control control)
    {
        var hold = global::Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(control)?.HoldWaitDuration
            ?? throw new InvalidOperationException("no platform settings: no hold timer");
        using var wait = new CancellationTokenSource(hold + TimeSpan.FromMilliseconds(300));
        Dispatcher.UIThread.MainLoop(wait.Token);
    }

    [AvaloniaFact]
    public void OnHolding_is_called_for_a_touch_hold_and_not_for_a_mouse_by_default()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnHolding((_, e) => log.Add($"{e.HoldingState} {e.PointerType}")));
        var window = Show(host);
        var border = host.Root.Child!;

        // A touch held still: Avalonia's Holding starts.
        var touch = window.TouchBegin(On);
        WaitForHold(border);
        Assert.Equal(["Started Touch"], log);
        window.TouchEnd(touch, On);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Started Touch", "Completed Touch"], log);

        // The mouse held as long: nothing, as in WinUI and Reactor's OnLongPress by default.
        log.Clear();
        window.MouseDown(On, MouseButton.Left);
        WaitForHold(border);
        window.MouseUp(On, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(log);
    }

    [AvaloniaFact]
    public void The_end_of_a_touch_hold_is_a_right_tap_as_in_Avalonia_and_WinUI()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnRightTapped((_, e) => log.Add($"right {e.Pointer.Type}")));
        var window = Show(host);

        var touch = window.TouchBegin(On);
        WaitForHold(host.Root.Child!);
        window.TouchEnd(touch, On);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["right Touch"], log);
    }
}
