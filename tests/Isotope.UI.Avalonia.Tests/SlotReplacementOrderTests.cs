using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// #284: a slot that holds one control (the root, a component's output, an error boundary's child) unmounts the control
/// it replaces before it mounts the replacement, as upstream's single slot does: the old component's cleanups run before
/// the new one renders (React renders the new one first, and runs the old cleanups before the new effects). A child list
/// mounts the replacement first (its effects run before the old one's cleanups), as upstream's does, except for a
/// flyout whose target changes, which upstream unmounts first everywhere.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class SlotReplacementOrderTests : IDisposable
{
    // A host captures the UI dispatcher; the engine's off-thread tests expect none (docs/LESSONS.md).
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;

    public void Dispose() => IsotopeApp.UIDispatcher = _previousDispatcher;

    private readonly List<string> _log = [];

    // A component that logs its render, its effect and its effect's cleanup.
    // Keyed by name, so the slot can't update one into the other.
    private Element Logged(string name) => Component(ctx => Log(ctx, name)).WithKey(name);

    private void SwapOldForNew(Func<bool, Element> render, string[] expected)
    {
        var swapped = false;
        var host = new TestHost(() => render(swapped));
        _log.Clear();

        swapped = true;
        host.Render();

        Assert.Equal(expected, _log);
    }

    private static readonly string[] UnmountFirst = ["old cleanup", "new render", "new effect"];

    [AvaloniaFact]
    public void The_root_slot_cleans_up_the_old_component_before_the_new_one_renders()
        => SwapOldForNew(swapped => Logged(swapped ? "new" : "old"), UnmountFirst);

    [AvaloniaFact]
    public void A_components_output_cleans_up_the_old_component_before_the_new_one_renders()
        => SwapOldForNew(swapped => Component(_ => Logged(swapped ? "new" : "old")), UnmountFirst);

    [AvaloniaFact]
    public void An_error_boundarys_child_cleans_up_the_old_component_before_the_new_one_renders()
        => SwapOldForNew(swapped => ErrorBoundary(Logged(swapped ? "new" : "old"), ex => TextBlock(ex.Message)), UnmountFirst);

    // Upstream's child list (ChildReconciler) mounts the replacement in the same position, then unmounts what it
    // replaced. (Another key is a removal and an insertion instead, and the removal comes first.)
    [AvaloniaFact]
    public void A_child_list_still_mounts_the_replacement_first_as_upstreams_does()
    {
        // Two functions, unkeyed: the same position, and a component the slot can't update.
        Element Old() => Component(ctx => Log(ctx, "old"));
        Element New() => Component(ctx => Log(ctx, "new"));
        SwapOldForNew(swapped => VStack(TextBlock("header"), swapped ? New() : Old()),
            ["new render", "new effect", "old cleanup"]);
    }

    private Element Log(RenderContext ctx, string name)
    {
        _log.Add($"{name} render");
        ctx.UseEffect(() =>
        {
            _log.Add($"{name} effect");
            return () => _log.Add($"{name} cleanup");
        }, Array.Empty<object>());
        return TextBlock(name);
    }

    // A flyout whose target becomes another control unmounts the old target first, in a slot and in a child list alike,
    // as upstream's UpdateFlyoutElement does.
    private void SwapFlyoutTarget(Func<Element, Element> place)
    {
        var log = new List<string>();
        var asButton = false;
        var host = new TestHost(() => place(Flyout(
            asButton
                ? Button("b").OnMount(_ => log.Add("button mount")).OnUnmount(_ => log.Add("button unmount"))
                : TextBox("a").OnMount(_ => log.Add("box mount")).OnUnmount(_ => log.Add("box unmount")),
            TextBlock("menu"))));

        asButton = true;
        host.Render();

        Assert.Equal(["box mount", "box unmount", "button mount"], log);
    }

    [AvaloniaFact]
    public void A_flyouts_target_replaced_in_the_root_slot_unmounts_first()
        => SwapFlyoutTarget(flyout => flyout);

    [AvaloniaFact]
    public void A_flyouts_target_replaced_in_a_child_list_unmounts_first_too()
        => SwapFlyoutTarget(flyout => VStack(TextBlock("header"), flyout));

    // ── A replacement that fails to mount ───────────────────────────────

    // A control whose descriptor's unmount hook counts: unlike a component's cleanups and .OnUnmount, nothing else
    // keeps it from running twice.
    private sealed record CountedElement(string Text) : Element;

    // A control that fails to mount: unlike a component's render, nothing catches it before the slot.
    private sealed record FailingMountElement : Element;

    private static int s_unmounts;

    static SlotReplacementOrderTests()
    {
        ControlRegistry.Register<CountedElement, ContentControl>(static () =>
            new DescriptorHandler<CountedElement, ContentControl>(
                new ControlDescriptor<CountedElement, ContentControl>()
                    .WithContent(static e => TextBlock(e.Text), static _ => null)
                    .WithUnmount(static (in UnmountContext _, ContentControl _) => s_unmounts++)));
        ControlRegistry.Register<FailingMountElement, ContentControl>(static () =>
            new DescriptorHandler<FailingMountElement, ContentControl>(
                new ControlDescriptor<FailingMountElement, ContentControl>
                {
                    Factory = static () => throw new InvalidOperationException("mount failed"),
                }));
    }

    private static Element Throws(string message) => Component(_ => throw new InvalidOperationException(message));

    [AvaloniaFact]
    public void A_replacement_that_throws_in_a_boundary_leaves_the_old_control_torn_down_once()
    {
        s_unmounts = 0;
        var cleanups = 0;
        var fail = false;
        var host = new TestHost(() => ErrorBoundary(
            fail ? Throws("boom") : Component(ctx =>
            {
                ctx.UseEffect(() => () => cleanups++, Array.Empty<object>());
                return new CountedElement("old");
            }),
            ex => TextBlock("fallback: " + ex.Message)));
        Assert.Equal(["old"], host.Texts());

        fail = true;
        host.Render();

        Assert.Equal(["fallback: boom"], host.Texts());
        Assert.Equal(1, s_unmounts);
        Assert.Equal(1, cleanups);

        host.Unmount(); // the fallback goes; the old control isn't torn down again
        Assert.Equal(1, s_unmounts);
        Assert.Equal(1, cleanups);
    }

    // A control's content slot replaces the same way (ReconcileV1Child).
    [AvaloniaFact]
    public void A_content_replacement_that_throws_in_a_boundary_leaves_the_old_content_torn_down_once()
    {
        s_unmounts = 0;
        var fail = false;
        var host = new TestHost(() => ErrorBoundary(
            Border(fail ? new FailingMountElement() : new CountedElement("old")),
            ex => TextBlock("fallback: " + ex.Message)));
        Assert.Equal(["old"], host.Texts());

        fail = true;
        host.Render();

        Assert.Equal(["fallback: mount failed"], host.Texts());
        Assert.Equal(1, s_unmounts);
        host.Unmount();
        Assert.Equal(1, s_unmounts);
    }

    [AvaloniaFact]
    public void A_root_replacement_that_throws_leaves_the_old_control_torn_down_once()
    {
        s_unmounts = 0;
        Action<bool>? setFail = null;
        var errors = new List<RenderError>();
        var host = new IsotopeHostControl(ctx =>
        {
            var (fail, set) = ctx.UseState(false);
            setFail = set;
            return fail ? new FailingMountElement() : new CountedElement("old");
        })
        {
            RenderErrorHandler = e => { errors.Add(e); return null; },
        };
        Dispatcher.UIThread.RunJobs();

        setFail!(true);
        Dispatcher.UIThread.RunJobs();

        var error = Assert.Single(errors);
        Assert.Equal(RenderErrorSource.Reconcile, error.Source);
        Assert.Equal("mount failed", error.Exception.Message);
        Assert.Equal(1, s_unmounts); // torn down by the slot; the host's release of the failed tree skips it

        host.Dispose();
        Assert.Equal(1, s_unmounts);
    }
}
