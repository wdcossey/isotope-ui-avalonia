using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Input;
using Xunit;
using static Isotope.UI.Factories;
using AvBorder = Avalonia.Controls.Border;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Drag and drop (#188): drop targets through the headless platform's raw drag events (enter, over, leave, drop), with
/// upstream's typed payloads and operation negotiation; drag sources through the reconciler's seam for
/// <c>DragDrop.DoDragDropAsync</c>, which the headless platform can't run (it has no drag source).
/// </summary>
public sealed class DragDropTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> _realDoDragDrop =
        InputEventHandlers.DoDragDrop;

    public void Dispose()
    {
        InputEventHandlers.DoDragDrop = _realDoDragDrop;
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // The target: a 200×200 transparent border at (10, 10), so (60, 60) is on it, 50, 50 inside it.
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

    // The effect a drag event leaves when its route ends: what the platform hands back to the source.
    private static Func<DragDropEffects?> Effect(Window window, RoutedEvent<DragEventArgs> routedEvent)
    {
        DragDropEffects? effect = null;
        window.AddHandler(routedEvent, (_, e) => effect = e.DragEffects, RoutingStrategies.Bubble, handledEventsToo: true);
        return () => effect;
    }

    private static IDataTransfer Typed<T>(T payload) => InputEventHandlers.ToTransfer(DragData.Typed(payload));

    // A drag as the platform reports it: it comes over the point, moves on it, and drops (or leaves).
    private static void DragTo(Window window, Point at, IDataTransfer data, DragDropEffects allowed, bool drop = true)
    {
        window.DragDrop(at, RawDragEventType.DragEnter, data, allowed);
        window.DragDrop(at, RawDragEventType.DragOver, data, allowed);
        window.DragDrop(at, drop ? RawDragEventType.Drop : RawDragEventType.DragLeave, data, allowed);
    }

    // ── Targets ───────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_typed_drop_gets_its_payload_and_the_best_operation_both_allow()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("column"))).OnDrop<BorderElement, string>(id => log.Add(id)));
        var window = Show(host);
        var over = Effect(window, DragDrop.DragOverEvent);
        var drop = Effect(window, DragDrop.DropEvent);
        var data = Typed("card-1");

        window.DragDrop(On, RawDragEventType.DragEnter, data, DragDropEffects.Copy | DragDropEffects.Move);
        window.DragDrop(On, RawDragEventType.DragOver, data, DragDropEffects.Copy | DragDropEffects.Move);
        Assert.Equal(DragDropEffects.Move, over());
        window.DragDrop(On, RawDragEventType.Drop, data, DragDropEffects.Copy | DragDropEffects.Move);

        Assert.Equal(["card-1"], log);
        Assert.Equal(DragDropEffects.Move, drop());
    }

    [AvaloniaFact]
    public void A_target_s_accepted_operations_narrow_the_negotiation_and_one_they_share_none_of_is_refused()
    {
        var accepted = DragOperations.Copy;
        var host = new TestHost(() => Target(Border(TextBlock("x"))).OnDrop<BorderElement, string>(_ => { }, accepted));
        var window = Show(host);
        var over = Effect(window, DragDrop.DragOverEvent);
        var data = Typed("a");

        DragTo(window, On, data, DragDropEffects.Copy | DragDropEffects.Move, drop: false);
        Assert.Equal(DragDropEffects.Copy, over());

        DragTo(window, On, data, DragDropEffects.Link, drop: false);
        Assert.Equal(DragDropEffects.None, over());
    }

    [AvaloniaFact]
    public void Enter_over_and_leave_get_the_target_args_and_a_handler_can_refuse_the_drop()
    {
        var log = new List<string>();
        var refuse = false;
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnDragEnter(a => log.Add($"enter {a.AllowedOperations} {a.AcceptedOperation}"))
            .OnDragOver(a =>
            {
                log.Add($"over {a.Position.X},{a.Position.Y} {a.Data.TryGetTypedPayload<string>(out var p)} {p}");
                if (refuse) a.AcceptedOperation = DragOperations.None;
            })
            .OnDragLeave(a => log.Add("leave")));
        var window = Show(host);
        var over = Effect(window, DragDrop.DragOverEvent);
        var data = Typed("x1");

        window.DragDrop(On, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(On, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        Assert.Equal(DragDropEffects.Copy, over());
        refuse = true;
        host.Render();
        window.DragDrop(On, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        Assert.Equal(DragDropEffects.None, over());
        window.DragDrop(new Point(350, 280), RawDragEventType.DragLeave, data, DragDropEffects.Copy); // out of the element

        Assert.Equal(["enter Copy Copy", "over 50,50 True x1", "over 50,50 True x1", "leave"], log);
    }

    [AvaloniaFact]
    public void A_typed_drop_of_another_type_calls_nothing_and_text_from_another_app_reaches_a_raw_drop()
    {
        var log = new List<string>();
        var host = new TestHost(() => HStack(
            Target(Border(TextBlock("typed"))).Width(100).OnDrop<BorderElement, int>(n => log.Add($"int {n}")),
            Border(TextBlock("raw")).Width(100).Height(200).Background(Brushes.Transparent)
                .OnDrop(a => log.Add($"raw {a.Data.TryGetText(out var t)} {t}"))));
        var window = Show(host);

        DragTo(window, On, Typed("not an int"), DragDropEffects.Copy);
        var outside = new DataTransfer();
        outside.Add(DataTransferItem.CreateText("hello"));
        DragTo(window, new Point(170, 60), outside, DragDropEffects.Copy);

        Assert.Equal(["raw True hello"], log);
    }

    [AvaloniaFact]
    public void A_target_inside_a_target_keeps_the_drop()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("inner")).Background(Brushes.Gray)
                .OnDrop<BorderElement, string>(p => log.Add($"inner {p}"), DragOperations.Copy)))
            .OnDrop<BorderElement, string>(p => log.Add($"outer {p}")));
        var window = Show(host);
        var drop = Effect(window, DragDrop.DropEvent);

        DragTo(window, On, Typed("p"), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);

        Assert.Equal(["inner p"], log);
        Assert.Equal(DragDropEffects.Copy, drop());
    }

    [AvaloniaFact]
    public void A_target_allows_drops_while_it_has_one_and_leaves_the_app_s_own_setting()
    {
        var on = true;
        var host = new TestHost(() => VStack(
            on ? Border(TextBlock("a")).OnDrop(_ => { }) : Border(TextBlock("a")),
            Border(TextBlock("b")).Set(b => DragDrop.SetAllowDrop(b, false)).OnDrop(_ => { })));
        var borders = host.All<AvBorder>();
        Assert.True(DragDrop.GetAllowDrop(borders[0]));
        Assert.False(DragDrop.GetAllowDrop(borders[1])); // set by the app before the target

        on = false;
        host.Render();
        Assert.False(borders[0].IsSet(DragDrop.AllowDropProperty));
    }

    [AvaloniaFact]
    public void A_hover_only_element_inside_a_target_leaves_the_drop_to_it()
    {
        // A row that only highlights on hover, inside a list that takes the drop (#188 review).
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("row")).Background(Brushes.Gray)
                .OnDragEnter(_ => log.Add("row enter"))))
            .OnDrop<BorderElement, string>(p => log.Add($"list {p}")));
        var window = Show(host);
        var drop = Effect(window, DragDrop.DropEvent);

        DragTo(window, On, Typed("card"), DragDropEffects.Move);

        Assert.Equal(["row enter", "list card"], log);
        Assert.Equal(DragDropEffects.Move, drop());
    }

    [AvaloniaFact]
    public void A_typed_target_inside_another_leaves_a_payload_of_another_type_to_it_and_one_nobody_takes_is_refused()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("tag")).Background(Brushes.Gray)
                .OnDrop<BorderElement, int>(n => log.Add($"tag {n}"))))
            .OnDrop<BorderElement, string>(p => log.Add($"column {p}")));
        var window = Show(host);
        var over = Effect(window, DragDrop.DragOverEvent);
        var drop = Effect(window, DragDrop.DropEvent);

        DragTo(window, On, Typed("card"), DragDropEffects.Move);
        Assert.Equal(["column card"], log);

        DragTo(window, On, Typed(1.5), DragDropEffects.Move); // a double: nobody's
        Assert.Equal(["column card"], log);
        Assert.Equal(DragDropEffects.None, over());
        Assert.Equal(DragDropEffects.None, drop());
    }

    [AvaloniaFact]
    public void Crossing_from_one_control_inside_to_another_is_neither_leaving_nor_entering()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(HStack(
                    Border(TextBlock("a")).Width(100).Background(Brushes.Gray),
                    Border(TextBlock("b")).Width(100).Background(Brushes.White)))
            .OnDragEnter(_ => log.Add("enter")).OnDragLeave(_ => log.Add("leave")).OnDrop(_ => log.Add("drop")));
        var window = Show(host);
        var data = Typed("x");

        window.DragDrop(new Point(40, 60), RawDragEventType.DragEnter, data, DragDropEffects.Move);
        window.DragDrop(new Point(40, 60), RawDragEventType.DragOver, data, DragDropEffects.Move);
        window.DragDrop(new Point(160, 60), RawDragEventType.DragOver, data, DragDropEffects.Move); // onto "b"
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["enter"], log);
        window.DragDrop(new Point(350, 280), RawDragEventType.DragLeave, data, DragDropEffects.Move);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["enter", "leave"], log);
    }

    [AvaloniaFact]
    public void A_drop_takes_the_operation_its_over_chose()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnDragOver(a => a.AcceptedOperation = DragOperations.Copy)
            .OnDrop(a => log.Add($"drop {a.AcceptedOperation}")));
        var window = Show(host);
        var drop = Effect(window, DragDrop.DropEvent);

        DragTo(window, On, Typed("x"), DragDropEffects.Copy | DragDropEffects.Move);

        Assert.Equal(["drop Copy"], log);
        Assert.Equal(DragDropEffects.Copy, drop());
    }

    [AvaloniaFact]
    public void A_leave_reported_inside_the_element_still_leaves_and_the_next_drag_enters()
    {
        // A cancelled drag (Escape) or one leaving the window can report its leave at a point over the element (#188 review).
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnDragEnter(_ => log.Add("enter")).OnDragLeave(_ => log.Add("leave")).OnDrop(_ => { }));
        var window = Show(host);
        var data = Typed("x");

        DragTo(window, On, data, DragDropEffects.Move, drop: false); // the leave at On, over the element
        DragTo(window, On, data, DragDropEffects.Move, drop: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["enter", "leave", "enter", "leave"], log);
    }

    [AvaloniaFact]
    public void A_typed_and_a_raw_drop_on_one_element_each_get_their_drags()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x")))
            .OnDrop<BorderElement, int>(n => log.Add($"typed {n}"))
            .OnDrop(a => log.Add($"raw {a.Data.TryGetText(out var t)} {t}")));
        var window = Show(host);

        DragTo(window, On, Typed(7), DragDropEffects.Copy);
        var outside = new DataTransfer();
        outside.Add(DataTransferItem.CreateText("hello"));
        DragTo(window, On, outside, DragDropEffects.Copy);

        Assert.Equal(["typed 7", "raw True hello"], log);
    }

    [AvaloniaFact]
    public void A_null_typed_payload_is_the_payload()
    {
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("x"))).OnDrop<BorderElement, string?>(n => log.Add($"got {n ?? "null"}")));
        var window = Show(host);

        DragTo(window, On, Typed<string?>(null), DragDropEffects.Move);

        Assert.Equal(["got null"], log);
    }

    [AvaloniaFact]
    public void A_drop_over_an_element_that_refused_it_is_refused()
    {
        // A locked row refuses on Over inside a list that takes drops: the cursor showed no drop, so there is none.
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(Border(TextBlock("locked")).Background(Brushes.Gray)
                .OnDragOver(a => a.AcceptedOperation = DragOperations.None)))
            .OnDrop(_ => log.Add("list")));
        var window = Show(host);
        var drop = Effect(window, DragDrop.DropEvent);

        DragTo(window, On, Typed("card"), DragDropEffects.Move);

        Assert.Empty(log);
        Assert.Equal(DragDropEffects.None, drop());
    }

    // ── Sources ───────────────────────────────────────────────────────────

    private sealed record Started(IDataTransfer Data, DragDropEffects Allowed);

    // The headless platform can't run a drag: record each start and end it with the given task.
    private static List<Started> FakeDrags(Func<Task<DragDropEffects>> result)
    {
        var started = new List<Started>();
        InputEventHandlers.DoDragDrop = (_, data, allowed) =>
        {
            started.Add(new Started(data, allowed));
            return result();
        };
        return started;
    }

    [AvaloniaFact]
    public void A_press_moved_past_the_tap_distance_starts_a_drag_with_the_payload_and_ends_with_the_operation()
    {
        var ends = new List<DragEndContext>();
        var end = new TaskCompletionSource<DragDropEffects>();
        var started = FakeDrags(() => end.Task);
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return Target(Border(TextBlock("card"))).OnDragStart(() => $"card-{current}", DragOperations.Move | DragOperations.Copy,
                e => ends.Add(e));
        });
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(62, 60), RawInputModifiers.LeftMouseButton); // a click's jitter
        Assert.Empty(started);
        n = 1;
        host.Render();
        window.MouseMove(new Point(80, 60), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton); // once per press

        var drag = Assert.Single(started);
        Assert.Equal(DragDropEffects.Move | DragDropEffects.Copy, drag.Allowed);
        Assert.True(InputEventHandlers.FromTransfer(drag.Data).TryGetTypedPayload<string>(out var payload));
        Assert.Equal("card-1", payload);
        Assert.Empty(ends);

        end.SetResult(DragDropEffects.Move);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([new DragEndContext(DragOperations.Move, false)], ends);
        window.MouseUp(new Point(90, 60), MouseButton.Left);
    }

    [AvaloniaFact]
    public void A_drag_no_target_took_ends_cancelled_and_DraggableWhen_false_starts_none()
    {
        var ends = new List<DragEndContext>();
        var started = FakeDrags(() => Task.FromResult(DragDropEffects.None));
        var allowed = false;
        var host = new TestHost(() => Target(Border(TextBlock("card")))
            .DraggableWhen(() => allowed)
            .OnDragStart(() => "c", onEnd: e => ends.Add(e)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(90, 60), MouseButton.Left);
        Assert.Empty(started);

        allowed = true;
        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(90, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(started);
        Assert.Equal([new DragEndContext(DragOperations.None, true)], ends);
    }

    [AvaloniaFact]
    public void A_drag_from_a_source_drops_its_payload_on_a_target_and_the_source_learns_the_operation()
    {
        // The seam carries the drag to the target as the platform would: enter, over and drop on the target's point, and
        // the drop's effect is what the source's drag returns.
        var log = new List<string>();
        Window? window = null;
        InputEventHandlers.DoDragDrop = (_, data, allowed) =>
        {
            var at = new Point(300, 60);
            DragDropEffects effect = DragDropEffects.None;
            window!.AddHandler(DragDrop.DropEvent, (_, e) => effect = e.DragEffects, RoutingStrategies.Bubble, handledEventsToo: true);
            window.DragDrop(at, RawDragEventType.DragEnter, data, allowed);
            window.DragDrop(at, RawDragEventType.DragOver, data, allowed);
            window.DragDrop(at, RawDragEventType.Drop, data, allowed);
            return Task.FromResult(effect);
        };
        var host = new TestHost(() => HStack(
            Border(TextBlock("card")).Width(200).Height(200).Background(Brushes.Transparent)
                .OnDragStart(() => 42, onEnd: e => log.Add($"source {e.CompletedOperation} {e.WasCancelled}")),
            Border(TextBlock("bin")).Width(150).Height(200).Background(Brushes.Transparent)
                .OnDrop<BorderElement, int>(n => log.Add($"target {n}"), DragOperations.Copy)));
        window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(90, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["target 42", "source Copy False"], log);
    }

    [AvaloniaFact]
    public void The_guide_s_board_moves_a_task_dropped_on_done()
    {
        Window? window = null;
        InputEventHandlers.DoDragDrop = (_, data, allowed) =>
        {
            DragTo(window!, new Point(190, 150), data, allowed);
            return Task.FromResult(DragDropEffects.Move);
        };
        var host = new TestHost(() => Component(InputEventExamples.Board));
        window = Show(host);

        window.MouseDown(new Point(20, 10), MouseButton.Left); // on "Write"
        window.MouseMove(new Point(60, 10), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(60, 10), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        host.Flush();

        Assert.Equal(["Test", "Write"], host.Texts());
    }

    [AvaloniaFact]
    public void A_drag_ends_with_the_starting_render_s_onEnd_even_when_its_element_is_gone()
    {
        var ends = new List<string>();
        var end = new TaskCompletionSource<DragDropEffects>();
        FakeDrags(() => end.Task);
        var shown = true;
        var host = new TestHost(() => shown
            ? Target(Border(TextBlock("card"))).OnDragStart(() => "c", onEnd: e => ends.Add($"first {e.CompletedOperation}"))
            : Target(Border(TextBlock("other"))));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(90, 60), MouseButton.Left);
        shown = false; // the drop re-rendered the source away before the drag returned
        host.Render();
        end.SetResult(DragDropEffects.Move);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["first Move"], ends);
    }

    [AvaloniaFact]
    public void A_press_a_control_inside_handles_or_no_data_starts_no_drag()
    {
        var started = FakeDrags(() => Task.FromResult(DragDropEffects.None));
        var host = new TestHost(() => HStack(
            Target(Border(Button("b"))).Width(100).OnDragStart(() => "c"),
            Border(TextBlock("nothing")).Width(100).Height(200).Background(Brushes.Transparent).OnDragStart(() => (DragData)null!)));
        var window = Show(host);

        var button = host.All<global::Avalonia.Controls.Button>().Single();
        var onButton = button.TranslatePoint(new Point(4, 4), window)!.Value;
        window.MouseDown(onButton, MouseButton.Left); // on the button, which handles its press
        window.MouseMove(onButton + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(onButton + new Vector(30, 0), MouseButton.Left);
        window.MouseDown(new Point(170, 60), MouseButton.Left); // no data: no drag, no crash
        window.MouseMove(new Point(200, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(200, 60), MouseButton.Left);

        Assert.Empty(started);
    }

    [AvaloniaFact]
    public void A_drag_s_text_is_read_only_when_a_target_asks_for_it()
    {
        var reads = 0;
        var started = FakeDrags(() => Task.FromResult(DragDropEffects.None));
        var host = new TestHost(() => Target(Border(TextBlock("x"))).OnDragStart(() => new DragData().WithText(() => { reads++; return "t"; })));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(90, 60), MouseButton.Left);
        Assert.Equal(0, reads);

        Assert.Equal("t", Assert.Single(started).Data.TryGetText());
        Assert.Equal(1, reads);
    }

    [AvaloniaFact]
    public void A_drag_the_platform_fails_ends_cancelled_and_the_error_goes_on()
    {
        var ends = new List<DragEndContext>();
        InputEventHandlers.DoDragDrop = (_, _, _) => Task.FromException<DragDropEffects>(new InvalidOperationException("no grab"));
        var host = new TestHost(() => Target(Border(TextBlock("x"))).OnDragStart(() => "c", onEnd: e => ends.Add(e)));
        var window = Show(host);

        window.MouseDown(On, MouseButton.Left);
        var error = Record.Exception(() =>
        {
            window.MouseMove(new Point(90, 60), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        });
        window.MouseUp(new Point(90, 60), MouseButton.Left);

        Assert.Equal([new DragEndContext(DragOperations.None, true)], ends);
        Assert.IsType<InvalidOperationException>(error);
        UnobservedTasks.Surface(); // the faulted dispatcher task, before another test counts it (#273)
    }

    [AvaloniaFact]
    public void A_button_s_own_press_starts_its_drag_and_DraggableWhen_alone_starts_none()
    {
        var started = FakeDrags(() => Task.FromResult(DragDropEffects.None));
        var host = new TestHost(() => HStack(
            Button("Card").Width(100).Height(100).OnDragStart(() => "card"),
            Border(TextBlock("gate")).Width(100).Height(100).Background(Brushes.Transparent).DraggableWhen(() => true)));
        var window = Show(host);
        var button = host.All<global::Avalonia.Controls.Button>().Single();
        var onButton = button.TranslatePoint(new Point(50, 50), window)!.Value;

        window.MouseDown(onButton, MouseButton.Left);
        window.MouseMove(onButton + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(onButton + new Vector(30, 0), MouseButton.Left);
        Assert.Single(started);

        var onGate = onButton + new Vector(100, 0);
        window.MouseDown(onGate, MouseButton.Left);
        window.MouseMove(onGate + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(onGate + new Vector(30, 0), MouseButton.Left);
        Assert.Single(started);
    }

    [AvaloniaFact]
    public void A_typed_drop_wins_over_a_raw_one_on_the_same_target_and_other_data_reaches_the_raw_one()
    {
        // #302: OnDrop<T> takes a drag that carries its type; OnDrop takes the rest.
        var log = new List<string>();
        var host = new TestHost(() => Target(Border(TextBlock("both")))
            .OnDrop<BorderElement, string>(id => log.Add("typed " + id))
            .OnDrop(a => log.Add($"raw {a.Data.TryGetText(out var t)} {t}")));
        var window = Show(host);

        DragTo(window, On, Typed("card-1"), DragDropEffects.Copy);
        var outside = new DataTransfer();
        outside.Add(DataTransferItem.CreateText("hello"));
        DragTo(window, On, outside, DragDropEffects.Copy);

        Assert.Equal(["typed card-1", "raw True hello"], log);
    }
}
