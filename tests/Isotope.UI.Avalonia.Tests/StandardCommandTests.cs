using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvCommandBar = Avalonia.Controls.CommandBar;
using AvCommandBarButton = Avalonia.Controls.CommandBarButton;
using AvMenu = Avalonia.Controls.Menu;
using AvMenuItem = Avalonia.Controls.MenuItem;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Upstream's preset commands (#193), vendored with Avalonia's keys: each preset's label, its symbol's Segoe Fluent Icons
/// glyph and its shortcut with the platform's command modifier (Ctrl here, the headless platform's; Cmd on macOS, with
/// Shift+Cmd+Z for Redo), in both overloads, and a preset run from a button, a menu item and a command bar button, by
/// click and by its shortcut.
/// </summary>
public sealed class StandardCommandTests : IDisposable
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
        var window = new Window { Width = 800, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private void Click(TestHost host, Control control)
    {
        Show(host);
        var top = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("the control isn't shown");
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("the control isn't shown");
        top.MouseDown(centre, MouseButton.Left);
        top.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
    }

    private void Press(TestHost host, PhysicalKey key, RawInputModifiers modifiers)
    {
        var window = Show(host);
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
    }

    // Upstream's 16 presets (upstream's StandardCommandTests): label, the glyph WinUI draws for the symbol (null: no icon),
    // and the shortcut on a platform whose command modifier is Ctrl (null: none).
    public static TheoryData<string, string, string?, Key?, KeyModifiers> Presets => new()
    {
        { "Cut", "Cut", "\uE8C6", Key.X, KeyModifiers.Control },
        { "Copy", "Copy", "\uE8C8", Key.C, KeyModifiers.Control },
        { "Paste", "Paste", "\uE77F", Key.V, KeyModifiers.Control },
        { "Undo", "Undo", "\uE7A7", Key.Z, KeyModifiers.Control },
        { "Redo", "Redo", "\uE7A6", Key.Y, KeyModifiers.Control },
        { "Delete", "Delete", "\uE74D", Key.Delete, KeyModifiers.None },
        { "SelectAll", "Select all", null, Key.A, KeyModifiers.Control },
        { "Save", "Save", "\uE74E", Key.S, KeyModifiers.Control },
        { "Open", "Open", "\uE8E5", Key.O, KeyModifiers.Control },
        { "Close", "Close", null, Key.W, KeyModifiers.Control },
        { "Share", "Share", "\uE72D", null, KeyModifiers.None },
        { "Play", "Play", "\uE768", null, KeyModifiers.None },
        { "Pause", "Pause", "\uE769", null, KeyModifiers.None },
        { "Stop", "Stop", "\uE71A", null, KeyModifiers.None },
        { "Forward", "Forward", "\uE72A", null, KeyModifiers.None },
        { "Backward", "Backward", "\uE72B", null, KeyModifiers.None },
    };

    // A preset's two overloads, by name.
    private static (Func<Action, bool, Command> Sync, Func<Func<Task>, bool, Command> Async) Preset(string name) => name switch
    {
        "Cut" => (StandardCommand.Cut, StandardCommand.Cut),
        "Copy" => (StandardCommand.Copy, StandardCommand.Copy),
        "Paste" => (StandardCommand.Paste, StandardCommand.Paste),
        "Undo" => (StandardCommand.Undo, StandardCommand.Undo),
        "Redo" => (StandardCommand.Redo, StandardCommand.Redo),
        "Delete" => (StandardCommand.Delete, StandardCommand.Delete),
        "SelectAll" => (StandardCommand.SelectAll, StandardCommand.SelectAll),
        "Save" => (StandardCommand.Save, StandardCommand.Save),
        "Open" => (StandardCommand.Open, StandardCommand.Open),
        "Close" => (StandardCommand.Close, StandardCommand.Close),
        "Share" => (StandardCommand.Share, StandardCommand.Share),
        "Play" => (StandardCommand.Play, StandardCommand.Play),
        "Pause" => (StandardCommand.Pause, StandardCommand.Pause),
        "Stop" => (StandardCommand.Stop, StandardCommand.Stop),
        "Forward" => (StandardCommand.Forward, StandardCommand.Forward),
        "Backward" => (StandardCommand.Backward, StandardCommand.Backward),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [AvaloniaTheory]
    [MemberData(nameof(Presets))]
    public void Each_preset_has_its_label_its_symbol_s_glyph_and_its_shortcut_in_both_overloads(
        string name, string label, string? glyph, Key? key, KeyModifiers modifiers)
    {
        var (sync, async) = Preset(name);
        var log = new List<string>();
        var commands = new[]
        {
            sync(() => log.Add("sync"), true),
            async(() => { log.Add("async"); return Task.CompletedTask; }, true),
        };
        foreach (var cmd in commands)
        {
            Assert.Equal(label, cmd.Label);
            // The glyph in FontIconData's default font (WinUI's Segoe icon fonts), as FontIcon(glyph) makes it.
            Assert.Equal(glyph is null ? null : FontIcon(glyph), cmd.Icon);
            Assert.Equal(key is { } k ? new KeyboardAcceleratorData(k, modifiers) : null, cmd.Accelerator);
            Assert.True(cmd.CanExecute);
            Assert.True(cmd.IsEnabled);
            Assert.Null(cmd.Description);
            Assert.Null(cmd.AccessKey);
        }

        // The sync overload sets Execute alone, the async one ExecuteAsync alone, and each runs its action.
        Assert.Null(commands[0].ExecuteAsync);
        Assert.Null(commands[1].Execute);
        commands[0].Execute!();
        commands[1].ExecuteAsync!().GetAwaiter().GetResult();
        Assert.Equal(["sync", "async"], log);

        // canExecute flows through both.
        Assert.False(sync(() => { }, false).IsEnabled);
        Assert.False(async(() => Task.CompletedTask, false).IsEnabled);
    }

    [Fact]
    public void The_command_modifier_is_the_platforms_and_Redo_is_Shift_Cmd_Z_where_it_is_Cmd()
    {
        // No platform settings yet: Cmd on macOS, Ctrl elsewhere.
        Assert.Equal(KeyModifiers.Control, StandardCommandKeys.CommandModifiersOf(null, macOS: false));
        Assert.Equal(KeyModifiers.Meta, StandardCommandKeys.CommandModifiersOf(null, macOS: true));
        Assert.Equal(new KeyboardAcceleratorData(Key.Y, KeyModifiers.Control), StandardCommandKeys.RedoFor(KeyModifiers.Control));
        Assert.Equal(new KeyboardAcceleratorData(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift), StandardCommandKeys.RedoFor(KeyModifiers.Meta));
    }

    [AvaloniaFact]
    public void The_running_platform_s_command_modifier_is_the_presets_and_their_shortcuts_take_it()
    {
        // The headless platform's is Ctrl, as Windows' and Linux's; macOS's is Cmd. Set it to Cmd on the app's hotkey
        // configuration (Avalonia's own text box reads it too), and put it back after.
        var hotkeys = Application.Current!.PlatformSettings!.HotkeyConfiguration;
        var was = hotkeys.CommandModifiers;
        Assert.Equal(KeyModifiers.Control, was);
        // The app's configuration wins over the guess made before Avalonia is set up.
        Assert.Equal(KeyModifiers.Control, StandardCommandKeys.CommandModifiersOf(hotkeys, macOS: true));
        try
        {
            hotkeys.CommandModifiers = KeyModifiers.Meta;
            Assert.Equal(new KeyboardAcceleratorData(Key.S, KeyModifiers.Meta), StandardCommand.Save(() => { }).Accelerator);
            Assert.Equal(new KeyboardAcceleratorData(Key.C, KeyModifiers.Meta), StandardCommand.Copy(() => Task.CompletedTask).Accelerator);
            Assert.Equal(new KeyboardAcceleratorData(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift), StandardCommand.Redo(() => { }).Accelerator);
            Assert.Equal(new KeyboardAcceleratorData(Key.Delete), StandardCommand.Delete(() => { }).Accelerator);
            // Off the UI thread the app isn't read (as elsewhere in the library): the guess, Cmd on macOS, Ctrl elsewhere.
            // A thread of its own: a waited-on Task.Run can run inline on this thread.
            Command? offThread = null;
            var thread = new Thread(() => offThread = StandardCommand.Save(() => { }));
            thread.Start();
            thread.Join();
            Assert.Equal(new KeyboardAcceleratorData(Key.S, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control), offThread!.Accelerator);

            var log = new List<string>();
            var host = new TestHost(() => VStack(
                Button(StandardCommand.Save(() => log.Add("save"))),
                Button(StandardCommand.Redo(() => log.Add("redo")))));
            Press(host, PhysicalKey.S, RawInputModifiers.Control); // Ctrl isn't this platform's command modifier
            Assert.Empty(log);
            Press(host, PhysicalKey.S, RawInputModifiers.Meta);
            Press(host, PhysicalKey.Z, RawInputModifiers.Meta | RawInputModifiers.Shift);
            Assert.Equal(["save", "redo"], log);
        }
        finally { hotkeys.CommandModifiers = was; }
    }

    [AvaloniaFact]
    public void A_preset_on_a_button_runs_from_a_click_and_from_its_shortcut()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            Button(StandardCommand.Save(() => log.Add("save"))),
            Button(StandardCommand.Undo(() => { log.Add("undo"); return Task.CompletedTask; })),
            Button(StandardCommand.Redo(() => log.Add("redo"))),
            Button(StandardCommand.Delete(() => log.Add("delete"))),
            Button(StandardCommand.Close(() => log.Add("close"), canExecute: false))));
        var buttons = host.All<Button>();
        Assert.Equal(["Save", "Undo", "Redo", "Delete", "Close"], buttons.Select(b => b.Content));

        Click(host, buttons[0]);
        Click(host, buttons[1]);
        Assert.Equal(["save", "undo"], log);

        Press(host, PhysicalKey.S, RawInputModifiers.Control);
        Press(host, PhysicalKey.Z, RawInputModifiers.Control);
        Press(host, PhysicalKey.Y, RawInputModifiers.Control);
        Press(host, PhysicalKey.Delete, RawInputModifiers.None);
        Press(host, PhysicalKey.W, RawInputModifiers.Control); // can't run: its button is disabled
        Assert.False(buttons[4].IsEffectivelyEnabled);
        Assert.Equal(["save", "undo", "save", "undo", "redo", "delete"], log);
    }

    [AvaloniaFact]
    public void A_preset_on_a_menu_item_shows_its_shortcut_and_on_a_command_bar_button_its_glyph()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            MenuBar(Menu("Edit", MenuItem(StandardCommand.Copy(() => log.Add("copy"))))),
            CommandBar([CommandBarButton(StandardCommand.Cut(() => log.Add("cut")))])));
        var copy = (AvMenuItem)((AvMenuItem)host.All<AvMenu>()[0].Items[0]!).Items[0]!;
        Assert.Equal("Copy", copy.Header);
        Assert.Equal(new KeyGesture(Key.C, KeyModifiers.Control), copy.InputGesture);

        var cut = Assert.IsType<AvCommandBarButton>(host.All<AvCommandBar>()[0].PrimaryCommands[0]);
        Assert.Equal("Cut", cut.Label);
        var icon = Assert.IsType<GlyphTextBlock>(cut.Icon);
        Assert.Equal("\uE8C6", icon.Text);

        Press(host, PhysicalKey.C, RawInputModifiers.Control); // the menu is closed: the shortcut still runs the item
        Press(host, PhysicalKey.X, RawInputModifiers.Control);
        Assert.Equal(["copy", "cut"], log);
    }
}
