using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The window hooks (#232), headless: UseOpenWindow opens, reuses and reopens keyed windows through IsotopeApp;
/// UseWindowDragMove starts the move with the press being handled; UseWindowAspectRatio keeps the window at the ratio
/// (last mounted wins); UseIsCovered follows minimized and hidden. Each leaves no subscription behind. They touch
/// IsotopeApp's window list and UI dispatcher, so they run alone and restore them.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class WindowHooksTests : IDisposable
{
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;
    private readonly IReadOnlyList<Window> _listedBefore = IsotopeApp.Windows;
    private readonly List<Window> _windows = new();
    private readonly List<IsotopeHostControl> _hosts = new();

    public void Dispose()
    {
        foreach (var h in _hosts) h.Dispose();
        foreach (var w in _windows) w.Close();
        foreach (var w in IsotopeApp.Windows.Except(_listedBefore).ToArray()) w.Close();
        Pump();
        IsotopeApp.UIDispatcher = _previousDispatcher;
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private Window NewWindow(double width = 400, double height = 300)
    {
        var window = new Window { Width = width, Height = height };
        _windows.Add(window);
        return window;
    }

    private IsotopeHostControl Show(Func<RenderContext, Element> root, Window? window = null, Action<IsotopeHostControl>? setUp = null)
    {
        window ??= NewWindow();
        var host = new IsotopeHostControl(root);
        _hosts.Add(host);
        setUp?.Invoke(host);
        window.Content = host;
        window.Show();
        Pump();
        return host;
    }

    private static string? TextOf(Control? c) => c switch
    {
        TextBlock t => t.Text,
        Panel p => p.Children.Select(TextOf).FirstOrDefault(t => t is not null),
        Decorator d => TextOf(d.Child),
        ContentControl { Content: Control content } => TextOf(content),
        _ => null,
    };

    private static IReadOnlyList<Window> Opened(IEnumerable<Window> before) => IsotopeApp.Windows.Except(before).ToArray();

    // ── UseOpenWindow ──

    [AvaloniaFact]
    public void UseOpenWindow_opens_a_keyed_window_on_the_first_render_and_reuses_it()
    {
        var before = IsotopeApp.Windows;
        Window? seen = null;
        Action<int>? setCount = null;
        Show(ctx =>
        {
            var (count, set) = ctx.UseState(0);
            setCount = set;
            seen = ctx.UseOpenWindow("settings", "Settings", _ => TextBlock("settings root"), width: 320, height: 240);
            return TextBlock(count.ToString());
        });
        var window = Assert.Single(Opened(before));
        Assert.Same(window, seen);
        Assert.Equal("Settings", window.Title);
        Assert.Equal((320d, 240d), (window.Width, window.Height));
        Assert.Same(window, IsotopeApp.FindWindow("settings"));
        Pump();
        Assert.Equal("settings root", TextOf(window));

        // A later render gets the same window and opens no other.
        setCount!(1);
        Pump();
        Assert.Same(window, seen);
        Assert.Single(Opened(before));
    }

    [AvaloniaFact]
    public void UseOpenWindow_reuses_an_open_window_with_its_key()
    {
        var mine = IsotopeApp.OpenWindow("Mine", _ => TextBlock("mine"), key: "shared");
        var before = IsotopeApp.Windows;
        Window? seen = null;
        Show(ctx =>
        {
            seen = ctx.UseOpenWindow("shared", "Shared", _ => TextBlock("other"));
            return TextBlock("x");
        });
        Assert.Same(mine, seen);
        Assert.Empty(Opened(before));
        // The render's title goes to the window it found.
        Assert.Equal("Shared", mine.Title);
    }

    [AvaloniaFact]
    public void UseOpenWindow_leaves_the_window_open_on_unmount_and_opens_it_again_after_it_closed()
    {
        var before = IsotopeApp.Windows;
        Action<bool>? setShow = null;
        Action<int>? setCount = null;
        Window? seen = null;
        Element Opener(RenderContext ctx)
        {
            seen = ctx.UseOpenWindow("panel", "Panel", _ => TextBlock("panel"));
            return TextBlock("opener");
        }
        Show(ctx =>
        {
            var (show, set) = ctx.UseState(true);
            var (count, setC) = ctx.UseState(0);
            setShow = set;
            setCount = setC;
            return show ? VStack(TextBlock(count.ToString()), Component(Opener)) : TextBlock("gone");
        });
        var first = Assert.Single(Opened(before));

        // Closed from outside: the next render opens another.
        first.Close();
        Assert.Empty(Opened(before));
        setCount!(1);
        Pump();
        var second = Assert.Single(Opened(before));
        Assert.NotSame(first, second);
        Assert.Same(second, seen);

        // Unmounting the component leaves its window open.
        setShow!(false);
        Pump();
        Assert.Equal([second], Opened(before));
    }

    [AvaloniaFact]
    public void UseOpenWindow_with_a_new_key_opens_another_and_leaves_the_first_open()
    {
        var before = IsotopeApp.Windows;
        Action<string>? setKey = null;
        Window? seen = null;
        Show(ctx =>
        {
            var (key, set) = ctx.UseState("a");
            setKey = set;
            seen = ctx.UseOpenWindow(key, key, _ => TextBlock(key));
            return TextBlock(key);
        });
        var a = seen!;
        setKey!("b");
        Pump();
        Assert.NotSame(a, seen);
        Assert.Equal([a, seen!], Opened(before));
        Assert.Same(seen, IsotopeApp.FindWindow("b"));
        Assert.Same(a, IsotopeApp.FindWindow("a"));
    }

    [AvaloniaFact]
    public void UseOpenWindow_applies_a_changed_title_and_size_to_the_window()
    {
        Action<int>? setStep = null;
        Window? seen = null;
        Show(ctx =>
        {
            var (step, set) = ctx.UseState(0);
            setStep = set;
            seen = ctx.UseOpenWindow("doc", $"Doc {step}", _ => TextBlock("doc"), width: 300 + step * 100, height: 200);
            return TextBlock(step.ToString());
        });
        var window = seen!;
        Assert.Equal(("Doc 0", 300d), (window.Title, window.Width));

        // A size the user set isn't put back while the render's values stay the same.
        window.Width = 280;
        setStep!(0);
        Pump();
        Assert.Equal(280, window.Width);

        setStep(1);
        Pump();
        Assert.Same(window, seen);
        Assert.Equal(("Doc 1", 400d), (window.Title, window.Width));
    }

    [AvaloniaFact]
    public void UseOpenWindow_applies_a_new_title_without_undoing_the_users_resize()
    {
        Action<int>? setCount = null;
        Window? seen = null;
        Show(ctx =>
        {
            var (count, set) = ctx.UseState(0);
            setCount = set;
            seen = ctx.UseOpenWindow("log", $"Log ({count})", _ => TextBlock("log"), width: 400, height: 300);
            return TextBlock(count.ToString());
        });
        var window = seen!;
        window.Width = 900;
        window.Height = 700;
        setCount!(1);
        Pump();
        Assert.Equal(("Log (1)", 900d, 700d), (window.Title, window.Width, window.Height));
    }

    [AvaloniaFact]
    public void UseOpenWindow_lets_a_throwing_component_factory_throw_to_the_render()
    {
        var before = IsotopeApp.Windows;
        IsotopeApp.UIDispatcher = DispatcherQueue.ForUIThread;
        var ctx = new RenderContext();
        ctx.BeginRender(() => { });
        var error = Assert.Throws<InvalidOperationException>(
            () => ctx.UseOpenWindow("broken", "Broken", () => throw new InvalidOperationException("the app's bug")));
        Assert.Equal("the app's bug", error.Message);
        Assert.Empty(Opened(before));
    }

    private sealed class SettingsRoot : Component
    {
        public override Element Render()
        {
            var (clicks, _) = UseState(7);
            return TextBlock($"settings {clicks}");
        }
    }

    [AvaloniaFact]
    public void UseOpenWindow_with_a_component_factory_renders_that_component_in_the_window()
    {
        int made = 0;
        Window? seen = null;
        Show(ctx =>
        {
            seen = ctx.UseOpenWindow("component", "Component", () => { made++; return new SettingsRoot(); });
            return TextBlock("x");
        });
        Pump();
        Assert.Equal("settings 7", TextOf(seen));
        Assert.Equal(1, made);
    }

    [AvaloniaFact]
    public void UseOpenWindow_returns_null_with_no_UI_dispatcher_and_keeps_its_slots()
    {
        var before = IsotopeApp.Windows;
        IsotopeApp.UIDispatcher = null;
        var ctx = new RenderContext();
        ctx.BeginRender(() => { });
        Assert.Null(ctx.UseOpenWindow("k", "K", _ => TextBlock("k")));
        var first = ctx.SnapshotHooks().Select(s => s.Hook).ToArray();
        ctx.BeginRender(() => { });
        Assert.Null(ctx.UseOpenWindow("other", "K", () => new SettingsRoot()));
        Assert.Equal(["useRef", "useEffect", "useEffect"], first);
        Assert.Equal(first, ctx.SnapshotHooks().Select(s => s.Hook).ToArray());
        Assert.Empty(Opened(before));
    }

    [AvaloniaFact]
    public void UseOpenWindow_checks_its_arguments()
    {
        var ctx = new RenderContext();
        ctx.BeginRender(() => { });
        Assert.Throws<ArgumentNullException>(() => ctx.UseOpenWindow("k", null!, _ => TextBlock("k")));
        Assert.Throws<ArgumentNullException>(() => ctx.UseOpenWindow("k", "K", (Func<RenderContext, Element>)null!));
        Assert.Throws<ArgumentNullException>(() => ctx.UseOpenWindow("k", "K", (Func<Component>)null!));
    }

    // ── UseWindowDragMove ──

    [AvaloniaFact]
    public void UseWindowDragMove_starts_the_move_with_the_left_press_being_handled()
    {
        var window = NewWindow();
        var started = new List<(Window Window, PointerPressedEventArgs Press)>();
        var callbacks = new List<Action>();
        Action<int>? setCount = null;
        PointerPressedEventArgs? handled = null;
        Show(ctx =>
        {
            var (count, set) = ctx.UseState(0);
            setCount = set;
            var drag = ctx.UseWindowDragMove();
            callbacks.Add(drag);
            // The handle is at the top; the rest of the window is the window's.
            return VStack(
                Border(TextBlock($"drag {count}"))
                    .Background(global::Avalonia.Media.Brushes.Gray)
                    .OnPointerPressed((_, e) => { handled = e; drag(); }));
        }, window, host => host.DragMoveOverride = (w, e) => started.Add((w, e)));

        // Not during a press: nothing.
        callbacks[^1]();
        Assert.Empty(started);

        window.MouseDown(new Point(10, 10), MouseButton.Left);
        window.MouseUp(new Point(10, 10), MouseButton.Left);
        var (movedWindow, press) = Assert.Single(started);
        Assert.Same(window, movedWindow);
        Assert.Same(handled, press);

        // Another button doesn't move the window, and the press is over once it has been routed.
        window.MouseDown(new Point(10, 10), MouseButton.Right);
        window.MouseUp(new Point(10, 10), MouseButton.Right);
        callbacks[^1]();
        Assert.Single(started);

        // A left press handled by no one who calls it is over once routed: a later call starts nothing.
        window.MouseDown(new Point(10, 250), MouseButton.Left);
        window.MouseUp(new Point(10, 250), MouseButton.Left);
        callbacks[^1]();
        Assert.Single(started);

        // The same callback on every render.
        setCount!(1);
        Pump();
        Assert.True(callbacks.Count >= 2);
        Assert.All(callbacks, c => Assert.Same(callbacks[0], c));
    }

    [AvaloniaFact]
    public void UseWindowDragMove_forgets_a_press_whose_route_was_cut_short_once_the_button_is_up()
    {
        var window = NewWindow();
        int started = 0;
        Action? drag = null;
        Show(ctx =>
        {
            drag = ctx.UseWindowDragMove();
            return VStack(
                Border(TextBlock("broken"))
                    .Background(global::Avalonia.Media.Brushes.Gray)
                    .OnPointerPressed((_, _) => throw new InvalidOperationException("a handler's bug")));
        }, window, host => host.DragMoveOverride = (_, _) => started++);

        // The handler throws, so the press never reaches the window's own handler after it.
        Assert.ThrowsAny<Exception>(() => window.MouseDown(new Point(10, 10), MouseButton.Left));
        window.MouseUp(new Point(10, 10), MouseButton.Left);
        drag!();
        Assert.Equal(0, started);
    }

    [AvaloniaFact]
    public void UseWindowDragMove_outside_a_window_returns_a_callback_that_does_nothing()
    {
        Action? drag = null;
        var host = new TestHost(() => Component(ctx => { drag = ctx.UseWindowDragMove(); return TextBlock("x"); }));
        drag!();
        host.Unmount();
    }

    // ── UseWindowAspectRatio ──

    // A resize made by the user, as the platform reports one: headless has no window edges to drag, and Avalonia 12 keeps
    // the platform window's Resize(size, reason) internal, so it is called by reflection.
    private static void UserResize(Window window, double width, double height)
    {
        var impl = window.PlatformImpl!;
        var resize = impl.GetType().GetInterfaces()
            .Select(i => i.GetMethod("Resize", [typeof(Size), typeof(WindowResizeReason)]))
            .First(m => m is not null)!;
        resize.Invoke(impl, [new Size(width, height), WindowResizeReason.User]);
        Pump();
    }

    [AvaloniaFact]
    public void UseWindowAspectRatio_sizes_the_window_to_the_ratio_and_keeps_it_after_user_resizes()
    {
        var window = NewWindow(400, 300);
        Show(ctx => { ctx.UseWindowAspectRatio(2.0); return TextBlock("x"); }, window);
        // When it applies, the width stays.
        Assert.Equal(new Size(400, 200), window.ClientSize);

        // A user resize that changes the width more keeps the width; one that changes the height more keeps the height.
        UserResize(window, 600, 200);
        Assert.Equal(new Size(600, 300), window.ClientSize);
        UserResize(window, 600, 400);
        Assert.Equal(new Size(800, 400), window.ClientSize);

        // The app's own resizes are its business.
        window.Width = 500;
        Pump();
        Assert.Equal(new Size(500, 400), window.ClientSize);
    }

    [AvaloniaFact]
    public void UseWindowAspectRatio_last_mounted_wins_and_unmounting_restores_the_one_before()
    {
        var window = NewWindow(400, 300);
        Action<bool>? setInner = null;
        Action<double?>? setOuterRatio = null;
        var inner = Component(ctx => { ctx.UseWindowAspectRatio(1.0); return TextBlock("inner"); });
        Show(ctx =>
        {
            var (show, set) = ctx.UseState(false);
            var (ratio, setRatio) = ctx.UseState<double?>(2.0);
            setInner = set;
            setOuterRatio = setRatio;
            ctx.UseWindowAspectRatio(ratio);
            return show ? VStack(TextBlock("outer"), inner) : TextBlock("outer");
        }, window);
        Assert.Equal(new Size(400, 200), window.ClientSize);

        setInner!(true);
        Pump();
        Assert.Equal(new Size(400, 400), window.ClientSize);

        setInner(false);
        Pump();
        Assert.Equal(new Size(400, 200), window.ClientSize);
        Assert.Equal(1, AspectRatioLock.For(window).Count);

        // null lifts the lock: a user resize stays as it is.
        setOuterRatio!(null);
        Pump();
        UserResize(window, 500, 450);
        Assert.Equal(new Size(500, 450), window.ClientSize);
    }

    [AvaloniaFact]
    public void UseWindowAspectRatio_refuses_a_ratio_that_isnt_positive_and_finite()
    {
        foreach (var bad in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            var ctx = new RenderContext();
            ctx.BeginRender(() => { });
            Assert.Throws<ArgumentOutOfRangeException>(() => ctx.UseWindowAspectRatio(bad));
        }
    }

    [AvaloniaFact]
    public void UseWindowAspectRatio_leaves_a_maximized_window_alone()
    {
        var window = NewWindow(400, 300);
        window.WindowState = WindowState.Maximized;
        Show(ctx => { ctx.UseWindowAspectRatio(2.0); return TextBlock("x"); }, window);
        Assert.NotEqual(2.0, window.ClientSize.Width / window.ClientSize.Height, 3);
    }

    [AvaloniaFact]
    public void UseWindowAspectRatio_sizes_a_window_it_left_alone_when_the_window_is_back_to_normal()
    {
        var window = NewWindow(400, 300);
        window.WindowState = WindowState.Maximized;
        Show(ctx => { ctx.UseWindowAspectRatio(2.0); return TextBlock("x"); }, window);
        window.WindowState = WindowState.Normal;
        Pump();
        Assert.Equal(new Size(400, 200), window.ClientSize);
    }

    [AvaloniaFact]
    public void UseWindowAspectRatio_sizes_a_hidden_window_when_it_is_shown_again()
    {
        var window = NewWindow(400, 300);
        Action<double>? setRatio = null;
        Show(ctx =>
        {
            var (ratio, set) = ctx.UseState(2.0);
            setRatio = set;
            ctx.UseWindowAspectRatio(ratio);
            return TextBlock("x");
        }, window);
        Assert.Equal(new Size(400, 200), window.ClientSize);

        window.Hide();
        Pump();
        setRatio!(1.0);
        Pump();
        window.Show();
        Pump();
        Assert.Equal(new Size(400, 400), window.ClientSize);
    }

    // ── UseIsCovered ──

    [AvaloniaFact]
    public void UseIsCovered_is_true_while_the_window_is_minimized_or_hidden()
    {
        var window = NewWindow();
        int renders = 0;
        var host = Show(ctx => { renders++; return TextBlock(ctx.UseIsCovered().ToString()); }, window);
        string? Text() => TextOf(host.Child);
        Assert.Equal("False", Text());
        Assert.Equal(1, renders);

        window.WindowState = WindowState.Minimized;
        Pump();
        Assert.Equal("True", Text());
        window.WindowState = WindowState.Normal;
        Pump();
        Assert.Equal("False", Text());
        Assert.Equal(3, renders);

        // Maximizing changes nothing it reports, so it doesn't re-render.
        window.WindowState = WindowState.Maximized;
        Pump();
        Assert.Equal(3, renders);

        window.Hide();
        Pump();
        Assert.Equal("True", Text());
    }

    // ── Every hook ──

    [AvaloniaFact]
    public void Outside_a_window_the_hooks_return_upstreams_fallbacks()
    {
        IsotopeApp.UIDispatcher = null;
        string? seen = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var window = ctx.UseOpenWindow("none", "None", _ => TextBlock("x"));
            ctx.UseWindowAspectRatio(1.5);
            ctx.UseWindowDragMove()();
            seen = $"{window is null}|{ctx.UseIsCovered()}";
            return TextBlock(seen);
        }));
        Assert.Equal("True|False", seen);
        host.Unmount();
    }

    public static TheoryData<string> Hooks() => ["UseWindowDragMove", "UseWindowAspectRatio", "UseIsCovered"];

    private static void Call(RenderContext ctx, string hook)
    {
        switch (hook)
        {
            case "UseWindowDragMove": ctx.UseWindowDragMove(); break;
            case "UseWindowAspectRatio": ctx.UseWindowAspectRatio(1.5); break;
            case "UseIsCovered": ctx.UseIsCovered(); break;
            default: throw new ArgumentException(hook);
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Hooks))]
    public void A_window_hook_takes_the_same_slots_with_or_without_a_window_and_unsubscribes_on_unmount(string hook)
    {
        var bare = new RenderContext();
        bare.BeginRender(() => { });
        Call(bare, hook);
        var withoutWindow = bare.SnapshotHooks().Select(s => s.Hook).ToArray();

        var before = PlatformHookDiagnostics.LiveSubscriptions;
        RenderContext? hosted = null;
        var host = Show(ctx => { hosted = ctx; Call(ctx, hook); return TextBlock("x"); });
        Assert.Equal(withoutWindow, hosted!.SnapshotHooks().Select(s => s.Hook).ToArray());
        Assert.True(PlatformHookDiagnostics.LiveSubscriptions > before + 1, "the hook subscribed to nothing in its window");

        host.Dispose();
        Assert.Equal(before, PlatformHookDiagnostics.LiveSubscriptions);
    }

    [AvaloniaFact]
    public void A_host_moved_to_another_window_takes_its_aspect_ratio_lock_along()
    {
        var first = NewWindow(400, 300);
        var second = NewWindow(300, 300);
        var host = Show(ctx => { ctx.UseWindowAspectRatio(3.0); return TextBlock("x"); }, first);
        Assert.Equal(1, AspectRatioLock.For(first).Count);

        first.Content = null;
        second.Content = host;
        second.Show();
        Pump();
        Assert.Equal(0, AspectRatioLock.For(first).Count);
        Assert.Equal(1, AspectRatioLock.For(second).Count);
        Assert.Equal(new Size(300, 100), second.ClientSize);
    }

    // ── Class components ──

    private static readonly List<string> s_probe = new();

    private sealed class WindowProbe : Component
    {
        public override Element Render()
        {
            var opened = UseOpenWindow("probe", "Probe", _ => TextBlock("probe"));
            var other = UseOpenWindow("probe-component", "Probe component", () => new SettingsRoot());
            var drag = UseWindowDragMove();
            UseWindowAspectRatio(2.0);
            s_probe.Add($"{opened?.Title}|{other?.Title}|{drag is not null}|{UseIsCovered()}");
            return TextBlock("probe");
        }
    }

    [AvaloniaFact]
    public void A_class_component_has_the_window_hooks()
    {
        s_probe.Clear();
        var window = NewWindow(400, 300);
        Show(_ => new ComponentElement(typeof(WindowProbe)), window);
        Assert.Equal("Probe|Probe component|True|False", s_probe[^1]);
        Assert.Equal(new Size(400, 200), window.ClientSize);
    }

    // ── The guide's examples ──

    [AvaloniaFact]
    public void Guide_inspector_example_opens_its_window_and_closes_it_when_it_goes()
    {
        var before = IsotopeApp.Windows;
        Action<bool>? setShow = null;
        var host = Show(ctx =>
        {
            var (show, set) = ctx.UseState(true);
            setShow = set;
            return show ? Component(PlatformHookExamples.Inspector) : TextBlock("closed");
        });
        var inspector = Assert.Single(Opened(before));
        Assert.Equal("Inspector is open", TextOf(host.Child));
        Assert.Equal((320d, 240d), (inspector.Width, inspector.Height));

        setShow!(false);
        Pump();
        Assert.Empty(Opened(before));
    }

    [AvaloniaFact]
    public void Guide_player_example_moves_from_a_press_keeps_its_shape_and_pauses_when_minimized()
    {
        var window = NewWindow(640, 480);
        int moves = 0;
        var host = Show(PlatformHookExamples.Player, window, h => h.DragMoveOverride = (_, _) => moves++);
        Assert.Equal(new Size(640, 360), window.ClientSize);
        Pump();
        var title = host.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Now playing");
        window.MouseDown(title.TranslatePoint(new Point(2, 2), window)!.Value, MouseButton.Left);
        window.MouseUp(title.TranslatePoint(new Point(2, 2), window)!.Value, MouseButton.Left);
        Assert.Equal(1, moves);

        window.WindowState = WindowState.Minimized;
        Pump();
        Assert.Contains(host.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Paused while hidden");
    }
}
