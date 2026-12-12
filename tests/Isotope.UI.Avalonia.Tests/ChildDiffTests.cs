using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Extensions.Logging;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Upstream's ChildReconciler and KeyedListDiff, unmodified, reconciling Avalonia panels through our Reconciler.
/// </summary>
public class ChildDiffTests
{
    [AvaloniaFact]
    public void Mount_builds_the_Avalonia_controls_in_order()
    {
        var host = new TestHost(() => VStack(TextBlock("a"), TextBlock("b")));
        var panel = Assert.IsType<StackPanel>(host.Root.Child);
        Assert.Equal(Orientation.Vertical, panel.Orientation);
        Assert.Equal(8, panel.Spacing);
        Assert.Equal(["a", "b"], host.Texts());
    }

    [AvaloniaFact]
    public void Keyed_reorder_moves_the_same_controls()
    {
        string[] items = ["a", "b", "c"];
        var host = new TestHost(() => VStack(items.Select(i => (Element)TextBlock(i).WithKey(i)).ToArray()));
        var before = host.All<TextBlock>().ToDictionary(t => t.Text!);

        items = ["c", "a", "b"];
        host.Render();

        var after = host.All<TextBlock>();
        Assert.Equal(["c", "a", "b"], after.Select(t => t.Text));
        Assert.All(after, t => Assert.Same(before[t.Text!], t));
    }

    [AvaloniaFact]
    public void Keyed_insert_and_remove_keep_the_survivors_and_unmount_the_removed()
    {
        var log = new List<string>();
        string[] items = ["a", "b", "c"];
        Element Row(string name) => Component(ctx =>
        {
            ctx.UseEffect(() => () => log.Add("cleanup " + name), Array.Empty<object>());
            return TextBlock(name);
        }).WithKey(name);
        var host = new TestHost(() => VStack(items.Select(Row).ToArray()));
        var before = host.All<TextBlock>().ToDictionary(t => t.Text!);

        items = ["x", "a", "c"];
        host.Render();

        Assert.Equal(["x", "a", "c"], host.Texts());
        Assert.Same(before["a"], host.All<TextBlock>()[1]);
        Assert.Same(before["c"], host.All<TextBlock>()[2]);
        Assert.Equal(["cleanup b"], log);
    }

    [AvaloniaFact]
    public void Unkeyed_children_update_in_place()
    {
        var text = "a";
        var host = new TestHost(() => VStack(TextBlock(text), TextBlock("fixed")));
        var before = host.All<TextBlock>();

        text = "b";
        host.Render();

        Assert.Equal(["b", "fixed"], host.Texts());
        Assert.Equal(before, host.All<TextBlock>());
    }

    [AvaloniaFact]
    public void A_conditional_child_does_not_shift_its_siblings_onto_other_controls()
    {
        var show = false;
        // A raw StackPanelElement, so the reconciler (not the factory) handles the EmptyElement child.
        var host = new TestHost(() => new StackPanelElement(Orientation.Vertical,
            [show ? TextBlock("banner") : EmptyElement.Instance, TextBlock("a"), TextBlock("b")]));
        var a = host.All<TextBlock>()[0];
        var b = host.All<TextBlock>()[1];

        show = true;
        host.Render();

        Assert.Equal(["banner", "a", "b"], host.Texts());
        Assert.Same(a, host.All<TextBlock>()[1]);
        Assert.Same(b, host.All<TextBlock>()[2]);
    }

    [AvaloniaFact]
    public void A_type_change_replaces_the_control_and_unmounts_the_old_one()
    {
        var log = new List<string>();
        var asButton = false;
        var host = new TestHost(() => VStack(asButton
            ? Button("now a button")
            : Component(ctx =>
            {
                ctx.UseEffect(() => () => log.Add("cleanup"), Array.Empty<object>());
                return TextBlock("text");
            })));

        asButton = true;
        host.Render();

        var panel = Assert.IsType<StackPanel>(host.Root.Child);
        Assert.IsType<Button>(Assert.Single(panel.Children));
        Assert.Equal(["cleanup"], log);
    }

    [AvaloniaFact]
    public void Duplicate_sibling_keys_are_reported_with_the_component_that_rendered_them()
    {
        var logger = new ListLogger();
        _ = new TestHost(() => Component(_ => VStack(TextBlock("1").WithKey("k"), TextBlock("2").WithKey("k"))), logger);

        var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("duplicate child keys", warning.Message);
        Assert.Contains("duplicate child keys: k.", warning.Message);
        Assert.DoesNotContain("Component: <unknown>", warning.Message);
    }

    [AvaloniaFact]
    public void Modifiers_are_applied_and_cleared_when_removed()
    {
        var withModifiers = true;
        var host = new TestHost(() => VStack(withModifiers
            ? TextBlock("a").WithModifiers(m => m with { Margin = new Thickness(4), Width = 50, Background = Brushes.Red })
            : TextBlock("a")));
        var text = host.All<TextBlock>()[0];
        Assert.Equal(new Thickness(4), text.Margin);
        Assert.Equal(50, text.Width);
        Assert.Same(Brushes.Red, text.Background);

        withModifiers = false;
        host.Render();

        Assert.Same(text, host.All<TextBlock>()[0]);
        Assert.Equal(default, text.Margin);
        Assert.True(double.IsNaN(text.Width));
        Assert.Null(text.Background);
    }

    [AvaloniaFact]
    public void A_flyout_wrapper_merges_its_modifiers_under_its_target_s()
    {
        var inner = TextBlock("a").WithModifiers(m => m with { Width = 10 });
        var host = new TestHost(() => VStack(Flyout(inner, TextBlock("more")).WithModifiers(m => m with { Width = 99, Height = 20 })));
        var text = host.All<TextBlock>()[0];
        Assert.Equal(10, text.Width);
        Assert.Equal(20, text.Height);
    }

    [AvaloniaFact]
    public void A_flyout_wrapper_s_modifier_wins_over_its_target_s_member_and_yields_to_its_target_s_modifier()
    {
        // #306: the wrapper's modifiers merge under the target's first; the merged modifier then outranks the target's
        // own member, as any modifier does.
        var host = new TestHost(() => VStack(
            Flyout(Border(TextBlock("member")) with { Padding = new Thickness(3) }, TextBlock("more")).Padding(5),
            Flyout(Border(TextBlock("modifier")).Padding(3), TextBlock("more")).Padding(5)));
        var borders = host.All<Border>().Where(b => b.Child is TextBlock).ToList();
        Assert.Equal((new Thickness(5), new Thickness(3)), (borders[0].Padding, borders[1].Padding));
    }

    [AvaloniaFact]
    public void A_flyout_wrapper_and_its_target_give_on_every_update_what_a_fresh_mount_gives()
    {
        // Upstream #1787: Reactor's wrapper and target each apply their own modifiers to the shared control, so an update
        // that changed only the target's value wrote it over the wrapper's, and dropping the wrapper's value cleared the
        // property. Isotope merges the two into one set before the update compares them, so each update writes what a
        // mount of the same render writes: the target's modifier, else the wrapper's, else the target's member.
        var shown = EveryUpdateMatchesAFreshMount(
        [
            new(Width: 100, PaddingMember: 3, WrapperWidth: 50, WrapperPadding: 5, WrapperBackground: Brushes.Blue),
            new(Width: 200, PaddingMember: 3, WrapperWidth: 50, WrapperPadding: 5, WrapperBackground: Brushes.Blue),
            // the wrapper drops its width and padding, so the member's padding is back; the target takes a background
            new(Width: 200, PaddingMember: 3, Background: Brushes.Red, WrapperBackground: Brushes.Blue),
            // the target drops its width and takes a padding modifier over the wrapper's; the wrapper drops its background
            new(PaddingMember: 3, Padding: 7, Background: Brushes.Red, WrapperPadding: 5),
            new(PaddingMember: 3, WrapperWidth: 50, WrapperPadding: 5), // the target's modifiers go: the wrapper's show
            new(Width: 100, PaddingMember: 3, Padding: 7, Background: Brushes.Red, WrapperWidth: 50, WrapperPadding: 5,
                WrapperBackground: Brushes.Blue),
            new(Width: 100, PaddingMember: 3, Padding: 7, Background: Brushes.Red, WrapperWidth: 70, WrapperPadding: 6,
                WrapperBackground: Brushes.Green), // only the wrapper's values change
        ]);
        Assert.Equal((100d, Brushes.Blue, new Thickness(5)), shown[0]);
        Assert.Equal(200, shown[1].Width);                  // the target's width wins, as at mount
        Assert.Equal(new Thickness(3), shown[2].Padding);   // the member comes back when the wrapper's modifier goes
        Assert.Equal(new Thickness(7), shown[3].Padding);   // the target's modifier wins over the wrapper's
        Assert.Equal((50d, new Thickness(5)), (shown[4].Width, shown[4].Padding)); // the wrapper's, once the target has none
    }

    [AvaloniaFact]
    public void Nested_flyout_wrappers_give_on_every_update_what_a_fresh_mount_gives()
    {
        // The inner wrapper's modifiers merge over the outer one's, as the target's merge over both.
        var shown = EveryUpdateMatchesAFreshMount(
        [
            new(Nested: true, WrapperWidth: 50, OuterWidth: 70, WrapperPadding: 6, OuterPadding: 4),
            new(Nested: true, OuterWidth: 70, WrapperPadding: 6, OuterPadding: 4), // the inner wrapper's width goes
            new(Nested: true, Width: 100, OuterWidth: 70, OuterPadding: 4),        // the target's width; its padding goes
            new(Nested: true, Width: 100, PaddingMember: 3),                       // the outer wrapper's go too
            new(Nested: true, WrapperWidth: 50, OuterWidth: 70, WrapperPadding: 6, OuterPadding: 4, PaddingMember: 3),
        ]);
        Assert.Equal((50d, new Thickness(6)), (shown[0].Width, shown[0].Padding));
        Assert.Equal(70, shown[1].Width);
        Assert.Equal((100d, new Thickness(4)), (shown[2].Width, shown[2].Padding));
        Assert.Equal(new Thickness(3), shown[3].Padding);
    }

    private sealed record WrapperLayers(
        double? Width = null, double? PaddingMember = null, double? Padding = null, IBrush? Background = null,
        double? WrapperWidth = null, double? WrapperPadding = null, IBrush? WrapperBackground = null,
        bool Nested = false, double? OuterWidth = null, double? OuterPadding = null);

    /// <summary>
    /// Renders each state in turn as an update of one host, checks the target's width, background and padding against a
    /// fresh mount of the same state, and returns what each update showed.
    /// </summary>
    private static List<(double Width, IBrush? Background, Thickness Padding)> EveryUpdateMatchesAFreshMount(WrapperLayers[] states)
    {
        var state = states[0];
        var host = new TestHost(() => Render(state));
        var shown = new List<(double, IBrush?, Thickness)> { Shown(host) };
        foreach (var next in states.Skip(1))
        {
            state = next;
            host.Render();
            var fresh = new TestHost(() => Render(next));
            // Equals, not ==: an unset width is NaN.
            Assert.True(Shown(fresh).Equals(Shown(host)), $"{next}: updated {Shown(host)}, mounted {Shown(fresh)}");
            shown.Add(Shown(host));
        }
        return shown;

        static Element Render(WrapperLayers s)
        {
            var target = s.PaddingMember is { } pm ? Border(TextBlock("t")) with { Padding = new Thickness(pm) } : Border(TextBlock("t"));
            if (s.Width is { } w) target = target.Width(w);
            if (s.Padding is { } p) target = target.Padding(p);
            if (s.Background is { } b) target = target.Background(b);
            Element wrapper = Flyout(target, TextBlock("menu"));
            if (s.WrapperWidth is { } ww) wrapper = wrapper.Width(ww);
            if (s.WrapperPadding is { } wp) wrapper = wrapper.Padding(wp);
            if (s.WrapperBackground is { } wb) wrapper = wrapper.Background(wb);
            if (s.Nested)
            {
                wrapper = Flyout(wrapper, TextBlock("outer menu"));
                if (s.OuterWidth is { } ow) wrapper = wrapper.Width(ow);
                if (s.OuterPadding is { } op) wrapper = wrapper.Padding(op);
            }
            return VStack(wrapper);
        }

        static (double Width, IBrush? Background, Thickness Padding) Shown(TestHost h)
        {
            var border = h.All<Border>().Single(b => b.Child is TextBlock { Text: "t" });
            return (border.Width, border.Background, border.Padding);
        }
    }

    [AvaloniaFact]
    public void Nested_flyout_wrappers_merge_every_level_and_provide_their_values()
    {
        var ctx = new Context<string>("default");
        var inner = Component(c => TextBlock(c.UseContext(ctx))).WithModifiers(m => m with { Width = 10 });
        var nested = Flyout(Flyout(inner, TextBlock("inner")).WithModifiers(m => m with { Width = 99, Height = 20 }),
            TextBlock("outer")).WithModifiers(m => m with { Height = 77, Opacity = 0.5 }).Provide(ctx, "provided");
        var host = new TestHost(() => VStack(nested));

        var wrapper = Assert.IsType<Border>(Assert.IsType<StackPanel>(host.Root.Child).Children[0]);
        Assert.Equal(10, wrapper.Width);
        Assert.Equal(20, wrapper.Height);
        Assert.Equal(0.5, wrapper.Opacity);
        Assert.Equal(["provided"], host.Texts());
    }

    [AvaloniaFact]
    public void A_wrapper_keeps_its_own_modifiers_and_an_inner_key()
    {
        var wrapped = Flyout(TextBlock("a").WithKey("k"), TextBlock("more"))
            .WithModifiers(m => m with { Width = 30, Height = 20 });
        var host = new TestHost(() => VStack(wrapped));
        var text = host.All<TextBlock>()[0];

        Assert.Equal(30, text.Width);
        Assert.Equal(20, text.Height);
        Assert.Equal("k", Reconciler.GetMountedElement(text)!.Key);
    }

    [AvaloniaFact]
    public void Groups_are_flattened_and_a_resized_group_keeps_its_siblings_controls()
    {
        var count = 1;
        // A raw StackPanelElement, so the group is flattened by the element (Reconciler.Flatten), not the factory.
        var host = new TestHost(() => new StackPanelElement(Orientation.Vertical, [
            new GroupElement(Enumerable.Range(0, count).Select(i => (Element)TextBlock("g" + i)).ToArray()),
            TextBlock("after")]));
        Assert.Equal(["g0", "after"], host.Texts());
        var after = host.All<TextBlock>()[1];

        count = 3;
        host.Render();

        Assert.Equal(["g0", "g1", "g2", "after"], host.Texts());
        Assert.Same(after, host.All<TextBlock>()[3]);
    }

    [AvaloniaFact]
    public void Keyed_flyout_wrappers_keep_their_controls_when_reordered()
    {
        string[] items = ["a", "b", "c"];
        var host = new TestHost(() => VStack(items.Select(i =>
            (Element)(Flyout(TextBlock(i), TextBlock("more")).WithModifiers(m => m with { Width = 40 }) with { Key = i })).ToArray()));
        var before = host.All<TextBlock>().ToDictionary(t => t.Text!);

        items = ["c", "x", "a"];
        host.Render();

        var after = host.All<TextBlock>();
        Assert.Equal(["c", "x", "a"], after.Select(t => t.Text));
        Assert.Same(before["c"], after[0]);
        Assert.Same(before["a"], after[2]);
        // The mounted element carries the wrapper's key (what the child diff sees), not the inner's (none).
        Assert.Equal("c", Reconciler.GetMountedElement(after[0])!.Key);
    }

    [AvaloniaFact]
    public void A_button_disabled_by_either_source_stays_disabled_across_updates()
    {
        var label = "one";
        var withModifier = true;
        var host = new TestHost(() => VStack(
            Button(label).WithModifiers(m => m with { IsEnabled = false }),
            withModifier
                ? (Button("two") with { IsEnabled = false }).WithModifiers(m => m with { IsEnabled = true })
                : Button("two") with { IsEnabled = false }));
        var buttons = host.All<Button>();
        Assert.All(buttons, b => Assert.False(b.IsEnabled));

        label = "changed";
        withModifier = false;
        host.Render();

        Assert.Same(buttons[0], host.All<Button>()[0]);
        Assert.All(host.All<Button>(), b => Assert.False(b.IsEnabled));
    }

    [AvaloniaFact]
    public void Reconcile_with_no_old_element_tears_down_the_control_it_is_given()
    {
        var log = new List<string>();
        var reconciler = new Reconciler();
        var first = reconciler.Mount(Component(ctx =>
        {
            ctx.UseEffect(() => () => log.Add("cleanup"), Array.Empty<object>());
            return TextBlock("old");
        }), () => { });

        var next = reconciler.Reconcile(null, TextBlock("new"), first, () => { });

        Assert.Equal(["cleanup"], log);
        Assert.Equal("new", Assert.IsType<TextBlock>(next).Text);
    }

    [AvaloniaFact]
    public void A_skipped_button_dispatches_to_the_current_render_closure()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            var (count, setCount) = ctx.UseState(0);
            return VStack(TextBlock($"count {count}"), Button("inc", () => setCount(count + 1)));
        }));

        for (int i = 0; i < 3; i++)
        {
            TestHost.Click(host.All<Button>()[0]);
            host.Flush();
        }

        Assert.Equal("count 3", host.Texts()[0]);
    }
}
