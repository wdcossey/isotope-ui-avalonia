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

    // A replaced slot mounts the new component before it unmounts the old one (a child list as upstream's does; a single
    // slot, the root here, will unmount first as upstream's does: #284): the new one's effects run before the old one's
    // cleanups.
    private static readonly string[] SwapLog =
        ["settings mounted", "tasks mounted", "settings unmounted", "settings mounted", "tasks unmounted"];

    [AvaloniaFact]
    public void Two_function_components_swapped_in_the_root_slot_each_mount_with_their_own_state_both_ways()
    {
        var page = 0;
        var host = new TestHost(() => page == 0 ? Component(Settings) : Component(Tasks));
        _setName!("changed");
        host.Flush();
        Assert.Equal(["settings changed"], host.Texts());

        page = 1;
        host.Render();
        Assert.Equal(["tasks 0"], host.Texts());
        _setCount!(4);
        host.Flush();
        Assert.Equal(["tasks 4"], host.Texts());

        page = 0;
        host.Render();
        Assert.Equal(["settings default"], host.Texts()); // unmounted, so its state went with it, as React's
        Assert.Equal(SwapLog, _log);
    }

    [AvaloniaFact]
    public void Two_function_components_swapped_among_children_each_mount_with_their_own_state_both_ways()
    {
        var page = 0;
        var host = new TestHost(() => VStack(TextBlock("header"), page == 0 ? Component(Settings) : Component(Tasks)));
        _setName!("changed");
        host.Flush();

        page = 1;
        host.Render();
        Assert.Equal(["header", "tasks 0"], host.Texts());

        page = 0;
        host.Render();
        Assert.Equal(["header", "settings default"], host.Texts());
        Assert.Equal(SwapLog, _log);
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

    [AvaloniaFact]
    public void Two_memo_components_swapped_in_one_slot_each_mount_with_their_own_state_both_ways()
    {
        var page = 0;
        var host = new TestHost(() => VStack(page == 0 ? Memo(Settings, page) : Memo(Tasks, page)));
        _setName!("changed");
        host.Flush();

        page = 1;
        host.Render();
        Assert.Equal(["tasks 0"], host.Texts());

        page = 0;
        host.Render();
        Assert.Equal(["settings default"], host.Texts());
        Assert.Equal(SwapLog, _log);
    }
}
