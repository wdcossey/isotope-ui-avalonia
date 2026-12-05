using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;
using AvDropDownButton = Avalonia.Controls.DropDownButton;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The <c>.AttachedFlyout(...)</c> modifier (Reactor's <c>.WithFlyout(...)</c>, #250): a button's own flyout, which a click
/// opens, else Avalonia's attached flyout; a menu, a flyout of elements or any element as content, reconciled in place; taken
/// off with its modifier or its control; and under a flyout element around the control, which writes the same slot.
/// </summary>
public sealed class AttachedFlyoutTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private void Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is not null) return;
        var window = new Window { Width = 800, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    // A real headless click on a control in the window: at its centre, or at a point of it (a stretched text block is hit
    // only on its text, at its top left).
    private void Click(TestHost host, Control control, Point? at = null)
    {
        Show(host);
        Dispatcher.UIThread.RunJobs();
        var top = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("the control isn't shown");
        var centre = control.TranslatePoint(at ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("the control isn't shown");
        top.MouseDown(centre, MouseButton.Left);
        top.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static string TextOf(object? content) => Assert.IsType<TextBlock>(content).Text!;

    // A function component that records its mounts and cleanups.
    private static Element Counted(List<string> log, string label) => Component(ctx =>
    {
        ctx.UseEffect(() =>
        {
            log.Add("mount " + label);
            return () => log.Add("cleanup " + label);
        });
        return TextBlock(label);
    });

    [Fact]
    public void Merge_keeps_the_attached_flyout_and_lets_the_other_s_win()
    {
        var mine = ContentFlyout(TextBlock("mine"));
        var theirs = MenuItems(MenuItem("Copy"));
        Assert.Same(mine, new ElementModifiers { AttachedFlyout = mine }.Merge(new ElementModifiers { Width = 10 }).AttachedFlyout);
        Assert.Same(theirs, new ElementModifiers { AttachedFlyout = mine }.Merge(new ElementModifiers { AttachedFlyout = theirs }).AttachedFlyout);
        Assert.Same(mine, TextBlock("row").Width(10).AttachedFlyout(mine).Modifiers!.AttachedFlyout);
    }

    [AvaloniaFact]
    public void On_a_button_it_is_the_button_s_flyout_which_a_click_opens_and_its_content_is_reconciled_in_place()
    {
        var log = new List<string>();
        var label = "a";
        var host = new TestHost(() => Button("Share").AttachedFlyout(ContentFlyout(VStack(TextBlock(label), Counted(log, "c")))));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        var panel = Assert.IsType<StackPanel>(flyout.Content);
        Assert.Null(FlyoutBase.GetAttachedFlyout(button));

        Click(host, button);
        Assert.True(flyout.IsOpen);

        label = "b";
        host.Render();
        Assert.Same(flyout, button.Flyout);
        Assert.Same(panel, flyout.Content);
        Assert.True(flyout.IsOpen);
        Assert.Equal("b", TextOf(panel.Children[0]));
        Assert.Equal(["mount c"], log);
    }

    [AvaloniaFact]
    public void On_any_other_control_it_is_the_attached_flyout_and_the_guide_s_tap_opens_it()
    {
        var host = new TestHost(() => FlyoutExamples.Total(12.5m, "10.00 + 2.50 delivery"));
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal("10.00 + 2.50 delivery", TextOf(flyout.Content));
        Assert.False(flyout.IsOpen);

        Click(host, text, at: new Point(5, 5));
        Assert.True(flyout.IsOpen);
        Assert.Same(text, flyout.Target);
    }

    [AvaloniaFact]
    public void A_menu_or_any_element_can_be_the_flyout_and_a_flyout_element_given_to_it_is_mounted_as_its_content()
    {
        var host = new TestHost(() => VStack(
            TextBlock("a").AttachedFlyout(MenuItems(MenuItem("Copy"))),
            TextBlock("b").AttachedFlyout(TextBlock("details")),
            TextBlock("c").AttachedFlyout(Flyout(Button("inner"), TextBlock("inner's own")))));
        var texts = host.All<TextBlock>().Where(t => t.Text is "a" or "b" or "c").ToArray();
        var menu = Assert.IsType<MenuFlyout>(FlyoutBase.GetAttachedFlyout(texts[0]));
        Assert.Equal("Copy", Assert.IsType<global::Avalonia.Controls.MenuItem>(Assert.Single(menu.Items)).Header);
        Assert.Equal("details", TextOf(Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(texts[1])).Content));
        var nested = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(texts[2]));
        var inner = Assert.IsType<AvButton>(nested.Content); // the target is mounted, with its own flyout
        Assert.Equal("inner's own", TextOf(Assert.IsType<Flyout>(inner.Flyout).Content));
    }

    [AvaloniaFact]
    public void Taking_the_modifier_off_or_unmounting_the_control_takes_the_flyout_off_and_unmounts_its_content()
    {
        var log = new List<string>();
        var with = true;
        var host = new TestHost(() => with ? TextBlock("row").AttachedFlyout(Counted(log, "c")) : TextBlock("row"));
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal(["mount c"], log);

        with = false;
        host.Render();
        Assert.Same(text, host.Root.Child);
        Assert.Null(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal(["mount c", "cleanup c"], log);

        with = true;
        host.Render();
        Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text));
        host.Unmount();
        Assert.Null(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal(["mount c", "cleanup c", "mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void A_flyout_element_around_the_control_wins_and_the_modifier_s_flyout_goes_back_in_when_it_goes()
    {
        var log = new List<string>();
        var wrapped = true;
        var host = new TestHost(() =>
        {
            var button = Button("Options").AttachedFlyout(ContentFlyout(Counted(log, "modifier's")));
            return wrapped ? Flyout(button, TextBlock("wrapper's")) : button;
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal("wrapper's", TextOf(Assert.IsType<Flyout>(button.Flyout).Content));
        Assert.Empty(log); // the modifier's content isn't mounted while the wrapper holds the slot

        wrapped = false;
        host.Render();
        Assert.Same(button, host.Root.Child);
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Assert.IsType<Border>(flyout.Content); // the component's
        Assert.Equal(["mount modifier's"], log);

        wrapped = true;
        host.Render();
        Assert.Equal("wrapper's", TextOf(Assert.IsType<Flyout>(button.Flyout).Content));
        Assert.Equal(["mount modifier's", "cleanup modifier's"], log);
    }

    [AvaloniaFact]
    public void A_command_bar_flyout_around_the_control_wins_over_the_modifier()
    {
        var host = new TestHost(() => CommandBarFlyout(
            Button("Edit").AttachedFlyout(ContentFlyout(TextBlock("modifier's"))),
            [CommandBarButton("Cut")]));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Assert.IsType<CommandBar>(flyout.Content);
    }

    [AvaloniaFact]
    public void On_a_drop_down_or_split_button_the_modifier_wins_over_its_own_flyout_which_comes_back_when_the_modifier_goes()
    {
        var with = true;
        var host = new TestHost(() =>
        {
            var drop = DropDownButton("Sort", ContentFlyout(TextBlock("own")));
            var split = SplitButton("Apply", null, ContentFlyout(TextBlock("split's own")));
            return with
                ? VStack(drop.AttachedFlyout(ContentFlyout(TextBlock("modifier's"))), split.AttachedFlyout(ContentFlyout(TextBlock("split modifier's"))))
                : VStack(drop, split);
        });
        var drop = Assert.Single(host.All<AvDropDownButton>());
        var split = Assert.Single(host.All<global::Avalonia.Controls.SplitButton>());
        Assert.Equal("modifier's", TextOf(Assert.IsType<Flyout>(drop.Flyout).Content));
        Assert.Equal("split modifier's", TextOf(Assert.IsType<Flyout>(split.Flyout).Content));

        with = false;
        host.Render();
        Assert.Equal("own", TextOf(Assert.IsType<Flyout>(drop.Flyout).Content));
        Assert.Equal("split's own", TextOf(Assert.IsType<Flyout>(split.Flyout).Content));
    }

    [AvaloniaFact]
    public void A_setter_s_flyout_wins_over_the_modifier_and_an_open_one_keeps_the_slot_until_it_closes()
    {
        // #304: the modifier's flyout is written before the setters, and doesn't take the place of a setter's open one.
        var mine = new Flyout { Content = "mine" };
        var useSetter = true;
        var n = 0; // a new content each render, so no render is skipped
        var host = new TestHost(() =>
        {
            var text = TextBlock("row").AttachedFlyout(ContentFlyout(TextBlock("modifier's " + n++)));
            return useSetter ? text.Set(t => FlyoutBase.SetAttachedFlyout(t, mine)) : text;
        });
        Show(host);
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        Assert.Same(mine, FlyoutBase.GetAttachedFlyout(text));
        host.Render();
        Assert.Same(mine, FlyoutBase.GetAttachedFlyout(text));

        mine.ShowAt(text);
        Dispatcher.UIThread.RunJobs();
        useSetter = false;
        host.Render();
        Assert.Same(mine, FlyoutBase.GetAttachedFlyout(text)); // open: it keeps the slot
        Assert.True(mine.IsOpen);

        mine.Hide();
        Dispatcher.UIThread.RunJobs();
        var modifiers = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text)); // the modifier's goes in once it closes
        Assert.NotSame(mine, modifiers);
        Assert.StartsWith("modifier's", TextOf(modifiers.Content));
    }

    // A component that records each of its renders.
    private static Element Rendered(List<string> log, string label) => Component(_ =>
    {
        log.Add("render " + label);
        return TextBlock(label);
    });

    [AvaloniaFact]
    public void A_handler_s_remount_inside_a_wrapper_never_makes_the_modifier_s_flyout()
    {
        // The handler mounts afresh when the slot holds a control of another type (upstream's #919 guard): that mount sees only
        // the target's own modifiers, so it leaves the flyouts to the update, which sees the wrapper.
        var log = new List<string>();
        var reconciler = new Reconciler();
        Element Edit() => Button("Edit").AttachedFlyout(ContentFlyout(Rendered(log, "modifier's")));
        Element InFlyout() => Flyout(Edit(), TextBlock("wrapper's"));
        Element InCommandBar() => CommandBarFlyout(Edit(), [CommandBarButton("Cut")]);

        var button = Assert.IsType<AvButton>(reconciler.Reconcile(InFlyout(), InFlyout(), new Border(), () => { }));
        Assert.Equal("wrapper's", TextOf(Assert.IsType<Flyout>(button.Flyout).Content));
        button = Assert.IsType<AvButton>(reconciler.Reconcile(InCommandBar(), InCommandBar(), new Border(), () => { }));
        Assert.IsType<CommandBar>(Assert.IsType<Flyout>(button.Flyout).Content);
        Assert.Empty(log);

        button = Assert.IsType<AvButton>(reconciler.Reconcile(Edit(), Edit(), new Border(), () => { })); // no wrapper: it is made
        Assert.Equal(["render modifier's"], log);
        Assert.IsType<Border>(Assert.IsType<Flyout>(button.Flyout).Content);
    }

    [AvaloniaFact]
    public void When_the_slot_passes_between_a_wrapper_and_the_modifier_each_gets_a_flyout_of_its_own()
    {
        var closed = new List<string>();
        var wrapped = true;
        var host = new TestHost(() =>
        {
            var button = Button("Options").AttachedFlyout(ContentFlyout(TextBlock("modifier's")));
            return wrapped ? Flyout(button, TextBlock("wrapper's")) with { IsOpen = true, OnClosed = () => closed.Add("wrapper's") } : button;
        });
        Show(host);
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var wrappers = Assert.IsType<Flyout>(button.Flyout);
        Assert.True(wrappers.IsOpen);

        wrapped = false; // the wrapper goes while its flyout is open: it closes, and the modifier's is another flyout
        host.Render();
        var modifiers = Assert.IsType<Flyout>(button.Flyout);
        Assert.NotSame(wrappers, modifiers);
        Assert.False(wrappers.IsOpen);
        Assert.Equal("modifier's", TextOf(modifiers.Content));

        Click(host, button); // the user opens the modifier's; a wrapper comes: the open flyout goes, the wrapper's is new
        Assert.True(modifiers.IsOpen);
        wrapped = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.False(modifiers.IsOpen);
        var again = Assert.IsType<Flyout>(button.Flyout);
        Assert.NotSame(modifiers, again);
        Assert.Equal("wrapper's", TextOf(again.Content));
        Assert.Empty(closed); // the modifier's closing isn't the wrapper's
    }

    [AvaloniaFact]
    public void A_menu_flyout_wrapper_wins_over_a_content_flyout_modifier_and_the_modifier_s_goes_in_when_it_goes()
    {
        var wrapped = true;
        var host = new TestHost(() =>
        {
            var button = Button("Sort").AttachedFlyout(ContentFlyout(TextBlock("modifier's")));
            return wrapped ? MenuFlyout(button, MenuItem("By name")) : button;
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.IsType<MenuFlyout>(button.Flyout);

        wrapped = false;
        host.Render();
        Assert.Equal("modifier's", TextOf(Assert.IsType<Flyout>(button.Flyout).Content));

        wrapped = true;
        host.Render();
        Assert.IsType<MenuFlyout>(button.Flyout);
    }

    [AvaloniaFact]
    public void When_a_command_bar_flyout_around_the_control_goes_the_modifier_s_flyout_goes_in()
    {
        var wrapped = true;
        var host = new TestHost(() =>
        {
            var button = Button("Edit").AttachedFlyout(ContentFlyout(TextBlock("modifier's")));
            return wrapped ? CommandBarFlyout(button, [CommandBarButton("Cut")]) : button;
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.IsType<CommandBar>(Assert.IsType<Flyout>(button.Flyout).Content);

        wrapped = false;
        host.Render();
        Assert.Same(button, host.Root.Child);
        Assert.Equal("modifier's", TextOf(Assert.IsType<Flyout>(button.Flyout).Content));

        wrapped = true;
        host.Render();
        Assert.IsType<CommandBar>(Assert.IsType<Flyout>(button.Flyout).Content);
    }
}
