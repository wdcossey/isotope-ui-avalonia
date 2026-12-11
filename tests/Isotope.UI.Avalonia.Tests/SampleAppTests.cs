using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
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
    private readonly List<DispatcherHost> _apps = new();

    // View > Dark theme sets the app's theme (#125), and an IsotopeHostControl sets the UI dispatcher: put both back.
    private readonly ThemeVariant? _appTheme = Application.Current!.RequestedThemeVariant;
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;
    // The Theme page's accessibility test registers a fake platform service (#231).
    private readonly IAccessibilityPreferences _previousPreferences = IsotopePlatformServices.AccessibilityPreferences;
    // The Forms page's switch sets the app's validation look (#333).
    private readonly bool _dataValidationErrors = Isotope.UI.Controls.Validation.ValidationDisplay.UseDataValidationErrors;

    public void Dispose()
    {
        // Unmounted first: the Async data page's fetches are cancelled, rather than landing in a later test (#238).
        foreach (var a in _apps) a.Unmount();
        foreach (var w in _windows) w.Close();
        foreach (var h in _hosts) h.Dispose();
        IsotopeApp.UIDispatcher = _previousDispatcher;
        Application.Current!.RequestedThemeVariant = _appTheme;
        IsotopePlatformServices.AccessibilityPreferences = _previousPreferences;
        Isotope.UI.Controls.Validation.ValidationDisplay.UseDataValidationErrors = _dataValidationErrors;
        Dispatcher.UIThread.RunJobs();
    }

    private (DispatcherHost Host, Window Window) Open()
    {
        var host = new DispatcherHost(() => new FuncElement(SampleApp.Root));
        _apps.Add(host);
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

    // Selects a page as the user does: a click on its item in the list, scrolled into view first (the list is longer than
    // the window: it scrolls, and only the items in view are realized).
    private static Control Page(DispatcherHost host, string name)
    {
        var list = PageList(host);
        list.ScrollIntoView(Array.FindIndex(SampleApp.Pages, p => p.Name == name));
        Dispatcher.UIThread.RunJobs();
        TopLevel.GetTopLevel(list)!.UpdateLayout(); // the scrolled list's layout, before the click finds the item's centre
        Click(Labelled<ListBoxItem>(list, name));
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
        Assert.Equal(SampleApp.Pages.Select(p => p.Name), list.Items.Cast<string>());
        // The list starts at the top, each item realized in order (the rest scroll into view).
        var realized = All<ListBoxItem>(list).Select(i => (string)i.Content!).ToList();
        Assert.True(realized.Count > 5, string.Join(", ", realized));
        Assert.Equal(SampleApp.Pages.Take(realized.Count).Select(p => p.Name), realized);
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

    private sealed class FakePreferences : IAccessibilityPreferences
    {
        public bool ReducedMotion { get; private set; }
        public string? HighContrastScheme { get; private set; }
        private Action? _changed;

        public IDisposable? Watch(TopLevel? topLevel, Action changed)
        {
            _changed += changed;
            return null; // the test never unwatches
        }

        public void Set(bool reducedMotion, string? scheme)
        {
            (ReducedMotion, HighContrastScheme) = (reducedMotion, scheme);
            _changed?.Invoke();
        }
    }

    [AvaloniaFact]
    public void Theme_page_reads_the_accessibility_preferences_and_announces()
    {
        // The platform's service and contrast faked (#231): the readout follows both, and Announce sets the live region
        // a screen reader reads.
        var prefs = new FakePreferences();
        IsotopePlatformServices.AccessibilityPreferences = prefs;
        var colors = new FakeColorValues();
        var host = new IsotopeHostControl(ThemePage.Render) { ColorValuesOverride = colors };
        _hosts.Add(host);
        var window = new Window { Width = 600, Height = 500, Content = host };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        string Readout() => Texts(host).Single(t => t.StartsWith("Less motion: ", StringComparison.Ordinal));
        Assert.Equal("Less motion: off. Contrast scheme: none.", Readout());

        prefs.Set(reducedMotion: true, scheme: "Night sky");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Less motion: on. Contrast scheme: none.", Readout()); // the scheme only while contrast is high

        colors.Set(ColorContrastPreference.High);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Less motion: on. Contrast scheme: Night sky.", Readout());

        var region = All<TextBlock>(host).Single(t => AutomationProperties.GetLiveSetting(t) == AutomationLiveSetting.Polite);
        Assert.Equal("", region.Text);
        Click(All<Button>(host).Single(b => b.Content as string == "Announce"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemePage.AnnouncedText, ControlAutomationPeer.CreatePeerForElement(region).GetName());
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
    public void Forms_page_shows_the_messages_once_sent_signs_up_when_valid_and_switches_to_Avalonia_s_look()
    {
        var (host, window) = Open();
        var page = Page(host, "Forms");
        List<string> Shown() => All<TextBlock>(page).Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
        TextBox Box(int i) => All<TextBox>(page).Where(b => b.TemplatedParent is null).ElementAt(i); // not the number box's own
        var errors = new[]
        {
            "Enter your name", "Enter your email", "You must be 18 or over", "At least 8 characters", "Type the password again", "Accept the terms to sign up",
        };

        // Nothing is touched yet: the descriptions show, no message.
        Assert.Contains("We'll send the receipt here", Shown());
        Assert.DoesNotContain(Shown(), errors.Contains);

        // A field's message shows once the focus leaves its editor: the number box's own text box, and a field whose
        // message comes from a rule across fields.
        void Leave(Control editor)
        {
            editor.Focus();
            Box(0).Focus();
            Dispatcher.UIThread.RunJobs();
        }
        var age = All<NumericUpDown>(page).Single();
        Leave(All<TextBox>(age).Single());
        Assert.Contains("You must be 18 or over", Shown());
        age.Value = null; // emptied: the age is missing, not the last number
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Enter your age", Shown());
        Type(window, Box(3), "x");
        Leave(Box(3));
        Assert.Contains("The passwords differ", Shown());
        Click(Labelled<Button>(page, "Start again"));
        Assert.DoesNotContain(Shown(), errors.Contains);
        Assert.DoesNotContain("The passwords differ", Shown());
        Assert.Equal(16m, age.Value);

        Click(Labelled<Button>(page, "Sign up"));
        Assert.Contains("Fix the fields marked first", Shown());
        Assert.Contains("To fix", Shown()); // the summary, once the form is sent
        foreach (var error in errors) Assert.Contains(error, Shown());
        Assert.Equal(Isotope.UI.Controls.Validation.ErrorStyling.ErrorBorderThickness, Box(0).BorderThickness);
        Save(window, "sample-forms.png");

        // Filled in: a password of 8 to 11 characters is only a warning, and the form goes.
        Type(window, Box(0), "Ada");
        Type(window, Box(1), "ada@example.com");
        All<NumericUpDown>(page).Single().Value = 30;
        Type(window, Box(2), "longer12");
        Type(window, Box(3), "longer12");
        Click(All<CheckBox>(page).Single(c => Equals(c.Content, "I accept the terms")));
        Assert.Contains("12 characters or more is safer", Shown());
        Click(Labelled<Button>(page, "Sign up"));
        Assert.Contains("Signed up as Ada", Shown());
        Assert.Contains("12 characters or more is safer", Shown());
        Assert.DoesNotContain("To fix", Shown()); // a warning isn't listed
        Type(window, Box(0), "!");
        Assert.Contains("Not sent yet", Shown()); // an edit after sending

        // Avalonia's look: a text box shows its error in its own theme; the check box keeps its message under the field.
        All<ToggleSwitch>(page).Single().IsChecked = true; // a headless click lands on the switch's drag handling
        Dispatcher.UIThread.RunJobs();
        Assert.True(Isotope.UI.Controls.Validation.ValidationDisplay.UseDataValidationErrors);
        Click(Labelled<Button>(page, "Start again"));
        Assert.DoesNotContain(Shown(), errors.Contains);
        Assert.DoesNotContain("To fix", Shown());
        Click(Labelled<Button>(page, "Sign up"));
        Assert.Equal(["Enter your name"], DataValidationErrors.GetErrors(Box(0))!.Select(e => e?.ToString()));
        Assert.NotEqual(Isotope.UI.Controls.Validation.ErrorStyling.ErrorBorderThickness, Box(0).BorderThickness);
        Assert.Equal(["You must be 18 or over"], DataValidationErrors.GetErrors(age)!.Select(e => e?.ToString()));
        // Shown once each: in the box's theme, not under the field as well (the summary lists them with a bullet).
        Assert.Single(Shown(), t => t == "Enter your name");
        Assert.Single(Shown(), t => t == "You must be 18 or over");
        var terms = All<CheckBox>(page).Single(c => Equals(c.Content, "I accept the terms"));
        Assert.Contains(All<TextBlock>((Control)terms.Parent!), t => t.IsEffectivelyVisible && t.Text == "Accept the terms to sign up");
        // A warning stays under its field, not in the box.
        Type(window, Box(2), "longer12");
        Assert.Empty(DataValidationErrors.GetErrors(Box(2)) ?? []);
        Assert.Contains(All<TextBlock>((Control)Box(2).Parent!), t => t.IsEffectivelyVisible && t.Text == "12 characters or more is safer");
        Save(window, "sample-forms-avalonia.png");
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
        static bool InScrollViewer(Control c, Control root)
        {
            for (var v = global::Avalonia.VisualTree.VisualExtensions.GetVisualParent(c); v is not null && !ReferenceEquals(v, root); v = global::Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
                if (v is ScrollViewer) return true;
            return false;
        }
        // Nothing hangs below the page's bottom edge (#238: the shell was 30 too tall, under the menu bar, so every
        // page's bottom was outside the window): no shown leaf control, unless it scrolls into view.
        static IEnumerable<string> Below(Control root) =>
            All<Control>(root)
                .Where(c => c.IsEffectivelyVisible && !InScrollViewer(c, root) && !global::Avalonia.VisualTree.VisualExtensions.GetVisualChildren(c).Any())
                .Select(c => (c, bottom: c.TranslatePoint(new Point(0, c.Bounds.Height), root)?.Y ?? 0))
                .Where(x => x.bottom > root.Bounds.Height + 0.5)
                .Select(x => $"{x.c.GetType().Name} ends at {x.bottom} of {root.Bounds.Height}");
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
        var window = TopLevel.GetTopLevel(list)!;
        Assert.Equal(window.Bounds.Height, list.TranslatePoint(new Point(0, list.Bounds.Height), window)!.Value.Y, 0.5); // the list ends at the window's bottom
        Assert.Empty(CutOff(list));
        foreach (var (name, _) in SampleApp.Pages)
        {
            var page = Page(host, name);
            Assert.Equal(SampleApp.WindowWidth - SampleApp.PaneWidth, page.Bounds.Width);
            Assert.True(!CutOff(page).Any(), $"{name}: {string.Join("; ", CutOff(page))}");
            Assert.True(!Below(page).Any(), $"{name}: {string.Join("; ", Below(page))}");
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

    // ── The pages of #238: one per area the alpha holds ──

    // Pumps the dispatcher until the condition holds (async work, transitions), for at most ten seconds. Each pump posts
    // an empty job and ticks the render timer: an animation (a page transition too) waits for its next frame on a
    // dispatcher timer, which RunJobs on an empty queue doesn't fire, and headless frames come only from the tick.
    private static void Until(Func<bool> condition, Func<string> what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("never: " + what());
            Dispatcher.UIThread.Post(() => { });
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    private static void Type(Window window, Control box, string text)
    {
        box.Focus();
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Flyouts_page_flyouts_menus_the_context_flyout_the_split_buttons_and_the_popup_work()
    {
        var (host, window) = Open();
        var page = Page(host, "Flyouts");
        string Last() => Texts(page).Single(t => t.StartsWith("Last: "));

        // A flyout of elements: its check box re-renders the button while the flyout stays open.
        var filter = Labelled<Button>(page, "Filter");
        var flyout = Assert.IsType<Flyout>(filter.Flyout);
        Click(filter);
        Assert.True(flyout.IsOpen);
        var unread = All<CheckBox>(Assert.IsAssignableFrom<Control>(flyout.Content)).Single();
        Click(unread);
        Assert.Equal("Filter: unread", filter.Content);
        Assert.True(flyout.IsOpen);
        flyout.Hide();

        var sort = Labelled<Button>(page, "Sort");
        Click(sort);
        Click(Assert.IsType<AvMenuItem>(Assert.IsType<MenuFlyout>(sort.Flyout).Items[1]));
        Assert.Equal("Last: Sorted by date", Last());

        // The right-click flyout's component keeps the name being typed, and Rename applies it.
        var file = All<Border>(page).Single(b => b.Child is TextBlock { Text: "notes.txt" });
        var rename = Assert.IsType<Flyout>(file.ContextFlyout);
        rename.ShowAt(file);
        Dispatcher.UIThread.RunJobs();
        var content = Assert.IsAssignableFrom<Control>(rename.Content);
        All<TextBox>(content).Single().Text = "todo.txt"; // as typing does
        Dispatcher.UIThread.RunJobs();
        Click(Labelled<Button>(content, "Rename"));
        Assert.Equal("Last: Renamed to todo.txt", Last());
        Assert.Contains("todo.txt", Texts(page));
        rename.Hide();

        var export = All<DropDownButton>(page).Single();
        Click(export);
        Click(Assert.IsType<AvMenuItem>(Assert.IsType<MenuFlyout>(export.Flyout).Items[0]));
        Assert.Equal("Last: Exported as PDF", Last());

        var send = All<SplitButton>(page).Single(b => Equals(b.Content, "Send"));
        Click(All<Button>(send).Single(b => b.Name == "PART_PrimaryButton"));
        Assert.Equal("Last: Sent", Last());
        var bold = All<ToggleSplitButton>(page).Single();
        Click(All<Button>(bold).Single(b => b.Name == "PART_PrimaryButton"));
        Assert.Equal(("Last: Bold on", true), (Last(), bold.IsChecked));

        // The popup: shown while the state says so.
        var popup = All<Popup>(page).Single();
        Assert.False(popup.IsOpen);
        Click(Labelled<Button>(page, "Save"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen);
        Save(window, "sample-flyouts.png");
    }

    [AvaloniaFact]
    public void Inputs_page_selection_password_suggestions_pickers_calendar_and_pips_are_controlled()
    {
        var (host, window) = Open();
        var page = Page(host, "Inputs");

        var text = All<TextBox>(page).Single(b => b.Text == "Hello, Isotope");
        Click(Labelled<Button>(page, "Select all"));
        Assert.Equal((0, 14), (text.SelectionStart, text.SelectionEnd));
        Assert.Contains("Selected 0–14: \"Hello, Isotope\"", Texts(page));
        Click(Labelled<Button>(page, "Select none"));
        Assert.Equal((0, 0), (text.SelectionStart, text.SelectionEnd));

        var password = All<TextBox>(page).Single(b => b.PlaceholderText == "Password");
        Assert.NotEqual(default, password.PasswordChar);
        Type(window, password, "secret");
        Assert.Contains("The password has 6 characters", Texts(page));

        var fruit = All<AutoCompleteBox>(page).Single();
        Type(window, All<TextBox>(fruit).Single(), "ap");
        Assert.Equal(["Apple", "Apricot"], fruit.ItemsSource!.Cast<string>());

        Assert.Contains("Date 2026-12-24, time 09:30", Texts(page));
        All<DatePicker>(page).Single().SelectedDate = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero);
        All<TimePicker>(page).Single().SelectedTime = new TimeSpan(18, 5, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Date 2027-01-02, time 18:05", Texts(page));

        All<CalendarDatePicker>(page).Single().SelectedDate = new DateTime(2027, 3, 1);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Arrival: 2027-03-01", Texts(page));
        var calendar = All<Calendar>(page).Single();
        Assert.Equal(CalendarSelectionMode.SingleRange, calendar.SelectionMode);
        calendar.SelectedDates.AddRange(new DateTime(2027, 3, 1), new DateTime(2027, 3, 3));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("3 days from 2027-03-01", Texts(page));

        All<PipsPager>(page).Single().SelectedPageIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Page 3 of 5", Texts(page));
        Save(window, "sample-inputs.png");
    }

    [AvaloniaFact]
    public void Panels_page_keypad_adds_to_the_chart_and_the_card_lays_out_relative_to_its_avatar()
    {
        var (host, window) = Open();
        var page = Page(host, "Panels");
        var canvas = All<Canvas>(page).Single();
        Assert.Equal(PanelsPage.Initial.Length, All<global::Avalonia.Controls.Shapes.Ellipse>(canvas).Count);

        foreach (var key in new[] { "4", "2" }) Click(Labelled<Button>(page, key));
        Assert.Contains("Typed: 42", Texts(page));
        Click(Labelled<Button>(page, "#"));
        Assert.Contains("Values: 20, 60, 40, 80, 42", Texts(page));
        Assert.Contains("Typed: nothing", Texts(page));
        Assert.Equal(5, All<global::Avalonia.Controls.Shapes.Ellipse>(canvas).Count);
        // A dot at (200, 100 - 42), centred: the canvas places it by its coordinates.
        var dot = All<global::Avalonia.Controls.Shapes.Ellipse>(canvas).Last();
        Assert.Equal((196.0, 54.0), (Canvas.GetLeft(dot), Canvas.GetTop(dot)));

        var panel = All<RelativePanel>(page).Single();
        var avatar = All<global::Avalonia.Controls.Shapes.Ellipse>(panel).Single();
        var name = All<TextBlock>(panel).Single(t => t.Text == "Ada");
        Assert.True(name.Bounds.Left >= avatar.Bounds.Right, $"{name.Bounds} beside {avatar.Bounds}");
        Click(Labelled<Button>(page, "Follow"));
        Assert.Contains("Following", Texts(page));
        Assert.Equal("Unfollow", All<Button>(panel).Single().Content);
        Save(window, "sample-panels.png");
    }

    [AvaloniaFact]
    public void Focus_page_moves_through_the_form_traps_the_focus_in_the_panel_and_scopes_F5()
    {
        var (host, window) = Open();
        var page = Page(host, "Focus");
        TextBox Box(string placeholder) => All<TextBox>(page).Single(b => b.PlaceholderText == placeholder);
        IInputElement? Focused() => window.FocusManager!.GetFocusedElement();

        Click(Labelled<Button>(page, "Focus the name"));
        Assert.Same(Box("Name"), Focused());
        window.KeyTextInput("Ada");
        Press(window, PhysicalKey.Enter);
        Assert.Same(Box("Email"), Focused());
        window.KeyTextInput("ada@example.com");
        Press(window, PhysicalKey.Enter); // the last field: submits
        Assert.Contains("Signed up Ada <ada@example.com>", Texts(page));

        Click(Labelled<Button>(page, "Delete…"));
        var cancel = Labelled<Button>(page, "Cancel");
        Assert.Same(cancel, Focused());
        var panel = cancel.GetVisualAncestorsOfType<Border>().First(b => b.Child is StackPanel);
        for (var i = 0; i < 4; i++)
        {
            Press(window, PhysicalKey.Tab);
            var at = Assert.IsAssignableFrom<Control>(Focused());
            Assert.Contains(panel, at.GetVisualAncestorsOfType<Border>());
        }
        Press(window, PhysicalKey.Escape);
        Assert.Contains("Answer: escaped", Texts(page));
        Assert.False(panel.IsVisible);
        Assert.Same(Labelled<Button>(page, "Delete…"), Focused()); // back where it came from

        Box("Search mail").Focus();
        Press(window, PhysicalKey.F5);
        Assert.Contains("Refreshed: mail", Texts(page));
        Box("Search events").Focus();
        Press(window, PhysicalKey.F5);
        Assert.Contains("Refreshed: calendar", Texts(page));
    }

    [AvaloniaFact]
    public void Pointer_page_cell_taps_the_composer_sends_on_Enter_and_the_card_pans()
    {
        var (host, window) = Open();
        var page = Page(host, "Pointer");
        var cell = All<Border>(page).Single(b => b.Child is TextBlock { Text: "cell" });
        Click(cell);
        Assert.Contains("Cell: Tapped", Texts(page));
        Click(cell, MouseButton.Right);
        Assert.Contains("Cell: Right-tapped", Texts(page));

        Type(window, All<TextBox>(page).Single(b => b.PlaceholderText == "Message, then Enter"), "hello");
        Press(window, PhysicalKey.Enter);
        Assert.Contains("Sent: hello", Texts(page));

        // The pan: the card follows the pointer, then stays where it was let go.
        var card = All<Border>(page).Single(b => b.Child is TextBlock { Text: "Drag me" });
        var at = card.TranslatePoint(new Point(10, 10), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Vector(40, 30), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Card at 40, 30", Texts(page));
        window.MouseUp(at + new Vector(40, 30), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Card at 40, 30", Texts(page));
        Assert.Equal(new Thickness(40, 30, 0, 0), card.Margin);
        Click(Labelled<Button>(page, "Put the card back"));
        Assert.Contains("Card at 0, 0", Texts(page));
        Save(window, "sample-pointer.png");
    }

    [AvaloniaFact]
    public void Animation_page_buttons_change_the_values_and_the_transitions_carry_them()
    {
        var (host, window) = Open();
        var page = Page(host, "Animation");
        var details = All<Border>(page).Single(b => b.Child is TextBlock t && t.Text!.StartsWith("Details"));
        Assert.Equal(0, details.Opacity);
        Assert.NotEmpty(details.Transitions!);
        Click(Labelled<Button>(page, "Show details"));
        Assert.Equal("Hide details", All<Button>(page).First().Content);
        Until(() => details.Opacity == 1, () => $"details at opacity {details.Opacity}");

        Click(Labelled<Button>(page, "+45°"));
        Click(Labelled<Button>(page, "+45°"));
        Assert.Contains("90°", Texts(page));
        Click(Labelled<Button>(page, "Grow"));
        Assert.Equal("Shrink", Labelled<Button>(page, "Shrink").Content);
        Save(window, "sample-animation.png");
    }

    [AvaloniaFact]
    public void Collections_page_carousel_and_grid_share_the_photo_and_a_refresh_reloads()
    {
        var (host, window) = Open();
        var page = Page(host, "Collections");
        var carousel = All<Carousel>(page).Single();
        var grid = All<ListBox>(page).Single();
        Assert.Contains("Photo 1 of 6: Harbour", Texts(page));

        Click(Labelled<Button>(page, "Next"));
        Assert.Equal((1, 1), (carousel.SelectedIndex, grid.SelectedIndex));
        Assert.Contains("Photo 2 of 6: Forest", Texts(page));

        Click(grid.ContainerFromIndex(4)!); // a tile turns the carousel to it
        Assert.Equal((4, 4), (carousel.SelectedIndex, grid.SelectedIndex));
        Assert.Contains("Photo 5 of 6: Sunset", Texts(page));
        Click(Labelled<Button>(page, "Previous"));
        Assert.Equal((3, 3), (carousel.SelectedIndex, grid.SelectedIndex));

        // A Ctrl+click on the selected tile clears the list box's selection (-1; set here directly, as whether a headless
        // Ctrl+click toggles it varied between runners): the page keeps its photo. The grid isn't given 3 again: a
        // controlled value equal to the last render's isn't re-applied.
        grid.SelectedIndex = -1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((3, -1), (carousel.SelectedIndex, grid.SelectedIndex));
        Assert.Contains("Photo 4 of 6: Glacier", Texts(page));

        All<RefreshContainer>(page).Single().RequestRefresh();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Reloaded 1 times", Texts(page));
        Save(window, "sample-collections.png");
    }

    [AvaloniaFact]
    public void Navigation_page_opens_messages_keeps_the_inbox_and_a_draft_stops_leaving()
    {
        var (host, window) = Open();
        var page = Page(host, "Navigation");
        // Shown texts only: the host keeps cached pages in the tree, hidden.
        List<string> Visible() => All<TextBlock>(page).Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
        bool Has(string text) => Visible().Contains(text);
        Button Back() => Labelled<Button>(page, "Back");
        Assert.False(Back().IsEnabled);

        Click(Labelled<Button>(page, "Message 2"));
        Until(() => Has("The text of message 2.") && !Has("Inbox"), () => string.Join(" | ", Visible()));
        Assert.True(Has("Depth 2: message 2"));
        Click(Back());
        Until(() => Has("Message 2 (read)") && !Has("The text of message 2."), () => string.Join(" | ", Texts(page))); // the inbox kept its state

        Click(Labelled<Button>(page, "New message"));
        Until(() => Has("New message") && !Has("Inbox"), () => string.Join(" | ", Visible()));
        var draft = All<TextBox>(page).Single(b => b.PlaceholderText == "Write something");
        Type(window, draft, "Hi");
        Click(Back());
        Assert.True(Has("Depth 2: compose"));
        Assert.True(Has("There's a draft: clear it to leave."));
        draft.Text = "";
        Dispatcher.UIThread.RunJobs();
        Click(Back());
        Until(() => Has("Depth 1: inbox") && Has("Inbox"), () => string.Join(" | ", Visible()));
    }

    [AvaloniaFact]
    public void Async_data_page_loads_switches_adds_fails_and_pages_the_long_list()
    {
        var latency = AsyncDataPage.Latency;
        AsyncDataPage.Latency = TimeSpan.FromMilliseconds(30);
        try
        {
            var (host, window) = Open(); // every page mounts now, this one with its fetches
            var page = Page(host, "Async data");
            bool Has(string text) => Texts(page).Contains(text);
            string All_() => string.Join(" | ", Texts(page));

            Until(() => Has("User 1: Ada"), All_);
            // (The loading state between is AsyncDataExampleTests' to check: here the click's own layout can outlast the
            // latency.)
            Click(Labelled<Button>(page, "Next user"));
            Until(() => Has("User 2: Grace"), All_);

            Until(() => Has("Water the plants"), All_);
            Click(Labelled<Button>(page, "Add a task"));
            Until(() => Has("Water the plants, Task 2"), All_); // the add invalidated the list, which was fetched again

            var fail = All<CheckBox>(page).Single();
            Click(fail);
            Assert.True(fail.IsChecked);
            Click(Labelled<Button>(page, "Add a task"));
            Until(() => Has("Couldn't add: the server is down"), All_);
            Until(() => fail.IsChecked == false, All_); // the failure used it up
            Assert.True(Has("Water the plants, Task 2"));
            Click(Labelled<Button>(page, "Add a task"));
            Until(() => Has("Water the plants, Task 2, Task 3"), All_); // the failed add took no number

            // Any request uses the failure up, and the box follows whichever did.
            Click(fail);
            Click(Labelled<Button>(page, "Next user"));
            Until(() => Has("Couldn't load the user: the server is down"), All_);
            Until(() => fail.IsChecked == false, All_);

            Until(() => Has("Commit 1") && Has($"A long list: {AsyncDataPage.PageSize} of {AsyncDataPage.CommitCount} fetched"), All_);
            var rows = All<ItemsControl>(page).Single(c => c is not ListBox && c.ItemCount > 0);
            Assert.Equal(AsyncDataPage.PageSize + 1, rows.ItemCount); // one more row while there are more pages
            Save(window, "sample-async-data.png");
        }
        finally
        {
            AsyncDataPage.Latency = latency;
        }
    }

    [AvaloniaFact]
    public void Async_data_page_shows_each_loading_state_and_counts_no_row_before_it_arrives()
    {
        // A server that never answers in the test's time: every hook stays loading (Dispose unmounts the app, which
        // cancels the fetches).
        var latency = AsyncDataPage.Latency;
        AsyncDataPage.Latency = TimeSpan.FromHours(1);
        try
        {
            var (host, _) = Open();
            var page = Page(host, "Async data");
            Assert.Contains("Loading the user…", Texts(page));
            Assert.Contains("Loading the list…", Texts(page));
            // The first page is being fetched: its rows are placeholders, and none counts as fetched.
            Assert.Contains($"A long list: 0 of {AsyncDataPage.CommitCount} fetched", Texts(page));
            Assert.Contains("Loading…", Texts(page));
        }
        finally
        {
            AsyncDataPage.Latency = latency;
        }
    }

    [AvaloniaFact]
    public void Windows_page_reads_the_window_and_opens_a_second_window_while_checked()
    {
        // The app's own host (IsotopeApp.Run's): the window hooks read the window it is in. The headless platform has no
        // screens, position or covering, so this reads the size and opens the second window; the rest is the developer's
        // check (README).
        var before = IsotopeApp.Windows;
        var host = new IsotopeHostControl(WindowsPage.Render);
        _hosts.Add(host);
        var window = new Window { Width = SampleApp.WindowWidth, Height = SampleApp.WindowHeight, Content = host };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        List<string> Shown() => Texts(host);
        Assert.Contains($"Size {SampleApp.WindowWidth:0} × {SampleApp.WindowHeight:0} (narrower than 900)", Shown());
        window.Width = 1000;
        Until(() => Shown().Contains($"Size 1000 × {SampleApp.WindowHeight:0} (900 or wider)"), () => string.Join(" | ", Shown()));

        var second = All<CheckBox>(host).Single(c => Equals(c.Content, "Open a second window"));
        Click(second);
        Assert.Contains("\"Second window\" is open", Shown());
        var opened = Assert.Single(IsotopeApp.Windows.Except(before));
        Assert.Equal("Second window", opened.Title);
        Click(second);
        Assert.Empty(IsotopeApp.Windows.Except(before)); // unmounting the component closed it
        Assert.DoesNotContain(Shown(), t => t.Contains("Second window"));

        // Closed by the user: the box follows, rather than the next render opening it again.
        Click(second);
        Assert.Single(IsotopeApp.Windows.Except(before)).Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(second.IsChecked);
        Assert.Empty(IsotopeApp.Windows.Except(before));
        window.Width = 900; // a render of the page, as a resize makes
        Until(() => Shown().Contains($"Size 900 × {SampleApp.WindowHeight:0} (900 or wider)"), () => string.Join(" | ", Shown()));
        Assert.Empty(IsotopeApp.Windows.Except(before));
    }

}
