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
using AvMenuItem = Avalonia.Controls.MenuItem;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Flyouts (#225): Reactor's Flyout and MenuFlyout as Avalonia's Flyout and MenuFlyout on their target's control, and
/// ContentFlyout in the context flyout slot. A button's click opens them, IsOpen is one-shot, the content is a subtree
/// reconciled in place while the flyout is open or closed, the callbacks are the current render's, and the flyout is taken
/// off, with its content unmounted, when its element or its control goes.
/// </summary>
public sealed class FlyoutTests : IDisposable
{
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

    private static bool IsShown(Control control) => TopLevel.GetTopLevel(control) is not null;

    // A function component that counts its own clicks and records its mounts and cleanups.
    private static Element Counter(List<string> log, string label, Action<Action>? expose = null) => Component(ctx =>
    {
        var (count, setCount) = ctx.UseState(0);
        ctx.UseEffect(() =>
        {
            log.Add("mount " + label);
            return () => log.Add("cleanup " + label);
        });
        expose?.Invoke(() => setCount(count + 1));
        return TextBlock($"{label} {count}");
    });

    [AvaloniaFact]
    public void On_a_button_it_is_the_button_s_flyout_and_a_click_opens_it_with_its_content_and_runs_the_button_s_callback()
    {
        var log = new List<string>();
        var host = new TestHost(() => Flyout(Button("Options", () => log.Add("click")), TextBlock("Sort by")));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal("Options", button.Content);
        Assert.IsType<ButtonElement>(Reconciler.GetElementTag(button)); // the target keeps its own element
        var flyout = FlyoutOf(button);
        var content = Assert.IsType<TextBlock>(flyout.Content);
        Assert.Equal("Sort by", content.Text); // mounted while the flyout is closed, as upstream's
        Assert.False(flyout.IsSet(PopupFlyoutBase.PlacementProperty));
        Assert.False(flyout.IsOpen);

        Click(host, button);
        Assert.Equal(["click"], log);
        Assert.True(flyout.IsOpen);
        Assert.True(IsShown(content));
    }

    [AvaloniaFact]
    public void On_any_other_target_it_is_the_attached_flyout_and_IsOpen_on_mount_opens_it_once_the_target_is_loaded()
    {
        var host = new TestHost(() => Flyout(TextBlock("row"), TextBlock("details")) with { IsOpen = true });
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal("details", Assert.IsType<TextBlock>(flyout.Content).Text);
        Assert.False(flyout.IsOpen); // not loaded yet

        Show(host);
        Assert.True(flyout.IsOpen);
        Assert.Same(text, flyout.Target);
    }

    [AvaloniaFact]
    public void IsOpen_is_one_shot_it_opens_on_a_rising_edge_and_false_does_not_close_it()
    {
        var open = false;
        var n = 0; // a new content each render, so no render is skipped
        var host = new TestHost(() => Flyout(Button("Options"), TextBlock("menu " + n++)) with { IsOpen = open });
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
        Assert.Equal("menu 2", Assert.IsType<TextBlock>(flyout.Content).Text);

        flyout.ShowAt(button);
        open = false;
        host.Render(); // false doesn't close it
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
    }

    [AvaloniaFact]
    public void OnOpened_and_OnClosed_are_the_current_render_s_and_OnClosed_lets_the_state_open_it_again()
    {
        var log = new List<string>();
        Action? setOpenFromOutside = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (open, setOpen) = ctx.UseState(false);
            var (renders, setRenders) = ctx.UseState(0);
            setOpenFromOutside = () => setOpen(true);
            return Flyout(Button($"Options {renders}", () => setRenders(renders + 1)), TextBlock("menu"))
                .Opened(() => log.Add($"opened {renders}"))
                .Closed(() =>
                {
                    log.Add($"closed {renders}");
                    setOpen(false);
                }) with { IsOpen = open };
        }));
        var button = host.All<AvButton>().Single();
        var flyout = FlyoutOf(button);
        Show(host);

        setOpenFromOutside!();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
        TestHost.Click(button); // a render while it is open: the callbacks are this render's
        host.Flush();
        flyout.Hide();
        Dispatcher.UIThread.RunJobs(); // the callbacks are posted
        host.Flush();
        Assert.Equal(["opened 0", "closed 1"], log);

        setOpenFromOutside!(); // OnClosed set the state back, so this is a rising edge
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
        Assert.Equal(["opened 0", "closed 1", "opened 1"], log);
    }

    [AvaloniaFact]
    public void A_skipped_flyout_with_callbacks_leaves_its_target_its_own_element_so_the_target_s_callbacks_still_run()
    {
        // The same element each render, with callbacks: the child diff skips it and refreshes its control's element, which
        // is the target's, not the flyout's.
        var clicks = 0;
        var same = Flyout(Button("Options", () => clicks++), TextBlock("menu")).Closed(() => { });
        var n = 0;
        var host = new TestHost(() => VStack(same, TextBlock("render " + n)));
        var button = host.All<AvButton>().Single();

        n = 1;
        host.Render();
        Assert.IsType<ButtonElement>(Reconciler.GetElementTag(button));
        TestHost.Click(button);
        Assert.Equal(1, clicks);
    }

    [AvaloniaFact]
    public void The_content_is_reconciled_in_place_while_the_flyout_is_open_and_a_component_inside_keeps_its_state()
    {
        var log = new List<string>();
        Action? bump = null;
        var label = "a";
        var host = new TestHost(() => Flyout(Button("Options"),
            VStack(TextBlock("label " + label), Counter(log, "inner", b => bump = b))));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);
        var panel = Assert.IsType<StackPanel>(flyout.Content);
        Show(host);
        bump!(); // the component inside re-renders itself before the flyout has ever opened (the content has no parent)
        host.Flush();
        Assert.Equal("inner 1", Texts(panel)[1]);

        Click(host, button);
        Assert.True(flyout.IsOpen);
        var labelText = Assert.IsType<TextBlock>(panel.Children[0]);
        bump!(); // and while it is open
        host.Flush();
        Assert.Equal("inner 2", Texts(panel)[1]);

        label = "b"; // the parent re-renders the content
        host.Render();
        Assert.True(flyout.IsOpen);
        Assert.Same(panel, flyout.Content);
        Assert.Same(labelText, panel.Children[0]);
        Assert.Equal(["label b", "inner 2"], Texts(panel)); // the component kept its state
        Assert.Equal(["mount inner"], log);
        Assert.True(IsShown(labelText));
    }

    [AvaloniaFact]
    public void A_component_in_the_content_of_an_unchanged_flyout_re_renders_itself_before_it_opens_and_while_it_is_open()
    {
        // The same element each render: the child diff skips it unless the dirty path goes from the content to its target.
        var log = new List<string>();
        Action? bump = null;
        var same = Flyout(Button("Options"), Counter(log, "inner", b => bump = b));
        var host = new TestHost(() => VStack(same));
        var button = host.All<AvButton>().Single();
        var flyout = FlyoutOf(button);
        var text = Assert.IsType<TextBlock>(Assert.IsType<Border>(flyout.Content).Child);
        Show(host);

        bump!(); // never opened: the content has no parent at all
        host.Flush();
        Assert.Equal("inner 1", text.Text);

        Click(host, button);
        Assert.True(flyout.IsOpen);
        bump!();
        host.Flush();
        Assert.Equal("inner 2", text.Text);
        Assert.Equal(["mount inner"], log);
    }

    [AvaloniaFact]
    public void A_component_in_the_content_sees_the_context_the_target_sees_and_follows_its_changes()
    {
        var theme = new Context<string>("none");
        var value = "light";
        var host = new TestHost(() => VStack(
            Flyout(Button("Options"), Component(ctx => TextBlock("theme " + ctx.UseContext(theme)))))
            .Provide(theme, value));
        var flyout = FlyoutOf(host.All<AvButton>().Single());
        var text = Assert.IsType<TextBlock>(Assert.IsType<Border>(flyout.Content).Child);
        Assert.Equal("theme light", text.Text);

        value = "dark";
        host.Render();
        Assert.Equal("theme dark", text.Text);
    }

    [AvaloniaFact]
    public void An_unchanged_flyout_is_not_skipped_when_a_component_in_its_content_read_a_context_value_that_changed()
    {
        // The same element each render: the child diff would skip it, but the context check walks into the content.
        var theme = new Context<string>("none");
        var value = "light";
        var same = Flyout(Button("Options"), Component(ctx => TextBlock("theme " + ctx.UseContext(theme))));
        var host = new TestHost(() => VStack(same).Provide(theme, value));
        var flyout = FlyoutOf(host.All<AvButton>().Single());
        var text = Assert.IsType<TextBlock>(Assert.IsType<Border>(flyout.Content).Child);

        value = "dark";
        host.Render();
        Assert.Equal("theme dark", text.Text);
    }

    [AvaloniaFact]
    public void Content_of_another_kind_replaces_the_last_in_the_open_flyout()
    {
        var log = new List<string>();
        var asButton = false;
        var host = new TestHost(() => Flyout(Button("Options"), asButton ? Button("Apply") : Counter(log, "c")));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);
        Click(host, button);
        Assert.IsType<Border>(flyout.Content);

        asButton = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        var apply = Assert.IsType<AvButton>(flyout.Content);
        Assert.Equal("Apply", apply.Content);
        Assert.True(flyout.IsOpen);
        Assert.Equal(["mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void Taking_the_flyout_off_while_it_is_open_closes_it_unmounts_its_content_and_raises_no_OnClosed()
    {
        var log = new List<string>();
        var wrapped = true;
        var host = new TestHost(() =>
        {
            var target = Button("Options");
            return wrapped ? Flyout(target, Counter(log, "c")).Closed(() => log.Add("closed")) : target;
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);
        Click(host, button);
        Assert.True(flyout.IsOpen);

        wrapped = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(button, host.Root.Child); // the target is updated in place
        Assert.Null(button.Flyout);
        Assert.False(flyout.IsOpen);
        Assert.Null(flyout.Content);
        Assert.Equal(["mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void Unmounting_the_target_while_the_flyout_is_open_closes_it_and_unmounts_its_content()
    {
        var log = new List<string>();
        var shown = true;
        var host = new TestHost(() => shown
            ? VStack(Flyout(Button("Options"), Counter(log, "c")).Closed(() => log.Add("closed")))
            : VStack());
        var button = host.All<AvButton>().Single();
        var flyout = FlyoutOf(button);
        Click(host, button);
        Assert.True(flyout.IsOpen);

        shown = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.False(flyout.IsOpen);
        Assert.Null(button.Flyout);
        Assert.Equal(["mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void A_flyout_the_user_closed_stays_closed_when_its_target_is_replaced()
    {
        var editing = false;
        var host = new TestHost(() => VStack(Flyout(editing ? TextBlock("editing") : Button("Edit"), TextBlock("menu")) with { IsOpen = true }));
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
        Assert.Equal("menu", Assert.IsType<TextBlock>(replaced.Content).Text);
        Assert.Null(button.Flyout); // the old target's flyout went with it
    }

    [AvaloniaFact]
    public void Placement_and_ShowMode_are_written_and_cleared_and_Set_runs_on_the_flyout_after_every_render()
    {
        PlacementMode? placement = PlacementMode.Right;
        FlyoutShowMode? showMode = FlyoutShowMode.Transient;
        var runs = new List<Flyout>();
        var host = new TestHost(() => Flyout(Button("Options"), TextBlock("menu"))
            .Set(f => runs.Add(f)) with { Placement = placement, ShowMode = showMode });
        var flyout = FlyoutOf(Assert.IsType<AvButton>(host.Root.Child));
        Assert.Equal(PlacementMode.Right, flyout.Placement);
        Assert.Equal(FlyoutShowMode.Transient, flyout.ShowMode);
        Assert.Equal([flyout], runs);

        placement = null;
        showMode = null;
        host.Render();
        Assert.False(flyout.IsSet(PopupFlyoutBase.PlacementProperty));
        Assert.False(flyout.IsSet(PopupFlyoutBase.ShowModeProperty));
        Assert.Equal([flyout, flyout], runs);
    }

    [AvaloniaFact]
    public void Keyed_flyouts_move_with_their_targets_and_keep_their_content()
    {
        var order = new[] { "a", "b" };
        var host = new TestHost(() => VStack([.. order.Select(k => Flyout(Button(k).WithKey(k), TextBlock("menu " + k)))]));
        var a = host.All<AvButton>()[0];
        var aContent = FlyoutOf(a).Content;

        order = ["b", "a"];
        host.Render();
        Assert.Same(a, host.All<AvButton>()[1]);
        Assert.Same(aContent, FlyoutOf(a).Content);
        Assert.Equal("menu a", Assert.IsType<TextBlock>(aContent).Text);
    }

    [AvaloniaFact]
    public void The_wrapper_s_modifiers_go_to_the_target_and_the_outermost_of_nested_flyouts_is_attached()
    {
        var log = new List<string>();
        var host = new TestHost(() => Flyout(Flyout(Button("Options"), Counter(log, "inner")), TextBlock("outer")).Margin(4));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal(new Thickness(4), button.Margin);
        Assert.Equal("outer", Assert.IsType<TextBlock>(FlyoutOf(button).Content).Text);
        Assert.Empty(log); // the inner one's content was never mounted
    }

    [AvaloniaFact]
    public void A_null_target_or_content_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => Flyout(null!, TextBlock("x")));
        Assert.Throws<ArgumentNullException>(() => Flyout(Button("x"), null!));
        Assert.Throws<ArgumentNullException>(() => MenuFlyout(null!));
        Assert.Throws<ArgumentNullException>(() => ContentFlyout(null!));
        Assert.Throws<ArgumentException>(() => new TestHost(() => new FlyoutElement(Button("x"), null!)));
        Assert.Throws<ArgumentException>(() => new TestHost(() => new FlyoutElement(null!, TextBlock("x"))));
    }

    // ── MenuFlyout ──────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_menu_flyout_on_a_button_opens_on_a_click_and_its_items_update_in_place_and_call_the_current_callback()
    {
        var log = new List<string>();
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return MenuFlyout(Button("Sort"), MenuItem("Name " + current, () => log.Add("name " + current)), MenuSeparator(),
                MenuItem("Date"));
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.IsType<ButtonElement>(Reconciler.GetElementTag(button));
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        var name = Assert.IsType<AvMenuItem>(menu.Items[0]);
        Assert.IsType<Separator>(menu.Items[1]);

        n = 1;
        host.Render();
        Assert.Same(menu, button.Flyout);
        Assert.Same(name, menu.Items[0]);
        Assert.Equal("Name 1", name.Header);

        Click(host, button);
        Assert.True(menu.IsOpen);
        Click(host, name);
        Assert.Equal(["name 1"], log);
    }

    [AvaloniaFact]
    public void A_menu_flyout_on_any_other_target_is_the_attached_flyout_and_goes_with_its_wrapper()
    {
        var wrapped = true;
        var runs = 0;
        var host = new TestHost(() =>
        {
            var row = TextBlock("row");
            return wrapped ? MenuFlyout(row, MenuItem("Delete")).Set(_ => runs++) : row;
        });
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        var menu = Assert.IsType<MenuFlyout>(FlyoutBase.GetAttachedFlyout(text));
        Assert.Equal("Delete", Assert.IsType<AvMenuItem>(menu.Items[0]).Header);
        Assert.Equal(1, runs);

        wrapped = false;
        host.Render();
        Assert.Same(text, host.Root.Child);
        Assert.Null(FlyoutBase.GetAttachedFlyout(text));
    }

    [AvaloniaFact]
    public void A_flyout_that_becomes_a_menu_flyout_on_the_same_target_unmounts_its_content()
    {
        var log = new List<string>();
        var menu = false;
        var host = new TestHost(() => menu
            ? MenuFlyout(Button("Options"), MenuItem("Copy"))
            : Flyout(Button("Options"), Counter(log, "c")));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var flyout = FlyoutOf(button);

        menu = true;
        host.Render();
        Assert.Same(button, host.Root.Child);
        Assert.Equal("Copy", Assert.IsType<AvMenuItem>(Assert.IsType<MenuFlyout>(button.Flyout).Items[0]).Header);
        Assert.Null(flyout.Content);
        Assert.Equal(["mount c", "cleanup c"], log);
    }

    // ── ContentFlyout in the context flyout slot ────────────────────

    [AvaloniaFact]
    public void A_content_flyout_is_the_control_s_context_flyout_with_its_content_reconciled_in_place()
    {
        var log = new List<string>();
        var label = "a";
        PlacementMode? placement = PlacementMode.Bottom;
        var host = new TestHost(() => TextBlock("row").ContextFlyout(ContentFlyout(VStack(TextBlock(label), Counter(log, "c")), placement)));
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(text.ContextFlyout);
        Assert.Equal(PlacementMode.Bottom, flyout.Placement);
        var panel = Assert.IsType<StackPanel>(flyout.Content);
        Show(host);
        flyout.ShowAt(text); // as a right-click does
        Dispatcher.UIThread.RunJobs();
        Assert.True(IsShown(panel));

        label = "b";
        placement = null;
        host.Render();
        Assert.Same(flyout, text.ContextFlyout);
        Assert.Same(panel, flyout.Content);
        Assert.Equal("b", Assert.IsType<TextBlock>(panel.Children[0]).Text);
        Assert.False(flyout.IsSet(PopupFlyoutBase.PlacementProperty));
        Assert.Equal(["mount c"], log);
    }

    [AvaloniaFact]
    public void A_context_flyout_switches_between_a_menu_and_content_and_goes_with_its_modifier()
    {
        var log = new List<string>();
        var kind = "menu";
        var host = new TestHost(() =>
        {
            var row = TextBlock("row");
            return kind switch
            {
                "menu" => row.ContextFlyout(MenuItems(MenuItem("Copy"))),
                "content" => row.ContextFlyout(ContentFlyout(Counter(log, "c"))),
                _ => row,
            };
        });
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        Assert.IsType<MenuFlyout>(text.ContextFlyout);

        kind = "content";
        host.Render();
        var flyout = Assert.IsType<Flyout>(text.ContextFlyout);
        Assert.IsType<Border>(flyout.Content);
        Assert.Equal(["mount c"], log);

        kind = "menu";
        host.Render();
        Assert.IsType<MenuFlyout>(text.ContextFlyout);
        Assert.Null(flyout.Content);
        Assert.Equal(["mount c", "cleanup c"], log);

        kind = "content";
        host.Render();
        kind = "none";
        host.Render();
        Assert.Null(text.ContextFlyout);
        Assert.Equal(["mount c", "cleanup c", "mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void Any_element_is_a_context_flyout_s_content_and_a_flyout_element_there_is_mounted_as_itself()
    {
        var host = new TestHost(() => VStack(
            TextBlock("a").ContextFlyout(TextBlock("details")),
            TextBlock("b").ContextFlyout(Flyout(Button("inner"), TextBlock("inner's own")))));
        var texts = host.All<TextBlock>();
        var plain = Assert.IsType<Flyout>(texts[0].ContextFlyout);
        Assert.Equal("details", Assert.IsType<TextBlock>(plain.Content).Text);
        var nested = Assert.IsType<Flyout>(texts[1].ContextFlyout);
        var inner = Assert.IsType<AvButton>(nested.Content); // the target is mounted, with its own flyout
        Assert.Equal("inner's own", Assert.IsType<TextBlock>(FlyoutOf(inner).Content).Text);
    }

    [AvaloniaFact]
    public void A_context_flyout_and_a_flyout_on_one_button_are_two_slots()
    {
        var host = new TestHost(() => Flyout(Button("Options").ContextFlyout(ContentFlyout(TextBlock("context"))), TextBlock("click")));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal("click", Assert.IsType<TextBlock>(FlyoutOf(button).Content).Text);
        Assert.Equal("context", Assert.IsType<TextBlock>(Assert.IsType<Flyout>(button.ContextFlyout).Content).Text);

        host.Unmount();
        Assert.Null(button.Flyout);
        Assert.Null(button.ContextFlyout);
    }

    // ── The guide's examples (FlyoutExamples) ───────────────────────

    [AvaloniaFact]
    public void The_guide_s_flyout_opens_from_its_button_and_its_check_box_re_renders_the_button_while_it_is_open()
    {
        var host = new TestHost(() => Component(FlyoutExamples.FilterButton));
        var button = host.All<AvButton>().Single();
        var flyout = FlyoutOf(button);
        Assert.Equal(PlacementMode.Bottom, flyout.Placement);
        Click(host, button);
        Assert.True(flyout.IsOpen);
        var check = Assert.IsType<CheckBox>(Assert.IsType<StackPanel>(flyout.Content).Children[1]);
        Click(host, check);
        host.Flush();
        Assert.Equal("Filter: unread", button.Content);
        Assert.True(flyout.IsOpen);
        Assert.True(check.IsChecked);
    }

    [AvaloniaFact]
    public void The_guide_s_menu_flyout_sorts_by_the_item_chosen()
    {
        var sorted = new List<string>();
        var host = new TestHost(() => FlyoutExamples.SortButton(sorted.Add));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        Click(host, button);
        Click(host, Assert.IsType<AvMenuItem>(menu.Items[1]));
        Assert.Equal(["date"], sorted);
    }

    [AvaloniaFact]
    public void The_guide_s_context_flyout_edits_its_own_state_and_renames()
    {
        var renamed = new List<string>();
        var host = new TestHost(() => FlyoutExamples.Row("notes.txt", renamed.Add));
        var text = Assert.IsType<TextBlock>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(text.ContextFlyout);
        Show(host);
        flyout.ShowAt(text);
        Dispatcher.UIThread.RunJobs();
        var row = Assert.IsType<StackPanel>(Assert.IsType<Border>(flyout.Content).Child);
        Assert.IsType<TextBox>(row.Children[0]).Text = "todo.txt"; // as typing does
        Dispatcher.UIThread.RunJobs(); // Avalonia raises TextChanged after the write
        host.Flush();
        Click(host, Assert.IsType<AvButton>(row.Children[1]));
        Assert.Equal(["todo.txt"], renamed);
    }

    [AvaloniaFact]
    public void The_guide_s_popup_opens_on_save_and_a_click_outside_closes_it_and_resets_the_state()
    {
        var host = new TestHost(() => Component(FlyoutExamples.SavedNotice));
        var window = Show(host);
        var save = host.All<AvButton>().Single();
        var popup = host.All<Popup>().Single();
        Click(host, save);
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen);

        window.MouseDown(new Point(700, 350), MouseButton.Left);
        window.MouseUp(new Point(700, 350), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.False(popup.IsOpen);
        Click(host, save); // the state went back to false, so this opens it again
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen);
    }

    private static List<string?> Texts(Panel panel) => panel.Children.Select(c => c switch
    {
        TextBlock t => t.Text,
        Border { Child: TextBlock t } => t.Text,
        _ => null,
    }).ToList();

    [AvaloniaFact]
    public void A_flyout_s_own_setters_run_before_IsOpen_opens_it()
    {
        // #304: a flyout element's actions run on the flyout at once, not at the end of its target's update.
        var open = false;
        var n = 0; // a new content each render, so no render is skipped
        PlacementMode? whenOpened = null;
        var host = new TestHost(() => Flyout(Button("Options"), TextBlock("menu " + n++))
            .Set(f => f.Placement = open ? PlacementMode.Right : PlacementMode.Left) with { IsOpen = open });
        var flyout = FlyoutOf(Assert.IsType<AvButton>(host.Root.Child));
        flyout.Opening += (_, _) => whenOpened ??= flyout.Placement;
        Show(host);

        open = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
        Assert.Equal(PlacementMode.Right, whenOpened);
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }
}
