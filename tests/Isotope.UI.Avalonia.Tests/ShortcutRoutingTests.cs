using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvAutoCompleteBox = Avalonia.Controls.AutoCompleteBox;
using AvNumericUpDown = Avalonia.Controls.NumericUpDown;
using AvSplitButton = Avalonia.Controls.SplitButton;
using AvTextBox = Avalonia.Controls.TextBox;
using AvToggleButton = Avalonia.Controls.Primitives.ToggleButton;
using AvToggleSplitButton = Avalonia.Controls.ToggleSplitButton;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Where a shortcut goes, as WinUI's accelerators: after the focused control (#254), so a focused text box keeps the keys
/// it uses (the presets' Cut, Copy, Paste, Undo, Redo, Delete and Select all) and a key it doesn't use still reaches the
/// accelerator; and through the control (#255), so a command's shortcut clicks its button: a toggle toggles, and an
/// explicit callback takes it over the command, as a click does. Real headless keys.
/// </summary>
public sealed class ShortcutRoutingTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is Window shown) return shown;
        var window = new Window { Width = 600, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private void Press(TestHost host, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var window = Show(host);
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Focus(InputElement control)
    {
        Assert.True(control.Focus());
        Dispatcher.UIThread.RunJobs();
    }

    private static IClipboard Clipboard(Control control) => TopLevel.GetTopLevel(control)!.Clipboard!;

    private static string? ClipboardText(Control control)
    {
        var read = Clipboard(control).TryGetTextAsync();
        Dispatcher.UIThread.RunJobs();
        return read.GetAwaiter().GetResult();
    }

    private static void SetClipboardText(Control control, string text)
    {
        Clipboard(control).SetTextAsync(text).GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }

    // The presets a text box has keys for, made with their own name logged, and the key each takes (Ctrl: the headless
    // platform's command modifier).
    private static Command Preset(string name, Action run) => name switch
    {
        "Cut" => StandardCommand.Cut(run),
        "Copy" => StandardCommand.Copy(run),
        "Paste" => StandardCommand.Paste(run),
        "Undo" => StandardCommand.Undo(run),
        "Redo" => StandardCommand.Redo(run),
        "Delete" => StandardCommand.Delete(run),
        "SelectAll" => StandardCommand.SelectAll(run),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static (PhysicalKey Key, RawInputModifiers Modifiers) KeyOf(string name) => name switch
    {
        "Cut" => (PhysicalKey.X, RawInputModifiers.Control),
        "Copy" => (PhysicalKey.C, RawInputModifiers.Control),
        "Paste" => (PhysicalKey.V, RawInputModifiers.Control),
        "Undo" => (PhysicalKey.Z, RawInputModifiers.Control),
        "Redo" => (PhysicalKey.Y, RawInputModifiers.Control),
        "Delete" => (PhysicalKey.Delete, RawInputModifiers.None),
        "SelectAll" => (PhysicalKey.A, RawInputModifiers.Control),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    public static TheoryData<string> TextBoxPresets => new() { "Cut", "Copy", "Paste", "Undo", "Redo", "Delete", "SelectAll" };

    // A text box beside a button with the preset, and what the box shows.
    private (TestHost Host, AvTextBox Box, List<string> Log, Func<string> Text) Editor(string preset)
    {
        var log = new List<string>();
        var text = "hello";
        var host = new TestHost(() => VStack(
            TextBox(text, t => text = t),
            Button(Preset(preset, () => log.Add(preset)))));
        Show(host);
        var box = host.All<AvTextBox>()[0];
        return (host, box, log, () => text);
    }

    [AvaloniaTheory]
    [MemberData(nameof(TextBoxPresets))]
    public void A_focused_text_box_keeps_a_preset_s_key_and_the_preset_doesn_t_run(string preset)
    {
        var (host, box, log, text) = Editor(preset);
        Focus(box);
        var (key, modifiers) = KeyOf(preset);
        switch (preset)
        {
            case "Cut":
                box.SelectAll();
                Press(host, key, modifiers);
                Assert.Equal("", text());
                Assert.Equal("hello", ClipboardText(box));
                break;
            case "Copy":
                box.SelectionStart = 0;
                box.SelectionEnd = 2;
                SetClipboardText(box, "before");
                Press(host, key, modifiers);
                Assert.Equal("he", ClipboardText(box));
                Assert.Equal("hello", text());
                break;
            case "Paste":
                SetClipboardText(box, " world");
                box.CaretIndex = 5;
                Press(host, key, modifiers);
                Assert.Equal("hello world", text());
                break;
            case "Undo":
                box.CaretIndex = 5;
                Show(host).KeyTextInput("!");
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("hello!", text());
                Press(host, key, modifiers);
                Assert.Equal("hello", text());
                break;
            case "Redo":
                box.CaretIndex = 5;
                Show(host).KeyTextInput("!");
                Dispatcher.UIThread.RunJobs();
                Press(host, PhysicalKey.Z, RawInputModifiers.Control); // the box's undo: no Undo preset on screen
                Assert.Equal("hello", text());
                Press(host, key, modifiers);
                Assert.Equal("hello!", text());
                break;
            case "Delete":
                box.CaretIndex = 0;
                Press(host, key, modifiers);
                Assert.Equal("ello", text());
                break;
            case "SelectAll":
                box.CaretIndex = 1;
                Press(host, key, modifiers);
                Assert.Equal((0, 5), (box.SelectionStart, box.SelectionEnd));
                break;
        }
        Assert.Empty(log);
    }

    [AvaloniaTheory]
    [MemberData(nameof(TextBoxPresets))]
    public void With_no_text_box_focused_a_preset_s_key_runs_it(string preset)
    {
        // The same window, the focus on the preset's button: the text box on screen doesn't take the key.
        var (host, box, log, text) = Editor(preset);
        Focus(host.All<Button>()[0]);
        box.SelectAll();
        var (key, modifiers) = KeyOf(preset);
        Press(host, key, modifiers);
        Assert.Equal([preset], log);
        Assert.Equal("hello", text());
    }

    [AvaloniaFact]
    public void A_key_the_focused_text_box_doesn_t_use_still_runs_the_shortcut()
    {
        var log = new List<string>();
        var text = "hello";
        var host = new TestHost(() => VStack(
            TextBox(text, t => text = t).Set(b => b.IsUndoEnabled = false),
            Button(StandardCommand.Save(() => log.Add("save"))),
            Button(StandardCommand.Undo(() => log.Add("undo")))));
        Show(host);
        Focus(host.All<AvTextBox>()[0]);

        Press(host, PhysicalKey.S, RawInputModifiers.Control); // not a text box key
        Press(host, PhysicalKey.Z, RawInputModifiers.Control); // a text box key, but this box's undo is off: it lets it go
        Assert.Equal(["save", "undo"], log);
        Assert.Equal("hello", text);
    }

    [AvaloniaFact]
    public void A_key_that_types_a_character_in_a_focused_text_box_is_the_box_s()
    {
        // Avalonia's text box takes a character as text input, after the key, so the key itself goes on unhandled; a
        // shortcut on it still waits for a focus that doesn't type.
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            TextBox("", _ => { }),
            TextBox("", _ => { }).Set(b => b.IsReadOnly = true),
            Button(new Command { Label = "Next", Execute = () => log.Add("next"), Accelerator = new(Key.N, KeyModifiers.None) }),
            Button(new Command { Label = "New", Execute = () => log.Add("new"), Accelerator = new(Key.N, KeyModifiers.Shift) })));
        Show(host);
        var boxes = host.All<AvTextBox>();
        Focus(boxes[0]);
        Press(host, PhysicalKey.N);
        Press(host, PhysicalKey.N, RawInputModifiers.Shift);
        Assert.Empty(log);

        Focus(boxes[1]); // read-only: it types nothing
        Press(host, PhysicalKey.N);
        Focus(host.All<Button>()[0]);
        Press(host, PhysicalKey.N, RawInputModifiers.Shift);
        Assert.Equal(["next", "new"], log);
    }

    [AvaloniaFact]
    public void A_menu_bar_s_Copy_and_Paste_leave_a_focused_text_box_its_keys_and_run_from_elsewhere()
    {
        // The guide's editor: an Edit menu with the presets, beside a text box.
        var log = new List<string>();
        var text = "hello";
        var host = new TestHost(() => VStack(
            MenuBar(Menu("Edit", MenuItem(StandardCommand.Copy(() => log.Add("copy"))), MenuItem(StandardCommand.Paste(() => log.Add("paste"))))),
            TextBox(text, t => text = t),
            Button("Elsewhere", () => { })));
        Show(host);
        var box = host.All<AvTextBox>()[0];
        Focus(box);
        box.SelectAll();
        Press(host, PhysicalKey.C, RawInputModifiers.Control);
        box.CaretIndex = 5;
        Press(host, PhysicalKey.V, RawInputModifiers.Control);
        Assert.Equal("hellohello", text);
        Assert.Empty(log);

        Focus(host.All<Button>()[0]);
        Press(host, PhysicalKey.C, RawInputModifiers.Control);
        Press(host, PhysicalKey.V, RawInputModifiers.Control);
        Assert.Equal(["copy", "paste"], log);
    }

    [AvaloniaFact]
    public void An_auto_complete_box_and_a_numeric_up_down_keep_their_text_box_s_keys()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            AutoCompleteBox("apple", _ => { }),
            NumericUpDown(42, _ => { }),
            Button(StandardCommand.SelectAll(() => log.Add("select all"))),
            Button(StandardCommand.Save(() => log.Add("save")))));
        Show(host);
        foreach (var owner in new Control[] { host.All<AvAutoCompleteBox>()[0], host.All<AvNumericUpDown>()[0] })
        {
            var inner = owner.GetVisualDescendants().OfType<AvTextBox>().First();
            Focus(inner);
            inner.CaretIndex = 0;
            Press(host, PhysicalKey.A, RawInputModifiers.Control);
            Assert.Equal((0, inner.Text!.Length), (inner.SelectionStart, inner.SelectionEnd));
            Assert.Empty(log);

            Press(host, PhysicalKey.S, RawInputModifiers.Control);
            Assert.Equal(["save"], log);
            log.Clear();
        }
    }

    [AvaloniaFact]
    public void A_window_s_own_key_handler_goes_before_a_shortcut()
    {
        // As in WinUI, where an accelerator outside the key's route runs after the root's KeyDown: a handler the window
        // had before the shortcut went live (Avalonia's focus navigation and access keys are added when it is made).
        var log = new List<string>();
        var window = new Window { Width = 600, Height = 400 };
        _windows.Add(window);
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.S) { log.Add("window"); e.Handled = true; }
        };
        var host = new TestHost(() => Button(StandardCommand.Save(() => log.Add("save"))));
        window.Content = host.Root;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Press(host, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(["window"], log);
    }

    // ── #255: the shortcut clicks the control ──

    private static Command Bold(List<string> log) =>
        new() { Label = "Bold", Execute = () => log.Add("command"), Accelerator = new(Key.B, KeyModifiers.Control) };

    [AvaloniaFact]
    public void A_toggle_button_s_command_shortcut_toggles_it_and_runs_the_command()
    {
        var log = new List<string>();
        var host = new TestHost(() => ToggleButton(Bold(log)));
        var toggle = Assert.IsType<AvToggleButton>(host.Root.Child);

        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Assert.True(toggle.IsChecked);
        Assert.Equal(["command"], log);
        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Assert.False(toggle.IsChecked);
        Assert.Equal(["command", "command"], log);
    }

    [AvaloniaFact]
    public void A_toggle_button_s_callback_takes_its_command_s_shortcut_as_it_takes_a_click()
    {
        var log = new List<string>();
        var host = new TestHost(() => ToggleButton("Bold", false, v => log.Add($"toggled {v}")) with { Command = Bold(log) });

        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Assert.Equal(["toggled True"], log);
    }

    [AvaloniaFact]
    public void A_button_s_command_shortcut_clicks_it_and_its_callback_wins_as_on_a_click()
    {
        var log = new List<string>();
        var clicks = 0;
        var host = new TestHost(() => VStack(
            Button(Bold(log)).Set(b => b.Click += (_, _) => clicks++),
            Button("Save", () => log.Add("callback")) with
            {
                Command = new Command { Label = "Save", Execute = () => log.Add("save command"), Accelerator = new(Key.S, KeyModifiers.Control) },
            }));

        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Assert.Equal(1, clicks);
        Press(host, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(["command", "callback"], log);
    }

    [AvaloniaFact]
    public void A_repeat_button_s_and_a_hyperlink_button_s_command_shortcuts_click_them_once()
    {
        var log = new List<string>();
        var clicks = new List<string>();
        var host = new TestHost(() => VStack(
            RepeatButton(Bold(log)).Set(b => b.Click += (_, _) => clicks.Add("repeat")),
            HyperlinkButton(new Command { Label = "Help", Execute = () => log.Add("help"), Accelerator = new(Key.F1, KeyModifiers.None) })
                .Set(b => b.Click += (_, _) => clicks.Add("link"))));

        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Press(host, PhysicalKey.F1);
        Assert.Equal(["command", "help"], log);
        Assert.Equal(["repeat", "link"], clicks);
    }

    [AvaloniaFact]
    public void A_split_button_s_command_shortcut_clicks_its_primary_part_and_its_callback_wins()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            SplitButton(Bold(log)),
            SplitButton("Send", () => log.Add("send callback")) with
            {
                Command = new Command { Label = "Send", Execute = () => log.Add("send command"), Accelerator = new(Key.Enter, KeyModifiers.Control) },
            }));
        var clicks = 0;
        host.All<AvSplitButton>()[0].Click += (_, _) => clicks++;

        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Press(host, PhysicalKey.Enter, RawInputModifiers.Control);
        Assert.Equal(["command", "send callback"], log);
        Assert.Equal(1, clicks);
    }

    [AvaloniaFact]
    public void A_toggle_split_button_s_command_shortcut_toggles_it_and_its_callback_wins()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            ToggleSplitButton(Bold(log)),
            ToggleSplitButton("Italic", false, v => log.Add($"italic {v}")) with
            {
                Command = new Command { Label = "Italic", Execute = () => log.Add("italic command"), Accelerator = new(Key.I, KeyModifiers.Control) },
            }));
        var bold = host.All<AvToggleSplitButton>()[0];

        Press(host, PhysicalKey.B, RawInputModifiers.Control);
        Assert.True(bold.IsChecked);
        Press(host, PhysicalKey.I, RawInputModifiers.Control);
        Assert.Equal(["command", "italic True"], log);
    }

    [AvaloniaFact]
    public void A_command_s_shortcut_is_the_button_s_automation_accelerator_key()
    {
        var host = new TestHost(() => Button(Bold([])));
        Show(host);
        var button = host.All<Button>()[0];
        var ctrlB = new KeyGesture(Key.B, KeyModifiers.Control).ToString();
        Assert.Equal(ctrlB, ControlAutomationPeer.CreatePeerForElement(button).GetAcceleratorKey());

        // Cleared by other code, it is written again; set by other code, it is left alone.
        button.ClearValue(global::Avalonia.Automation.AutomationProperties.AcceleratorKeyProperty);
        Assert.Equal(ctrlB, global::Avalonia.Automation.AutomationProperties.GetAcceleratorKey(button));
        global::Avalonia.Automation.AutomationProperties.SetAcceleratorKey(button, "Bold key");
        host.Render();
        Assert.Equal("Bold key", global::Avalonia.Automation.AutomationProperties.GetAcceleratorKey(button));
    }
}
