using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvCommandBar = Avalonia.Controls.CommandBar;
using AvCommandBarButton = Avalonia.Controls.CommandBarButton;
using AvCommandBarSeparator = Avalonia.Controls.CommandBarSeparator;
using AvCommandBarToggleButton = Avalonia.Controls.CommandBarToggleButton;
using AvImage = Avalonia.Controls.Image;
using AvPathIcon = Avalonia.Controls.PathIcon;
using AvToolTip = Avalonia.Controls.ToolTip;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The command bar (#147): Reactor's CommandBar and its items on Avalonia's CommandBar, CommandBarButton,
/// CommandBarToggleButton and CommandBarSeparator. The items are built from data and updated in place by position, a click
/// reaches the current render's callback, a toggle's value is written when it changes, an item's icon is an element the bar
/// owns, and IsOpen is written when it changes, with OnIsOpenChanged (#149) reporting the user's opening and closing.
/// </summary>
public sealed class CommandBarTests : IDisposable
{
    private const string Plus = "M 11,5 H 13 V 11 H 19 V 13 H 13 V 19 H 11 V 13 H 5 V 11 H 11 Z";

    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static AvCommandBar Bar(TestHost host) => Assert.IsType<AvCommandBar>(host.Root.Child);

    private Window Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is Window shown) return shown;
        var window = new Window { Width = 800, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // A real headless click on an item, in the bar or in the overflow menu's popup.
    private void Click(TestHost host, Control item)
    {
        Show(host);
        Dispatcher.UIThread.RunJobs();
        var top = TopLevel.GetTopLevel(item) ?? throw new InvalidOperationException("the item isn't shown");
        var centre = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("the item isn't shown");
        top.MouseDown(centre, MouseButton.Left);
        top.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Uri Png(int size)
    {
        var path = Path.Combine(Path.GetTempPath(), "isotope-commandbar-" + Guid.NewGuid().ToString("N") + ".png");
        using (var bitmap = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
        {
            using (var fb = bitmap.Lock())
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        Marshal.WriteInt32(fb.Address + y * fb.RowBytes + x * 4, unchecked((int)0xFFFF0000));
            bitmap.Save(path, new PngBitmapEncoderOptions());
        }
        return new Uri(path);
    }

    [AvaloniaFact]
    public void CommandBar_mounts_its_primary_and_secondary_commands_and_its_members()
    {
        var host = new TestHost(() => CommandBar(
            [CommandBarButton("Add"), CommandBarSeparator(), CommandBarToggleButton("Bold", true), CommandBarButton("Off") with { IsEnabled = false }],
            [CommandBarButton("Settings")]) with { DefaultLabelPosition = CommandBarDefaultLabelPosition.Right, Content = TextBlock("Title") });
        var bar = Bar(host);
        Assert.Equal(CommandBarDefaultLabelPosition.Right, bar.DefaultLabelPosition);
        Assert.Equal("Title", Assert.IsType<TextBlock>(bar.Content).Text);
        Assert.Equal(4, bar.PrimaryCommands.Count);
        Assert.Equal("Add", Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[0]).Label);
        Assert.IsType<AvCommandBarSeparator>(bar.PrimaryCommands[1]);
        var bold = Assert.IsType<AvCommandBarToggleButton>(bar.PrimaryCommands[2]);
        Assert.Equal(("Bold", true), (bold.Label, bold.IsChecked));
        Assert.False(Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[3]).IsEnabled);
        Assert.Equal("Settings", Assert.IsType<AvCommandBarButton>(Assert.Single(bar.SecondaryCommands)).Label);
        Assert.False(bar.IsOpen);
    }

    [AvaloniaFact]
    public void CommandBar_updates_its_items_in_place_and_a_click_calls_the_current_callback()
    {
        var log = new List<string>();
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return CommandBar([CommandBarButton("Add " + current, () => log.Add("add " + current))]);
        });
        var bar = Bar(host);
        var add = Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[0]);

        n = 1;
        host.Render();
        Assert.Same(bar, Bar(host));
        Assert.Same(add, bar.PrimaryCommands[0]);
        Assert.Equal("Add 1", add.Label);

        Click(host, add);
        Assert.Equal(["add 1"], log);
    }

    [AvaloniaFact]
    public void CommandBar_replaces_an_item_whose_kind_changes_and_drops_removed_items()
    {
        var long_ = true;
        var host = new TestHost(() => long_
            ? CommandBar([CommandBarButton("Add"), CommandBarButton("Edit"), CommandBarButton("Delete")], [CommandBarButton("Help")])
            : CommandBar([CommandBarButton("Add"), CommandBarSeparator()]));
        var bar = Bar(host);
        var add = bar.PrimaryCommands[0];

        long_ = false;
        host.Render();
        Assert.Equal(2, bar.PrimaryCommands.Count);
        Assert.Same(add, bar.PrimaryCommands[0]);
        Assert.IsType<AvCommandBarSeparator>(bar.PrimaryCommands[1]);
        Assert.Empty(bar.SecondaryCommands);
    }

    [AvaloniaFact]
    public void CommandBarToggleButton_click_toggles_and_reaches_the_state_and_an_engine_write_does_not_echo()
    {
        var reported = new List<bool>();
        Action<bool>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (bold, setBold) = ctx.UseState(false);
            set = setBold;
            return VStack(TextBlock("bold " + bold),
                CommandBar([CommandBarToggleButton("Bold", bold, v => { reported.Add(v); setBold(v); })]));
        }));
        var toggle = host.All<AvCommandBar>().Single().PrimaryCommands[0];
        var button = Assert.IsType<AvCommandBarToggleButton>(toggle);
        Assert.False(button.IsChecked);

        Click(host, button);
        host.Flush();
        Assert.Equal([true], reported);
        Assert.Equal(["bold True"], host.Texts());
        Assert.True(button.IsChecked);

        set!(false); // from the state: written, not reported
        host.Flush();
        Assert.False(button.IsChecked);
        Assert.Equal([true], reported);
    }

    [AvaloniaFact]
    public void CommandBarToggleButton_keeps_a_toggle_until_the_value_changes_and_a_new_label_writes_it()
    {
        // As a ToggleButton's: a controlled value equal to the last render's isn't written again, so the user's toggle stays
        // while the app's value doesn't change. An item paired with another label is another item: its value is written.
        var label = "Bold";
        var host = new TestHost(() => CommandBar([CommandBarToggleButton(label, false)]));
        var button = Assert.IsType<AvCommandBarToggleButton>(Bar(host).PrimaryCommands[0]);
        Click(host, button);
        Assert.True(button.IsChecked);

        host.Render();
        Assert.True(button.IsChecked);

        label = "Italic";
        host.Render();
        Assert.Same(button, Bar(host).PrimaryCommands[0]);
        Assert.False(button.IsChecked);
    }

    [AvaloniaFact]
    public void A_button_s_shortcut_access_key_and_description_are_written_and_cleared()
    {
        var on = true;
        var host = new TestHost(() => CommandBar([CommandBarButton("Save") with
        {
            KeyboardAccelerators = on ? [new(Key.S, KeyModifiers.Control), new(Key.F2, KeyModifiers.None)] : null,
            AccessKey = on ? "S" : null,
            Description = on ? "Save the file" : null,
        }]));
        var save = Assert.IsType<AvCommandBarButton>(Bar(host).PrimaryCommands[0]);
        Assert.Equal(new KeyGesture(Key.S, KeyModifiers.Control), AcceleratorScope.Get(save));
        Assert.Equal("S", AutomationProperties.GetAccessKey(save));
        Assert.Equal("Save the file", AvToolTip.GetTip(save));
        Assert.Equal("Save the file", AutomationProperties.GetHelpText(save));

        on = false;
        host.Render();
        Assert.Null(AcceleratorScope.Get(save));
        Assert.Null(AutomationProperties.GetAccessKey(save));
        Assert.Null(AvToolTip.GetTip(save));
        Assert.Null(AutomationProperties.GetHelpText(save));
    }

    [AvaloniaFact]
    public void A_button_s_shortcut_clicks_it_through_the_current_callback()
    {
        var log = new List<string>();
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return CommandBar([CommandBarButton("Save", () => log.Add("save " + current)) with { KeyboardAccelerators = [new(Key.S, KeyModifiers.Control)] }]);
        });
        var window = Show(host);
        n = 1;
        host.Render();
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["save 1"], log);
    }

    [AvaloniaFact]
    public void An_item_s_icon_is_mounted_updated_in_place_replaced_with_its_kind_and_removed()
    {
        var png = Png(4);
        try
        {
            IconData? icon = PathIcon(Plus);
            var host = new TestHost(() => CommandBar([CommandBarButton("Add", icon: icon), CommandBarToggleButton("Pin", icon: icon)]));
            var bar = Bar(host);
            var add = Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[0]);
            var pin = Assert.IsType<AvCommandBarToggleButton>(bar.PrimaryCommands[1]);
            var path = Assert.IsType<AvPathIcon>(add.Icon);
            Assert.NotNull(path.Data);
            Assert.IsType<AvPathIcon>(pin.Icon);

            icon = PathIcon("M 0,0 L 24,0 L 12,20 Z"); // the same kind: updated in place
            host.Render();
            Assert.Same(path, add.Icon);

            icon = ImageIcon(png); // another kind: a new control
            host.Render();
            var image = Assert.IsType<AvImage>(add.Icon);
            var loaded = Assert.IsType<Bitmap>(image.Source);
            Assert.Equal(new PixelSize(4, 4), loaded.PixelSize);

            icon = null; // removed: the icon is unmounted, so its bitmap is disposed
            host.Render();
            Assert.Null(add.Icon);
            Assert.Null(pin.Icon);
            Assert.Throws<ObjectDisposedException>(() => loaded.PixelSize);
        }
        finally { File.Delete(png.LocalPath); }
    }

    [AvaloniaFact]
    public void An_item_s_icon_is_unmounted_with_its_item_and_with_the_bar()
    {
        var (first, second) = (Png(2), Png(3));
        try
        {
            var both = true;
            var host = new TestHost(() => CommandBar(both
                ? [CommandBarButton("Keep", icon: ImageIcon(first)), CommandBarButton("Drop", icon: ImageIcon(second))]
                : [CommandBarSeparator()]));
            var bar = Bar(host);
            var kept = (Bitmap)((AvImage)((AvCommandBarButton)bar.PrimaryCommands[0]).Icon!).Source!;
            var dropped = (Bitmap)((AvImage)((AvCommandBarButton)bar.PrimaryCommands[1]).Icon!).Source!;

            both = false; // the first is replaced by a separator, the second removed
            host.Render();
            Assert.Throws<ObjectDisposedException>(() => kept.PixelSize);
            Assert.Throws<ObjectDisposedException>(() => dropped.PixelSize);

            both = true;
            host.Render();
            var again = (Bitmap)((AvImage)((AvCommandBarButton)bar.PrimaryCommands[0]).Icon!).Source!;
            host.Unmount();
            Assert.Throws<ObjectDisposedException>(() => again.PixelSize);
        }
        finally
        {
            File.Delete(first.LocalPath);
            File.Delete(second.LocalPath);
        }
    }

    [AvaloniaFact]
    public void The_content_is_an_element_reconciled_in_place_so_a_component_keeps_its_state_and_removed()
    {
        var on = true;
        Action<int>? set = null;
        var host = new TestHost(() => CommandBar([CommandBarButton("Add")]) with
        {
            Content = on ? Component(ctx =>
            {
                var (count, setCount) = ctx.UseState(7);
                set = setCount;
                return TextBlock("count " + count);
            }) : null,
        });
        var bar = Bar(host);
        var content = Assert.IsAssignableFrom<Control>(bar.Content);
        TextBlock Text() => ((Control)bar.Content!).GetLogicalDescendants().Prepend((Control)bar.Content!).OfType<TextBlock>().Single();
        Assert.Equal("count 7", Text().Text);

        set!(8);
        host.Flush();
        host.Render(); // the bar's own render: the content is updated in place, keeping the component's state
        Assert.Same(content, bar.Content);
        Assert.Equal("count 8", Text().Text);

        on = false;
        host.Render();
        Assert.Null(bar.Content);
    }

    [AvaloniaFact]
    public void IsOpen_is_written_when_it_changes_so_a_menu_the_user_opened_stays_open()
    {
        var open = false;
        var host = new TestHost(() => CommandBar([CommandBarButton("Add")], [CommandBarButton("Help")]) with { IsOpen = open });
        var bar = Bar(host);
        Show(host);
        Assert.False(bar.IsOpen);

        bar.SetCurrentValue(AvCommandBar.IsOpenProperty, true); // the user opens the overflow menu
        host.Render();
        Assert.True(bar.IsOpen);

        open = true;
        host.Render();
        Assert.True(bar.IsOpen);

        open = false;
        host.Render();
        Assert.False(bar.IsOpen);

        open = true;
        host.Render();
        Assert.True(bar.IsOpen);
        var help = Assert.IsType<AvCommandBarButton>(bar.SecondaryCommands[0]);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(TopLevel.GetTopLevel(help)); // shown in the open overflow menu
    }

    [AvaloniaFact]
    public void A_command_chosen_in_the_overflow_menu_closes_it_unless_the_bar_is_sticky()
    {
        var log = new List<string>();
        var sticky = false;
        var host = new TestHost(() => CommandBar([CommandBarButton("Add")], [CommandBarButton("Help", () => log.Add("help")), CommandBarToggleButton("Pin")])
            .Set(b => b.IsSticky = sticky));
        var bar = Bar(host);
        Show(host);
        bar.SetCurrentValue(AvCommandBar.IsOpenProperty, true);
        Dispatcher.UIThread.RunJobs();

        Click(host, (Control)bar.SecondaryCommands[0]);
        Assert.Equal(["help"], log);
        Assert.False(bar.IsOpen);

        sticky = true;
        host.Render();
        bar.SetCurrentValue(AvCommandBar.IsOpenProperty, true);
        Dispatcher.UIThread.RunJobs();
        var pin = Assert.IsType<AvCommandBarToggleButton>(bar.SecondaryCommands[1]);
        Click(host, pin);
        Assert.True(pin.IsChecked);
        Assert.True(bar.IsOpen);
    }

    [AvaloniaFact]
    public void OnIsOpenChanged_reports_the_user_s_opening_and_closing_and_not_the_app_s()
    {
        var reported = new List<bool>();
        var open = false;
        var host = new TestHost(() => CommandBar([CommandBarButton("Add")], [CommandBarButton("Help")]) with
        {
            IsOpen = open, OnIsOpenChanged = reported.Add,
        });
        var bar = Bar(host);
        Show(host);

        var more = bar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_OverflowButton");
        Click(host, more); // the user opens the overflow menu with its "..." button
        Assert.True(bar.IsOpen);
        Assert.Equal([true], reported);

        Click(host, (Control)bar.SecondaryCommands[0]); // a command chosen in it closes it
        Assert.False(bar.IsOpen);
        Assert.Equal([true, false], reported);

        open = true; // the app opens and closes it: not reported
        host.Render();
        Assert.True(bar.IsOpen);
        open = false;
        host.Render();
        Assert.False(bar.IsOpen);
        Assert.Equal([true, false], reported);
    }

    [AvaloniaFact]
    public void Unmounting_a_bar_with_its_overflow_menu_open_reports_nothing()
    {
        var reported = new List<bool>();
        var shown = true;
        var host = new TestHost(() => VStack(shown
            ? CommandBar([CommandBarButton("Add")], [CommandBarButton("Help")]) with { IsOpen = true, OnIsOpenChanged = reported.Add }
            : TextBlock("gone")));
        var bar = host.All<AvCommandBar>().Single();
        Show(host);
        Dispatcher.UIThread.RunJobs();
        Assert.True(bar.IsOpen);

        shown = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void Removing_a_bar_with_its_overflow_menu_open_from_a_list_reports_nothing()
    {
        // The list shrinks: the child diff takes the bar out of the panel before it unmounts it, so its popup closes on
        // detach first.
        var reported = new List<bool>();
        var shown = true;
        var host = new TestHost(() => VStack(
            shown ? CommandBar([CommandBarButton("Add")], [CommandBarButton("Help")]) with { IsOpen = true, OnIsOpenChanged = reported.Add } : null,
            TextBlock("other")));
        var bar = host.All<AvCommandBar>().Single();
        Show(host);
        Dispatcher.UIThread.RunJobs();
        Assert.True(bar.IsOpen);

        shown = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(host.All<AvCommandBar>());
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void With_OnIsOpenChanged_in_state_IsOpen_is_controlled_so_true_opens_it_again_after_the_user_closes_it()
    {
        Action<bool>? setOpen = null;
        var renders = new List<bool>();
        var host = new TestHost(() => Component(ctx =>
        {
            var (open, set) = ctx.UseState(false);
            setOpen = set;
            renders.Add(open);
            return CommandBar([CommandBarButton("Add")], [CommandBarButton("Help")]) with { IsOpen = open, OnIsOpenChanged = set };
        }));
        var bar = host.All<AvCommandBar>().Single();
        Show(host);

        setOpen!(true);
        host.Flush();
        Assert.True(bar.IsOpen);

        Click(host, (Control)bar.SecondaryCommands[0]); // the user closes it: the state follows
        host.Flush();
        Assert.False(bar.IsOpen);
        Assert.False(renders[^1]);

        setOpen!(true); // so the app's true is a change again, and opens it
        host.Flush();
        Assert.True(bar.IsOpen);
    }

    [AvaloniaFact]
    public void CommandBarButton_of_a_command_takes_its_label_icon_action_state_and_metadata()
    {
        var log = new List<string>();
        var command = new Command
        {
            Label = "Save", Execute = () => log.Add("save"), Icon = PathIcon(Plus), Description = "Save the file",
            Accelerator = new(Key.S, KeyModifiers.Control), AccessKey = "S",
        };
        var data = CommandBarButton(command);
        Assert.Equal(("Save", true, "Save the file", "S"), (data.Label, data.IsEnabled, data.Description, data.AccessKey));
        Assert.Equal(command.Icon, data.Icon);
        Assert.Equal([new KeyboardAcceleratorData(Key.S, KeyModifiers.Control)], data.KeyboardAccelerators!);
        data.OnClick!();
        Assert.Equal(["save"], log);

        Assert.False(CommandBarButton(command with { CanExecute = false }).IsEnabled);
        Assert.Null(CommandBarButton(new Command { Label = "Nothing" }).OnClick);
        Assert.Throws<ArgumentNullException>(() => CommandBarButton((Command)null!));
    }

    [AvaloniaFact]
    public void CommandBarButton_of_an_async_command_starts_it()
    {
        var started = 0;
        var data = CommandBarButton(new Command { Label = "Upload", ExecuteAsync = () => { started++; return Task.CompletedTask; } });
        data.OnClick!();
        Assert.Equal(1, started);
    }

    [AvaloniaFact]
    public void The_guide_s_toolbar_saves_from_its_command_and_its_shortcut_and_toggles_bold()
    {
        var saved = 0;
        var host = new TestHost(() => Component(ctx => CommandBarExamples.Toolbar(ctx, () => saved++)));
        var bar = host.All<AvCommandBar>().Single();
        Assert.Equal(CommandBarDefaultLabelPosition.Right, bar.DefaultLabelPosition);
        Assert.Equal("notes.txt", Assert.IsType<TextBlock>(bar.Content).Text);
        var save = Assert.IsType<AvCommandBarButton>(bar.PrimaryCommands[0]);
        Assert.Equal(("Save", "Save the file"), (save.Label, AvToolTip.GetTip(save)));
        Assert.IsType<AvPathIcon>(save.Icon);

        Click(host, save);
        Assert.Equal(1, saved);
        var window = Show(host);
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, saved);

        var bold = Assert.IsType<AvCommandBarToggleButton>(bar.PrimaryCommands[2]);
        Click(host, bold);
        host.Flush();
        Assert.True(bold.IsChecked);
        Assert.Equal("Settings", Assert.IsType<AvCommandBarButton>(Assert.Single(bar.SecondaryCommands)).Label);
    }

    private sealed record UnknownItem : CommandBarItemBase;

    [AvaloniaFact]
    public void A_null_item_or_one_of_an_unknown_kind_is_refused_before_any_item_is_written()
    {
        var png = Png(2);
        try
        {
            Assert.Throws<ArgumentException>(() => new TestHost(() => CommandBar([CommandBarButton("Add"), null!])));
            Assert.Throws<NotSupportedException>(() => new TestHost(() => CommandBar([CommandBarSeparator()], [new UnknownItem()])));

            // On an update: the earlier items keep the last render's, and no icon was loaded for them.
            var bad = false;
            var host = new TestHost(() => bad
                ? CommandBar([CommandBarButton("New", icon: ImageIcon(png)), new UnknownItem()])
                : CommandBar([CommandBarButton("Old")]));
            var bar = Bar(host);
            bad = true;
            Assert.Throws<NotSupportedException>(host.Render);
            var item = Assert.IsType<AvCommandBarButton>(Assert.Single(bar.PrimaryCommands));
            Assert.Equal("Old", item.Label);
            Assert.Null(item.Icon);
        }
        finally { File.Delete(png.LocalPath); }
    }
}
