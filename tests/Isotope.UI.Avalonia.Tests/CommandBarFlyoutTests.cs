using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;
using AvCommandBar = Avalonia.Controls.CommandBar;
using AvCommandBarButton = Avalonia.Controls.CommandBarButton;
using AvCommandBarToggleButton = Avalonia.Controls.CommandBarToggleButton;
using AvPathIcon = Avalonia.Controls.PathIcon;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The command bar flyout (#149): Reactor's CommandBarFlyout as an Avalonia Flyout holding an Avalonia CommandBar, on its
/// target's control. A button's click opens it, IsOpen is one-shot, the items are #147's data updated in place, a
/// secondary command closes it, and it is taken off with its wrapper or its control.
/// </summary>
public sealed class CommandBarFlyoutTests : IDisposable
{
    private const string Plus = "M 11,5 H 13 V 11 H 19 V 13 H 13 V 19 H 11 V 13 H 5 V 11 H 11 Z";

    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is Window shown) return shown;
        var window = new Window { Width = 800, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // A real headless click on a control, in the window or in a popup.
    private void Click(TestHost host, Control control)
    {
        Show(host);
        Dispatcher.UIThread.RunJobs();
        var top = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("the control isn't shown");
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("the control isn't shown");
        top.MouseDown(centre, MouseButton.Left);
        top.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Flyout FlyoutOf(AvButton button) => Assert.IsType<Flyout>(button.Flyout);

    private static AvCommandBar BarOf(Flyout flyout) => Assert.IsType<AvCommandBar>(flyout.Content);

    [AvaloniaFact]
    public void On_a_button_it_is_the_button_s_flyout_and_a_click_opens_it_and_runs_the_button_s_own_callback()
    {
        var log = new List<string>();
        var host = new TestHost(() => CommandBarFlyout(
            Button("Edit", () => log.Add("edit")),
            [CommandBarButton("Cut", () => log.Add("cut"), PathIcon(Plus)), CommandBarSeparator(), CommandBarToggleButton("Bold", true)],
            [CommandBarButton("Select all")]));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal("Edit", button.Content);
        Assert.IsType<ButtonElement>(Reconciler.GetElementTag(button)); // the target keeps its own element
        var flyout = FlyoutOf(button);
        var bar = BarOf(flyout);
        Assert.Equal(3, bar.PrimaryCommands.Count);
        var cut = Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[0]);
        Assert.Equal("Cut", cut.Label);
        Assert.IsType<AvPathIcon>(cut.Icon);
        Assert.True(Assert.IsType<AvCommandBarToggleButton>(bar.PrimaryCommands[2]).IsChecked);
        Assert.Equal("Select all", Assert.IsType<AvCommandBarButton>(Assert.Single(bar.SecondaryCommands)).Label);
        Assert.False(flyout.IsSet(PopupFlyoutBase.PlacementProperty));
        Assert.False(flyout.IsOpen);

        Click(host, button);
        Assert.Equal(["edit"], log);
        Assert.True(flyout.IsOpen);
        Assert.NotNull(TopLevel.GetTopLevel(cut)); // the bar is shown in the flyout
    }

    [AvaloniaFact]
    public void On_any_other_target_it_is_the_attached_flyout_and_IsOpen_on_mount_opens_it_once_the_target_is_loaded()
    {
        var host = new TestHost(() => CommandBarFlyout(TextBlock("row"), [CommandBarButton("Copy")]) with { IsOpen = true });
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal("Copy", Assert.IsType<AvCommandBarButton>(BarOf(flyout).PrimaryCommands[0]).Label);
        Assert.False(flyout.IsOpen); // not loaded yet

        Show(host);
        Assert.True(flyout.IsOpen);
        Assert.Same(text, flyout.Target);
    }

    [AvaloniaFact]
    public void A_deferred_open_is_dropped_when_a_render_sets_IsOpen_back_to_false_before_the_target_loads()
    {
        var open = true;
        var host = new TestHost(() => CommandBarFlyout(TextBlock("row"), [CommandBarButton("Copy")]) with { IsOpen = open });
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        open = false;
        host.Render();
        Show(host);
        Assert.False(Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text)).IsOpen);
    }

    [AvaloniaFact]
    public void IsOpen_is_one_shot_it_opens_on_a_rising_edge_and_false_does_not_close_it()
    {
        var open = false;
        var host = new TestHost(() => CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut")]) with { IsOpen = open });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);
        Show(host);
        Assert.False(flyout.IsOpen);

        open = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);

        flyout.Hide(); // the user closes it
        host.Render(); // IsOpen is still true: no edge, so it stays closed
        Dispatcher.UIThread.RunJobs();
        Assert.False(flyout.IsOpen);

        flyout.ShowAt(button);
        open = false;
        host.Render(); // false doesn't close it
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);

        flyout.Hide();
        open = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
        Assert.Same(flyout, button.Flyout);
    }

    [AvaloniaFact]
    public void A_flyout_the_user_closed_stays_closed_when_its_target_is_replaced()
    {
        // As upstream's decorator: a target that can't be updated is mounted afresh, but IsOpen didn't go from false to
        // true, so the flyout isn't shown again.
        var editing = false;
        var host = new TestHost(() => VStack(
            CommandBarFlyout(editing ? TextBlock("editing") : Button("Edit"), [CommandBarButton("Cut")]) with { IsOpen = true }));
        Show(host);
        var button = host.All<AvButton>().Single();
        var flyout = FlyoutOf(button);
        Assert.True(flyout.IsOpen);
        flyout.Hide(); // the user closes it

        editing = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        var text = host.All<TextBlock>().Single(t => t.Text == "editing");
        var replaced = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text));
        Assert.False(replaced.IsOpen);
        Assert.Equal("Cut", Assert.IsType<AvCommandBarButton>(BarOf(replaced).PrimaryCommands[0]).Label);
    }

    [AvaloniaFact]
    public void Its_items_update_in_place_and_a_click_calls_the_current_callback_and_a_primary_command_leaves_it_open()
    {
        var log = new List<string>();
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut " + current, () => log.Add("cut " + current))]);
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);
        var bar = BarOf(flyout);
        var cut = Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[0]);

        n = 1;
        host.Render();
        Assert.Same(button, host.Root.Child);
        Assert.Same(flyout, button.Flyout);
        Assert.Same(bar, flyout.Content);
        Assert.Same(cut, bar.PrimaryCommands[0]);
        Assert.Equal("Cut 1", cut.Label);

        Click(host, button);
        Assert.True(flyout.IsOpen);
        Click(host, cut);
        Assert.Equal(["cut 1"], log);
        Assert.True(flyout.IsOpen); // as WinUI's: a primary command leaves the flyout open
    }

    [AvaloniaFact]
    public void A_secondary_command_chosen_closes_the_flyout_and_its_overflow_menu_and_calls_its_callback()
    {
        var log = new List<string>();
        var host = new TestHost(() => CommandBarFlyout(Button("More"), [CommandBarButton("Share")],
            [CommandBarButton("Print", () => log.Add("print")), CommandBarToggleButton("Pin", false, v => log.Add("pin " + v))]));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);
        var bar = BarOf(flyout);

        Click(host, button);
        Assert.True(flyout.IsOpen);
        bar.SetCurrentValue(AvCommandBar.IsOpenProperty, true); // the user opens the bar's overflow menu
        Dispatcher.UIThread.RunJobs();
        var print = Assert.IsType<AvCommandBarButton>(bar.SecondaryCommands[0]);
        Click(host, print);
        Assert.Equal(["print"], log);
        Assert.False(bar.IsOpen);
        Assert.False(flyout.IsOpen);

        Click(host, button);
        bar.SetCurrentValue(AvCommandBar.IsOpenProperty, true);
        Dispatcher.UIThread.RunJobs();
        Click(host, (Control)bar.SecondaryCommands[1]);
        Assert.Equal(["print", "pin True"], log);
        Assert.False(flyout.IsOpen);
    }

    [AvaloniaFact]
    public void The_target_is_updated_in_place_and_the_wrapper_comes_and_goes_on_the_same_control()
    {
        var wrapped = false;
        var label = "Edit";
        var host = new TestHost(() =>
        {
            var button = Button(label);
            return wrapped ? CommandBarFlyout(button, [CommandBarButton("Cut", icon: PathIcon(Plus))]) : button;
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Null(button.Flyout);

        wrapped = true;
        label = "Edit 2";
        host.Render();
        Assert.Same(button, host.Root.Child);
        Assert.Equal("Edit 2", button.Content);
        var flyout = FlyoutOf(button);
        var cut = Assert.IsType<AvCommandBarButton>(BarOf(flyout).PrimaryCommands[0]);
        var icon = Assert.IsType<AvPathIcon>(cut.Icon);
        Assert.NotNull(Reconciler.GetMountedElement(icon));

        Click(host, button);
        Assert.True(flyout.IsOpen);
        wrapped = false;
        host.Render();
        Assert.Same(button, host.Root.Child);
        Assert.Null(button.Flyout);
        Assert.False(flyout.IsOpen);
        Assert.Empty(BarOf(flyout).PrimaryCommands);
        Assert.Null(cut.Icon); // the item's icon was unmounted with it
    }

    [AvaloniaFact]
    public void A_component_target_keeps_its_state_across_renders_of_the_flyout()
    {
        Action? bump = null;
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return CommandBarFlyout(Component(ctx =>
            {
                var (count, setCount) = ctx.UseState(0);
                bump = () => setCount(count + 1);
                return TextBlock($"count {count}");
            }), [CommandBarButton("Item " + current)]);
        });
        bump!();
        host.Flush();
        Assert.Equal(["count 1"], host.Texts());
        n = 1;
        host.Render();
        Assert.Equal(["count 1"], host.Texts());
    }

    [AvaloniaFact]
    public void Unmounting_the_target_closes_the_flyout_and_unmounts_its_items_icons()
    {
        var shown = true;
        var host = new TestHost(() => shown
            ? VStack(CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut", icon: PathIcon(Plus))]))
            : VStack());
        var button = host.All<AvButton>().Single();
        var flyout = FlyoutOf(button);
        var cut = Assert.IsType<AvCommandBarButton>(BarOf(flyout).PrimaryCommands[0]);
        Click(host, button);
        Assert.True(flyout.IsOpen);

        shown = false;
        host.Render();
        Assert.False(flyout.IsOpen);
        Assert.Null(cut.Icon);
        Assert.Null(button.Flyout);
    }

    [AvaloniaFact]
    public void Placement_is_written_and_cleared_and_Set_runs_on_the_flyout_after_every_render()
    {
        PlacementMode? placement = PlacementMode.Right;
        var runs = new List<Flyout>();
        var host = new TestHost(() => CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut")])
            .Set(f => runs.Add(f)) with { Placement = placement });
        var flyout = FlyoutOf(Assert.IsType<AvButton>(host.Root.Child));
        Assert.Equal(PlacementMode.Right, flyout.Placement);
        Assert.Equal([flyout], runs);

        placement = null;
        host.Render();
        Assert.False(flyout.IsSet(PopupFlyoutBase.PlacementProperty));
        Assert.Equal([flyout, flyout], runs);
    }

    [AvaloniaFact]
    public void A_placement_a_setter_writes_is_not_cleared_and_written_again_on_every_render()
    {
        var host = new TestHost(() => CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut")]).Set(f => f.Placement = PlacementMode.Left));
        var flyout = FlyoutOf(Assert.IsType<AvButton>(host.Root.Child));
        var changes = 0;
        flyout.PropertyChanged += (_, e) => { if (e.Property == PopupFlyoutBase.PlacementProperty) changes++; };
        host.Render();
        Assert.Equal(PlacementMode.Left, flyout.Placement);
        Assert.Equal(0, changes);
    }

    [AvaloniaFact]
    public void Keyed_flyouts_move_with_their_targets()
    {
        var order = new[] { "a", "b" };
        var host = new TestHost(() => VStack([.. order.Select(k => CommandBarFlyout(Button(k), [CommandBarButton("Cut " + k)]).WithKey(k))]));
        var buttons = host.All<AvButton>();
        var a = buttons[0];

        order = ["b", "a"];
        host.Render();
        var moved = host.All<AvButton>();
        Assert.Same(a, moved[1]);
        Assert.Equal("Cut a", Assert.IsType<AvCommandBarButton>(BarOf(FlyoutOf(a)).PrimaryCommands[0]).Label);
    }

    [AvaloniaFact]
    public void A_key_on_the_target_is_the_flyout_s_so_a_keyed_target_moves()
    {
        var order = new[] { "a", "b" };
        var host = new TestHost(() => VStack([.. order.Select(k => CommandBarFlyout(Button(k).WithKey(k), [CommandBarButton("Cut " + k)]))]));
        var a = host.All<AvButton>()[0];
        Assert.Equal("a", CommandBarFlyout(Button("x").WithKey("a")).Key);

        order = ["b", "a"];
        host.Render();
        Assert.Same(a, host.All<AvButton>()[1]);
    }

    [AvaloniaFact]
    public void The_wrapper_s_modifiers_go_to_the_target_and_the_outermost_of_nested_flyouts_is_attached()
    {
        var host = new TestHost(() => CommandBarFlyout(CommandBarFlyout(Button("Edit"), [CommandBarButton("Inner")]), [CommandBarButton("Outer")])
            .Margin(4));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal(new Thickness(4), button.Margin);
        Assert.Equal("Outer", Assert.IsType<AvCommandBarButton>(BarOf(FlyoutOf(button)).PrimaryCommands[0]).Label);
    }

    [AvaloniaFact]
    public void A_null_target_or_item_is_refused_before_anything_is_written()
    {
        Assert.Throws<ArgumentNullException>(() => CommandBarFlyout(null!));
        Assert.Throws<ArgumentException>(() => new TestHost(() => new CommandBarFlyoutElement(null!)));
        Assert.Throws<ArgumentException>(() => new TestHost(() => CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut"), null!])));

        var bad = false;
        var host = new TestHost(() => bad
            ? CommandBarFlyout(Button("Edit"), [CommandBarButton("New", icon: PathIcon(Plus)), null!])
            : CommandBarFlyout(Button("Edit"), [CommandBarButton("Old")]));
        var bar = BarOf(FlyoutOf(Assert.IsType<AvButton>(host.Root.Child)));
        bad = true;
        Assert.Throws<ArgumentException>(host.Render);
        var item = Assert.IsType<AvCommandBarButton>(Assert.Single(bar.PrimaryCommands));
        Assert.Equal("Old", item.Label);
        Assert.Null(item.Icon);
    }
}
