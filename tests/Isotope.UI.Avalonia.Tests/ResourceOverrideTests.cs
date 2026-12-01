using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Elements;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Per-control resource overrides (#200), headless: <c>.Resources(r =&gt; r.Set(key, value))</c> writes into the control's
/// resources, which its Fluent theme reads in each state, and which reach the controls inside a panel; a later render's
/// values replace them and a dropped key goes; a token follows a theme switch, the contrast preference and the
/// application's resources, with no re-render. Hosts set the process-wide UI dispatcher, so these run alone.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class ResourceOverrideTests : IDisposable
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

        public List<T> All<T>() where T : Control => Host.GetVisualDescendants().OfType<T>().ToList();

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

    private static Color ColorOf(object? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static Color Hex(uint argb) => Color.FromUInt32(argb);

    // The brush the Fluent theme's button template draws its background with.
    private static IBrush? Drawn(Button button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter").Background;

    private static void PointerOver(Button button, bool on)
    {
        ((IPseudoClasses)button.Classes).Set(":pointerover", on);
        Pump();
    }

    // The colour a resource of the Fluent theme has for a variant.
    private static Color FluentColor(Window window, string key, ThemeVariant variant)
    {
        Assert.True(window.TryFindResource(key, variant, out var value), key + " is a Fluent theme resource");
        return Assert.IsType<Color>(value);
    }

    // ── Literal values ──

    [AvaloniaFact]
    public void Brushes_reach_the_buttons_template_in_each_state()
    {
        var m = Mount(_ => Button("Go", () => { }).Resources(r => r
            .Set("ButtonBackground", "#0078D4")
            .Set("ButtonBackgroundPointerOver", "#106EBE")
            .Set("ButtonForeground", new ImmutableSolidColorBrush(Colors.White))), ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.Equal(Hex(0xFF0078D4), ColorOf(button.Resources["ButtonBackground"]));
        Assert.Equal(Hex(0xFF0078D4), ColorOf(Drawn(button)));
        Assert.Equal(Colors.White, ColorOf(button.Foreground));

        PointerOver(button, true);
        Assert.Equal(Hex(0xFF106EBE), ColorOf(Drawn(button)));
        PointerOver(button, false);
        Assert.Equal(Hex(0xFF0078D4), ColorOf(Drawn(button)));
    }

    [AvaloniaFact]
    public void A_number_fills_a_thickness_or_corner_radius_and_typed_values_go_in_as_they_are()
    {
        var m = Mount(_ => VStack(
            Button("Thick", () => { }).Resources(r => r.Set("ButtonBorderThemeThickness", 3.0).Set("ControlCornerRadius", 6.0)),
            Button("Typed", () => { }).Resources(r => r
                .Set("ButtonBorderThemeThickness", new Thickness(1, 2, 3, 4))
                .Set("ControlCornerRadius", new CornerRadius(16))
                .Set("MyNumber", 2.5)
                .Set("MyFlag", true)
                .SetColor("MyColor", Colors.Orange)
                .Set("SystemAccentColor", "#FF8000")
                .Set("ButtonPadding", 0)
                .Set("SystemAccentColorDark1", new ImmutableSolidColorBrush(Colors.Red, 0.5))),
            Button("Token", () => { }).Resources(r => r.Set("SystemAccentColor", Theme.Ref("SystemAccentColorLight1")))),
            ThemeVariant.Light);
        var buttons = m.All<Button>();
        // The Fluent theme's values are a Thickness and a CornerRadius: a number is that value on every side and corner.
        Assert.Equal(new Thickness(3), buttons[0].BorderThickness);
        Assert.Equal(new CornerRadius(6), buttons[0].CornerRadius);
        Assert.Equal(new Thickness(1, 2, 3, 4), buttons[1].BorderThickness);
        Assert.Equal(new CornerRadius(16), buttons[1].CornerRadius);
        // A key the theme doesn't have keeps the number, and other kinds go in unchanged.
        Assert.Equal(2.5, buttons[1].Resources["MyNumber"]);
        Assert.Equal(true, buttons[1].Resources["MyFlag"]);
        Assert.Equal(Colors.Orange, buttons[1].Resources["MyColor"]);
        // A whole number is a number too (a 0 isn't taken for a font weight).
        Assert.Equal(new Thickness(0), buttons[1].Padding);
        // A colour string, or a token, under a key whose theme value is a colour is that colour, not a brush.
        Assert.Equal(Color.Parse("#FF8000"), buttons[1].Resources["SystemAccentColor"]);
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorLight1", ThemeVariant.Light), buttons[2].Resources["SystemAccentColor"]);
        // A brush's opacity is the colour's alpha.
        Assert.Equal(Color.FromArgb(128, 255, 0, 0), buttons[1].Resources["SystemAccentColorDark1"]);
    }

    [AvaloniaFact]
    public void A_number_is_converted_for_the_resources_an_ancestor_defines_once_the_control_is_in_the_tree()
    {
        // MyPadding: the application's is a number, the host's a thickness, which is what the control sees.
        var app = Application.Current!;
        app.Resources["MyPadding"] = 1.0;
        try
        {
            var m = Mount(_ => VStack(Button("Go", () => { })
                    .Resources(r => r.Set("MyThickness", 8.0).Set("MyRadius", 2.0).Set("MyPadding", 5.0))),
                ThemeVariant.Light, h =>
                {
                    h.Resources["MyThickness"] = new Thickness(4);
                    h.Resources["MyRadius"] = new CornerRadius(1);
                    h.Resources["MyPadding"] = new Thickness(1);
                });
            var button = m.First<Button>();
            Assert.Equal(new Thickness(8), button.Resources["MyThickness"]);
            Assert.Equal(new CornerRadius(2), button.Resources["MyRadius"]);
            Assert.Equal(new Thickness(5), button.Resources["MyPadding"]);
        }
        finally
        {
            app.Resources.Remove("MyPadding");
        }    }

    [AvaloniaFact]
    public void Values_set_on_a_panel_reach_the_controls_inside_it()
    {
        var m = Mount(_ => HStack(8,
                Button("A", () => { }),
                Button("B", () => { }))
            .Resources(r => r.Set("ButtonBackground", "#107C10")), ThemeVariant.Light);
        Assert.Equal(["ButtonBackground"], Reconciler.OverriddenResourceKeys(m.First<StackPanel>()));
        foreach (var button in m.All<Button>())
        {
            Assert.Equal(Hex(0xFF107C10), ColorOf(Drawn(button)));
            Assert.Empty(Reconciler.OverriddenResourceKeys(button));
        }
    }

    // ── Later renders ──

    [AvaloniaFact]
    public void A_later_render_replaces_the_values_and_removes_a_dropped_key_but_not_other_codes()
    {
        Action<int>? setStep = null;
        var m = Mount(ctx =>
        {
            var (step, set) = ctx.UseState(0);
            setStep = set;
            var button = Button("Go", () => { });
            return step switch
            {
                0 => button.Resources(r => r.Set("ButtonBackground", "#0078D4").Set("ButtonForeground", "#FFFFFF")),
                1 => button.Resources(r => r.Set("ButtonBackground", "#D13438")),
                _ => button,
            };
        }, ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.True(m.Window.TryFindResource("ButtonForeground", ThemeVariant.Light, out var fluentForeground));
        Assert.Equal(Colors.White, ColorOf(button.Foreground));
        button.Resources["Mine"] = 1.0; // set by other code: never the overrides' to remove

        setStep!(1);
        Pump();
        Assert.Same(button, m.First<Button>());
        Assert.Equal(Hex(0xFFD13438), ColorOf(Drawn(button)));
        Assert.False(button.Resources.ContainsKey("ButtonForeground"));
        Assert.Equal(ColorOf(fluentForeground), ColorOf(button.Foreground));

        setStep(2);
        Pump();
        Assert.False(button.Resources.ContainsKey("ButtonBackground"));
        Assert.Empty(Reconciler.OverriddenResourceKeys(button));
        Assert.Equal(1.0, button.Resources["Mine"]);
        Assert.NotEqual(Hex(0xFFD13438), ColorOf(Drawn(button)));
    }

    [AvaloniaFact]
    public void A_dropped_key_gets_back_the_value_it_held_before_the_overrides_wrote_it()
    {
        Action<int>? setStep = null;
        var theirs = new ImmutableSolidColorBrush(Colors.Purple);
        var m = Mount(ctx =>
        {
            var (step, set) = ctx.UseState(0);
            setStep = set;
            var button = Button("Go", () => { }).OnMount(c => c.Resources["ButtonBackground"] = theirs);
            return step == 1 ? button.Resources(r => r.Set("ButtonBackground", "#0078D4")) : button;
        }, ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.Equal(Colors.Purple, ColorOf(Drawn(button)));

        setStep!(1);
        Pump();
        Assert.Equal(Hex(0xFF0078D4), ColorOf(Drawn(button)));

        setStep(2);
        Pump();
        Assert.Same(theirs, button.Resources["ButtonBackground"]);
    }

    [AvaloniaFact]
    public void Other_codes_value_stays_until_the_next_render_even_when_a_token_is_resolved_again()
    {
        Action<int>? setCount = null;
        var m = Mount(ctx =>
        {
            var (count, set) = ctx.UseState(0);
            setCount = set;
            return Button($"Go {count}", () => { }).Resources(r => r
                .Set("ButtonBackground", "#0078D4").Set("ButtonForeground", Theme.Accent));
        }, ThemeVariant.Light);
        var button = m.First<Button>();
        var theirs = new ImmutableSolidColorBrush(Colors.Purple);
        button.Resources["ButtonBackground"] = theirs;
        // The change of resources makes the token resolve again, which leaves the key other code set.
        m.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Assert.Same(theirs, button.Resources["ButtonBackground"]);

        setCount!(1);
        Pump();
        Assert.Equal(Hex(0xFF0078D4), ColorOf(button.Resources["ButtonBackground"]));
    }

    [Fact]
    public void A_default_token_is_refused_where_it_is_set()
    {
        ThemeRef none = default;
        Assert.Throws<ArgumentException>(() => TextBlock("a").Resources(r => r.Set("X", none)));
    }

    [AvaloniaFact]
    public void A_key_another_value_replaced_since_is_left_when_the_render_drops_it()
    {
        Action<bool>? setOn = null;
        var m = Mount(ctx =>
        {
            var (on, set) = ctx.UseState(true);
            setOn = set;
            return on ? Button("Go", () => { }).Resources(r => r.Set("ButtonBackground", "#0078D4")) : Button("Go", () => { });
        }, ThemeVariant.Light);
        var button = m.First<Button>();
        var theirs = new ImmutableSolidColorBrush(Colors.Purple);
        button.Resources["ButtonBackground"] = theirs;

        setOn!(false);
        Pump();
        Assert.Same(theirs, button.Resources["ButtonBackground"]);
    }

    [Fact]
    public void Overrides_compare_by_value_so_an_unchanged_element_is_skipped()
    {
        static Element Brand(string background) => TextBlock("a").Resources(r => r
            .Set("ButtonBackground", background).Set("Pad", 4.0).Set("Font", new FontFamily("Arial")));
        // Parsed again each render, the brushes are new objects; equal values still compare equal.
        Assert.True(Element.CanSkipUpdate(Brand("#0078D4"), Brand("#0078D4")));
        Assert.False(Element.CanSkipUpdate(Brand("#0078D4"), Brand("#106EBE")));
        Assert.False(Element.CanSkipUpdate(Brand("#0078D4"), TextBlock("a")));
        Assert.False(Element.CanSkipUpdate(Brand("#0078D4"), TextBlock("a").Resources(r => r.Set("ButtonBackground", "#0078D4"))));
        // A token compares by its key; an element with one is never skipped (upstream's rule), since its brush is resolved.
        var a = TextBlock("a").Resources(r => r.Set("X", Theme.Accent));
        Assert.True(Element.ShallowEquals(a, TextBlock("a").Resources(r => r.Set("X", Theme.Accent))));
        Assert.False(Element.ShallowEquals(a, TextBlock("a").Resources(r => r.Set("X", Theme.AccentSecondary))));
        Assert.False(Element.CanSkipUpdate(a, a with { }));
    }

    // ── Theme tokens ──

    [AvaloniaFact]
    public void A_token_follows_a_theme_switch_without_a_rerender()
    {
        var m = Mount(_ => Button("Go", () => { }).Resources(r => r
            .Set("ButtonBackground", Theme.Accent)
            .Set("ButtonForeground", Theme.Ref("TextOnAccentFillColorPrimaryBrush"))), ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorDark1", ThemeVariant.Light), ColorOf(Drawn(button)));
        Assert.Equal(Colors.White, ColorOf(button.Foreground));

        m.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorLight2", ThemeVariant.Dark), ColorOf(Drawn(button)));
        Assert.Equal(Colors.Black, ColorOf(button.Foreground));
        Assert.Equal(1, m.Renders);
    }

    [AvaloniaFact]
    public void A_token_follows_the_contrast_preference_and_the_resources_outside_the_control()
    {
        var fake = new FakeColorValues();
        var m = Mount(_ => Button("Go", () => { }).Resources(r => r.Set("ButtonForeground", Theme.SecondaryText)),
            ThemeVariant.Dark, h => h.ColorValuesOverride = fake);
        var button = m.First<Button>();
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(button.Foreground));

        fake.Set(ColorContrastPreference.High);
        Pump();
        Assert.Equal(Colors.White, ColorOf(button.Foreground)); // High Contrast Black's text

        fake.Set(ColorContrastPreference.NoPreference);
        m.Window.Resources["TextFillColorSecondaryBrush"] = Brushes.Red;
        Pump();
        Assert.Equal(Colors.Red, ColorOf(button.Foreground));
        m.Window.Resources.Remove("TextFillColorSecondaryBrush");
        Pump();
        Assert.Equal(Hex(0xC5FFFFFF), ColorOf(button.Foreground));

        // The button's overrides and the host (#125) watch the platform, only while they are in the window.
        Assert.Equal(2, fake.Handlers);
        m.Window.Content = null;
        Pump();
        Assert.Equal(0, fake.Handlers);
    }

    [AvaloniaFact]
    public void A_token_wins_over_a_literal_for_its_key_which_shows_while_the_token_resolves_to_nothing()
    {
        var m = Mount(_ => VStack(
            Button("A", () => { }).Resources(r => r.Set("ButtonBackground", "#0078D4").Set("ButtonBackground", Theme.CardBackground)),
            Button("B", () => { }).Resources(r => r.Set("ButtonBackground", Theme.Ref("NoSuchBrush")).Set("ButtonBackground", "#0078D4")),
            Button("C", () => { }).Resources(r => r.Set("ButtonBackground", Theme.Ref("NoSuchBrush")))), ThemeVariant.Light);
        var buttons = m.All<Button>();
        Assert.Equal(Hex(0xB3FFFFFF), ColorOf(Drawn(buttons[0])));
        Assert.Equal(Hex(0xFF0078D4), ColorOf(Drawn(buttons[1])));
        Assert.False(buttons[2].Resources.ContainsKey("ButtonBackground"));
    }

    [AvaloniaFact]
    public void The_guides_example_brands_a_button_and_a_panels_buttons()
    {
        var m = Mount(ThemeTokenExamples.BrandButtons, ThemeVariant.Light);
        var buttons = m.All<Button>();
        Assert.Equal(Hex(0xFF0078D4), ColorOf(Drawn(buttons[0])));
        Assert.Equal(Colors.White, ColorOf(buttons[0].Foreground));
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorDark1", ThemeVariant.Light), ColorOf(Drawn(buttons[1])));
        Assert.Equal(new Thickness(3), buttons[2].BorderThickness);

        m.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Assert.Equal(FluentColor(m.Window, "SystemAccentColorLight2", ThemeVariant.Dark), ColorOf(Drawn(buttons[2])));
        Assert.Equal(Colors.Black, ColorOf(buttons[2].Foreground));
        Assert.Equal(1, m.Renders);

        // Out of the window the panel sees no theme: its number stays the thickness its buttons take.
        var panel = buttons[2].GetVisualParent<StackPanel>()!;
        m.Window.Content = null;
        Pump();
        Assert.Equal(new Thickness(3), panel.Resources["ButtonBorderThemeThickness"]);
    }

    [AvaloniaFact]
    public void Overrides_on_a_ModifiedElement_wrapper_reach_its_control_inner_ones_winning()
    {
        var inner = Button("Go", () => { }).Resources(r => r.Set("ButtonBackground", "#D13438"));
        // The inner literal wins over the wrapper's token for its key, as it would over a literal.
        var wrapped = new ModifiedElement(inner, new ElementModifiers { Margin = new Thickness(4) })
            .Resources(r => r.Set("ButtonBackground", Theme.Accent).Set("ButtonForeground", "#FFFFFF"));
        var m = Mount(_ => wrapped, ThemeVariant.Light);
        var button = m.First<Button>();
        Assert.Equal(Hex(0xFFD13438), ColorOf(Drawn(button)));
        Assert.Equal(Colors.White, ColorOf(button.Foreground));
        Assert.Equal(new Thickness(4), button.Margin);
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

        public void Set(ColorContrastPreference contrast)
        {
            Values = Values with { ContrastPreference = contrast };
            _changed?.Invoke(this, Values);
        }
    }
}
