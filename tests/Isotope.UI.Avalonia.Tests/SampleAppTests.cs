using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Isotope.UI.Samples;
using Xunit;
using AvMenuItem = Avalonia.Controls.MenuItem;
using AvSplitView = Avalonia.Controls.SplitView;
using AvToolTip = Avalonia.Controls.ToolTip;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The sample app's pages (#30), headless: the whole app in a headless window (no real window), each page selected with a
/// headless click on its item in the page list (#96) and its main interaction driven with headless mouse input, then
/// rendered to PNG. What only a
/// real window shows (hover tooltips appearing, how menus and the split view look) is the developer's check, from
/// samples/Isotope.UI.Samples/README.md.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class SampleAppTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly List<IsotopeHostControl> _hosts = new();

    // View > Dark theme sets the app's theme (#125), and an IsotopeHostControl sets the UI dispatcher: put both back.
    private readonly ThemeVariant? _appTheme = Application.Current!.RequestedThemeVariant;
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        foreach (var h in _hosts) h.Dispose();
        IsotopeApp.UIDispatcher = _previousDispatcher;
        Application.Current!.RequestedThemeVariant = _appTheme;
        Dispatcher.UIThread.RunJobs();
    }

    private (DispatcherHost Host, Window Window) Open()
    {
        var host = new DispatcherHost(() => new FuncElement(SampleApp.Root));
        var window = new Window
        {
            Width = SampleApp.WindowWidth, Height = SampleApp.WindowHeight, SizeToContent = SizeToContent.Manual, Background = Brushes.White, Content = host.Root,
        };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (host, window);
    }

    // holdMs: a pause between press and release, as a slow runner makes (#55).
    private static void Click(Control control, MouseButton button = MouseButton.Left, int holdMs = 0)
    {
        var top = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("not shown");
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("not shown");
        TestHost.HoldOffRepeat(control);
        top.MouseDown(centre, button);
        if (holdMs > 0) Thread.Sleep(holdMs);
        top.MouseUp(centre, button);
        Dispatcher.UIThread.RunJobs(); // the posted root pass and the layout that follows it
    }

    private static List<T> All<T>(Control root) where T : Control => root.GetSelfAndVisualDescendantsOfType<T>();

    private static List<string> Texts(Control root) => All<TextBlock>(root).Select(t => t.Text ?? "").ToList();

    private static TextBox TodoBox(Control basics) => All<TextBox>(basics).Single(b => b.PlaceholderText == "What needs doing?");

    private static T Labelled<T>(Control root, string label) where T : ContentControl =>
        All<T>(root).FirstOrDefault(c => Equals(c.Content, label)) ?? throw new InvalidOperationException("nothing labelled " + label);

    // The app's split view: the first in the tree (the Split view page has its own, inside the content).
    private static AvSplitView Shell(DispatcherHost host) => All<AvSplitView>(host.Root).First();

    private static ListBox PageList(DispatcherHost host) => Assert.IsType<ListBox>(Shell(host).Pane);

    // Every page's control, in list order: all mounted, one shown.
    private static List<Control> PageControls(DispatcherHost host) =>
        Assert.IsType<Grid>(Shell(host).Content).Children.ToList();

    // The page shown, after checking that it's the only one shown and that the list has it selected.
    private static Control Shown(DispatcherHost host, string name)
    {
        var index = Array.FindIndex(SampleApp.Pages, p => p.Name == name);
        Assert.Equal(index, PageList(host).SelectedIndex);
        var pages = PageControls(host);
        Assert.Equal(SampleApp.Pages.Length, pages.Count);
        Assert.Equal([index], pages.Select((p, i) => (p, i)).Where(x => x.p.IsVisible).Select(x => x.i));
        return pages[index];
    }

    // The app's menu bar: the first in the tree (every page is in the tree too, hidden or not).
    private static Menu MenuBar(DispatcherHost host) => All<Menu>(host.Root).First();

    // The Go menu's items that have the radio mark.
    private static IEnumerable<string> GoMarked(DispatcherHost host) =>
        All<AvMenuItem>(MenuBar(host)).Single(i => Equals(i.Header, "Go")).Items.Cast<AvMenuItem>().Where(i => i.IsChecked).Select(i => (string)i.Header!);

    // Selects a page as the user does: a click on its item in the list.
    private static Control Page(DispatcherHost host, string name)
    {
        Click(Labelled<ListBoxItem>(PageList(host), name));
        return Shown(host, name);
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    // Opens a menu bar's top-level menu with a click on its header, then clicks the item.
    private static void ChooseFromMenuBar(DispatcherHost host, string menu, string item)
    {
        var top = All<AvMenuItem>(MenuBar(host)).Single(i => Equals(i.Header, menu));
        Click(top);
        Assert.True(top.IsSubMenuOpen);
        Click(top.Items.OfType<AvMenuItem>().Single(i => Equals(i.Header, item)));
    }

    private static void Save(Window window, string name)
    {
        var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame");
        var path = Path.Combine(AppContext.BaseDirectory, name);
#pragma warning disable CS0618 // Save(string) is obsolete in 12.x but still the plain PNG path (as in Spike D)
        frame.Save(path);
#pragma warning restore CS0618
        Assert.True(new FileInfo(path).Length > 1000);
    }

    [AvaloniaFact]
    public void The_app_lists_every_page_beside_it_and_the_Basics_counter_and_todo_work()
    {
        var (host, window) = Open();
        var shell = Shell(host);
        Assert.Equal((SplitViewDisplayMode.Inline, true), (shell.DisplayMode, shell.IsPaneOpen));
        var list = PageList(host);
        Assert.Equal(SampleApp.Pages.Select(p => p.Name), All<ListBoxItem>(list).Select(i => (string)i.Content!));
        var page = Shown(host, "Basics");
        Assert.Equal(["Basics"], GoMarked(host));

        Click(Labelled<Button>(page, "Click"));
        Assert.Contains("Clicked 1 times", Texts(page));

        // #157: the note box takes focus through its ref, and its size is read through it.
        var note = All<TextBox>(page).Single(b => b.PlaceholderText == "A note");
        Click(Labelled<Button>(page, "Focus the note"));
        Assert.True(note.IsFocused);
        Click(Labelled<Button>(page, "Measure it"));
        Assert.Contains($"The note is {note.Bounds.Width:F0} × {note.Bounds.Height:F0}", Texts(page));
        Assert.True(note.Bounds.Width > 0);

        var box = TodoBox(page);
        box.Focus();
        window.KeyTextInput("Water the plants");
        Dispatcher.UIThread.RunJobs();
        Click(Labelled<Button>(page, "Add"));
        Assert.Contains("[ ] Water the plants", Texts(page));
        Assert.Contains("1 of 1 left", Texts(page));
        Save(window, "sample-basics.png");
    }

    [AvaloniaFact]
    public void The_Go_menu_and_the_list_share_the_page_and_the_View_menu_turns_tooltips_off()
    {
        var (host, window) = Open();

        ChooseFromMenuBar(host, "Go", "Numbers"); // the menu moves the list's selection
        Assert.Contains("Value: 20", Texts(Shown(host, "Numbers")));
        Assert.Equal(["Numbers"], GoMarked(host));

        var page = Page(host, "Buttons"); // a click in the list moves the Go menu's radio item
        Assert.Equal(["Buttons"], GoMarked(host));

        var bold = Labelled<ToggleButton>(page, "Bold");
        Assert.Equal("Stays pressed until clicked again", AvToolTip.GetTip(bold));
        ChooseFromMenuBar(host, "View", "Show tooltips");
        Assert.Null(AvToolTip.GetTip(bold));
        ChooseFromMenuBar(host, "View", "Show tooltips");
        Assert.Equal("Stays pressed until clicked again", AvToolTip.GetTip(bold));
    }

    [AvaloniaFact]
    public void Switching_pages_keeps_each_pages_state()
    {
        var (host, window) = Open();
        var basics = Shown(host, "Basics");
        Click(Labelled<Button>(basics, "Click"));
        Click(Labelled<Button>(basics, "Click"));
        var draft = TodoBox(basics);
        draft.Focus();
        window.KeyTextInput("Not added yet");
        Dispatcher.UIThread.RunJobs();

        var numbers = Page(host, "Numbers");
        var box = All<NumericUpDown>(numbers).Single();
        Click(All<RepeatButton>(box).Single(b => b.Name == "PART_IncreaseButton"));
        Assert.Equal(25m, box.Value);

        var errors = Page(host, "Errors");
        Click(Labelled<Button>(errors, "Throw"));
        Assert.Contains("The panel failed: " + ErrorsPage.Message, Texts(errors));

        // Back to each: the same controls, with what was done on them.
        Assert.Same(basics, Page(host, "Basics"));
        Assert.Contains("Clicked 2 times", Texts(basics));
        Assert.Equal("Not added yet", draft.Text);
        Assert.Same(numbers, Page(host, "Numbers"));
        Assert.Equal(25m, box.Value);
        Assert.Contains("Value: 25", Texts(numbers));
        Assert.Same(errors, Page(host, "Errors"));
        Assert.Contains("The panel failed: " + ErrorsPage.Message, Texts(errors));
    }

    [AvaloniaFact]
    public void Arrow_keys_in_the_list_change_the_page_and_Tab_goes_into_the_page_shown()
    {
        var (host, window) = Open();
        var list = PageList(host);
        var basics = All<ListBoxItem>(list)[0];
        basics.Focus();
        Dispatcher.UIThread.RunJobs();

        Press(window, PhysicalKey.ArrowDown);
        var buttons = Shown(host, "Buttons");
        Assert.Equal(["Buttons"], GoMarked(host));
        Press(window, PhysicalKey.ArrowDown);
        Shown(host, "Menus");
        Press(window, PhysicalKey.ArrowUp);
        Assert.Same(buttons, Shown(host, "Buttons"));

        Press(window, PhysicalKey.Tab); // out of the list and into the shown page, not a hidden one
        var focused = Assert.IsAssignableFrom<Control>(window.FocusManager!.GetFocusedElement());
        Assert.Contains(buttons, focused.GetVisualAncestorsOfType<Control>());
    }

    [AvaloniaFact]
    public void Buttons_page_element_content_toggle_three_state_repeat_and_hyperlink_buttons_work()
    {
        var (host, window) = Open();
        var page = Page(host, "Buttons");

        var save = All<Button>(page).Single(b => b.Content is StackPanel); // element content: a badge and a label
        Assert.Equal(["S", "Save"], Texts(save));
        Click(save);
        Assert.Contains("Saved once", Texts(page));

        Click(Labelled<ToggleButton>(page, "Bold"));
        Assert.Contains("Bold: on", Texts(page));

        var filter = Labelled<ToggleButton>(page, "Filter");
        var states = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            Click(filter);
            states.Add(Texts(page).Single(t => t.StartsWith("Filter: ")));
        }
        Assert.Equal(["Filter: on", "Filter: mixed", "Filter: off"], states);

        Click(Labelled<RepeatButton>(page, "+"));
        Click(Labelled<RepeatButton>(page, "+"));
        Click(Labelled<RepeatButton>(page, "-"));
        Assert.Contains("Volume 51", Texts(page));

        Click(Labelled<HyperlinkButton>(page, "A link-styled button"));
        Assert.Contains("Link clicked once", Texts(page));
        Save(window, "sample-buttons.png");
    }

    [AvaloniaFact]
    public void Buttons_page_publish_is_an_accent_button_with_an_automation_id()
    {
        var (host, _) = Open();
        var page = Page(host, "Buttons");
        var publish = Labelled<Button>(page, "Publish");
        Assert.Contains("accent", publish.Classes);
        Assert.Equal("PublishButton", global::Avalonia.Automation.AutomationProperties.GetAutomationId(publish));
        Assert.Contains("Published 0 times", Texts(page));
        Click(publish);
        Assert.Contains("Published once", Texts(page));
        // The other buttons keep the plain look.
        Assert.DoesNotContain(All<Button>(page), b => b != publish && b.Classes.Contains("accent"));
    }

    [AvaloniaFact]
    public void Buttons_page_send_is_an_accent_button_in_the_brushes_look()
    {
        var (host, _) = Open();
        var page = Page(host, "Buttons");
        var send = Labelled<Button>(page, "Send");
        var publish = Labelled<Button>(page, "Publish");
        Assert.DoesNotContain("accent", send.Classes); // its brushes are set on it, not by the theme's class (#119)
        Assert.Equal("SendButton", global::Avalonia.Automation.AutomationProperties.GetAutomationId(send));
        // The brushes are the accent tokens, WinUI's accent fill as Reactor's button has it, so they follow the theme: a
        // darker shade with white text in light, a lighter one with dark text in dark. The Fluent class keeps its own
        // accent colour (measured headless: #0078D7 in both, against #00589E and #64BBFF).
        var classLight = ColorOf(Presenter(publish).Background);
        foreach (var (item, variant) in new[] { ("Light theme", ThemeVariant.Light), ("Dark theme", ThemeVariant.Dark) })
        {
            ChooseFromMenuBar(host, "View", item);
            Assert.Equal(Token(Theme.Accent, variant), ColorOf(Presenter(send).Background));
            Assert.Equal(Token(new ThemeRef("TextOnAccentFillColorPrimaryBrush"), variant), ColorOf(Presenter(send).Foreground));
            Assert.NotEqual(ColorOf(Presenter(publish).Background), ColorOf(Presenter(send).Background));
        }
        Assert.NotEqual(Token(Theme.Accent, ThemeVariant.Light), Token(Theme.Accent, ThemeVariant.Dark));
        Assert.Equal(classLight, ColorOf(Presenter(publish).Background));
        Assert.Contains("Sent 0 times", Texts(page));
        Click(send);
        Assert.Contains("Sent once", Texts(page));
    }

    private static ContentPresenter Presenter(Button button) =>
        All<ContentPresenter>(button).First(p => p.Name == "PART_ContentPresenter");

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static Color Token(ThemeRef token, ThemeVariant variant, bool highContrast = false) =>
        ColorOf(ThemeTokens.Resolve(Application.Current, token.ResourceKey, variant, highContrast));

    private static string Readout(Control page) => Texts(page).Single(t => t.StartsWith("Theme: ", StringComparison.Ordinal));

    private static Border Card(Control page) => All<Border>(page).First(b => b.BorderThickness != default && b.Child is StackPanel);

    private static Border Swatch(Control page) =>
        All<Border>(page).Single(b => global::Avalonia.Automation.AutomationProperties.GetAutomationId(b) == "AccentSwatch");

    // The View menu's theme items that have the radio mark.
    private static IEnumerable<string> ThemeMarked(DispatcherHost host) =>
        All<AvMenuItem>(MenuBar(host)).Single(i => Equals(i.Header, "View")).Items.OfType<AvMenuItem>()
            .Where(i => i.GroupName == "theme" && i.IsChecked).Select(i => (string)i.Header!);

    [AvaloniaFact]
    public void Theme_page_follows_the_theme_chosen_from_the_View_menu()
    {
        var (host, window) = Open();
        window.ClearValue(Window.BackgroundProperty); // the theme's window background, as the app's window has, in the PNG
        var page = Page(host, "Theme");
        var app = Application.Current!;
        var start = app.ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Assert.Equal(["System theme"], ThemeMarked(host));
        Assert.StartsWith(start == ThemeVariant.Dark ? "Theme: dark." : "Theme: light.", Readout(page));

        foreach (var (item, variant) in new[] { ("Dark theme", ThemeVariant.Dark), ("Light theme", ThemeVariant.Light) })
        {
            ChooseFromMenuBar(host, "View", item);
            Assert.Equal(variant, app.RequestedThemeVariant);
            Assert.Equal([item], ThemeMarked(host));
            Assert.Equal($"Theme: {(variant == ThemeVariant.Dark ? "dark" : "light")}. High contrast: off.", Readout(page));
            Assert.Equal(Token(Theme.CardBackground, variant), ColorOf(Card(page).Background)); // a bound token
            Assert.Equal(Token(Theme.Accent, variant), ColorOf(Swatch(page).Background)); // resolved in a render
            if (variant == ThemeVariant.Dark) Save(window, "sample-theme-dark.png");
        }

        ChooseFromMenuBar(host, "View", "System theme");
        Assert.Equal(ThemeVariant.Default, app.RequestedThemeVariant);
        Assert.Equal(["System theme"], ThemeMarked(host));
    }

    private sealed class FakeColorValues : IColorValuesSource
    {
        public PlatformColorValues Values = new() { ThemeVariant = PlatformThemeVariant.Light };
        private EventHandler<PlatformColorValues>? _changed;

        public PlatformColorValues GetColorValues() => Values;

        public event EventHandler<PlatformColorValues>? ColorValuesChanged { add => _changed += value; remove => _changed -= value; }

        public void Set(ColorContrastPreference contrast)
        {
            Values = Values with { ContrastPreference = contrast };
            _changed?.Invoke(this, Values);
        }
    }

    [AvaloniaFact]
    public void Theme_page_follows_a_contrast_switch_and_its_memoized_swatch_too()
    {
        // The app's own host (IsotopeApp.Run's) with the system's contrast faked: the hook's readout, the bound card and
        // the swatch a memoized component resolved in its render all follow (#125).
        var fake = new FakeColorValues();
        var host = new IsotopeHostControl(ThemePage.Render) { ColorValuesOverride = fake };
        _hosts.Add(host);
        var window = new Window { Width = 600, Height = 400, RequestedThemeVariant = ThemeVariant.Light, Content = host };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var swatch = Swatch(host);
        Assert.Equal("Theme: light. High contrast: off.", Readout(host));
        Assert.Equal(Token(Theme.Accent, ThemeVariant.Light), ColorOf(swatch.Background));

        fake.Set(ColorContrastPreference.High);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(swatch, Swatch(host));
        Assert.Equal("Theme: light. High contrast: on.", Readout(host));
        Assert.Equal(Token(Theme.CardBackground, ThemeVariant.Light, highContrast: true), ColorOf(Card(host).Background));
        Assert.Equal(Token(Theme.Accent, ThemeVariant.Light, highContrast: true), ColorOf(swatch.Background));

        fake.Set(ColorContrastPreference.NoPreference);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Theme: light. High contrast: off.", Readout(host));
        Assert.Equal(Token(Theme.Accent, ThemeVariant.Light), ColorOf(swatch.Background));
    }

    [AvaloniaFact]
    public void Menus_page_right_click_menu_pins_labels_and_deletes_a_file()
    {
        var (host, window) = Open();
        var page = Page(host, "Menus");
        Border Row(string name) => All<TextBlock>(page).Single(t => t.Text?.StartsWith(name) == true).GetVisualAncestorsOfType<Border>().First();

        void Choose(string file, params string[] path)
        {
            Click(Row(file), MouseButton.Right); // the context flyout opens on a right-click
            var flyout = Assert.IsType<MenuFlyout>(Row(file).ContextFlyout);
            Assert.True(flyout.IsOpen);
            var items = flyout.Items.Cast<object>();
            AvMenuItem? item = null;
            foreach (var header in path)
            {
                if (item is not null)
                {
                    item.IsSubMenuOpen = true;
                    Dispatcher.UIThread.RunJobs();
                }
                item = items.OfType<AvMenuItem>().Single(i => Equals(i.Header, header));
                items = item.Items.Cast<object>();
            }
            Click(item!);
        }

        Choose("notes.txt", "Pinned");
        Assert.Contains("notes.txt (pinned)", Texts(page));
        Assert.Contains("Last command: Pinned notes.txt", Texts(page));

        Choose("report.docx", "Label", "green");
        Assert.Contains("report.docx [green]", Texts(page));

        Choose("photo.png", "Delete");
        Assert.DoesNotContain(Texts(page), t => t.StartsWith("photo.png"));
        Assert.Contains("Last command: Deleted photo.png", Texts(page));

        Click(Labelled<Button>(page, "Bring the files back"));
        Assert.Contains("photo.png", Texts(page));
        Save(window, "sample-menus.png");
    }

    [AvaloniaFact]
    public void After_a_slow_click_no_tooltip_takes_the_next_click()
    {
        // #55: a headless MouseUp runs the due timers first. Held past a tooltip's ShowDelay (400 ms), as on a slow
        // runner, Bold's tooltip opened over Filter and took its click.
        var (host, _) = Open();
        var page = Page(host, "Buttons");
        Click(Labelled<ToggleButton>(page, "Bold"), holdMs: 500);
        Click(Labelled<ToggleButton>(page, "Filter"));
        Assert.Contains("Filter: on", Texts(page));
    }

    [AvaloniaFact]
    public void Command_bar_page_runs_its_commands_from_the_bar_the_overflow_menu_and_a_shortcut()
    {
        var (host, window) = Open();
        var page = Page(host, "Commands");
        var bar = All<CommandBar>(page).Single();
        CommandBarButton Command(string label) =>
            bar.PrimaryCommands.Concat(bar.SecondaryCommands).OfType<CommandBarButton>().Single(b => b.Label == label);
        Assert.Contains("notes.txt", Texts(bar));
        Assert.False(Command("Undo").IsEnabled);
        Assert.IsType<PathIcon>(Command("New").Icon);

        Click(Command("New"));
        Assert.Contains("Last command: New note", Texts(page));
        Assert.True(Command("Undo").IsEnabled);
        var bold = bar.PrimaryCommands.OfType<CommandBarToggleButton>().Single();
        Click(bold);
        Assert.Contains("Last command: Bold on", Texts(page));
        Assert.Contains("Notes: 1. Bold: on. Word wrap: on.", Texts(page));
        Save(window, "sample-command-bar.png");

        // The "..." button opens the overflow menu; a command chosen in it closes it.
        Click(All<Button>(bar).Single(b => b.Name == "PART_OverflowButton"));
        Assert.True(bar.IsOpen);
        Save(window, "sample-command-bar-overflow.png");
        Click(Command("Settings"));
        Assert.Contains("Last command: Settings", Texts(page));
        Assert.False(bar.IsOpen);

        // Ctrl+S is the Save command's shortcut.
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Last command: Saved", Texts(page));

        // The labels go beside the icons. The "Menu open" box opens the overflow menu, and follows the user closing it
        // (#149); "Keep it open" makes the bar sticky.
        All<ComboBox>(page).Single().SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(CommandBarDefaultLabelPosition.Right, bar.DefaultLabelPosition);
        var menuOpen = Labelled<CheckBox>(page, "Menu open");
        Click(menuOpen);
        Assert.True(bar.IsOpen);
        Click(Command("Help"));
        Assert.False(bar.IsOpen);
        Assert.False(menuOpen.IsChecked);
        Click(Labelled<CheckBox>(page, "Keep it open"));
        Click(menuOpen);
        Assert.True((bar.IsOpen, bar.IsSticky) == (true, true));
        Click(All<Button>(bar).Single(b => b.Name == "PART_OverflowButton"));
        Assert.False(bar.IsOpen);
        Assert.False(menuOpen.IsChecked);
    }

    [AvaloniaFact]
    public void Commands_page_s_flyout_opens_from_its_button_and_a_secondary_command_closes_it()
    {
        var (host, window) = Open();
        var page = Page(host, "Commands");
        var edit = Labelled<Button>(page, "Edit the note");
        var flyout = Assert.IsType<Flyout>(edit.Flyout);
        var bar = Assert.IsType<CommandBar>(flyout.Content);
        CommandBarButton Command(string label) =>
            bar.PrimaryCommands.Concat(bar.SecondaryCommands).OfType<CommandBarButton>().Single(b => b.Label == label);

        Click(edit);
        Assert.True(flyout.IsOpen);
        Assert.IsType<PathIcon>(Command("Copy").Icon);
        Save(window, "sample-command-bar-flyout.png");
        Click(Command("Copy"));
        Assert.Contains("Last edit: Copy", Texts(page));
        Assert.True(flyout.IsOpen); // a primary command leaves it open

        Click(All<Button>(bar).Single(b => b.Name == "PART_OverflowButton"));
        Assert.True(bar.IsOpen);
        Click(Command("Print"));
        Assert.Contains("Last edit: Print", Texts(page));
        Assert.False(flyout.IsOpen);
    }

    [AvaloniaFact]
    public void Dialogs_page_opens_each_dialog_over_the_page_reads_out_the_answer_and_stacks_two()
    {
        var (host, window) = Open();
        var page = Page(host, "Dialogs");
        Assert.Empty(Reconciler.OpenDialogs(window));

        Click(Labelled<Button>(page, "Delete notes.txt"));
        var dialog = Assert.Single(Reconciler.OpenDialogs(window));
        Assert.Contains("Delete notes.txt?", Texts(dialog));
        Save(window, "sample-dialogs.png");
        Click(Labelled<Button>(dialog, "Archive"));
        Assert.Empty(Reconciler.OpenDialogs(window));
        Assert.Contains("Last answer: Archive", Texts(page));
        // Enter presses the accent button, Cancel, which has the focus (the body has nothing to focus).
        Click(Labelled<Button>(page, "Delete notes.txt"));
        Press(window, PhysicalKey.Enter);
        Assert.Empty(Reconciler.OpenDialogs(window));
        Assert.Contains("Last answer: Cancel", Texts(page));

        // The primary button waits for the tick in the body.
        Click(Labelled<Button>(page, "Accept the terms"));
        dialog = Assert.Single(Reconciler.OpenDialogs(window));
        var accept = Labelled<Button>(dialog, "Accept");
        Assert.False(accept.IsEnabled);
        Click(All<CheckBox>(dialog).Single());
        Assert.True(accept.IsEnabled);
        Click(accept);
        Assert.Contains("Terms: accepted", Texts(page));

        // A dialog opened from another stacks on it; closing it gives input back to the first.
        Click(Labelled<Button>(page, "Settings"));
        var settings = Assert.Single(Reconciler.OpenDialogs(window));
        Click(Labelled<Button>(settings, "Advanced..."));
        var both = Reconciler.OpenDialogs(window);
        Assert.Equal(2, both.Count);
        Assert.Same(settings, both[0]);
        Save(window, "sample-dialogs-stacked.png");
        Click(Labelled<Button>(both[1], "Reset"));
        Assert.Same(settings, Assert.Single(Reconciler.OpenDialogs(window)));
        Assert.Contains("Reset 1 times.", Texts(settings));
        Press(window, PhysicalKey.Escape);
        Assert.Empty(Reconciler.OpenDialogs(window));
    }

    [AvaloniaFact]
    public void Numbers_page_number_box_and_slider_show_one_value()
    {
        var (host, window) = Open();
        var page = Page(host, "Numbers");
        var box = All<NumericUpDown>(page).Single();
        var slider = All<Slider>(page).Single();
        Assert.Equal((20m, 20.0), (box.Value, slider.Value));

        // The spinner's up button, with the mouse: one step of 5.
        Click(All<RepeatButton>(box).Single(b => b.Name == "PART_IncreaseButton"));
        Assert.Equal((25m, 25.0), (box.Value, slider.Value));
        Assert.Contains("Value: 25", Texts(page));

        slider.Value = 69.6; // as a drag does: the page keeps whole numbers
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((70m, 70.0), (box.Value, slider.Value));
        Assert.Contains("Value: 70", Texts(page));

        // Emptied with the keyboard: the box reports no number, and the value stays as it was.
        var text = All<TextBox>(box).Single();
        text.Focus();
        text.SelectAll();
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(box.Value);
        Assert.Equal(70.0, slider.Value);
        Assert.Contains("Value: 70", Texts(page));

        Click(Labelled<Button>(page, "Reset"));
        Assert.Equal((20m, 20.0), (box.Value, slider.Value));
        Save(window, "sample-numbers.png");
    }

    [AvaloniaFact]
    public void Split_view_page_toggle_drives_the_pane_and_a_light_dismiss_comes_back_to_it()
    {
        var (host, window) = Open();
        var page = Page(host, "Split view");
        var view = All<AvSplitView>(page).Single();
        var toggle = Labelled<ToggleButton>(page, "Pane");
        Assert.True(view.IsPaneOpen);

        Click(Labelled<Button>(page, "Archive")); // a pane button picks the content
        Assert.Contains("Showing Archive", Texts(page));
        Save(window, "sample-split-view.png");

        Click(toggle);
        Assert.False(view.IsPaneOpen);
        Assert.Contains("Pane closed", Texts(page));

        All<ComboBox>(page).Single().SelectedIndex = 1; // Overlay, as choosing it from the drop-down does
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(SplitViewDisplayMode.Overlay, view.DisplayMode);
        Click(toggle);
        Assert.True(view.IsPaneOpen);

        // A click on the content, outside the overlaid pane: the control closes it and the state follows.
        var content = All<TextBlock>(page).Single(t => t.Text?.StartsWith("In an overlay mode") == true);
        Click(content);
        Assert.False(view.IsPaneOpen);
        Assert.Equal(false, toggle.IsChecked);
        Assert.Contains("Pane closed", Texts(page));
    }

    // A text block's text, from its inlines when it has some (#65).
    private static string TextOf(TextBlock block) => block.Inlines is { Count: > 0 } inlines ? inlines.Text ?? "" : block.Text ?? "";

    [AvaloniaFact]
    public void Rich_text_page_likes_from_a_button_in_the_text_and_rotates_its_keyed_runs()
    {
        var (host, window) = Open();
        var page = Page(host, "Rich text");
        var blocks = All<TextBlock>(page);
        Assert.Contains(blocks, b => TextOf(b) == "Rich text is bold, italic, underlined, struck through and coloured, in one text block.");

        Click(Labelled<Button>(page, "Like")); // a button in the flow of the text, clicked where it is laid out
        Assert.Contains(All<TextBlock>(page), b => TextOf(b).EndsWith(" liked 1 times.", StringComparison.Ordinal));

        var colours = All<TextBlock>(page).Single(b => TextOf(b) == "Red Green Blue ");
        var runs = colours.Inlines!.ToArray();
        Click(Labelled<Button>(page, "Rotate the colours"));
        Assert.Equal("Green Blue Red ", TextOf(colours));
        Assert.Equal([runs[1], runs[2], runs[0]], colours.Inlines!.ToArray());

        var selectable = All<SelectableTextBlock>(page).Single();
        Assert.StartsWith("Selectable text. Drag over", TextOf(selectable));
        Save(window, "sample-rich-text.png");
    }

    [AvaloniaFact]
    public void Every_page_and_the_list_fit_in_the_apps_window()
    {
        // Nothing is cut off on the right (#96): each page name's text gets the width it wants, and on each page, laid out
        // beside the list in the app's window, no control reaches past the page's right edge and no one-line text is
        // narrower than its text. Wrapping text may wrap. Run on each system: the fonts differ (CI run 318).
        var (host, _) = Open();
        static double Wanted(TextBlock t)
        {
            t.Measure(Size.Infinity);
            var width = t.DesiredSize.Width;
            t.InvalidateMeasure();
            return width;
        }
        // A horizontal lazy stack's rows (#121: the Long lists page's tags) aren't cut off: they scroll into view.
        static bool ScrollsAcross(Control c, Control root)
        {
            for (var v = global::Avalonia.VisualTree.VisualExtensions.GetVisualParent(c); v is not null && !ReferenceEquals(v, root); v = global::Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
                if (v is ScrollViewer viewer)
                    return viewer.TemplatedParent is ItemsControl list && LazyStackItemsHost.StateOf(list) is not null
                        && viewer.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled;
            return false;
        }
        static IEnumerable<string> CutOff(Control root) =>
            All<Control>(root)
                .Where(c => !ScrollsAcross(c, root))
                .Select(c => (c, right: c.TranslatePoint(new Point(c.Bounds.Width, 0), root)?.X ?? 0))
                .Where(x => x.right > root.Bounds.Width + 0.5)
                .Select(x => $"{x.c.GetType().Name} ends at {x.right} of {root.Bounds.Width}")
                .Concat(All<TextBlock>(root)
                    .Where(t => t.TextWrapping == TextWrapping.NoWrap && t.IsEffectivelyVisible && Wanted(t) > t.Bounds.Width + 0.5)
                    .Select(t => $"\"{t.Text}\" wants {Wanted(t)} of {t.Bounds.Width}"));

        var list = PageList(host);
        Assert.Equal(SampleApp.PaneWidth, list.Bounds.Width);
        Assert.Empty(CutOff(list));
        foreach (var (name, _) in SampleApp.Pages)
        {
            var page = Page(host, name);
            Assert.Equal(SampleApp.WindowWidth - SampleApp.PaneWidth, page.Bounds.Width);
            Assert.True(!CutOff(page).Any(), $"{name}: {string.Join("; ", CutOff(page))}");
        }
    }

    [AvaloniaFact]
    public void Icons_page_shows_each_kind_and_its_last_icon_changes_kind()
    {
        var (host, window) = Open();
        var page = Page(host, "Icons");
        var paths = All<global::Avalonia.Controls.PathIcon>(page);
        Assert.Equal(4, paths.Count); // three shapes and the icon that changes kind
        Assert.Equal([new Size(20, 20), new Size(32, 32), new Size(48, 48)], paths.Take(3).Select(p => p.Bounds.Size));
        // The ring, an avares resource of the app, loaded by both bitmap icons and the image.
        Assert.Equal(2, All<BitmapIconPresenter>(page).Count(b => b.Source is { PixelSize.Width: 48 }));
        Assert.Single(All<Image>(page), i => i.Source is { Size.Width: 48 });
        Save(window, "sample-icons.png");

        var last = paths[3];
        Click(Labelled<Button>(page, "Next kind"));
        Assert.Contains("One icon showing a glyph: another kind mounts another control.", Texts(page));
        Assert.Equal(3, All<global::Avalonia.Controls.PathIcon>(page).Count);
        Assert.Null(last.Parent);
        Click(Labelled<Button>(page, "Next kind"));
        Assert.Equal(3, All<BitmapIconPresenter>(page).Count);
        Click(Labelled<Button>(page, "Next kind"));
        Assert.Equal(2, All<Image>(page).Count);
        Click(Labelled<Button>(page, "Next kind"));
        Assert.Equal(4, All<global::Avalonia.Controls.PathIcon>(page).Count);
        Assert.Contains("One icon showing a shape: another kind mounts another control.", Texts(page));
    }

    [AvaloniaFact]
    public void Icons_page_shapes_are_drawn_in_the_page_s_colour_and_follow_it()
    {
        var (host, _) = Open();
        var page = Page(host, "Icons");
        var square = All<global::Avalonia.Controls.Shapes.Rectangle>(page).Single();
        var ellipses = All<global::Avalonia.Controls.Shapes.Ellipse>(page);
        Assert.Equal(2, ellipses.Count);
        static Color ColourOf(IBrush? b) => Assert.IsAssignableFrom<ISolidColorBrush>(b).Color;
        Assert.Equal((new Size(32, 32), 6.0, Colors.SteelBlue), (square.Bounds.Size, square.RadiusX, ColourOf(square.Fill)));
        Assert.Equal((Colors.SteelBlue, 3.0), (ColourOf(ellipses[0].Stroke), ellipses[0].StrokeThickness));
        Assert.Equal(global::Avalonia.Automation.AccessibilityView.Raw, global::Avalonia.Automation.AutomationProperties.GetAccessibilityView(ellipses[1]));

        Click(Labelled<Button>(page, "Change the colour"));
        Assert.Same(square, All<global::Avalonia.Controls.Shapes.Rectangle>(page).Single());
        Assert.Equal((Colors.SeaGreen, Colors.SeaGreen, Colors.SeaGreen), (ColourOf(square.Fill), ColourOf(ellipses[0].Stroke), ColourOf(ellipses[1].Fill)));
    }

    [AvaloniaFact]
    public void Lists_page_rows_keep_their_counts_across_moves_and_report_selection_and_clicks()
    {
        var (host, window) = Open();
        var page = Page(host, "Lists");
        var lists = All<ListBox>(page);
        Assert.Equal(2, lists.Count);
        var fruit = lists[0];
        // The control mounted for a row (#102: the items are slots, each with its element's control once shown).
        Control RowControl(int i) => ((ListBoxItemSlot)fruit.Items[i]!).Control!;
        string Row(int i) => All<TextBlock>(RowControl(i))[0].Text!;
        Assert.Equal(["Apple", "Banana", "Cherry", "Damson"], Enumerable.Range(0, 4).Select(Row));

        Click(All<Button>(RowControl(1)).Single()); // Banana's +1: the button's click, not the item's
        Assert.Contains("counted 1", Texts(RowControl(1)));
        Assert.Contains("Last clicked: nothing yet", Texts(page));

        Click(Labelled<Button>(page, "Reverse"));
        Assert.Equal(["Damson", "Cherry", "Banana", "Apple"], Enumerable.Range(0, 4).Select(Row));
        Assert.Contains("counted 1", Texts(RowControl(2))); // Banana kept its count

        Click(fruit.ContainerFromIndex(0)!);
        Assert.Contains("Selected: Damson", Texts(page));
        Assert.Contains("Last clicked: Damson", Texts(page));

        var thousand = lists[1];
        Assert.Equal(1000, thousand.Items.Count);
        Assert.InRange(thousand.GetRealizedContainers().Count(), 1, 20);
        Save(window, "sample-lists.png");
    }

    [AvaloniaFact]
    public void Long_lists_page_mounts_only_the_rows_in_view_scrolls_by_its_handle_and_keeps_a_star_above_the_list()
    {
        var (host, window) = Open();
        var page = Page(host, "Long lists");
        var lists = All<ItemsControl>(page).Where(c => c is not ListBox).ToList();
        Assert.Equal(3, lists.Count);
        var (rows, tasks, tags) = (lists[0], lists[1], lists[2]);
        Control? RowOf(ItemsControl list, int i) => (list.ContainerFromIndex(i) as ContentPresenter)?.Content as Control;

        Assert.Equal(LongListsPage.Count, rows.ItemCount);
        Assert.InRange(LazyStackItemsHost.StateOf(rows)!.Mounted.Count, 1, 12);
        Assert.Contains($"Showing 0 to 5 of {LongListsPage.Count:N0}, 0 starred", Texts(page)); // 190 high, rows 33 apart

        Click(All<CheckBox>(RowOf(rows, 2)!).Single());
        Assert.Contains($"Showing 0 to 5 of {LongListsPage.Count:N0}, 1 starred", Texts(page));
        Click(Labelled<Button>(page, "End"));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("99,999", Texts(RowOf(rows, LongListsPage.Count - 1)!));
        Assert.Null(RowOf(rows, 2));
        Click(Labelled<Button>(page, "Top"));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True(All<CheckBox>(RowOf(rows, 2)!).Single().IsChecked); // the star lives above the list

        // A counted row keeps its count while it moves in view.
        Click(All<Button>(RowOf(tasks, 0)!).Single());
        Assert.Contains("counted 1", Texts(RowOf(tasks, 0)!));
        Click(Labelled<Button>(page, "Swap the first two"));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Task 2", "counted 0"], Texts(RowOf(tasks, 0)!).Take(2));
        Assert.Equal(["Task 1", "counted 1"], Texts(RowOf(tasks, 1)!).Take(2));

        Assert.Equal(LongListsPage.Tags.Length, tags.ItemCount);
        Assert.InRange(tags.GetRealizedContainers().Count(), 1, 20);
        Save(window, "sample-long-lists.png");
    }

    [AvaloniaFact]
    public void Errors_page_throw_shows_the_fallback_retry_recovers_and_the_outside_counter_keeps_its_state()
    {
        var (host, window) = Open();
        var page = Page(host, "Errors");

        Click(Labelled<Button>(page, "Click")); // the counter outside the boundary
        Click(Labelled<Button>(page, "Click the panel"));
        Assert.Contains("The panel works: clicked 1 times", Texts(page));

        Click(Labelled<Button>(page, "Throw"));
        Assert.Contains("The panel failed: " + ErrorsPage.Message, Texts(page));
        Assert.DoesNotContain(Texts(page), t => t.StartsWith("The panel works"));
        Assert.Contains("Clicked 1 times", Texts(page));
        Save(window, "sample-errors.png");

        Click(Labelled<Button>(page, "Retry"));
        Assert.Contains("The panel works: clicked 0 times", Texts(page)); // a new mount: the failed panel's state went with it
        Assert.Contains("The panel has failed once", Texts(page));
        Assert.Contains("Clicked 1 times", Texts(page));
    }
}
