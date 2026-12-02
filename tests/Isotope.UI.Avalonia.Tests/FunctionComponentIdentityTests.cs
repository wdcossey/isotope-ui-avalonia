using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// #282: a function component is its render function's method. Another function in the same slot mounts afresh, with its
/// own hooks (upstream matches by position and key only, and ran the second function on the first one's hook state); a
/// lambda created on each render is the same method, so it keeps its state.
/// </summary>
public class FunctionComponentIdentityTests
{
    private delegate Element Page(RenderContext ctx);

    private readonly List<string> _log = [];
    private Action<string>? _setName;
    private Action<int>? _setCount;

    // Different hooks of different types, as the issue's pages had: run on each other's state, the first hook throws.
    private Element Settings(RenderContext ctx)
    {
        var (name, setName) = ctx.UseState("default");
        _setName = setName;
        ctx.UseEffect(() =>
        {
            _log.Add("settings mounted");
            return () => _log.Add("settings unmounted");
        });
        return TextBlock($"settings {name}");
    }

    private Element Tasks(RenderContext ctx)
    {
        var (count, setCount) = ctx.UseState(0);
        _setCount = setCount;
        ctx.UseEffect(() =>
        {
            _log.Add("tasks mounted");
            return () => _log.Add("tasks unmounted");
        });
        return TextBlock($"tasks {count}");
    }

    // Swaps Settings → Tasks → Settings in the slot render builds, changing each one's state on the way: each mounts with
    // its own state, and the one swapped out is unmounted. Each component's own events are compared, not their
    // interleaving: a replacement mounts the new one before it unmounts the old (#284 may change that in a single slot).
    private void SwapBothWays(Func<int, Element> render, params string[] before)
    {
        var page = 0;
        var host = new TestHost(() => render(page));
        _setName!("changed");
        host.Flush();
        Assert.Equal([.. before, "settings changed"], host.Texts());

        page = 1;
        host.Render();
        Assert.Equal([.. before, "tasks 0"], host.Texts());
        _setCount!(4);
        host.Flush();
        Assert.Equal([.. before, "tasks 4"], host.Texts());

        page = 0;
        host.Render();
        Assert.Equal([.. before, "settings default"], host.Texts()); // unmounted, so its state went with it, as React's
        Assert.Equal(["settings mounted", "settings unmounted", "settings mounted"], _log.Where(e => e.StartsWith("settings")));
        Assert.Equal(["tasks mounted", "tasks unmounted"], _log.Where(e => e.StartsWith("tasks")));
    }

    [AvaloniaFact]
    public void Two_function_components_swapped_in_the_root_slot_each_mount_with_their_own_state_both_ways()
        => SwapBothWays(page => page == 0 ? Component(Settings) : Component(Tasks));

    [AvaloniaFact]
    public void Two_function_components_swapped_among_children_each_mount_with_their_own_state_both_ways()
        => SwapBothWays(page => VStack(TextBlock("header"), page == 0 ? Component(Settings) : Component(Tasks)), "header");

    // No dependencies: a memo with unchanged dependencies would skip its render, so only the identity check mounts Tasks.
    [AvaloniaFact]
    public void Two_memo_components_with_no_dependencies_swapped_in_the_root_slot_each_mount_with_their_own_state_both_ways()
        => SwapBothWays(page => page == 0 ? Memo(Settings) : Memo(Tasks));

    [AvaloniaFact]
    public void Two_memo_components_swapped_among_children_each_mount_with_their_own_state_both_ways()
        => SwapBothWays(page => VStack(page == 0 ? Memo(Settings, page) : Memo(Tasks, page)));

    // One lambda that calls whichever page is current is one component whatever it calls (its method is the lambda's):
    // a key per page keeps them apart, as the guide says.
    [AvaloniaFact]
    public void One_lambda_that_calls_either_page_swaps_them_when_keyed_by_page()
    {
        Func<RenderContext, Element>[] pages = [Settings, Tasks];
        SwapBothWays(page => Component(ctx => pages[page](ctx)).WithKey(page == 0 ? "settings" : "tasks"));
    }

    // Keyed children match by key first (upstream's ChildReconciler), then by CanUpdate: the same key with another
    // function mounts afresh too.
    [AvaloniaFact]
    public void Two_function_components_under_one_key_among_keyed_children_each_mount_with_their_own_state_both_ways()
        => SwapBothWays(page => VStack(
            TextBlock("header").WithKey("header"),
            (page == 0 ? Component(Settings) : Component(Tasks)).WithKey("page")), "header");

    // A delegate bound to another delegate's Invoke is that delegate's function, not Invoke (shared by every page).
    [AvaloniaFact]
    public void Pages_passed_through_another_delegate_type_each_mount_with_their_own_state_both_ways()
    {
        Page[] pages = [Settings, Tasks];
        SwapBothWays(page => Component(pages[page].Invoke));
    }

    [AvaloniaFact]
    public void A_lambda_created_on_each_render_keeps_its_state()
    {
        var label = "a";
        Action<int>? set = null;
        var host = new TestHost(() =>
        {
            var current = label; // captured: each render makes a new delegate of the same method
            return VStack(Component(ctx =>
            {
                var (count, setCount) = ctx.UseState(0);
                set = setCount;
                ctx.UseEffect(() =>
                {
                    _log.Add("mounted");
                    return () => _log.Add("unmounted");
                });
                return TextBlock($"{current} {count}");
            }));
        });
        set!(2);
        host.Flush();

        label = "b";
        host.Render();

        Assert.Equal(["b 2"], host.Texts());
        Assert.Equal(["mounted"], _log);
    }
}
