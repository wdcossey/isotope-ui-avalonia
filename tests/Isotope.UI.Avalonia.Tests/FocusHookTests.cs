using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Xunit;
using static Isotope.UI.Factories;
// Avalonia.Input has a FocusManager too: this file's is UseFocus's.
using FocusManager = Isotope.UI.Hooks.FocusManager;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Reactor's focus hooks on Avalonia (#230): <c>UseFocus</c>, a focus order over named fields (upstream's file, compiled),
/// and <c>UseFocusTrap</c>, which keeps the focus inside a container while it is active (upstream's file on Avalonia's
/// LosingFocus, with Tab cycling inside the container as upstream's docs say). Headless, with real Tab presses.
/// </summary>
public sealed class FocusHookTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private (TestHost Host, Window Window) Show(Func<Element> render)
    {
        var host = new TestHost(render);
        var w = new Window { Width = 400, Height = 400, Content = host.Root };
        _windows.Add(w);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (host, w);
    }

    private static void Tab(Window window, bool shift = false)
    {
        var modifiers = shift ? RawInputModifiers.Shift : RawInputModifiers.None;
        window.KeyPressQwerty(PhysicalKey.Tab, modifiers);
        window.KeyReleaseQwerty(PhysicalKey.Tab, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static object? Focused(Window window) => window.FocusManager!.GetFocusedElement();

    private static Button Labelled(TestHost host, string label) => host.All<Button>().Single(b => Equals(b.Content, label));

    private static TextBox Watermarked(TestHost host, string placeholder) =>
        host.All<TextBox>().Single(t => t.PlaceholderText == placeholder);

    // ── UseFocus ────────────────────────────────────────────────────────

    // Three text boxes registered in order a, b, c; the manager is captured for the test to drive.
    private (TestHost Host, Window Window, FocusManager Fields) ShowForm(string? autoFocus = null)
    {
        FocusManager? fields = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            fields = ctx.UseFocus();
            return VStack(
                Button("before"),
                TextBox("", placeholderText: "a").Focus(fields, "a", autoFocus: autoFocus == "a"),
                TextBox("", placeholderText: "b").Focus(fields, "b", autoFocus: autoFocus == "b"),
                TextBox("", placeholderText: "c").Focus(fields, "c", autoFocus: autoFocus == "c"));
        }));
        return (host, window, fields!);
    }

    [AvaloniaFact]
    public void FocusField_focuses_the_text_box_registered_under_that_name()
    {
        var (host, window, fields) = ShowForm();

        fields.FocusField("b");

        Assert.Same(Watermarked(host, "b"), Focused(window));
        Assert.Equal(new[] { "a", "b", "c" }, fields.Fields);
    }

    [AvaloniaFact]
    public void FocusNext_and_FocusPrevious_follow_the_registration_order()
    {
        var (host, window, fields) = ShowForm();

        fields.FocusNext(null);
        Assert.Same(Watermarked(host, "a"), Focused(window));
        fields.FocusNext("a");
        Assert.Same(Watermarked(host, "b"), Focused(window));
        fields.FocusPrevious("c");
        Assert.Same(Watermarked(host, "b"), Focused(window));
        fields.FocusPrevious(null);
        Assert.Same(Watermarked(host, "c"), Focused(window));
        // Nothing before the first field: the focus stays.
        fields.FocusField("a");
        fields.FocusPrevious("a");
        Assert.Same(Watermarked(host, "a"), Focused(window));
    }

    [AvaloniaFact]
    public void FocusNext_from_the_last_field_submits_and_leaves_the_focus()
    {
        var (host, window, fields) = ShowForm();
        int submitted = 0;
        fields.SetSubmitHandler(() => submitted++);
        fields.FocusField("c");

        fields.FocusNext("c");

        Assert.Equal(1, submitted);
        Assert.Same(Watermarked(host, "c"), Focused(window));
    }

    [AvaloniaFact]
    public void FocusFirst_focuses_the_first_listed_name_that_is_a_field()
    {
        var (host, window, fields) = ShowForm();

        // As with a validation context's invalid fields: a name with no field is passed over.
        fields.FocusFirst(["unknown", "c", "a"]);

        Assert.Same(Watermarked(host, "c"), Focused(window));
    }

    [AvaloniaFact]
    public void AutoFocus_focuses_the_field_once_it_is_in_the_window_and_not_on_later_renders()
    {
        var (host, window, fields) = ShowForm(autoFocus: "b");

        Assert.Same(Watermarked(host, "b"), Focused(window));

        // A later render doesn't take the focus back.
        fields.FocusField("a");
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(Watermarked(host, "a"), Focused(window));
    }

    [AvaloniaFact]
    public void AutoFocus_focuses_a_field_that_mounts_after_the_first_render()
    {
        Action<bool>? setShown = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            var fields = ctx.UseFocus();
            var (shown, set) = ctx.UseState(false);
            setShown = set;
            return VStack(
                Button("before"),
                shown ? TextBox("", placeholderText: "late").Focus(fields, "late", autoFocus: true) : TextBlock("not yet"));
        }));
        Labelled(host, "before").Focus();

        setShown!(true);
        host.Flush();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(Watermarked(host, "late"), Focused(window));
    }

    [AvaloniaFact]
    public void A_field_replaced_by_a_new_control_is_focused_as_the_new_one()
    {
        // The manager is told the field's control on every mount and update (upstream's .Set), so a field whose control
        // is replaced (here by a key change) is focused as its new control.
        FocusManager? fields = null;
        Action<int>? setVersion = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            fields = ctx.UseFocus();
            var (version, set) = ctx.UseState(1);
            setVersion = set;
            return VStack(TextBox("", placeholderText: $"v{version}").Focus(fields, "name") with { Key = $"v{version}" });
        }));
        var first = Watermarked(host, "v1");

        setVersion!(2);
        host.Flush();
        fields!.FocusField("name");

        var second = Watermarked(host, "v2");
        Assert.NotSame(first, second);
        Assert.Same(second, Focused(window));
    }

    [AvaloniaFact]
    public void Focus_registers_a_NumericUpDown_too()
    {
        FocusManager? fields = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            fields = ctx.UseFocus();
            return VStack(Button("before"), NumericUpDown(1).Focus(fields, "count", autoFocus: true));
        }));
        var spinner = host.All<NumericUpDown>().Single();

        Assert.True(spinner.IsKeyboardFocusWithin);
        Labelled(host, "before").Focus();
        fields!.FocusField("count");
        Assert.True(spinner.IsKeyboardFocusWithin);
    }

    [AvaloniaFact]
    public void A_class_component_gets_the_same_manager_on_every_render()
    {
        FocusForm.Managers.Clear();
        var (host, window) = Show(() => Component<FocusForm>());

        FocusForm.Rerender!(1);
        host.Flush();
        FocusForm.Managers[^1].FocusField("only");

        Assert.Equal(2, FocusForm.Managers.Count);
        Assert.Same(FocusForm.Managers[0], FocusForm.Managers[1]);
        Assert.Same(host.All<TextBox>().Single(), Focused(window));
    }

    private sealed class FocusForm : Component
    {
        [ThreadStatic] private static List<FocusManager>? t_managers;
        public static List<FocusManager> Managers => t_managers ??= new();
        [ThreadStatic] public static Action<int>? Rerender;

        public override Element Render()
        {
            var fields = this.UseFocus();
            var (_, set) = UseState(0);
            Rerender = set;
            Managers.Add(fields);
            return TextBox("").Focus(fields, "only");
        }
    }

    // ── UseFocusTrap ────────────────────────────────────────────────────

    // Buttons "out 1", then a trapped panel of "in 1", "in 2" (inside a border of its own) and "in 3", then "out 2".
    private (TestHost Host, Window Window, Action<bool> SetActive, FocusTrapHandle Trap) ShowTrap(bool active)
    {
        Action<bool>? setActive = null;
        FocusTrapHandle? trap = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            var (isActive, set) = ctx.UseState(active);
            setActive = set;
            trap = ctx.UseFocusTrap(isActive);
            return VStack(
                Button("out 1"),
                VStack(Button("in 1"), Border(Button("in 2")), Button("in 3")).FocusTrap(trap),
                Button("out 2"));
        }));
        return (host, window, v => { setActive!(v); host.Flush(); Dispatcher.UIThread.RunJobs(); }, trap!);
    }

    private static StackPanel TrapPanel(TestHost host) => (StackPanel)Labelled(host, "in 1").GetVisualParent()!;

    [AvaloniaFact]
    public void An_active_trap_cycles_Tab_and_Shift_Tab_inside_its_container()
    {
        var (host, window, _, _) = ShowTrap(active: true);
        Labelled(host, "in 3").Focus();

        Tab(window);
        Assert.Same(Labelled(host, "in 1"), Focused(window));
        Tab(window);
        Assert.Same(Labelled(host, "in 2"), Focused(window));
        Tab(window, shift: true);
        Assert.Same(Labelled(host, "in 1"), Focused(window));
        Tab(window, shift: true);
        Assert.Same(Labelled(host, "in 3"), Focused(window));
    }

    [AvaloniaFact]
    public void An_inactive_trap_lets_Tab_leave_and_leaves_the_container_as_it_was()
    {
        var (host, window, _, trap) = ShowTrap(active: false);
        Labelled(host, "in 3").Focus();

        Tab(window);

        Assert.False(trap.IsActive);
        Assert.Same(Labelled(host, "out 2"), Focused(window));
        Assert.False(TrapPanel(host).IsSet(KeyboardNavigation.TabNavigationProperty));
    }

    [AvaloniaFact]
    public void An_active_trap_refuses_the_focus_to_a_control_outside_it()
    {
        var (host, window, _, _) = ShowTrap(active: true);
        Labelled(host, "in 2").Focus();

        // Programmatic focus, and a click, which focuses the control it presses.
        Assert.False(Labelled(host, "out 1").Focus());
        Assert.Same(Labelled(host, "in 2"), Focused(window));
        var outside = Labelled(host, "out 2");
        var centre = outside.TranslatePoint(new Point(outside.Bounds.Width / 2, outside.Bounds.Height / 2), window)!.Value;
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(Labelled(host, "in 2"), Focused(window));
    }

    [AvaloniaFact]
    public void A_trap_does_not_pull_in_the_focus_from_outside_until_it_arrives()
    {
        // As upstream's: activating a trap doesn't move the focus; Tab moves it in, and then it stays.
        var (host, window, setActive, _) = ShowTrap(active: false);
        Labelled(host, "out 1").Focus();

        setActive(true);
        Assert.Same(Labelled(host, "out 1"), Focused(window));
        Tab(window);
        Assert.Same(Labelled(host, "in 1"), Focused(window));
        Tab(window, shift: true);
        Assert.Same(Labelled(host, "in 3"), Focused(window));
    }

    [AvaloniaFact]
    public void Releasing_the_trap_lets_the_focus_leave_and_puts_the_containers_Tab_navigation_back()
    {
        var (host, window, setActive, trap) = ShowTrap(active: false);
        var panel = TrapPanel(host);
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Contained);

        setActive(true);
        Assert.True(trap.IsActive);
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(panel));
        // One the app sets while the trap holds the container takes effect when it lets go.
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Continue);
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(panel));
        setActive(false);

        Assert.Equal(KeyboardNavigationMode.Continue, KeyboardNavigation.GetTabNavigation(panel));
        Labelled(host, "in 3").Focus();
        Tab(window);
        Assert.Same(Labelled(host, "out 2"), Focused(window));
        Assert.True(Labelled(host, "out 1").Focus());
    }

    [AvaloniaFact]
    public void An_inactive_trap_that_moves_to_another_container_leaves_the_active_ones_alone()
    {
        // The inactive handle detaches from the shared container when its .FocusTrap mounts elsewhere: that mustn't end the
        // active trap's Tab cycling there.
        Action<bool>? setMoved = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            var (moved, set) = ctx.UseState(false);
            setMoved = set;
            var active = ctx.UseFocusTrap(true);
            var idle = ctx.UseFocusTrap(false);
            var shared = VStack(Button("in 1"), Button("in 2")).FocusTrap(active);
            return VStack(
                moved ? shared : shared.FocusTrap(idle),
                moved ? VStack(Button("elsewhere")).FocusTrap(idle) : TextBlock("not yet"));
        }));
        var panel = TrapPanel(host);

        setMoved!(true);
        host.Flush();

        Assert.Same(panel, TrapPanel(host));
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(panel));
        Labelled(host, "in 2").Focus();
        Tab(window);
        Assert.Same(Labelled(host, "in 1"), Focused(window));
    }

    [AvaloniaFact]
    public void A_trap_whose_container_is_hidden_with_an_ancestor_holds_nothing()
    {
        // Upstream's gate against a hidden container wedging the keyboard, for a container hidden by an ancestor.
        Action<bool>? setShown = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            var trap = ctx.UseFocusTrap(true);
            var (shown, set) = ctx.UseState(true);
            setShown = set;
            return VStack(
                Button("out 1"),
                Border(VStack(Button("in 1"), Button("in 2")).FocusTrap(trap)).IsVisible(shown));
        }));
        Labelled(host, "in 2").Focus();

        setShown!(false);
        host.Flush();
        Dispatcher.UIThread.RunJobs();

        Assert.True(Labelled(host, "out 1").Focus());
        Assert.Same(Labelled(host, "out 1"), Focused(window));
    }

    [AvaloniaFact]
    public void A_trap_on_a_popups_content_keeps_the_focus_in_the_popup()
    {
        // Upstream's guide pairs a Popup with a trap on its content, for a popup that behaves modally. (Tab cycles in a
        // popup by itself.)
        Button? close = null, ok = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            var trap = ctx.UseFocusTrap(true);
            return VStack(
                Button("page"),
                Popup(Border(VStack(
                        Button("Close").OnMount(c => close = (Button)c),
                        Button("OK").OnMount(c => ok = (Button)c))).FocusTrap(trap),
                    isOpen: true));
        }));
        Dispatcher.UIThread.RunJobs();
        Assert.True(ok!.Focus());

        Tab(window);
        Assert.Same(close, Focused(window));
        Tab(window, shift: true);
        Assert.Same(ok, Focused(window));
        // Headless popups are overlay popups, in the window's own focus: the trap holds the focus there too.
        Assert.Same(window, TopLevel.GetTopLevel(ok));
        Assert.False(Labelled(host, "page").Focus());
    }

    [AvaloniaFact]
    public void Nested_traps_keep_the_focus_in_the_inner_one_until_it_is_released()
    {
        Action<bool>? setInner = null;
        var (host, window) = Show(() => Component(ctx =>
        {
            var (innerActive, set) = ctx.UseState(true);
            setInner = set;
            var outer = ctx.UseFocusTrap(true);
            var inner = ctx.UseFocusTrap(innerActive);
            return VStack(
                Button("page"),
                VStack(
                    Button("o 1"),
                    VStack(Button("i 1"), Button("i 2")).FocusTrap(inner),
                    Button("o 2")).FocusTrap(outer));
        }));
        Labelled(host, "i 2").Focus();

        Tab(window);
        Assert.Same(Labelled(host, "i 1"), Focused(window));
        Assert.False(Labelled(host, "o 1").Focus());

        setInner!(false);
        host.Flush();
        Labelled(host, "i 2").Focus();
        Tab(window);
        Assert.Same(Labelled(host, "o 2"), Focused(window));
        Tab(window);
        Assert.Same(Labelled(host, "o 1"), Focused(window));
        Assert.False(Labelled(host, "page").Focus());
    }

    [AvaloniaFact]
    public void Two_traps_on_one_container_put_it_back_only_when_both_are_released()
    {
        Action<bool>? setFirst = null, setSecond = null;
        var (host, _) = Show(() => Component(ctx =>
        {
            var (first, set1) = ctx.UseState(true);
            var (second, set2) = ctx.UseState(true);
            setFirst = set1;
            setSecond = set2;
            var a = ctx.UseFocusTrap(first);
            var b = ctx.UseFocusTrap(second);
            return VStack(Button("in 1")).FocusTrap(a).FocusTrap(b);
        }));
        var panel = (StackPanel)Labelled(host, "in 1").GetVisualParent()!;
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(panel));

        setFirst!(false);
        host.Flush();
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(panel));
        setSecond!(false);
        host.Flush();
        Assert.False(panel.IsSet(KeyboardNavigation.TabNavigationProperty));
    }

    [AvaloniaFact]
    public void UseFocusTrap_returns_the_same_handle_on_every_render_and_follows_isActive()
    {
        var handles = new List<FocusTrapHandle>();
        Action<bool>? setActive = null;
        var (host, _) = Show(() => Component(ctx =>
        {
            var (active, set) = ctx.UseState(false);
            setActive = set;
            var trap = ctx.UseFocusTrap(active);
            handles.Add(trap);
            return VStack(Button("in 1")).FocusTrap(trap);
        }));
        Assert.False(handles[0].IsActive);

        setActive!(true);
        host.Flush();

        Assert.Equal(2, handles.Count);
        Assert.Same(handles[0], handles[1]);
        Assert.True(handles[1].IsActive);
        Assert.Same(Labelled(host, "in 1").GetVisualParent(), handles[1].Container);
    }
}
