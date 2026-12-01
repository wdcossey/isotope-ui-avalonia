using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// A keyboard accelerator fires only while its control is on screen (#196), as WinUI's: Avalonia's hot keys are
/// window-wide, so a button in a tab that isn't selected, or inside a hidden panel, took the key from the one shown.
/// </summary>
public sealed class AcceleratorScopeTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        var window = new Window { Width = 500, Height = 400, Content = host.Root };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Press(Window window, TestHost host, PhysicalKey key = PhysicalKey.S)
    {
        window.KeyPressQwerty(key, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
    }

    private static void Rerender(TestHost host)
    {
        host.Render();
        Dispatcher.UIThread.RunJobs();
    }

    private static Command Save(List<string> log, string name) =>
        new() { Label = "Save " + name, Execute = () => log.Add(name), Accelerator = new(Key.S, KeyModifiers.Control) };

    [AvaloniaFact]
    public void Of_two_tabs_sharing_a_shortcut_only_the_selected_one_s_command_runs()
    {
        var log = new List<string>();
        var selected = 1;
        var host = new TestHost(() => TabControl(selected, null,
            TabItem("A", Button(Save(log, "A"))),
            TabItem("B", Button(Save(log, "B")))));
        var window = Show(host);

        Press(window, host);
        Assert.Equal(["B"], log);

        // Selecting the other tab moves the shortcut with it.
        selected = 0;
        Rerender(host);
        Press(window, host);
        Assert.Equal(["B", "A"], log);
    }

    [AvaloniaFact]
    public void A_button_in_a_hidden_panel_takes_no_shortcut_until_the_panel_is_shown()
    {
        var log = new List<string>();
        var shown = false;
        var host = new TestHost(() => VStack(
            VStack(Button(Save(log, "hidden"))).IsVisible(shown),
            Button("Other", () => { })));
        var window = Show(host);

        Press(window, host);
        Assert.Empty(log);

        shown = true;
        Rerender(host);
        Press(window, host);
        Assert.Equal(["hidden"], log);

        // Hidden again, from an ancestor.
        shown = false;
        Rerender(host);
        Press(window, host);
        Assert.Equal(["hidden"], log);
    }

    [AvaloniaFact]
    public void A_hidden_button_leaves_the_shortcut_to_a_shown_one()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            VStack(Button(Save(log, "hidden"))).IsVisible(false),
            Button(Save(log, "shown"))));
        var window = Show(host);

        Press(window, host);
        Assert.Equal(["shown"], log);
    }

    [AvaloniaFact]
    public void A_hot_key_set_otherwise_is_left_alone()
    {
        // The command's shortcut goes; the app's own HotKey (a .Set) stays through leaving the tab and coming back.
        var log = new List<string>();
        var withShortcut = true;
        var selected = 0;
        var host = new TestHost(() => TabControl(selected, null,
            TabItem("A", withShortcut
                ? Button(Save(log, "cmd"))
                : Button(new Command { Label = "Save cmd", Execute = () => log.Add("cmd") })
                    .Set(b => b.HotKey = new KeyGesture(Key.K, KeyModifiers.Control))),
            TabItem("B", TextBlock("b"))));
        var window = Show(host);

        withShortcut = false;
        Rerender(host);
        selected = 1;
        Rerender(host);
        selected = 0;
        Rerender(host);
        Press(window, host, PhysicalKey.K);
        Assert.Equal(["cmd"], log);
    }

    [AvaloniaFact]
    public void A_command_bar_button_s_shortcut_comes_back_with_its_tab()
    {
        var log = new List<string>();
        var selected = 0;
        var host = new TestHost(() => TabControl(selected, null,
            TabItem("Bar", CommandBar(primaryCommands: [CommandBarButton(Save(log, "bar"))])),
            TabItem("Other", TextBlock("x"))));
        var window = Show(host);

        Press(window, host);
        Assert.Equal(["bar"], log);

        selected = 1;
        Rerender(host);
        Press(window, host);
        Assert.Equal(["bar"], log);

        selected = 0;
        Rerender(host);
        Press(window, host);
        Assert.Equal(["bar", "bar"], log);
    }

    [AvaloniaFact]
    public void A_menu_item_in_a_tab_that_isn_t_selected_takes_no_shortcut()
    {
        var log = new List<string>();
        var selected = 1;
        var host = new TestHost(() => TabControl(selected, null,
            TabItem("Menu", MenuBar(Menu("File", MenuItem(new Command { Label = "Open", Execute = () => log.Add("open"), Accelerator = new(Key.O, KeyModifiers.Control) })))),
            TabItem("Other", TextBlock("x"))));
        var window = Show(host);

        Press(window, host, PhysicalKey.O);
        Assert.Empty(log);

        selected = 0;
        Rerender(host);
        Press(window, host, PhysicalKey.O);
        Assert.Equal(["open"], log);
    }
}
