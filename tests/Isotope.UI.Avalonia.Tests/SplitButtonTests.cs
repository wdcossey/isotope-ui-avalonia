using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;
using AvDropDownButton = Avalonia.Controls.DropDownButton;
using AvMenuItem = Avalonia.Controls.MenuItem;
using AvSplitButton = Avalonia.Controls.SplitButton;
using AvToggleSplitButton = Avalonia.Controls.ToggleSplitButton;
using AvToolTip = Avalonia.Controls.ToolTip;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The drop-down and split buttons (#226), in a headless window: DropDownButton opens its flyout on a click; SplitButton's
/// primary part calls its callback or command and its arrow opens the flyout; ToggleSplitButton's primary part toggles its
/// controlled IsChecked, whose writes don't echo. A menu is an Avalonia MenuFlyout made once and updated in place, a
/// ContentFlyout or any other element (#256) an Avalonia Flyout whose content is reconciled in place, and an element
/// content is reconciled in place.
/// </summary>
public sealed class SplitButtonTests : IDisposable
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
        var window = new Window { Width = 600, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    // A real headless click on a control, in the window or in a popup.
    private void Click(TestHost host, Control control)
    {
        Show(host);
        var top = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("the control isn't shown");
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("the control isn't shown");
        top.MouseDown(centre, MouseButton.Left);
        top.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // A split button's two parts, from Avalonia's template.
    private AvButton Part(TestHost host, AvSplitButton button, string name)
    {
        Show(host);
        return button.GetVisualDescendants().OfType<AvButton>().Single(b => b.Name == name);
    }

    private AvButton Primary(TestHost host, AvSplitButton button) => Part(host, button, "PART_PrimaryButton");

    private AvButton Arrow(TestHost host, AvSplitButton button) => Part(host, button, "PART_SecondaryButton");

    private static AvMenuItem Item(MenuFlyout flyout, int index) => Assert.IsType<AvMenuItem>(flyout.Items[index]);

    // A function component that counts its own bumps and records its mounts and cleanups.
    private static Element Counted(List<string> log, string label, Action<Action>? expose = null) => Component(ctx =>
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

    private static List<string> TextsIn(Control root) =>
        (root is TextBlock self ? [self] : root.GetLogicalDescendants().OfType<TextBlock>()).Select(t => t.Text ?? "").ToList();

    // A child component with its own state, to see that an element content is reconciled in place.
    private static Func<RenderContext, Element> Counter(Action<Action> exposeBump) => ctx =>
    {
        var (n, setN) = ctx.UseState(0);
        exposeBump(() => setN(n + 1));
        return TextBlock("count " + n);
    };

    // ── DropDownButton ──────────────────────────────────────────────

    [AvaloniaFact]
    public void DropDownButton_is_Avalonia_s_and_a_click_opens_its_menu_whose_item_runs_its_callback()
    {
        var log = new List<string>();
        var host = new TestHost(() => DropDownButton("Sort", MenuItems(
            MenuItem("By name", () => log.Add("name")),
            MenuSeparator(),
            MenuItem("By date", () => log.Add("date")))));
        var button = Assert.IsType<AvDropDownButton>(host.Root.Child);
        Assert.Equal("Sort", button.Content);
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
        Assert.Equal(3, flyout.Items.Count);
        Assert.Equal("By name", Item(flyout, 0).Header);
        Assert.IsType<Separator>(flyout.Items[1]);
        Assert.False(flyout.IsOpen);

        Click(host, button);
        Assert.True(flyout.IsOpen);
        var byDate = Item(flyout, 2);
        Assert.NotNull(TopLevel.GetTopLevel(byDate)); // shown in the flyout's popup

        Click(host, byDate);
        Assert.Equal(["date"], log);
        Assert.False(flyout.IsOpen); // choosing an item closes the menu
    }

    [AvaloniaFact]
    public void A_drop_down_button_s_menu_is_updated_in_place_and_an_item_calls_the_current_render_s_callback()
    {
        var log = new List<string>();
        var n = 1;
        var host = new TestHost(() =>
        {
            var current = n;
            return DropDownButton("Pick", MenuItems(MenuItem("Item " + current, () => log.Add("chose " + current))));
        });
        var button = Assert.IsType<AvDropDownButton>(host.Root.Child);
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
        Click(host, button);
        var item = Item(flyout, 0);

        n = 2;
        host.Render(); // while it is open
        Assert.Same(flyout, button.Flyout);
        Assert.Same(item, Item(flyout, 0));
        Assert.Equal("Item 2", item.Header);
        Assert.True(flyout.IsOpen);

        Click(host, item);
        Assert.Equal(["chose 2"], log);
    }

    [AvaloniaFact]
    public void A_menu_that_goes_is_taken_off_and_a_flyout_set_otherwise_is_left_alone()
    {
        var mode = 0;
        var theirs = new Flyout { Content = "theirs" };
        var host = new TestHost(() => mode switch
        {
            0 => DropDownButton("Pick", MenuItems(MenuItem("A"))),
            1 => DropDownButton("Pick " + mode),
            _ => DropDownButton("Pick", MenuItems(MenuItem("A"))).Set(b => b.Flyout = theirs),
        });
        var button = Assert.IsType<AvDropDownButton>(host.Root.Child);
        Assert.IsType<MenuFlyout>(button.Flyout);

        mode = 1;
        host.Render();
        Assert.Null(button.Flyout);

        // A flyout the app set on the control itself isn't the element's to clear.
        button.Flyout = theirs;
        host.Render();
        Assert.Same(theirs, button.Flyout);

        // A setter runs after the menu is written, so its flyout wins.
        mode = 2;
        host.Render();
        Assert.Same(theirs, button.Flyout);
        host.Render();
        Assert.Same(theirs, button.Flyout);
    }

    [AvaloniaFact]
    public void An_open_flyout_a_setter_or_a_command_bar_flyout_put_in_the_slot_stays_open_across_renders()
    {
        // Avalonia hides the open flyout when the slot changes: the menu doesn't take the slot back on an update.
        var n = 0;
        var theirs = new Flyout { Content = "theirs" };
        var host = new TestHost(() => VStack(
            DropDownButton("Pick " + n, MenuItems(MenuItem("A"))).Set(b => b.Flyout = theirs),
            CommandBarFlyout(SplitButton("Send " + n, null, MenuItems(MenuItem("Later"))), [CommandBarButton("Cut")])));
        var drop = Assert.Single(host.All<AvDropDownButton>());
        var split = Assert.Single(host.All<AvSplitButton>());
        Assert.Same(theirs, drop.Flyout);
        var bar = Assert.IsType<Flyout>(split.Flyout); // the command bar flyout, written after the menu
        Click(host, drop);
        Assert.True(theirs.IsOpen);

        n = 1;
        host.Render();
        Assert.Equal("Pick 1", drop.Content);
        Assert.True(theirs.IsOpen);
        Assert.Same(theirs, drop.Flyout);
        theirs.Hide();
        Dispatcher.UIThread.RunJobs();

        Click(host, Arrow(host, split));
        Assert.True(bar.IsOpen);
        n = 2;
        host.Render();
        Assert.Equal("Send 2", split.Content);
        Assert.Same(bar, split.Flyout);
        Assert.True(bar.IsOpen);
    }

    [AvaloniaFact]
    public void When_a_command_bar_flyout_around_the_button_goes_the_menu_is_back_in_the_slot_at_once()
    {
        var wrapped = true;
        var host = new TestHost(() =>
        {
            var button = DropDownButton("Pick", MenuItems(MenuItem("A")));
            return wrapped ? CommandBarFlyout(button, [CommandBarButton("Cut")]) : button;
        });
        var drop = Assert.Single(host.All<AvDropDownButton>());
        Assert.IsType<Flyout>(drop.Flyout);

        wrapped = false;
        host.Render();
        Assert.Same(drop, Assert.Single(host.All<AvDropDownButton>()));
        Assert.IsType<MenuFlyout>(drop.Flyout);
    }

    [AvaloniaFact]
    public void When_an_open_command_bar_flyout_around_a_split_button_goes_its_menu_is_back_and_a_menu_that_comes_leaves_it_open()
    {
        // The same menu element on every render, so a render that changes nothing else about the button is skipped.
        var menu = MenuItems(MenuItem("Later"));
        var wrapped = true;
        var withMenu = false;
        var host = new TestHost(() =>
        {
            var button = SplitButton("Send", null, withMenu ? menu : null);
            return wrapped ? CommandBarFlyout(button, [CommandBarButton("Cut")]) : button;
        });
        var split = Assert.Single(host.All<AvSplitButton>());
        var bar = Assert.IsType<Flyout>(split.Flyout);
        Click(host, Arrow(host, split));
        Assert.True(bar.IsOpen);

        withMenu = true; // the menu comes while the bar flyout is open: it stays open
        host.Render();
        Assert.Same(bar, split.Flyout);
        Assert.True(bar.IsOpen);

        wrapped = false; // the wrapper goes while its flyout is open
        host.Render();
        Assert.IsType<MenuFlyout>(split.Flyout);
        host.Render(); // skipped
        Click(host, Arrow(host, split));
        Assert.True(Assert.IsType<MenuFlyout>(split.Flyout).IsOpen);
    }

    [AvaloniaFact]
    public void A_placement_a_setter_writes_on_the_menu_is_not_cleared_and_written_again_on_each_render()
    {
        var n = 0;
        var host = new TestHost(() => DropDownButton("Sort " + n, MenuItems(MenuItem("A")))
            .Set(b => ((MenuFlyout)b.Flyout!).Placement = PlacementMode.Top));
        var flyout = Assert.IsType<MenuFlyout>(Assert.IsType<AvDropDownButton>(host.Root.Child).Flyout);
        Assert.Equal(PlacementMode.Top, flyout.Placement);
        var writes = 0;
        flyout.PropertyChanged += (_, e) => { if (e.Property == PopupFlyoutBase.PlacementProperty) writes++; };

        n = 1;
        host.Render();
        Assert.Equal(PlacementMode.Top, flyout.Placement);
        Assert.Equal(0, writes);
    }

    [AvaloniaFact]
    public void A_menu_s_placement_is_written_and_cleared()
    {
        PlacementMode? placement = PlacementMode.Top;
        var host = new TestHost(() => DropDownButton("Pick", placement is { } p
            ? MenuItems(p, MenuItem("A"))
            : MenuItems(MenuItem("A"))));
        var flyout = Assert.IsType<MenuFlyout>(Assert.IsType<AvDropDownButton>(host.Root.Child).Flyout);
        Assert.Equal(PlacementMode.Top, flyout.Placement);

        placement = null;
        host.Render();
        Assert.False(flyout.IsSet(PopupFlyoutBase.PlacementProperty));
    }

    [AvaloniaFact]
    public void An_element_content_is_reconciled_in_place_so_a_component_inside_keeps_its_state()
    {
        Action bump = () => { };
        var label = "a";
        var host = new TestHost(() => VStack(
            DropDownButton(HStack(TextBlock(label), Component(Counter(b => bump = b))), MenuItems(MenuItem("x"))),
            SplitButton(TextBlock("split " + label)),
            ToggleSplitButton(TextBlock("toggle " + label))));
        var drop = host.All<AvDropDownButton>()[0];
        bump();
        host.Flush();
        Assert.Contains("count 1", host.Texts());
        var text = host.All<TextBlock>().Single(t => t.Text == "split a");

        label = "b";
        host.Render();
        Assert.Same(drop, host.All<AvDropDownButton>()[0]);
        Assert.Contains("count 1", host.Texts()); // the component kept its state
        Assert.Contains("b", host.Texts());
        Assert.Same(text, host.All<TextBlock>().Single(t => t.Text == "split b")); // updated in place
        Assert.Contains("toggle b", host.Texts());
    }

    // ── SplitButton ─────────────────────────────────────────────────

    [AvaloniaFact]
    public void SplitButton_s_primary_part_calls_its_callback_and_its_arrow_opens_the_menu()
    {
        var log = new List<string>();
        var host = new TestHost(() => SplitButton("Send", () => log.Add("send"), MenuItems(
            MenuItem("Send later", () => log.Add("later")))));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        Assert.Equal("Send", button.Content);
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);

        Click(host, Primary(host, button));
        Assert.Equal(["send"], log);
        Assert.False(flyout.IsOpen);

        Click(host, Arrow(host, button));
        Assert.True(flyout.IsOpen);
        Assert.Equal(["send"], log); // the arrow isn't a click

        Click(host, Item(flyout, 0));
        Assert.Equal(["send", "later"], log);
    }

    [AvaloniaFact]
    public void A_split_button_s_content_and_menu_are_written_when_they_change()
    {
        var content = 1;
        var menu = 1;
        var host = new TestHost(() => SplitButton("Send " + content, null, MenuItems(MenuItem("Later " + menu))));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);

        content = 2;
        host.Render();
        Assert.Equal("Send 2", button.Content);

        menu = 2; // the menu alone
        host.Render();
        Assert.Same(flyout, button.Flyout);
        Assert.Equal("Later 2", Item(flyout, 0).Header);
    }

    [AvaloniaFact]
    public void A_split_button_s_command_shortcut_runs_it_and_its_description_is_the_tooltip()
    {
        var log = new List<string>();
        var host = new TestHost(() => SplitButton(new Command
        {
            Label = "Send", Execute = () => log.Add("send"), Description = "Send the mail", Accelerator = new(Key.Enter, KeyModifiers.Control),
        }));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        Assert.Equal(new KeyGesture(Key.Enter, KeyModifiers.Control), AcceleratorScope.Get(button));
        Assert.Equal("Send the mail", AvToolTip.GetTip(button));
        Assert.Equal("Send the mail", AutomationProperties.GetHelpText(button));

        Show(host);
        TopLevel.GetTopLevel(button)!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["send"], log);
    }

    [AvaloniaFact]
    public void A_split_button_s_click_calls_the_current_render_s_callback()
    {
        var log = new List<string>();
        var n = 1;
        var host = new TestHost(() =>
        {
            var current = n;
            return SplitButton("Go", () => log.Add("go " + current));
        });
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        n = 2;
        host.Render();
        Assert.Same(button, host.Root.Child);
        Click(host, Primary(host, button));
        Assert.Equal(["go 2"], log);
    }

    [AvaloniaFact]
    public void A_split_button_s_command_runs_on_the_primary_part_and_disables_the_button_while_it_can_t_run()
    {
        var log = new List<string>();
        var canRun = true;
        var host = new TestHost(() => SplitButton(
            new Command { Label = "Publish", CanExecute = canRun, Execute = () => log.Add("publish") },
            MenuItems(MenuItem("Publish as draft", () => log.Add("draft")))));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        Assert.Equal("Publish", button.Content);
        Assert.NotNull(button.Command);

        Click(host, Primary(host, button));
        Assert.Equal(["publish"], log);

        canRun = false;
        host.Render();
        Assert.False(button.IsEffectivelyEnabled);
        Click(host, Primary(host, button));
        Assert.Equal(["publish"], log);

        canRun = true;
        host.Render();
        Assert.True(button.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void The_callback_wins_over_the_command_and_the_Command_modifier_clears_it()
    {
        var log = new List<string>();
        var cmd = new Command { Label = "Run", Execute = () => log.Add("command") };
        var withCallback = true;
        var host = new TestHost(() => withCallback
            ? new SplitButtonElement("Run", () => log.Add("click")) { Command = cmd }
            : SplitButton("Run", () => log.Add("click")).Command(cmd));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        Click(host, Primary(host, button));
        Assert.Equal(["click"], log);

        withCallback = false;
        host.Render();
        Click(host, Primary(host, button));
        Assert.Equal(["click", "command"], log);
    }

    [AvaloniaFact]
    public void A_command_that_goes_is_taken_off_the_split_button()
    {
        var withCommand = true;
        var host = new TestHost(() => withCommand
            ? SplitButton(new Command { Label = "Go", CanExecute = false, Execute = () => { } })
            : SplitButton("Go"));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        Show(host);
        Assert.False(button.IsEffectivelyEnabled);

        withCommand = false;
        host.Render();
        Assert.Null(button.Command);
        Assert.True(button.IsEffectivelyEnabled);
    }

    // ── ToggleSplitButton ───────────────────────────────────────────

    [AvaloniaFact]
    public void ToggleSplitButton_is_controlled_a_click_reaches_the_callback_and_the_state_s_write_does_not_echo()
    {
        var log = new List<bool>();
        var host = new TestHost(() => Component(ctx =>
        {
            var (bold, setBold) = ctx.UseState(false);
            return ToggleSplitButton("Bold", bold, v => { log.Add(v); setBold(v); }, MenuItems(MenuItem("Italic")));
        }));
        var button = Assert.Single(host.All<AvToggleSplitButton>());
        Assert.False(button.IsChecked);

        Click(host, Primary(host, button));
        Assert.True(button.IsChecked);
        Assert.Equal([true], log);
        host.Flush(); // the state's re-render writes nothing back through the callback
        Assert.True(button.IsChecked);
        Assert.Equal([true], log);

        Click(host, Primary(host, button));
        host.Flush();
        Assert.False(button.IsChecked);
        Assert.Equal([true, false], log);
    }

    [AvaloniaFact]
    public void A_toggle_split_button_s_IsChecked_written_by_the_app_does_not_reach_its_callback()
    {
        var log = new List<bool>();
        var isChecked = false;
        var host = new TestHost(() => ToggleSplitButton("Bold", isChecked, log.Add));
        var button = Assert.IsType<AvToggleSplitButton>(host.Root.Child);
        Show(host);

        isChecked = true;
        host.Render();
        Assert.True(button.IsChecked);
        isChecked = false;
        host.Render();
        Assert.False(button.IsChecked);
        Assert.Empty(log);

        // A click still reaches it afterwards: the write left nothing armed.
        Click(host, Primary(host, button));
        Assert.Equal([true], log);
    }

    [AvaloniaFact]
    public void A_toggle_the_state_ignores_is_put_back_when_the_element_next_updates()
    {
        // As upstream's controlled value: an equal element is skipped (upstream's arm compares IsChecked), and the next
        // update writes the element's value over the control's, without echoing it to the callback.
        var log = new List<bool>();
        var label = "Bold";
        var host = new TestHost(() => ToggleSplitButton(label, false, log.Add));
        var button = Assert.IsType<AvToggleSplitButton>(host.Root.Child);
        Click(host, Primary(host, button));
        Assert.Equal([true], log);
        Assert.True(button.IsChecked);

        label = "Bold!";
        host.Render();
        Assert.False(button.IsChecked); // the element's value is the authority
        Assert.Equal([true], log);
    }

    [AvaloniaFact]
    public void An_unset_IsChecked_leaves_the_control_its_own_state()
    {
        var label = "Bold";
        var host = new TestHost(() => ToggleSplitButton(label));
        var button = Assert.IsType<AvToggleSplitButton>(host.Root.Child);
        Click(host, Primary(host, button));
        Assert.True(button.IsChecked);
        label = "Bold!"; // an update, not a skip
        host.Render();
        Assert.Equal("Bold!", button.Content);
        Assert.True(button.IsChecked);
    }

    [AvaloniaFact]
    public void A_toggle_split_button_s_arrow_opens_its_menu_without_toggling()
    {
        var log = new List<bool>();
        var host = new TestHost(() => ToggleSplitButton("Bold", false, log.Add, MenuItems(MenuItem("Italic"))));
        var button = Assert.IsType<AvToggleSplitButton>(host.Root.Child);
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
        Click(host, Arrow(host, button));
        Assert.True(flyout.IsOpen);
        Assert.False(button.IsChecked);
        Assert.Empty(log);
    }

    [AvaloniaFact]
    public void A_toggle_split_button_s_command_runs_on_each_toggle_unless_the_callback_is_set()
    {
        var log = new List<string>();
        var cmd = new Command { Label = "Bold", Execute = () => log.Add("command") };
        var withCallback = false;
        var host = new TestHost(() => withCallback
            ? ToggleSplitButton("Bold", default, v => log.Add("toggled " + v)) with { Command = cmd }
            : ToggleSplitButton(cmd));
        var button = Assert.IsType<AvToggleSplitButton>(host.Root.Child);
        Assert.Equal("Bold", button.Content);

        Click(host, Primary(host, button));
        Click(host, Primary(host, button));
        Assert.Equal(["command", "command"], log);

        withCallback = true;
        host.Render();
        Click(host, Primary(host, button));
        Assert.Equal(["command", "command", "toggled True"], log);

        Assert.Same(cmd, ToggleSplitButton("x", true, v => { }).Command(cmd).Command);
        Assert.Null(ToggleSplitButton("x", true, v => { }).Command(cmd).OnIsCheckedChanged);
    }

    // ── Any flyout (#256) ───────────────────────────────────────────

    [AvaloniaFact]
    public void A_split_button_s_arrow_opens_a_content_flyout_whose_content_is_reconciled_in_place_while_it_is_open()
    {
        var log = new List<string>();
        Action? bump = null;
        var label = "a";
        var host = new TestHost(() => SplitButton("Apply", null, ContentFlyout(
            VStack(TextBlock("label " + label), Counted(log, "inner", b => bump = b)), PlacementMode.Bottom)));
        var button = Assert.IsType<AvSplitButton>(host.Root.Child);
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Assert.Equal(PlacementMode.Bottom, flyout.Placement);
        var panel = Assert.IsType<StackPanel>(flyout.Content);
        Assert.False(flyout.IsOpen);

        Click(host, Arrow(host, button));
        Assert.True(flyout.IsOpen);
        var labelText = Assert.IsType<TextBlock>(panel.Children[0]);
        Assert.NotNull(TopLevel.GetTopLevel(labelText)); // shown in the flyout's popup
        bump!(); // the component inside re-renders itself while it is open
        host.Flush();
        Assert.Equal(["label a", "inner 1"], TextsIn(panel));

        label = "b"; // the parent re-renders the content
        host.Render();
        Assert.True(flyout.IsOpen);
        Assert.Same(flyout, button.Flyout);
        Assert.Same(panel, flyout.Content);
        Assert.Same(labelText, panel.Children[0]);
        Assert.Equal(["label b", "inner 1"], TextsIn(panel)); // the component kept its state
        Assert.Equal(["mount inner"], log);
    }

    [AvaloniaFact]
    public void Any_element_is_a_drop_down_s_flyout_content_and_a_flyout_element_there_is_mounted_as_itself()
    {
        var host = new TestHost(() => VStack(
            DropDownButton("Details", TextBlock("details")),
            ToggleSplitButton("Bold", false, null, Flyout(Button("inner"), TextBlock("inner's own"))),
            SplitButton(new Command { Label = "Send", Execute = () => { } }, ContentFlyout(TextBlock("later")))));
        var drop = Assert.Single(host.All<AvDropDownButton>());
        Assert.Equal("details", Assert.IsType<TextBlock>(Assert.IsType<Flyout>(drop.Flyout).Content).Text);
        var toggle = Assert.Single(host.All<AvToggleSplitButton>());
        var inner = Assert.IsType<AvButton>(Assert.IsType<Flyout>(toggle.Flyout).Content); // the target, with its own flyout
        Assert.Equal("inner's own", Assert.IsType<TextBlock>(Assert.IsType<Flyout>(inner.Flyout).Content).Text);
        var send = Assert.Single(host.All<AvSplitButton>(), b => b is not AvToggleSplitButton);
        Assert.Equal("later", Assert.IsType<TextBlock>(Assert.IsType<Flyout>(send.Flyout).Content).Text);

        Click(host, drop);
        Assert.True(drop.Flyout!.IsOpen);
    }

    [AvaloniaFact]
    public void A_component_in_an_unchanged_content_flyout_re_renders_itself_and_follows_a_context_change()
    {
        // The same element each render: the button is skipped unless the dirty path or the context check reaches its flyout.
        var log = new List<string>();
        Action? bump = null;
        var theme = new Context<string>("none");
        var value = "light";
        var same = SplitButton("Apply", null, ContentFlyout(VStack(
            Counted(log, "inner", b => bump = b),
            Component(ctx => TextBlock("theme " + ctx.UseContext(theme))))));
        var host = new TestHost(() => VStack(same).Provide(theme, value));
        var button = Assert.Single(host.All<AvSplitButton>());
        var panel = Assert.IsType<StackPanel>(Assert.IsType<Flyout>(button.Flyout).Content);
        Show(host);
        Assert.Equal(["inner 0", "theme light"], TextsIn(panel));

        bump!(); // never opened: the content has no parent at all
        host.Flush();
        Assert.Equal(["inner 1", "theme light"], TextsIn(panel));

        value = "dark";
        host.Render();
        Assert.Equal(["inner 1", "theme dark"], TextsIn(panel));
        Assert.Equal(["mount inner"], log);
    }

    [AvaloniaFact]
    public void The_flyout_switches_between_a_menu_and_content_and_is_taken_off_when_the_element_has_none()
    {
        var log = new List<string>();
        var kind = "menu";
        var host = new TestHost(() => DropDownButton("Pick", kind switch
        {
            "menu" => MenuItems(MenuItem("A")),
            "content" => ContentFlyout(Counted(log, "c")),
            _ => null,
        }));
        var button = Assert.IsType<AvDropDownButton>(host.Root.Child);
        Assert.IsType<MenuFlyout>(button.Flyout);

        kind = "content";
        host.Render();
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Assert.Equal(["mount c"], log);

        kind = "menu";
        host.Render();
        Assert.IsType<MenuFlyout>(button.Flyout);
        Assert.Null(flyout.Content);
        Assert.Equal(["mount c", "cleanup c"], log);

        kind = "content";
        host.Render();
        kind = "none";
        host.Render();
        Assert.Null(button.Flyout);
        Assert.Equal(["mount c", "cleanup c", "mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void Unmounting_the_button_while_its_content_flyout_is_open_closes_it_and_unmounts_its_content()
    {
        var log = new List<string>();
        var shown = true;
        var host = new TestHost(() => VStack(shown ? SplitButton("Apply", null, ContentFlyout(Counted(log, "c"))) : TextBlock("gone")));
        var button = Assert.Single(host.All<AvSplitButton>());
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Click(host, Arrow(host, button));
        Assert.True(flyout.IsOpen);

        shown = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.False(flyout.IsOpen);
        Assert.Null(flyout.Content);
        Assert.Null(button.Flyout);
        Assert.Equal(["mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void A_flyout_element_around_the_button_wins_and_when_it_goes_while_open_the_button_s_own_is_back_at_once()
    {
        // The same button element on every render, so a render that changes nothing else about it is skipped.
        var log = new List<string>();
        var same = SplitButton("Apply", null, ContentFlyout(Counted(log, "own")));
        var wrapped = true;
        var host = new TestHost(() => wrapped ? Flyout(same, TextBlock("outer")) : same);
        var button = Assert.Single(host.All<AvSplitButton>());
        var outer = Assert.IsType<Flyout>(button.Flyout);
        Assert.Equal("outer", Assert.IsType<TextBlock>(outer.Content).Text);
        Assert.Equal(["mount own"], log); // the button's own flyout is mounted, out of the slot
        Click(host, Arrow(host, button));
        Assert.True(outer.IsOpen);

        wrapped = false; // the wrapper goes while its flyout is open
        host.Render();
        var own = Assert.IsType<Flyout>(button.Flyout);
        Assert.NotSame(outer, own);
        Assert.Equal("own 0", TextsIn(Assert.IsAssignableFrom<Control>(own.Content)).Single());
        host.Render(); // skipped
        Assert.Same(own, button.Flyout);
        Click(host, Arrow(host, button));
        Assert.True(own.IsOpen);
        Assert.Equal(["mount own"], log);
    }

    [AvaloniaFact]
    public void A_content_flyout_that_comes_while_another_flyout_in_the_slot_is_open_leaves_it_open()
    {
        var withOwn = false;
        var label = 0;
        var host = new TestHost(() => Flyout(
            SplitButton("Apply " + label, null, withOwn ? ContentFlyout(TextBlock("own")) : null), TextBlock("outer")));
        var button = Assert.Single(host.All<AvSplitButton>());
        var outer = Assert.IsType<Flyout>(button.Flyout);
        Click(host, Arrow(host, button));
        Assert.True(outer.IsOpen);

        withOwn = true;
        host.Render();
        Assert.Same(outer, button.Flyout);
        Assert.True(outer.IsOpen);

        label = 1; // and on later renders
        host.Render();
        Assert.Equal("Apply 1", button.Content);
        Assert.Same(outer, button.Flyout);
        Assert.True(outer.IsOpen);
    }

    [AvaloniaFact]
    public void The_guide_s_zoom_button_follows_its_open_flyout_s_slider_and_zooms()
    {
        var zoomed = new List<int>();
        var host = new TestHost(() => Component(ctx => SplitButtonExamples.ZoomButton(ctx, zoomed.Add)));
        var button = Assert.Single(host.All<AvSplitButton>());
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Click(host, Arrow(host, button));
        Assert.True(flyout.IsOpen);
        var panel = Assert.IsType<StackPanel>(flyout.Content);
        var slider = Assert.IsType<Slider>(panel.Children[0]);
        var actualSize = Assert.IsType<AvButton>(panel.Children[1]);
        Assert.False(actualSize.IsEnabled);

        slider.Value = 200; // as dragging does
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.Equal("Zoom 200%", button.Content);
        Assert.True(flyout.IsOpen); // the open flyout follows the state
        Assert.Same(slider, panel.Children[0]);
        Assert.True(actualSize.IsEnabled);

        Click(host, actualSize);
        host.Flush();
        Assert.Equal("Zoom 100%", button.Content);
        Assert.Equal(100, slider.Value);
        Assert.False(actualSize.IsEnabled);

        flyout.Hide();
        Dispatcher.UIThread.RunJobs();
        Click(host, Primary(host, button));
        Assert.Equal([100], zoomed);
    }

    [AvaloniaFact]
    public void The_guide_s_example_sorts_sends_and_toggles()
    {
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx => SplitButtonExamples.MailToolbar(ctx, log.Add)));
        var sort = Assert.Single(host.All<AvDropDownButton>());
        var send = Assert.Single(host.All<AvSplitButton>(), b => b is not AvToggleSplitButton);
        var bold = Assert.Single(host.All<AvToggleSplitButton>());

        Click(host, sort);
        Click(host, Item(Assert.IsType<MenuFlyout>(sort.Flyout), 1));
        Click(host, Primary(host, send));
        Click(host, Arrow(host, send));
        Click(host, Item(Assert.IsType<MenuFlyout>(send.Flyout), 0));
        Click(host, Primary(host, bold));
        host.Flush();
        Assert.Equal(["sort by date", "send", "send later"], log);
        Assert.True(bold.IsChecked);
    }

    [AvaloniaFact]
    public void The_factories_reject_a_null_content_or_command()
    {
        Assert.Throws<ArgumentNullException>(() => DropDownButton((Element)null!));
        Assert.Throws<ArgumentNullException>(() => SplitButton((Element)null!));
        Assert.Throws<ArgumentNullException>(() => ToggleSplitButton((Element)null!));
        Assert.Throws<ArgumentNullException>(() => SplitButton((Command)null!));
        Assert.Throws<ArgumentNullException>(() => ToggleSplitButton((Command)null!));
    }

    [AvaloniaFact]
    public void A_setter_s_flyout_wins_over_a_flyout_element_around_the_button()
    {
        // #304: the setters run after the wrapper's flyout is written, on every render.
        var mine = new Flyout { Content = "mine" };
        var host = new TestHost(() => Flyout(SplitButton("Apply", null).Set(b => b.Flyout = mine), TextBlock("outer")));
        var button = Assert.Single(host.All<AvSplitButton>());
        Assert.Same(mine, button.Flyout);

        host.Render();
        Assert.Same(mine, button.Flyout);
    }

    [AvaloniaFact]
    public void An_open_flyout_a_setter_put_in_the_slot_stays_open_when_a_wrapper_or_context_flyout_renders_again()
    {
        // #304: the wrapper's and the context modifier's flyouts are written before the setters; they don't take the place
        // of an open one, which Avalonia would hide.
        var mine = new Flyout { Content = "mine" };
        var own = new MenuFlyout();
        var n = 0; // a new content each render, so no render is skipped
        var host = new TestHost(() => VStack(
            Flyout(SplitButton("Apply", null).Set(b => b.Flyout = mine), TextBlock("outer " + n)),
            TextBlock("row " + n++).Set(t => t.ContextFlyout = own).ContextFlyout(MenuItems(MenuItem("Copy")))));
        Show(host);
        var button = Assert.Single(host.All<AvSplitButton>());
        var row = host.All<TextBlock>().Single(t => t.Text!.StartsWith("row"));
        mine.ShowAt(button);
        own.ShowAt(row);
        Dispatcher.UIThread.RunJobs();
        Assert.True(mine.IsOpen && own.IsOpen);

        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(mine, button.Flyout);
        Assert.Same(own, row.ContextFlyout);
        Assert.True(mine.IsOpen);
        Assert.True(own.IsOpen);
    }

    [AvaloniaFact]
    public void A_setter_wins_over_the_modifiers_when_the_handler_remounts_for_a_control_of_another_type()
    {
        // #304: upstream's #919 guard mounts the element afresh during an update; its setters still run after the
        // update's own writes of the modifiers.
        var reconciler = new Reconciler();
        Element Row() => TextBlock("x").Margin(4).Set(c => c.Margin = new Thickness(9));
        var block = Assert.IsType<TextBlock>(reconciler.Reconcile(Row(), Row(), new Border(), () => { }));
        Assert.Equal(new Thickness(9), block.Margin);
    }

    [AvaloniaFact]
    public void A_flyout_element_around_the_button_takes_the_slot_from_the_button_s_own_open_flyout()
    {
        // #304: only a setter's open flyout keeps the slot; Isotope's own may be replaced while open, as before.
        var wrapped = false;
        var same = SplitButton("Apply", null, ContentFlyout(TextBlock("own")));
        var host = new TestHost(() => wrapped ? Flyout(same, TextBlock("outer")) : same);
        Show(host);
        var button = Assert.Single(host.All<AvSplitButton>());
        var own = Assert.IsType<Flyout>(button.Flyout);
        Click(host, Arrow(host, button));
        Assert.True(own.IsOpen);

        wrapped = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        var outer = Assert.IsType<Flyout>(button.Flyout);
        Assert.NotSame(own, outer);
        Assert.Equal("outer", Assert.IsType<TextBlock>(outer.Content).Text);
    }

    [AvaloniaFact]
    public void A_context_flyout_left_out_for_a_setter_s_open_one_goes_in_when_that_one_closes()
    {
        // #304: the setter goes in a render while its flyout is open; the modifier's flyout waits for it to close, since a
        // later render (the same element) might never come.
        var own = new MenuFlyout();
        var withSetter = true;
        var n = 0;
        var host = new TestHost(() =>
        {
            var row = TextBlock("row " + n++);
            if (withSetter) row = row.Set(t => t.ContextFlyout = own);
            return row.ContextFlyout(MenuItems(MenuItem("Copy")));
        });
        Show(host);
        var text = host.All<TextBlock>()[0];
        own.ShowAt(text);
        Dispatcher.UIThread.RunJobs();
        Assert.True(own.IsOpen);

        withSetter = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(own, text.ContextFlyout);
        Assert.True(own.IsOpen);

        own.Hide();
        Dispatcher.UIThread.RunJobs();
        var modifiers = Assert.IsType<MenuFlyout>(text.ContextFlyout);
        Assert.NotSame(own, modifiers);
        Assert.Single(modifiers.Items);
    }

    [AvaloniaFact]
    public void The_remount_for_a_control_of_another_type_runs_the_setters_before_the_ref_and_OnMount()
    {
        var log = new List<string>();
        var reconciler = new Reconciler();
        Element Row() => TextBlock("x").OnMount(_ => log.Add("mount")).Set(_ => log.Add("set"));
        reconciler.Reconcile(Row(), Row(), new Border(), () => { });
        Assert.Equal(["set", "mount"], log);
    }
}
