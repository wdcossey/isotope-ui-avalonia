using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The examples of a subtree's theme variant (#199), for docs/guide/theme-tokens.md: each region is a snippet of the page
/// (DocSnippetTests checks they match) and RequestedThemeVariantTests runs it in a headless window.
/// </summary>
internal static class RequestedThemeVariantExamples
{
    #region theme-variant-sidebar
    public static Element Sidebar(RenderContext ctx)
    {
        var (dark, setDark) = ctx.UseState(true);
        return HStack(
            VStack(8,
                    TextBlock("Sidebar").Foreground(Theme.PrimaryText),
                    ToggleSwitch(dark, setDark))
                .Background(Theme.SolidBackground)
                // Dark whatever the app's theme; Default follows it again.
                .RequestedThemeVariant(dark ? ThemeVariant.Dark : ThemeVariant.Default),
            TextBlock("Content").Foreground(Theme.PrimaryText));
    }
    #endregion
}

/// <summary>
/// A subtree's theme variant (#199), headless: <c>.RequestedThemeVariant(...)</c> puts an element's control and its
/// subtree in a variant (their bound tokens and the Fluent theme's resources resolve for it), a later render switches it
/// or takes it off without mounting the controls again, and <see cref="ThemeVariant.Default"/> inherits again. Hosts set
/// the process-wide UI dispatcher, so these run alone.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class RequestedThemeVariantTests : IDisposable
{
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;
    private readonly List<Window> _windows = new();
    private readonly List<IsotopeHostControl> _hosts = new();

    public void Dispose()
    {
        foreach (var h in _hosts) h.Dispose();
        foreach (var w in _windows) w.Close();
        Pump();
        IsotopeApp.UIDispatcher = _previousDispatcher;
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    // WinUI's Fluent values of two tokens (ThemeTokenTests checks them): PrimaryText and SolidBackground.
    private static readonly Color LightText = Color.FromUInt32(0xE4000000);
    private static readonly Color DarkText = Color.FromUInt32(0xFFFFFFFF);
    private static readonly Color LightBackground = Color.FromUInt32(0xFFF3F3F3);
    private static readonly Color DarkBackground = Color.FromUInt32(0xFF202020);

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private (Window Window, IsotopeHostControl Host) Mount(Func<RenderContext, Element> render, ThemeVariant windowTheme)
    {
        var window = new Window { Width = 400, Height = 300, RequestedThemeVariant = windowTheme };
        _windows.Add(window);
        var host = new IsotopeHostControl(render);
        _hosts.Add(host);
        window.Content = host;
        window.Show();
        Pump();
        return (window, host);
    }

    private static List<T> All<T>(Control? root) where T : Control
    {
        var found = new List<T>();
        void Walk(Control? c)
        {
            if (c is T t) found.Add(t);
            switch (c)
            {
                case Panel p: foreach (var child in p.Children) Walk(child); break;
                case Decorator d: Walk(d.Child); break;
                case ContentControl { Content: Control content }: Walk(content); break;
            }
        }
        Walk(root);
        return found;
    }

    private static TextBlock Text(IsotopeHostControl host, string text) => All<TextBlock>(host.Child).Single(t => t.Text == text);

    [AvaloniaFact]
    public void A_token_inside_a_dark_subtree_resolves_dark_and_one_outside_keeps_the_windows_theme()
    {
        var (_, host) = Mount(_ => HStack(
            TextBlock("outside").Foreground(Theme.PrimaryText),
            VStack(
                    TextBlock("inside").Foreground(Theme.PrimaryText),
                    Button("button", () => { }))
                .Background(Theme.SolidBackground)
                .RequestedThemeVariant(ThemeVariant.Dark)), ThemeVariant.Light);

        var outside = Text(host, "outside");
        var inside = Text(host, "inside");
        var panel = All<StackPanel>(host.Child).Single(p => p.Children.Contains(inside));
        Assert.Equal(ThemeVariant.Light, outside.ActualThemeVariant);
        Assert.Equal(LightText, ColorOf(outside.Foreground));
        // The element's own control is in the variant, and its own token resolves for it, as a WinUI element's does.
        Assert.Equal(ThemeVariant.Dark, panel.ActualThemeVariant);
        Assert.Equal(DarkBackground, ColorOf(panel.Background));
        Assert.Equal(ThemeVariant.Dark, inside.ActualThemeVariant);
        Assert.Equal(DarkText, ColorOf(inside.Foreground));
        // A Fluent control inside takes the theme's dark resources.
        var button = All<Button>(host.Child).Single();
        Assert.Equal(ThemeVariant.Dark, button.ActualThemeVariant);
        Assert.True(button.TryFindResource("ButtonBackground", button.ActualThemeVariant, out var dark));
        Assert.True(button.TryFindResource("ButtonBackground", ThemeVariant.Light, out var light));
        Assert.NotEqual(light, dark);
    }

    [AvaloniaFact]
    public void Switching_the_variant_updates_the_subtree_on_the_same_controls_and_Default_inherits_again()
    {
        var (window, host) = Mount(RequestedThemeVariantExamples.Sidebar, ThemeVariant.Light);
        var sidebar = All<StackPanel>(host.Child).Single(p => p.Children.OfType<TextBlock>().Any(t => t.Text == "Sidebar"));
        var label = Text(host, "Sidebar");
        var content = Text(host, "Content");
        var toggle = All<ToggleSwitch>(host.Child).Single();
        Assert.Equal(DarkBackground, ColorOf(sidebar.Background));
        Assert.Equal(DarkText, ColorOf(label.Foreground));
        Assert.Equal(LightText, ColorOf(content.Foreground));

        // The sidebar's toggle: Default, so the sidebar follows the window again, on the same controls.
        toggle.IsChecked = false;
        Pump();
        Assert.Same(sidebar, All<StackPanel>(host.Child).Single(p => p.Children.Contains(label)));
        Assert.Same(label, Text(host, "Sidebar"));
        Assert.Same(toggle, All<ToggleSwitch>(host.Child).Single());
        Assert.Equal(ThemeVariant.Light, sidebar.ActualThemeVariant);
        Assert.Equal(LightBackground, ColorOf(sidebar.Background));
        Assert.Equal(LightText, ColorOf(label.Foreground));

        // Inherited: the window's switch reaches it.
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Assert.Equal(DarkText, ColorOf(label.Foreground));
        Assert.Equal(DarkText, ColorOf(content.Foreground));

        // Back to Dark in a light window: only the sidebar.
        window.RequestedThemeVariant = ThemeVariant.Light;
        toggle.IsChecked = true;
        Pump();
        Assert.Same(label, Text(host, "Sidebar"));
        Assert.Equal(DarkText, ColorOf(label.Foreground));
        Assert.Equal(LightText, ColorOf(content.Foreground));
    }

    [AvaloniaFact]
    public void Adding_or_removing_the_modifier_keeps_the_controls_and_their_state()
    {
        Action<ThemeVariant?>? setVariant = null;
        var (_, host) = Mount(ctx =>
        {
            var (variant, set) = ctx.UseState<ThemeVariant?>(null);
            setVariant = set;
            Element inner = Component(c =>
            {
                var (count, setCount) = c.UseState(0);
                return Button($"Clicked {count}", () => setCount(count + 1)).Foreground(Theme.PrimaryText);
            });
            var panel = VStack(TextBox("typed"), inner);
            return variant is null ? panel : panel.RequestedThemeVariant(variant);
        }, ThemeVariant.Light);
        var stack = All<StackPanel>(host.Child).Single();
        var box = All<TextBox>(host.Child).Single();
        var button = All<Button>(host.Child).Single();
        TestHost.Click(button);
        Pump();
        Assert.Equal("Clicked 1", button.Content);
        Assert.Equal(LightText, ColorOf(button.Foreground));

        setVariant!(ThemeVariant.Dark);
        Pump();
        Assert.Same(stack, All<StackPanel>(host.Child).Single());
        Assert.Same(box, All<TextBox>(host.Child).Single());
        Assert.Same(button, All<Button>(host.Child).Single());
        Assert.Equal("Clicked 1", button.Content);
        Assert.Equal(ThemeVariant.Dark, box.ActualThemeVariant);
        Assert.Equal(DarkText, ColorOf(button.Foreground));

        setVariant(null);
        Pump();
        Assert.Same(stack, All<StackPanel>(host.Child).Single());
        Assert.Same(button, All<Button>(host.Child).Single());
        Assert.Equal("Clicked 1", button.Content);
        Assert.False(stack.IsSet(ThemeVariantScope.RequestedThemeVariantProperty));
        Assert.Equal(ThemeVariant.Light, box.ActualThemeVariant);
        Assert.Equal(LightText, ColorOf(button.Foreground));
    }

    [AvaloniaFact]
    public void A_component_or_a_padded_panel_puts_its_whole_subtree_in_the_variant()
    {
        var (_, host) = Mount(_ => HStack(
            Component(_ => TextBlock("component").Foreground(Theme.PrimaryText)).RequestedThemeVariant(ThemeVariant.Dark),
            // A padded panel is mounted inside a border (#49), which takes the modifiers and so the variant.
            VStack(TextBlock("padded").Foreground(Theme.PrimaryText)).Padding(4).RequestedThemeVariant(ThemeVariant.Dark)),
            ThemeVariant.Light);
        Assert.Equal(DarkText, ColorOf(Text(host, "component").Foreground));
        Assert.Equal(DarkText, ColorOf(Text(host, "padded").Foreground));
    }

    [AvaloniaFact]
    public void The_innermost_variant_wins_and_a_light_one_inside_a_dark_window_is_light()
    {
        var (_, host) = Mount(_ => VStack(
                TextBlock("dark").Foreground(Theme.PrimaryText),
                VStack(TextBlock("light").Foreground(Theme.PrimaryText)).RequestedThemeVariant(ThemeVariant.Light))
            .RequestedThemeVariant(ThemeVariant.Dark), ThemeVariant.Dark);
        Assert.Equal(DarkText, ColorOf(Text(host, "dark").Foreground));
        Assert.Equal(LightText, ColorOf(Text(host, "light").Foreground));
    }

    [AvaloniaFact]
    public void The_theme_hooks_inside_a_variant_report_the_hosts_theme_as_upstreams_report_the_apps()
    {
        bool? seen = null;
        var (_, host) = Mount(_ => VStack(Component(ctx =>
        {
            seen = ctx.UseIsDarkTheme();
            return TextBlock("hook");
        })).RequestedThemeVariant(ThemeVariant.Dark), ThemeVariant.Light);
        Assert.False(seen);
        Assert.Equal(ThemeVariant.Dark, Text(host, "hook").ActualThemeVariant);
    }

    [AvaloniaFact]
    public void A_null_variant_takes_the_modifier_off_and_an_outer_modifier_gives_way_to_the_elements_own()
    {
        Assert.Null(TextBlock("a").RequestedThemeVariant(ThemeVariant.Dark).RequestedThemeVariant(null).Modifiers!.RequestedThemeVariant);
        var outer = new ElementModifiers { RequestedThemeVariant = ThemeVariant.Dark };
        var inner = new ElementModifiers { RequestedThemeVariant = ThemeVariant.Light };
        Assert.Equal(ThemeVariant.Light, outer.Merge(inner).RequestedThemeVariant);
        Assert.Equal(ThemeVariant.Dark, outer.Merge(new ElementModifiers()).RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void A_context_menu_and_an_element_tooltip_opened_inside_take_the_variant()
    {
        // Their popups' content inherits through the control that opens them (headless, in the window's overlay layer).
        var (_, host) = Mount(_ => VStack(
                Button("b", () => { })
                    .ContextFlyout(MenuItems(MenuItem("Copy")))
                    .WithToolTip(TextBlock("tip").Foreground(Theme.PrimaryText)))
            .RequestedThemeVariant(ThemeVariant.Dark), ThemeVariant.Light);
        var button = All<Button>(host.Child).Single();
        var flyout = Assert.IsType<MenuFlyout>(button.ContextFlyout);
        flyout.ShowAt(button);
        var tip = Assert.IsType<TextBlock>(ToolTip.GetTip(button));
        ToolTip.SetIsOpen(button, true);
        Pump();
        var item = flyout.Items.OfType<MenuItem>().Single();
        Assert.NotNull(TopLevel.GetTopLevel(item));
        Assert.Equal(ThemeVariant.Dark, item.ActualThemeVariant);
        Assert.NotNull(TopLevel.GetTopLevel(tip));
        Assert.Equal(ThemeVariant.Dark, tip.ActualThemeVariant);
        Assert.Equal(DarkText, ColorOf(tip.Foreground));
        flyout.Hide();
        ToolTip.SetIsOpen(button, false);
        Pump();
    }
}
