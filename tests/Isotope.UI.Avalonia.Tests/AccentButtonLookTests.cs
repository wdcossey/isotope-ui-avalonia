using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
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
        AccentButtonLook? look = AccentButtonLook.ThemeClass;
        var host = new TestHost(() => look is { } l ? Button("Save").AccentButton(l) : Button("Save"));
        var (button, window) = Show(host);
        var plain = ColorOf(Presenter(button).Background);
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
        Assert.Empty(Reconciler.BoundThemeProperties(button));
        Assert.NotEqual(Token(Theme.Accent, button), ColorOf(Presenter(button).Background));
        window.Close();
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
