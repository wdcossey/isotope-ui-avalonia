using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Theme tokens (#41), headless: upstream's Theme tokens resolve per theme (light, dark, high contrast, the Fluent
/// theme's accent, an app's override), bound tokens follow a theme switch without a re-render, and a component that
/// resolves a token in its render re-renders on a switch. Hosts set the process-wide UI dispatcher, so these run alone.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class ThemeTokenTests : IDisposable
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

    private sealed class Mounted
    {
        public required Window Window;
        public required IsotopeHostControl Host;
        public int Renders;

        public List<T> All<T>() where T : Control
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
            Walk(Host.Child);
            return found;
        }

        public T First<T>() where T : Control => All<T>()[0];
    }

    private Mounted Mount(Func<RenderContext, Element> render, ThemeVariant? theme = null, Action<IsotopeHostControl>? setUp = null)
    {
        var window = new Window { Width = 400, Height = 300 };
        _windows.Add(window);
        if (theme is not null) window.RequestedThemeVariant = theme;
        Mounted? m = null;
        var host = new IsotopeHostControl(ctx =>
        {
            m!.Renders++;
            return render(ctx);
        });
        _hosts.Add(host);
        setUp?.Invoke(host);
        m = new Mounted { Window = window, Host = host };
        window.Content = host;
        window.Show();
        Pump();
        return m;
    }

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static double OpacityOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Opacity;

    private static Color Hex(uint argb) => Color.FromUInt32(argb);

    // The colour a resource of the Fluent theme has for a variant.
    private static Color FluentColor(Window window, string key, ThemeVariant variant)
    {
        Assert.True(window.TryFindResource(key, variant, out var value), key + " is a Fluent theme resource");
        return Assert.IsType<Color>(value);
    }

    // ── Token values per theme ──

    [AvaloniaTheory]
    [InlineData("Light", 0xE4000000u, 0x9E000000u, 0xFFF3F3F3u)]
    [InlineData("Dark", 0xFFFFFFFFu, 0xC5FFFFFFu, 0xFF202020u)]
    public void Tokens_take_WinUIs_Fluent_values_for_the_controls_theme(string theme, uint primary, uint secondary, uint background)
    {
        var variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var m = Mount(_ => VStack(
            TextBlock("a").Foreground(Theme.PrimaryText),
            TextBlock("b").Foreground(Theme.SecondaryText)).Background(Theme.SolidBackground), variant);
        var texts = m.All<TextBlock>();
        Assert.Equal(Hex(primary), ColorOf(texts[0].Foreground));
        Assert.Equal(Hex(secondary), ColorOf(texts[1].Foreground));
        Assert.Equal(Hex(background), ColorOf(m.First<StackPanel>().Background));
    }

    [AvaloniaFact]
    public void Accent_tokens_take_the_Fluent_themes_accent_shades()
    {
        var light = Mount(_ => TextBlock("a").Background(Theme.Accent).Foreground(Theme.AccentText), ThemeVariant.Light);
        var dark = Mount(_ => TextBlock("a").Background(Theme.AccentSecondary).Foreground(Theme.AccentText), ThemeVariant.Dark);
        var l = light.First<TextBlock>();
        var d = dark.First<TextBlock>();
        Assert.Equal(FluentColor(light.Window, "SystemAccentColorDark1", ThemeVariant.Light), ColorOf(l.Background));
        Assert.Equal(FluentColor(light.Window, "SystemAccentColorDark2", ThemeVariant.Light), ColorOf(l.Foreground));
        // AccentSecondary: the default accent fill at 90 %.
        Assert.Equal(FluentColor(dark.Window, "SystemAccentColorLight2", ThemeVariant.Dark), ColorOf(d.Background));
        Assert.Equal(0.9, OpacityOf(d.Background), 3);
        Assert.Equal(FluentColor(dark.Window, "SystemAccentColorLight3", ThemeVariant.Dark), ColorOf(d.Foreground));
    }

    [AvaloniaFact]
    public void Every_Theme_token_has_a_value_in_both_themes()
    {
        var tokens = typeof(Theme).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(ThemeRef))
            .Select(p => (ThemeRef)p.GetValue(null)!)
            .ToList();
        Assert.Equal(36, tokens.Count);
        foreach (var token in tokens)
        {
            Assert.NotNull(ThemeTokens.Resolve(null, token.ResourceKey, ThemeVariant.Light, highContrast: false));
            Assert.NotNull(ThemeTokens.Resolve(null, token.ResourceKey, ThemeVariant.Dark, highContrast: false));
        }
        Assert.Null(ThemeTokens.Resolve(null, "NoSuchKeyBrush", ThemeVariant.Light, highContrast: false));
    }

    [AvaloniaFact]
    public void Without_theme_resources_an_accent_token_derives_from_the_accent_colour()
    {
        // No resource host: the default accent, and a darker shade of it for the light theme's accent fill.
        var accent = ColorOf(ThemeTokens.Resolve(null, "SystemAccentColor", ThemeVariant.Light, highContrast: false));
        // The same hue (within the rounding of 8-bit channels), darker for light and lighter for dark.
        Assert.InRange(ColorOf(ThemeTokens.Resolve(null, "AccentFillColorDefaultBrush", ThemeVariant.Light, false)).ToHsl().H - accent.ToHsl().H, -2, 2);
        Assert.True(ColorOf(ThemeTokens.Resolve(null, "AccentFillColorDefaultBrush", ThemeVariant.Light, false)).ToHsl().L < accent.ToHsl().L);
        Assert.True(ColorOf(ThemeTokens.Resolve(null, "AccentFillColorDefaultBrush", ThemeVariant.Dark, false)).ToHsl().L > accent.ToHsl().L);
    }

    [AvaloniaFact]
    public void An_apps_resource_overrides_a_token_and_its_removal_restores_it()
    {
        var m = Mount(_ => TextBlock("a").Foreground(Theme.SecondaryText), ThemeVariant.Light);
        var text = m.First<TextBlock>();
        Assert.Equal(Hex(0x9E000000), ColorOf(text.Foreground));

        m.Window.Resources["TextFillColorSecondaryBrush"] = Brushes.Red;
        Pump();
        Assert.Equal(Colors.Red, ColorOf(text.Foreground));

        m.Window.Resources.Remove("TextFillColorSecondaryBrush");
        Pump();
        Assert.Equal(Hex(0x9E000000), ColorOf(text.Foreground));
        Assert.Equal(1, m.Renders);
    }

    private sealed class FakeColorValues : IColorValuesSource
    {
        public PlatformColorValues Values = new() { ThemeVariant = PlatformThemeVariant.Light };
        public int Handlers;
        private EventHandler<PlatformColorValues>? _changed;

        public PlatformColorValues GetColorValues() => Values;

        public event EventHandler<PlatformColorValues>? ColorValuesChanged
        {
            add { _changed += value; Handlers++; }
            remove { _changed -= value; Handlers--; }
        }

        public void Set(ColorContrastPreference contrast) => Set(Values with { ContrastPreference = contrast });

        public void Set(PlatformColorValues values)
        {
            Values = values;
            _changed?.Invoke(this, Values);
        }

        /// <summary>Raises the event with values other than the current ones (an event a posted call outlived).</summary>
        public void Raise(PlatformColorValues values) => _changed?.Invoke(this, values);
    }

    [AvaloniaFact]
    public void A_contrast_switch_renders_a_memoized_component_that_resolves_a_token_in_its_render_again()
    {
        // #125 (upstream's #1755): only the contrast changes, not the theme variant, so neither the theme hook nor a
        // re-render notices; the host renders its whole tree once, past memoized components.
        var fake = new FakeColorValues();
        var memoRenders = 0;
        var m = Mount(_ => VStack(Memo(ctx =>
        {
            memoRenders++;
            var dark = ctx.UseIsDarkTheme();
            return TextBlock("a").Background(ThemeRef.Resolve(Theme.Accent.ResourceKey, dark));
        }, 1)), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        var text = m.First<TextBlock>();
        var normal = ColorOf(text.Background);
        var (roots, memos) = (m.Renders, memoRenders);

        fake.Set(ColorContrastPreference.High);
        Pump();
        Assert.Same(text, m.First<TextBlock>());
        Assert.Equal((roots + 1, memos + 1), (m.Renders, memoRenders));
        Assert.NotEqual(normal, ColorOf(text.Background));
        Assert.Equal(ColorOf(ThemeTokens.Resolve(null, Theme.Accent.ResourceKey, ThemeVariant.Light, true)), ColorOf(text.Background));

        fake.Set(ColorContrastPreference.NoPreference);
        Pump();
        Assert.Equal(normal, ColorOf(text.Background));
    }

    private static Func<RenderContext, Element> ResolvingMemo(Action? rendered = null) => _ => VStack(Memo(ctx =>
    {
        rendered?.Invoke();
        var dark = ctx.UseIsDarkTheme();
        return TextBlock("a").Background(ThemeRef.Resolve(Theme.Accent.ResourceKey, dark));
    }, 1));

    private static Color HighContrastAccent => ColorOf(ThemeTokens.Resolve(null, Theme.Accent.ResourceKey, ThemeVariant.Light, true));

    [AvaloniaFact]
    public void A_contrast_switch_while_the_host_is_out_of_the_tree_is_caught_when_it_comes_back()
    {
        var fake = new FakeColorValues();
        var m = Mount(ResolvingMemo(), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        var text = m.First<TextBlock>();
        m.Window.Content = null;
        Pump();
        fake.Set(ColorContrastPreference.High); // nothing is watching
        m.Window.Content = m.Host;
        Pump();
        Assert.Same(text, m.First<TextBlock>());
        Assert.Equal(HighContrastAccent, ColorOf(text.Background));
    }

    [AvaloniaFact]
    public void A_contrast_switch_before_a_host_that_rendered_is_first_shown_is_caught_when_it_is()
    {
        var fake = new FakeColorValues();
        var window = new Window { Width = 400, Height = 300, RequestedThemeVariant = ThemeVariant.Light };
        _windows.Add(window);
        var host = new IsotopeHostControl(ResolvingMemo()) { ColorValuesOverride = fake };
        _hosts.Add(host);
        Pump(); // renders while out of any tree
        fake.Set(ColorContrastPreference.High); // nothing is watching
        window.Content = host;
        window.Show();
        Pump();
        var text = host.GetVisualDescendants().OfType<TextBlock>().Single();
        Assert.Equal(HighContrastAccent, ColorOf(text.Background));
    }

    [AvaloniaFact]
    public void The_host_compares_the_contrast_now_not_the_values_an_event_carried()
    {
        // A call posted from another thread can outlive its event's values: the host reads the values when it runs.
        var fake = new FakeColorValues();
        var m = Mount(ResolvingMemo(), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        var text = m.First<TextBlock>();
        var stale = fake.Values;
        fake.Values = fake.Values with { ContrastPreference = ColorContrastPreference.High };
        fake.Raise(stale);
        Pump();
        Assert.Equal(HighContrastAccent, ColorOf(text.Background));
    }

    [AvaloniaFact]
    public void An_accent_change_renders_a_memoized_component_that_resolves_a_token_in_its_render_again()
    {
        // As a contrast switch (#125, the developer's answer of 2026-11-29): an accent colour resolved in a render
        // follows only a render, and the theme variant doesn't change, so the host renders its whole tree once.
        // Only the renders are checked: with a test's colour values the accent still comes from the Fluent theme's
        // resources, which headless tests can't change, so the colour taking the new accent is a checklist line.
        var fake = new FakeColorValues();
        var memoRenders = 0;
        var m = Mount(ResolvingMemo(() => memoRenders++), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        var (roots, memos) = (m.Renders, memoRenders);

        fake.Set(fake.Values with { AccentColor1 = Colors.Orange });
        Pump();
        Assert.Equal((roots + 1, memos + 1), (m.Renders, memoRenders));

        // The other two accent colours (which default to the first) count as well, and the same values again render nothing.
        fake.Set(fake.Values with { AccentColor2 = Colors.Purple });
        Pump();
        fake.Set(fake.Values with { AccentColor3 = Colors.Teal });
        Pump();
        fake.Set(fake.Values);
        Pump();
        Assert.Equal((roots + 3, memos + 3), (m.Renders, memoRenders));
    }

    [AvaloniaFact]
    public void An_accent_change_while_the_host_is_out_of_the_tree_is_caught_when_it_comes_back()
    {
        var fake = new FakeColorValues();
        var memoRenders = 0;
        var m = Mount(ResolvingMemo(() => memoRenders++), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        m.Window.Content = null;
        Pump();
        var memos = memoRenders;
        fake.Set(fake.Values with { AccentColor1 = Colors.Orange }); // nothing is watching
        m.Window.Content = m.Host;
        Pump();
        Assert.Equal(memos + 1, memoRenders);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_change_while_out_of_the_tree_is_caught_after_an_ordinary_pass_ran_in_between(bool accent)
    {
        // An ordinary pass (here a state change while the host is out of the tree) skips the memoized component, so it
        // mustn't count as rendering under the new values: back in the tree, the host still renders the whole tree once.
        var fake = new FakeColorValues();
        var memoRenders = 0;
        Action? bump = null;
        var m = Mount(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = () => setN(n + 1);
            return VStack(TextBlock($"{n}"), Memo(c =>
            {
                memoRenders++;
                var dark = c.UseIsDarkTheme();
                return TextBlock("a").Background(ThemeRef.Resolve(Theme.Accent.ResourceKey, dark));
            }, 1));
        }, ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        m.Window.Content = null;
        Pump();
        if (accent) fake.Set(fake.Values with { AccentColor1 = Colors.Orange });
        else fake.Set(ColorContrastPreference.High); // nothing is watching
        var (roots, memos) = (m.Renders, memoRenders);
        bump!();
        Pump();
        Assert.Equal((roots + 1, memos), (m.Renders, memoRenders)); // the ordinary pass, past the memoized component
        m.Window.Content = m.Host;
        Pump();
        Assert.Equal(memos + 1, memoRenders);
    }

    [AvaloniaFact]
    public void A_change_of_the_platforms_variant_alone_renders_nothing()
    {
        // UseIsDarkTheme re-renders what reads it, and the bound tokens follow on their own.
        var fake = new FakeColorValues();
        var m = Mount(_ => VStack(Memo(_ => TextBlock("a"), 1)), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        var renders = m.Renders;
        fake.Set(fake.Values with { ThemeVariant = PlatformThemeVariant.Dark });
        Pump();
        Assert.Equal(renders, m.Renders);
    }

    [AvaloniaFact]
    public void The_host_watches_its_colour_values_only_while_it_is_in_a_visual_tree()
    {
        var fake = new FakeColorValues();
        var m = Mount(_ => TextBlock("a"), ThemeVariant.Light, h => h.ColorValuesOverride = fake);
        var watching = fake.Handlers;
        Assert.True(watching >= 1);
        m.Window.Content = null;
        Pump();
        Assert.Equal(watching - 1, fake.Handlers);
        m.Window.Content = m.Host;
        Pump();
        Assert.Equal(watching, fake.Handlers);
        m.Host.Dispose();
        Assert.Equal(watching - 1, fake.Handlers);
    }

    [AvaloniaFact]
    public void High_contrast_gives_the_high_contrast_colours_and_follows_the_preference()
    {
        var fake = new FakeColorValues();
        fake.Set(ColorContrastPreference.High);
        var m = Mount(_ => VStack(TextBlock("a").Foreground(Theme.SecondaryText)).Background(Theme.CardBackground),
            ThemeVariant.Dark, h => h.ColorValuesOverride = fake);
        var text = m.First<TextBlock>();
        var panel = m.First<StackPanel>();
        // High Contrast Black: white text on black.
        Assert.Equal(Colors.White, ColorOf(text.Foreground));
        Assert.Equal(Colors.Black, ColorOf(panel.Background));
        Assert.Equal(3, fake.Handlers); // the two controls' bindings, and the host's own watch of the contrast (#125)

        var renders = m.Renders;
        fake.Set(ColorContrastPreference.NoPreference);
        // The bound tokens follow at once, on their own; the host's render (#125) comes after.
        Assert.Equal(renders, m.Renders);
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(text.Foreground));
        Assert.Equal(Hex(0x0DFFFFFF), ColorOf(panel.Background));
        Pump();
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(text.Foreground));
        Assert.Equal(Hex(0x0DFFFFFF), ColorOf(panel.Background));

        m.Window.RequestedThemeVariant = ThemeVariant.Light;
        fake.Set(ColorContrastPreference.High);
        Pump();
        // High Contrast White: black text on white.
        Assert.Equal(Colors.Black, ColorOf(text.Foreground));
        Assert.Equal(Colors.White, ColorOf(panel.Background));
        // The bound tokens followed on their own; the host also rendered once per contrast switch (#125), for tokens a
        // render reads (ThemeRef.Resolve). Before #125, 1.
        Assert.Equal(3, m.Renders);

        // Out of the window, the controls stop watching the platform.
        m.Window.Content = null;
        Pump();
        Assert.Equal(0, fake.Handlers);
    }

    // ── A theme switch ──

    [AvaloniaFact]
    public void A_theme_switch_updates_bound_tokens_without_a_rerender()
    {
        var m = Mount(ThemeTokenExamples.Card, ThemeVariant.Light);
        var border = m.First<Border>();
        var texts = m.All<TextBlock>();
        Assert.Equal(Hex(0xB3FFFFFF), ColorOf(border.Background));
        Assert.Equal(Hex(0x0F000000), ColorOf(border.BorderBrush));
        Assert.Equal(new Thickness(1), border.BorderThickness);
        Assert.Equal(Hex(0xE4000000), ColorOf(texts[0].Foreground));

        m.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Assert.Equal(Hex(0x0DFFFFFF), ColorOf(border.Background));
        Assert.Equal(Hex(0x19000000), ColorOf(border.BorderBrush));
        Assert.Equal(Hex(0xFFFFFFFF), ColorOf(texts[0].Foreground));
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(texts[1].Foreground));
        Assert.Equal(1, m.Renders);

        // A re-render that changes the count keeps the bindings (and the same controls).
        TestHost.Click(m.First<Button>());
        Pump();
        Assert.Equal(2, m.Renders);
        Assert.Same(border, m.First<Border>());
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(m.All<TextBlock>()[1].Foreground));
    }

    [AvaloniaFact]
    public void A_theme_switch_rerenders_a_component_that_resolves_a_token_in_its_render()
    {
        var m = Mount(ThemeTokenExamples.Swatch, ThemeVariant.Light);
        var light = m.First<TextBlock>();
        Assert.Equal("Accent on light", light.Text);
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorDark1", ThemeVariant.Light), ColorOf(light.Background));

        m.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        var dark = m.First<TextBlock>();
        Assert.Equal(2, m.Renders);
        Assert.Equal("Accent on dark", dark.Text);
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorLight2", ThemeVariant.Dark), ColorOf(dark.Background));
    }

    // ── Resolve in a render ──

    [AvaloniaFact]
    public void Resolve_reads_the_apps_resources_per_theme_and_sees_a_resource_added_later()
    {
        Assert.Equal(Hex(0xE4000000), ColorOf(ThemeRef.Resolve(Theme.PrimaryText.ResourceKey, isDark: false)));
        Assert.Equal(Hex(0xFFFFFFFF), ColorOf(ThemeRef.Resolve(Theme.PrimaryText.ResourceKey, isDark: true)));
        Assert.Null(ThemeRef.Resolve("IsotopeTestNoSuchBrush", isDark: false));

        var app = Application.Current!;
        try
        {
            // A key the table lacks, added to the app's resources after a miss; and a token the app overrides after
            // it was resolved (and cached).
            app.Resources["IsotopeTestNoSuchBrush"] = Brushes.Green;
            app.Resources["TextFillColorPrimaryBrush"] = Brushes.Blue;
            Assert.Equal(Colors.Green, ColorOf(ThemeRef.Resolve("IsotopeTestNoSuchBrush", isDark: false)));
            Assert.Equal(Colors.Blue, ColorOf(ThemeRef.Resolve(Theme.PrimaryText.ResourceKey, isDark: false)));
        }
        finally
        {
            app.Resources.Remove("IsotopeTestNoSuchBrush");
            app.Resources.Remove("TextFillColorPrimaryBrush");
        }
        Assert.Equal(Hex(0xE4000000), ColorOf(ThemeRef.Resolve(Theme.PrimaryText.ResourceKey, isDark: false)));
    }

    [AvaloniaFact]
    public void NotifyResourcesChanged_rerenders_every_live_host()
    {
        var a = Mount(_ => TextBlock("a"));
        var b = Mount(_ => TextBlock("b"));
        Theme.NotifyResourcesChanged();
        Pump();
        Assert.Equal(2, a.Renders);
        Assert.Equal(2, b.Renders);

        // A disposed host is no longer notified.
        a.Host.Dispose();
        Theme.NotifyResourcesChanged();
        Pump();
        Assert.Equal(2, a.Renders);
        Assert.Equal(3, b.Renders);
    }

    [AvaloniaFact]
    public void ThemeResource_reads_the_Fluent_themes_corner_radii_and_brushes_with_the_tokens_behind_them()
    {
        var app = Application.Current!;
        Assert.True(app.TryGetResource("ControlCornerRadius", app.ActualThemeVariant, out var control));
        Assert.Equal(Assert.IsType<CornerRadius>(control), ThemeResource.CornerRadius("ControlCornerRadius"));
        Assert.True(app.TryGetResource("OverlayCornerRadius", app.ActualThemeVariant, out var overlay));
        Assert.Equal(Assert.IsType<CornerRadius>(overlay), ThemeResource.CornerRadius("OverlayCornerRadius"));
        Assert.Throws<KeyNotFoundException>(() => ThemeResource.CornerRadius("IsotopeTestNoSuchRadius"));

        // A key the Fluent theme lacks: Isotope's token, for the app's theme.
        var expected = ThemeTokens.IsDark(app.ActualThemeVariant) ? 0xFF6CCB5Fu : 0xFF0F7B0Fu;
        Assert.Equal(Hex(expected), ColorOf(ThemeResource.Brush("SystemFillColorSuccessBrush")));
        Assert.Throws<KeyNotFoundException>(() => ThemeResource.Brush("IsotopeTestNoSuchBrush"));
        Assert.Equal(7.5, ThemeResource.Get("IsotopeTestNoSuchDouble", 7.5));
    }

    [AvaloniaFact]
    public void NotifyResourcesChanged_resolves_again_a_token_a_memoized_component_reads()
    {
        var m = Mount(_ => VStack(Memo(_ =>
            TextBlock("memo").Background(ThemeRef.Resolve("IsotopeTestBrandBrush", isDark: false)), 1)));
        Assert.Null(m.First<TextBlock>().Background);

        var app = Application.Current!;
        try
        {
            app.Resources["IsotopeTestBrandBrush"] = Brushes.Orange;
            Theme.NotifyResourcesChanged();
            Pump();
            Assert.Equal(Colors.Orange, ColorOf(m.First<TextBlock>().Background));
        }
        finally
        {
            app.Resources.Remove("IsotopeTestBrandBrush");
        }
    }

    [AvaloniaFact]
    public void NotifyResourcesChanged_builds_again_the_cells_of_UseMemoCells_and_its_variants()
    {
        // #233: a resource-refresh pass counts as a change of the cell-memo hooks' dependencies, so a token a cell's
        // builder resolves is resolved again, as it is in a memoized component.
        string[] items = ["a", "b"];
        var builds = 0;
        Element Cell(string item)
        {
            builds++;
            return TextBlock(item).WithKey(item).Background(ThemeRef.Resolve("IsotopeTestBrandBrush", isDark: false));
        }
        var m = Mount(ctx => VStack(
            VStack(ctx.UseMemoCells(items, (x, _) => Cell(x))),
            VStack(ctx.UseMemoCellsByKey(items, x => x, (x, _) => Cell(x))),
            VStack(ctx.UseMemoCellsByIndex(items, [], (x, _) => Cell(x)))));
        Assert.Equal(6, builds);
        Assert.All(m.All<TextBlock>(), t => Assert.Null(t.Background));

        var app = Application.Current!;
        try
        {
            app.Resources["IsotopeTestBrandBrush"] = Brushes.Orange;
            Theme.NotifyResourcesChanged();
            Pump();
            Assert.Equal(12, builds);
            Assert.All(m.All<TextBlock>(), t => Assert.Equal(Colors.Orange, ColorOf(t.Background)));
        }
        finally
        {
            app.Resources.Remove("IsotopeTestBrandBrush");
        }
    }

    [AvaloniaFact]
    public void NotifyResourcesChanged_resolves_bound_tokens_again_with_no_event_from_the_platform()
    {
        var fake = new FakeColorValues();
        var m = Mount(_ => VStack(Memo(_ => TextBlock("a").Foreground(Theme.SecondaryText), 1)), ThemeVariant.Dark,
            h => h.ColorValuesOverride = fake);
        var text = m.First<TextBlock>();
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(text.Foreground));

        // The preference changes with no event: only the refresh sees it.
        fake.Values = fake.Values with { ContrastPreference = ColorContrastPreference.High };
        Pump();
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(text.Foreground));
        Theme.NotifyResourcesChanged();
        Pump();
        Assert.Same(text, m.First<TextBlock>());
        Assert.Equal(Colors.White, ColorOf(text.Foreground));

        // Back to no preference, in light (the theme switch raises its own event).
        fake.Values = fake.Values with { ContrastPreference = ColorContrastPreference.NoPreference };
        m.Window.RequestedThemeVariant = ThemeVariant.Light;
        Pump();
        Assert.Equal(Hex(0x9E000000), ColorOf(text.Foreground));
    }

    [AvaloniaFact]
    public void WithBorder_on_a_wrapped_border_element_gives_the_border_its_width()
    {
        var wrapped = Flyout(Border(TextBlock("in")).Margin(2), TextBlock("more"))
            .WithBorder(Theme.CardStroke, thickness: 3);
        var m = Mount(_ => wrapped, ThemeVariant.Light);
        var border = m.First<Border>();
        Assert.Equal(new Thickness(3), border.BorderThickness);
        Assert.Equal(Hex(0x0F000000), ColorOf(border.BorderBrush));
    }

    [AvaloniaFact]
    public void A_border_s_own_brushes_win_over_token_modifiers_which_show_when_the_brushes_go()
    {
        // #296/#306: a literal modifier outranks the border's own brush, but a token modifier is a style, under every
        // local value, so the border's own brushes still win over it.
        Action<bool>? setOwn = null;
        var m = Mount(ctx =>
        {
            var (own, set) = ctx.UseState(true);
            setOwn = set;
            var border = own ? Border(TextBlock("a")) with { Background = Brushes.Red, BorderBrush = Brushes.Green } : Border(TextBlock("a"));
            return border.Background(Theme.CardBackground).WithBorder(Theme.CardStroke, thickness: 1);
        }, ThemeVariant.Light);
        var b = m.First<Border>();
        Assert.Equal((Colors.Red, Colors.Green), (ColorOf(b.Background), ColorOf(b.BorderBrush)));

        setOwn!(false);
        Pump();
        Assert.Same(b, m.First<Border>());
        Assert.Equal((Hex(0xB3FFFFFF), Hex(0x0F000000)), (ColorOf(b.Background), ColorOf(b.BorderBrush)));
    }

    [AvaloniaFact]
    public void WithBorder_s_thickness_wins_over_a_border_s_own_and_a_later_thickness_modifier_replaces_it()
    {
        // #302: WithBorder's width is the BorderThickness modifier, so it wins over the member (#306) and a later modifier
        // replaces it.
        var m = Mount(_ => VStack(
            (Border(TextBlock("own")) with { BorderThickness = 5 }).WithBorder(Theme.CardStroke, thickness: 2),
            Border(TextBlock("later")).WithBorder(Theme.CardStroke, thickness: 2).BorderThickness(7)), ThemeVariant.Light);
        var borders = m.Host.GetVisualDescendants().OfType<Border>().Where(b => b.Child is TextBlock).ToList();
        Assert.Equal(new Thickness(2), borders[0].BorderThickness);
        Assert.Equal(new Thickness(7), borders[1].BorderThickness);
        Assert.Equal(Hex(0x0F000000), ColorOf(borders[0].BorderBrush));
    }

    [AvaloniaFact]
    public void A_memo_skips_an_ordinary_root_pass_but_not_a_resource_refresh()
    {
        int memoRenders = 0;
        Element Tree(RenderContext ctx)
        {
            var (n, setN) = ctx.UseState(0);
            return VStack(
                Button($"root {n}", () => setN(n + 1)),
                Memo(_ => { memoRenders++; return TextBlock("memo"); }, 1));
        }
        var m = Mount(Tree);
        Assert.Equal(1, memoRenders);

        TestHost.Click(m.First<Button>());
        Pump();
        Assert.Equal(2, m.Renders);
        Assert.Equal(1, memoRenders);

        Theme.NotifyResourcesChanged();
        Pump();
        Assert.Equal(3, m.Renders);
        Assert.Equal(2, memoRenders);

        TestHost.Click(m.First<Button>());
        Pump();
        Assert.Equal(2, memoRenders);
    }

    [AvaloniaFact]
    public void Tokens_on_a_flyout_wrapper_reach_its_target_s_control_inner_ones_winning()
    {
        var inner = TextBlock("a").Foreground(Theme.SecondaryText);
        var wrapped = Flyout(inner, TextBlock("more")).Margin(4)
            .Foreground(Theme.PrimaryText).Background(Theme.CardBackground);
        var m = Mount(_ => wrapped, ThemeVariant.Light);
        var text = m.First<TextBlock>();
        Assert.Equal(Hex(0x9E000000), ColorOf(text.Foreground));
        Assert.Equal(Hex(0xB3FFFFFF), ColorOf(text.Background));
        Assert.Equal(new Thickness(4), text.Margin);
    }

    [AvaloniaFact]
    public void WithBorder_on_a_component_gives_its_wrapper_border_a_width()
    {
        var m = Mount(_ => Component(_ => TextBlock("inside")).WithBorder(Theme.CardStroke, thickness: 2), ThemeVariant.Light);
        var wrapper = Assert.IsType<Border>(m.Host.Child);
        Assert.Equal(new Thickness(2), wrapper.BorderThickness);
        Assert.Equal(Hex(0x0F000000), ColorOf(wrapper.BorderBrush));
    }

    [AvaloniaFact]
    public void A_binding_to_a_property_that_isnt_a_brush_is_skipped()
    {
        var el = Button("b") with
        {
            ThemeBindings = new Dictionary<string, ThemeRef> { ["Content"] = Theme.Accent, ["Tag"] = Theme.Accent, ["Background"] = Theme.Accent },
        };
        var m = Mount(_ => el, ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.Equal("b", button.Content);
        Assert.Null(button.Tag);
        Assert.Equal(["Background"], Reconciler.BoundThemeProperties(button));
    }

    // ── Precedence and changes ──

    [AvaloniaFact]
    public void A_brush_the_element_sets_wins_and_its_removal_shows_the_token()
    {
        Action<bool>? setOwn = null;
        var m = Mount(ctx =>
        {
            var (own, set) = ctx.UseState(true);
            setOwn = set;
            var el = TextBlock("a").Background(Theme.CardBackground);
            return own ? el.Background(Brushes.Red) : el;
        }, ThemeVariant.Light);
        var text = m.First<TextBlock>();
        Assert.Equal(Colors.Red, ColorOf(text.Background));

        setOwn!(false);
        Pump();
        Assert.Same(text, m.First<TextBlock>());
        Assert.Equal(Hex(0xB3FFFFFF), ColorOf(text.Background));
    }

    [AvaloniaFact]
    public void A_changed_or_removed_token_rebinds_or_clears_the_property()
    {
        Action<int>? setStep = null;
        var m = Mount(ctx =>
        {
            var (step, set) = ctx.UseState(0);
            setStep = set;
            return step switch
            {
                0 => TextBlock("a").Foreground(Theme.PrimaryText),
                1 => TextBlock("a").Foreground(Theme.SystemCritical),
                _ => TextBlock("a"),
            };
        }, ThemeVariant.Light);
        var text = m.First<TextBlock>();
        Assert.Equal(Hex(0xE4000000), ColorOf(text.Foreground));

        setStep!(1);
        Pump();
        Assert.Same(text, m.First<TextBlock>());
        Assert.Equal(Hex(0xFFC42B1C), ColorOf(text.Foreground));
        Assert.Equal(["Foreground"], Reconciler.BoundThemeProperties(text));

        setStep!(2);
        Pump();
        Assert.Empty(Reconciler.BoundThemeProperties(text));
        // The binding's value is gone: the text block's foreground is its theme's again.
        Assert.NotEqual(Hex(0xFFC42B1C), (text.Foreground as ISolidColorBrush)?.Color);
        Assert.NotEqual(Hex(0xE4000000), (text.Foreground as ISolidColorBrush)?.Color);
    }

    [AvaloniaFact]
    public void WithBorder_on_a_templated_control_sets_its_border_width_and_a_property_it_lacks_is_skipped()
    {
        var m = Mount(_ => VStack(
            Button("b").WithBorder(Theme.ControlStroke, thickness: 3),
            TextBlock("t").BorderBrush(Theme.CardStroke)), ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.Equal(new Thickness(3), button.BorderThickness);
        Assert.Equal(Hex(0x0F000000), ColorOf(button.BorderBrush));
        // A text block has no border brush.
        Assert.Empty(Reconciler.BoundThemeProperties(m.First<TextBlock>()));
    }

    [AvaloniaFact]
    public void PaneBackground_binds_a_split_views_pane_brush()
    {
        var m = Mount(_ => SplitView(TextBlock("pane"), TextBlock("content")).PaneBackground(Theme.LayerFill), ThemeVariant.Dark);
        Assert.Equal(Hex(0x4C3A3A3A), ColorOf(m.First<SplitView>().PaneBackground));
    }

    [AvaloniaFact]
    public void Equal_theme_bindings_let_an_unchanged_element_be_skipped()
    {
        var a = TextBlock("a").Foreground(Theme.PrimaryText);
        var b = TextBlock("a").Foreground(Theme.PrimaryText);
        var c = TextBlock("a").Foreground(Theme.SecondaryText);
        Assert.True(Element.ShallowEquals(a, b));
        Assert.False(Element.ShallowEquals(a, c));
        Assert.False(Element.ShallowEquals(a, TextBlock("a")));
    }
}
