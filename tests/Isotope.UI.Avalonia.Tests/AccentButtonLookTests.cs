using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The accent button's two looks (#119): the Fluent theme's accent class (the default, #115), or the accent brushes set
/// on the button itself for its normal, pointer-over, pressed and disabled states, from the theme tokens, so it has the
/// look under any theme. ReactorApp.AccentButtonLook picks the look .AccentButton() gives when none is named.
/// </summary>
public sealed class AccentButtonLookTests
{
    private static (AvButton Button, Window Window) Show(TestHost host, ThemeVariant? variant = null)
    {
        var window = new Window { Content = host.Root, Width = 300, Height = 200, RequestedThemeVariant = variant ?? ThemeVariant.Light };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (host.All<AvButton>().Single(), window);
    }

    private static ContentPresenter Presenter(AvButton button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static Color Token(ThemeRef token, Control scope) => ColorOf(ThemeRef.Resolve(token.ResourceKey, scope));

    private static void SetState(AvButton button, string pseudoClass, bool on)
    {
        ((global::Avalonia.Controls.IPseudoClasses)button.Classes).Set(pseudoClass, on);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Brushes_give_each_state_its_accent_token_over_the_theme_s_own_button_brushes()
    {
        var enabled = true;
        var host = new TestHost(() => Button("Save").AccentButton(AccentButtonLook.Brushes).IsEnabled(enabled));
        var (button, window) = Show(host);
        Assert.DoesNotContain("accent", button.Classes);
        var presenter = Presenter(button);
        Assert.Equal(Token(Theme.Accent, button), ColorOf(presenter.Background));
        Assert.Equal(Token(new ThemeRef("TextOnAccentFillColorPrimaryBrush"), button), ColorOf(presenter.Foreground));

        SetState(button, ":pointerover", true);
        Assert.Equal(Token(Theme.AccentSecondary, button), ColorOf(presenter.Background));
        SetState(button, ":pressed", true);
        Assert.Equal(Token(Theme.AccentTertiary, button), ColorOf(presenter.Background));
        Assert.Equal(Token(new ThemeRef("TextOnAccentFillColorSecondaryBrush"), button), ColorOf(presenter.Foreground));
        SetState(button, ":pressed", false);
        SetState(button, ":pointerover", false);

        enabled = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Token(Theme.AccentDisabled, button), ColorOf(presenter.Background));
        Assert.Equal(Token(new ThemeRef("TextOnAccentFillColorDisabledBrush"), button), ColorOf(presenter.Foreground));
        window.Close();
    }

    [AvaloniaFact]
    public void Brushes_follow_the_theme_variant()
    {
        var host = new TestHost(() => Button("Save").AccentButton(AccentButtonLook.Brushes));
        var (button, window) = Show(host, ThemeVariant.Light);
        var light = ColorOf(Presenter(button).Background);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Dispatcher.UIThread.RunJobs();
        var dark = ColorOf(Presenter(button).Background);
        Assert.NotEqual(light, dark);
        Assert.Equal(Token(Theme.Accent, button), dark);
        window.Close();
    }

    [AvaloniaFact]
    public void Changing_the_look_swaps_the_class_and_the_brushes_and_none_takes_both_away()
    {
        AccentButtonLook? look = null;
        var host = new TestHost(() => look is { } l ? Button("Save").AccentButton(l) : Button("Save"));
        var (button, window) = Show(host);
        var plain = ColorOf(Presenter(button).Background);

        look = AccentButtonLook.ThemeClass;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("accent", button.Classes);
        Assert.Empty(button.Styles);

        look = AccentButtonLook.Brushes;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(button, host.All<AvButton>().Single());
        Assert.DoesNotContain("accent", button.Classes);
        Assert.Single(button.Styles);
        Assert.Equal(Token(Theme.Accent, button), ColorOf(Presenter(button).Background));

        look = null;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(button.Classes);
        Assert.Empty(button.Styles);
        Assert.Equal(plain, ColorOf(Presenter(button).Background));
        window.Close();
    }

    [AvaloniaFact]
    public void Brushes_resolve_again_on_a_resource_refresh_with_no_event_from_the_platform()
    {
        // As the element's own theme bindings (#41): Theme.NotifyResourcesChanged() reaches the accent brushes too.
        var previousDispatcher = ReactorApp.UIDispatcher; // a host captures it; later tests expect it back
        try
        {
            var fake = new FakeColorValues();
            var window = new Window { Width = 300, Height = 200, RequestedThemeVariant = ThemeVariant.Dark };
            var host = new ReactorHostControl(_ => Button("Save").AccentButton(AccentButtonLook.Brushes)) { ColorValuesOverride = fake };
            window.Content = host;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var button = (AvButton)host.Child!;
            var before = ColorOf(Presenter(button).Background);

            fake.Values = fake.Values with { ContrastPreference = global::Avalonia.Platform.ColorContrastPreference.High };
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, ColorOf(Presenter(button).Background)); // no event: nothing sees it yet
            Theme.NotifyResourcesChanged();
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(before, ColorOf(Presenter(button).Background));
            Assert.Equal(Token(Theme.Accent, button), ColorOf(Presenter(button).Background));
            host.Dispose();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
        finally { ReactorApp.UIDispatcher = previousDispatcher; }
    }

    private sealed class FakeColorValues : IColorValuesSource
    {
        public global::Avalonia.Platform.PlatformColorValues Values = new() { ThemeVariant = global::Avalonia.Platform.PlatformThemeVariant.Dark };

        public global::Avalonia.Platform.PlatformColorValues GetColorValues() => Values;

        public event EventHandler<global::Avalonia.Platform.PlatformColorValues>? ColorValuesChanged { add { } remove { } }
    }

    [AvaloniaFact]
    public void With_the_brushes_a_local_background_wins_at_rest_and_a_token_one_is_covered_as_with_the_Fluent_class()
    {
        // Measured (#119): the brushes set the button's own Background in a style on the button, so a brush the element
        // sets (a local value) wins at rest, but a token it binds (style priority, as upstream's) is covered by the accent.
        // The Fluent theme's accent class sets its template's presenter instead, over both.
        (Color Shown, Color Accent) Show(AccentButtonLook look, Func<ButtonElement, Element> background)
        {
            var host = new TestHost(() => background(Button("Save").AccentButton(look)));
            var (button, window) = AccentButtonLookTests.Show(host);
            var shown = (ColorOf(Presenter(button).Background), Token(Theme.Accent, button));
            window.Close();
            return shown;
        }
        Assert.Equal(Colors.Red, Show(AccentButtonLook.Brushes, b => b.Background(Brushes.Red)).Shown);
        var (card, accent) = Show(AccentButtonLook.Brushes, b => b.Background(Theme.CardBackground));
        Assert.Equal(accent, card);
        var (classShown, classAccent) = Show(AccentButtonLook.ThemeClass, b => b.Background(Brushes.Red));
        Assert.NotEqual(Colors.Red, classShown); // measured: the Fluent accent colour
    }

    [AvaloniaFact]
    public void A_bare_AccentButton_keeps_a_look_named_before_and_an_unknown_look_is_refused()
    {
        Assert.Equal(AccentButtonLook.Brushes, Button("Save").AccentButton(AccentButtonLook.Brushes).AccentButton().Accent);
        Assert.Throws<ArgumentOutOfRangeException>(() => Button("Save").AccentButton((AccentButtonLook)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReactorApp.AccentButtonLook = (AccentButtonLook)7);
        Assert.Equal(AccentButtonLook.ThemeClass, ReactorApp.AccentButtonLook);
    }

    [AvaloniaFact]
    public void AccentButton_without_a_look_takes_the_app_s_and_the_looks_are_not_equal()
    {
        var before = ReactorApp.AccentButtonLook;
        try
        {
            Assert.Equal(AccentButtonLook.ThemeClass, before); // the default keeps #115's class
            ReactorApp.AccentButtonLook = AccentButtonLook.Brushes;
            var host = new TestHost(() => Button("Save").AccentButton());
            var button = host.All<AvButton>().Single();
            Assert.DoesNotContain("accent", button.Classes);
            Assert.Single(button.Styles);
        }
        finally { ReactorApp.AccentButtonLook = before; }
        var plain = Button("Save");
        Assert.False(Element.ShallowEquals(plain.AccentButton(AccentButtonLook.Brushes), plain.AccentButton(AccentButtonLook.ThemeClass)));
        Assert.True(Element.ShallowEquals(plain.AccentButton(AccentButtonLook.Brushes), plain.AccentButton(AccentButtonLook.Brushes)));
    }
}
