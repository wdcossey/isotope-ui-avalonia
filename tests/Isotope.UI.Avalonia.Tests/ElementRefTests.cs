using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Isotope.UI.Input;
using Xunit;
using static Isotope.UI.Factories;
using FocusManager = Isotope.UI.Input.FocusManager;
using NavigationMethod = Avalonia.Input.NavigationMethod;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Element refs and mount callbacks (#157): <c>.Ref</c>, <c>UseElementRef</c>, <c>UseElementFocus</c>, <c>.OnMount</c>,
/// <c>.OnUnmount</c> and <c>FocusManager</c>, in upstream's order relative to children, effects and replacements.
/// </summary>
public sealed class ElementRefTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private TestHost Show(Func<Element> render)
    {
        var host = new TestHost(render);
        var w = new Window { Width = 400, Height = 300, Content = host.Root };
        _windows.Add(w);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return host;
    }

    // ── .Ref ────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_ref_holds_the_mounted_control_until_it_unmounts()
    {
        var box = new ElementRef();
        var host = new TestHost(() => VStack(TextBox("a").Ref(box)));

        Assert.Same(host.All<TextBox>().Single(), box.Current);

        host.Unmount();
        Assert.Null(box.Current);
    }

    [AvaloniaFact]
    public void A_typed_ref_gives_the_control_as_its_type()
    {
        var box = TypedElementRef.Create<TextBox>();
        var host = new TestHost(() => TextBox("a").Ref(box));

        TextBox current = box.Current!;
        Assert.Same(host.Root.Child, current);
        Assert.Same(current, ((ElementRef)box).Current);
    }

    [AvaloniaFact]
    public void A_ref_keeps_its_control_across_renders_and_skips()
    {
        var box = new ElementRef();
        var text = "a";
        var host = new TestHost(() => VStack(TextBox(text).Ref(box)));
        var control = box.Current;

        text = "b";
        host.Render(); // an update in place
        Assert.Same(control, box.Current);

        var skipped = host.Reconciler.DebugElementsSkipped;
        host.Render(); // the same element: skipped
        Assert.True(host.Reconciler.DebugElementsSkipped > skipped);
        Assert.Same(control, box.Current);
    }

    [AvaloniaFact]
    public void A_ref_moves_to_the_control_that_replaces_its_control()
    {
        var target = new ElementRef();
        var asButton = false;
        var host = new TestHost(() => VStack(asButton ? Button("b").Ref(target) : TextBox("a").Ref(target)));
        Assert.IsType<TextBox>(target.Current);

        asButton = true;
        host.Render();

        // In a child list the button mounted (taking the ref) before the text box unmounted, which left the ref alone.
        Assert.Same(host.All<Button>().Single(), target.Current);
        Assert.Empty(host.All<TextBox>());
    }

    [AvaloniaFact]
    public void A_ref_follows_a_keyed_move_without_a_remount()
    {
        var a = new ElementRef();
        var mounts = 0;
        var unmounts = 0;
        string[] keys = ["a", "b", "c"];
        var host = new TestHost(() => VStack(keys.Select(k => k == "a"
            ? TextBox(k).Ref(a).OnMount(_ => mounts++).OnUnmount(_ => unmounts++).WithKey(k)
            : (Element)TextBox(k).WithKey(k)).ToArray()));
        var control = a.Current;

        keys = ["c", "b", "a"];
        host.Render();

        Assert.Same(control, a.Current);
        Assert.Same(control, host.All<TextBox>()[2]);
        Assert.Equal((1, 0), (mounts, unmounts));
    }

    [AvaloniaFact]
    public void A_ref_the_element_swaps_or_drops_is_cleared()
    {
        var first = new ElementRef();
        var second = new ElementRef();
        ElementRef? current = first;
        var host = new TestHost(() => current is null ? TextBox("a") : TextBox("a").Ref(current));
        var control = host.Root.Child;
        Assert.Same(control, first.Current);

        current = second;
        host.Render();
        Assert.Null(first.Current);
        Assert.Same(control, second.Current);

        current = null;
        host.Render();
        Assert.Null(second.Current);
    }

    [AvaloniaFact]
    public void A_ref_on_a_removed_child_is_cleared()
    {
        var box = new ElementRef();
        var show = true;
        var host = new TestHost(() => VStack(TextBlock("x"), When(show, () => TextBox("a").Ref(box))));
        Assert.NotNull(box.Current);

        show = false;
        host.Render();
        Assert.Null(box.Current);
    }

    [AvaloniaFact]
    public void A_ref_on_a_panel_with_chrome_holds_the_panel()
    {
        // #49: a stack with padding is mounted inside a border that has it; the ref holds the element's own control.
        var stack = TypedElementRef.Create<StackPanel>();
        var host = new TestHost(() => VStack(TextBlock("a")).Padding(4).Ref(stack));

        Assert.IsAssignableFrom<Decorator>(host.Root.Child);
        Assert.NotNull(stack.Current);
        Assert.Same(stack.Current, ((Decorator)host.Root.Child!).Child);

        host.Unmount();
        Assert.Null(stack.Current);
    }

    [AvaloniaFact]
    public void A_ref_shared_by_two_elements_is_cleared_only_by_the_control_it_holds()
    {
        // The last control written keeps the ref; the other one unmounting leaves it alone.
        var shared = new ElementRef();
        var both = true;
        var host = new TestHost(() => VStack(both ? TextBox("a").Ref(shared) : TextBlock("gone"), Button("b").Ref(shared)));
        Assert.IsType<Button>(shared.Current);

        both = false;
        host.Render();
        Assert.IsType<Button>(shared.Current);
    }

    [AvaloniaFact]
    public void A_typed_ref_on_a_control_of_another_type_is_null_and_fails_a_debug_build()
    {
        // Debug.Fail goes to the trace listeners; the default one would end the process.
        var listeners = Trace.Listeners.Cast<TraceListener>().ToArray();
        var failures = new RecordingListener();
        Trace.Listeners.Clear();
        Trace.Listeners.Add(failures);
        try
        {
            var button = TypedElementRef.Create<Button>();
            var host = new TestHost(() => TextBox("a").Ref(button));

            Assert.Null(button.Current);
            Assert.Same(host.Root.Child, ((ElementRef)button).Current);
#if DEBUG
            Assert.Equal("ElementRef<Button> attached to a TextBox. Use ElementRef<TextBox> or untyped ElementRef.", Assert.Single(failures.Messages));
#else
            Assert.Empty(failures.Messages);
#endif
        }
        finally
        {
            Trace.Listeners.Clear();
            Trace.Listeners.AddRange(listeners);
        }
    }

    private sealed class RecordingListener : TraceListener
    {
        public List<string?> Messages { get; } = new();
        public override void Fail(string? message, string? detailMessage) => Messages.Add(message);
        public override void Write(string? message) { }
        public override void WriteLine(string? message) { }
    }

    [AvaloniaFact]
    public void UseElementRef_gives_the_same_ref_on_every_render()
    {
        var refs = new List<ElementRef<TextBox>>();
        var text = "a";
        var host = new TestHost(() => Component(ctx =>
        {
            var box = ctx.UseElementRef<TextBox>();
            refs.Add(box);
            return TextBox(text).Ref(box);
        }));

        text = "b";
        host.Render();

        Assert.Equal(2, refs.Count);
        Assert.Same(refs[0], refs[1]);
        Assert.Same(host.All<TextBox>().Single(), refs[1].Current);
    }

    // ── .OnMount and .OnUnmount ─────────────────────────────────────────

    [AvaloniaFact]
    public void OnMount_and_OnUnmount_run_once_each_with_the_control()
    {
        var log = new List<(string, Control)>();
        var text = "a";
        var host = new TestHost(() => TextBox(text).OnMount(c => log.Add(("mount", c))).OnUnmount(c => log.Add(("unmount", c))));
        var control = host.Root.Child!;

        text = "b";
        host.Render();
        host.Render();
        Assert.Equal([("mount", control)], log);

        host.Unmount();
        Assert.Equal([("mount", control), ("unmount", control)], log);
    }

    [AvaloniaFact]
    public void Mount_callbacks_run_in_upstreams_order_around_children_and_effects()
    {
        // Mount: a component's effects run after its render and before its output mounts; a control's .OnMount runs after
        // its children's. Unmount: a control's .OnUnmount runs before its component's cleanups and before its children's.
        var log = new List<string>();
        var parent = new ElementRef();
        var host = new TestHost(() => Component(ctx =>
            {
                ctx.UseEffect(() =>
                {
                    log.Add("effect");
                    return () => log.Add("cleanup");
                }, Array.Empty<object>());
                return VStack(TextBlock("child").OnMount(_ => log.Add("child mount")).OnUnmount(_ => log.Add("child unmount")))
                    .Ref(parent)
                    .OnMount(c => log.Add("stack mount, ref " + (ReferenceEquals(parent.Current, c) ? "set" : "not set")))
                    .OnUnmount(c => log.Add("stack unmount, ref " + (parent.Current is null ? "cleared" : "set")));
            })
            .OnMount(_ => log.Add("component mount"))
            .OnUnmount(_ => log.Add("component unmount")));

        Assert.Equal(["effect", "child mount", "stack mount, ref set", "component mount"], log);

        log.Clear();
        host.Unmount();
        Assert.Equal(["component unmount", "cleanup", "stack unmount, ref cleared", "child unmount"], log);
    }

    [AvaloniaFact]
    public void A_replacement_mounts_after_the_control_it_replaces_unmounts()
    {
        var log = new List<string>();
        var asButton = false;
        var host = new TestHost(() => asButton
            ? Button("b").OnMount(_ => log.Add("button mount")).OnUnmount(_ => log.Add("button unmount"))
            : TextBox("a").OnMount(_ => log.Add("box mount")).OnUnmount(_ => log.Add("box unmount")));

        asButton = true;
        host.Render();

        // As upstream's single slot (#284); a child list mounts the replacement first, as upstream's does.
        Assert.Equal(["box mount", "box unmount", "button mount"], log);
    }

    [AvaloniaFact]
    public void The_latest_OnUnmount_runs_and_a_dropped_one_doesnt()
    {
        var log = new List<string>();
        string? name = "first";
        var host = new TestHost(() =>
        {
            var n = name; // each render's delegate captures its own value
            return n is null ? TextBox("a") : TextBox("a").OnUnmount(_ => log.Add(n));
        });

        name = "second";
        host.Render();
        host.Unmount();
        Assert.Equal(["second"], log);

        log.Clear();
        name = "third";
        host.Render();
        name = null;
        host.Render();
        host.Unmount();
        Assert.Empty(log);
    }

    private void Logged(Control control) => _unmountLog.Add(control);

    private readonly List<Control> _unmountLog = new();

    [AvaloniaFact]
    public void A_dropped_OnUnmount_doesnt_run_after_a_render_that_gave_an_equal_delegate()
    {
        // A method group makes a new delegate each render, equal by value to the last (the same method and target): as
        // upstream's, the modifier compares it by reference, so that render records it and a later drop finds it.
        var on = true;
        var host = new TestHost(() => VStack(on ? TextBox("a").OnUnmount(Logged) : TextBox("a")));

        host.Render();
        on = false;
        host.Render();
        host.Unmount();

        Assert.Empty(_unmountLog);
    }

    [AvaloniaFact]
    public void A_control_a_handler_remounts_runs_OnMount_once()
    {
        // Upstream's #919 defence: an update that finds a control of another type mounts the element afresh (through
        // Mount, which runs its .OnMount); the update doesn't run it again. A wrapper's mount action, which Mount doesn't
        // see, runs once too.
        var mounts = new List<string>();
        var host = new TestHost(() => Button("b"));
        var foreign = host.Root.Child!;
        var target = new ElementRef();

        var updated = host.Reconciler.UpdateChildTracked(TextBox("a"), TextBox("b").OnMount(_ => mounts.Add("own")).Ref(target),
            foreign, () => { }, out _);
        var wrapped = host.Reconciler.UpdateChildTracked(TextBox("a"),
            new ModifiedElement(TextBox("b"), new ElementModifiers { OnMountAction = _ => mounts.Add("wrapper") }), foreign, () => { }, out _);

        Assert.IsType<TextBox>(updated);
        Assert.Same(updated, target.Current);
        Assert.IsType<TextBox>(wrapped);
        Assert.Equal(["own", "wrapper"], mounts);
    }

    [AvaloniaFact]
    public void OnMount_runs_before_the_control_is_in_its_parent()
    {
        // As upstream's: the control's modifiers, .OnMount last, are applied before the parent puts it in its slot.
        bool? attached = null;
        var show = false;
        var host = Show(() => VStack(TextBlock("x"), When(show, () => TextBox("a").OnMount(c => attached = c.Parent is not null))));

        show = true;
        host.Render();

        Assert.False(attached);
    }

    [AvaloniaFact]
    public void A_throwing_OnMount_leaves_the_ref_empty()
    {
        // A mount outside any pass: nothing tears the control down afterwards, so the ref mustn't keep it.
        var box = new ElementRef();
        var reconciler = new Reconciler();

        Assert.Throws<InvalidOperationException>(() =>
            reconciler.Mount(TextBox("a").Ref(box).OnMount(_ => throw new InvalidOperationException("boom")), () => { }));

        Assert.Null(box.Current);
    }

    [AvaloniaFact]
    public void OnMountAdd_and_OnUnmountAdd_run_after_the_ones_already_there()
    {
        var log = new List<string>();
        var host = new TestHost(() => TextBox("a")
            .OnMount(_ => log.Add("mount 1")).OnMountAdd(_ => log.Add("mount 2"))
            .OnUnmount(_ => log.Add("unmount 1")).OnUnmountAdd(_ => log.Add("unmount 2")));

        host.Unmount();
        Assert.Equal(["mount 1", "mount 2", "unmount 1", "unmount 2"], log);
    }

    [AvaloniaFact]
    public void A_throwing_OnUnmount_in_an_isolated_teardown_is_reported_and_the_rest_unmounts()
    {
        var failures = new List<Exception>();
        var cleaned = false;
        var box = new ElementRef();
        var host = new TestHost(() => VStack(
            TextBlock("a").OnUnmount(_ => throw new InvalidOperationException("boom")),
            Component(ctx =>
            {
                ctx.UseEffect(() => () => cleaned = true, Array.Empty<object>());
                return TextBox("b").Ref(box);
            })));

        using (host.Reconciler.IsolateUnmountCleanupFailures(failures.Add))
            host.Unmount();

        Assert.Equal("boom", Assert.Single(failures).Message);
        Assert.True(cleaned);
        Assert.Null(box.Current);
    }

    [AvaloniaFact]
    public void A_wrapper_merges_the_ref_and_callbacks_onto_its_control()
    {
        var box = new ElementRef();
        var mounted = 0;
        var host = new TestHost(() => new ModifiedElement(TextBox("a"), new ElementModifiers { Ref = box, OnMountAction = _ => mounted++ }));

        Assert.Same(host.Root.Child, box.Current);
        Assert.Equal(1, mounted);
    }

    // ── Equality: what lets an element skip ─────────────────────────────

    [Fact]
    public void Modifiers_ignore_OnMount_and_compare_the_ref_and_OnUnmount()
    {
        Action<Control> mount1 = _ => { }, mount2 = _ => { };
        var r = new ElementRef();
        var target = new object();
        Action<Control> Unmount(object t) => _ => GC.KeepAlive(t);

        Assert.Equal(new ElementModifiers { OnMountAction = mount1 }, new ElementModifiers { OnMountAction = mount2 });
        Assert.Equal(new ElementModifiers { OnMountAction = mount1 }, new ElementModifiers());
        Assert.Equal(new ElementModifiers { Ref = r }, new ElementModifiers { Ref = r });
        Assert.NotEqual(new ElementModifiers { Ref = r }, new ElementModifiers { Ref = new ElementRef() });
        Assert.NotEqual(new ElementModifiers { OnUnmountAction = Unmount(target) }, new ElementModifiers { OnUnmountAction = Unmount(new object()) });
        // By reference, as upstream's: two delegates of one method on one target are equal as values, not here.
        Action<Control> a = Logged, b = Logged;
        Assert.Equal(a, b);
        Assert.NotEqual(new ElementModifiers { OnUnmountAction = a }, new ElementModifiers { OnUnmountAction = b });
        Assert.Equal(new ElementModifiers { OnUnmountAction = a }, new ElementModifiers { OnUnmountAction = a });
        Assert.Same(mount1, new ElementModifiers { OnMountAction = mount1 }.OnMountAction);
    }

    [AvaloniaFact]
    public void An_element_with_a_new_OnMount_closure_each_render_still_skips()
    {
        var renders = 0;
        var host = new TestHost(() =>
        {
            var render = renders++; // a closure of its own each render, unequal to the last
            return VStack(TextBox("a").OnMount(_ => GC.KeepAlive(render)));
        });
        var skipped = host.Reconciler.DebugElementsSkipped;

        host.Render();

        Assert.True(host.Reconciler.DebugElementsSkipped > skipped);
    }

    [Fact]
    public void Merge_carries_the_ref_and_callbacks()
    {
        var r = new ElementRef();
        Action<Control> mount = _ => { }, unmount = _ => { };
        var merged = new ElementModifiers { Ref = r, OnMountAction = mount, OnUnmountAction = unmount }.Merge(new ElementModifiers { Width = 3 });

        Assert.Same(r, merged.Ref);
        Assert.Same(mount, merged.OnMountAction);
        Assert.Same(unmount, merged.OnUnmountAction);
    }

    // ── FocusManager ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void FocusManager_focuses_the_refs_control_in_a_window()
    {
        var box = TypedElementRef.Create<TextBox>();
        Show(() => VStack(Button("first"), TextBox("a").Ref(box)));

        Assert.True(FocusManager.Focus(box));

        Assert.True(box.Current!.IsFocused);
        Assert.Same(box.Current, TopLevel.GetTopLevel(box.Current)!.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public async Task FocusAsync_has_focused_the_control_when_it_returns()
    {
        var box = TypedElementRef.Create<TextBox>();
        Show(() => TextBox("a").Ref(box));

        var task = FocusManager.FocusAsync(box);

        Assert.True(task.IsCompleted);
        Assert.True(await task);
        Assert.True(box.Current!.IsFocused);
    }

    [AvaloniaFact]
    public void FocusManager_says_false_for_a_control_that_cant_take_focus()
    {
        var empty = new ElementRef();
        var text = new ElementRef();
        var disabled = new ElementRef();
        var hidden = new ElementRef();
        Show(() => VStack(
            TextBlock("not focusable").Ref(text),
            TextBox("off").IsEnabled(false).Ref(disabled),
            TextBox("hidden").IsVisible(false).Ref(hidden)));
        var detached = new ElementRef();
        new TestHost(() => TextBox("in no window").Ref(detached));

        Assert.False(FocusManager.Focus(empty));
        Assert.False(FocusManager.Focus(null!));
        Assert.False(FocusManager.Focus(text));
        Assert.False(FocusManager.Focus(disabled));
        Assert.False(FocusManager.Focus(hidden));
        Assert.False(FocusManager.Focus(detached));
    }

    [AvaloniaFact]
    public void FocusManager_passes_the_navigation_method()
    {
        // WinUI's FocusState.Programmatic is Avalonia's NavigationMethod.Unspecified, the default: no focus rectangle.
        // Keyboard is Tab, which shows it (Avalonia's :focus-visible).
        var first = TypedElementRef.Create<TextBox>();
        var second = TypedElementRef.Create<TextBox>();
        Show(() => VStack(TextBox("a").Ref(first), TextBox("b").Ref(second)));

        Assert.True(FocusManager.Focus(first));
        Assert.True(first.Current!.IsFocused);
        Assert.DoesNotContain(":focus-visible", first.Current.Classes);

        Assert.True(FocusManager.Focus(second, NavigationMethod.Tab));
        Assert.True(second.Current!.IsFocused);
        Assert.Contains(":focus-visible", second.Current.Classes);
    }

    [AvaloniaFact]
    public void UseElementFocus_focuses_after_the_pass_so_a_first_render_effect_can_ask()
    {
        // A component's effects run before its output mounts, so on the first render the ref is still null there:
        // RequestFocus posts the focus to the dispatcher, which runs it after the pass.
        ElementRef? seen = null;
        Control? inEffect = null;
        var host = Show(() => Component(ctx =>
        {
            var (input, requestFocus) = ctx.UseElementFocus();
            seen = input;
            ctx.UseEffect(() =>
            {
                inEffect = input.Current;
                requestFocus();
            }, Array.Empty<object>());
            return VStack(Button("first"), TextBox("a").Ref(input));
        }));

        Assert.Null(inEffect);
        Assert.True(host.All<TextBox>().Single().IsFocused);
        Assert.Same(host.All<TextBox>().Single(), seen!.Current);
    }
}
