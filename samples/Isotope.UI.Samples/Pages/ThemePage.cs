using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// The theme (#125): the View menu switches the app between the system's theme, light and dark, and high contrast and
/// the accent colour come from the system's settings. The page follows them three ways: hooks read in its render, theme
/// tokens bound to its controls (no render), and a token resolved in a memoized component's render, which the host
/// renders again on a contrast switch or an accent change. Below, the accessibility hooks (#231): reduced motion and the
/// high contrast scheme's name, from the platform's service, and a screen reader announcement.
/// </summary>
public static class ThemePage
{
    public static Element Render(RenderContext ctx)
    {
        var dark = ctx.UseIsDarkTheme();
        var contrast = ctx.UseHighContrast();
        return VStack(12,
            TextBlock("The View menu switches between the system's theme, light and dark. High contrast and the accent " +
                "colour come from the system's settings.") with { TextWrapping = TextWrapping.Wrap },
            // The hooks: each re-renders this component when its value changes.
            TextBlock($"Theme: {(dark ? "dark" : "light")}. High contrast: {(contrast ? "on" : "off")}.")
                .AutomationId("ThemeReadout"),
            // Bound tokens: the controls follow the theme, the app's resources and the contrast with no render.
            Border(VStack(6,
                    TextBlock("A card drawn with theme tokens").Foreground(Theme.PrimaryText),
                    TextBlock("Its colours follow the theme with no render").Foreground(Theme.SecondaryText)))
                .Background(Theme.CardBackground).WithBorder(Theme.CardStroke).Padding(12),
            // Memoized, with nothing to change: only a theme change (its hook), a contrast switch or an accent change
            // (the host renders its whole tree, #125) renders it again.
            Memo(Swatch),
            Component(Accessibility));
    }

    /// <summary>The accessibility hooks: the two preferences Avalonia doesn't report, and an announcement.</summary>
    public static Element Accessibility(RenderContext ctx)
    {
        var lessMotion = ctx.UseReducedMotion();
        var scheme = ctx.UseHighContrastScheme();
        var announce = ctx.UseAnnounce();
        return VStack(6,
            announce.Region, // hidden: what screen readers read the announcement from
            TextBlock($"Less motion: {(lessMotion ? "on" : "off")}. Contrast scheme: {scheme ?? "none"}.")
                .AutomationId("AccessibilityReadout"),
            Button("Announce", () => announce.Announce(AnnouncedText)));
    }

    /// <summary>What <b>Announce</b> has screen readers say (the screen doesn't show it).</summary>
    public const string AnnouncedText = "Hello from the Theme page";

    /// <summary>The accent, resolved in the render: <see cref="ThemeRef.Resolve"/> reads it once, so it follows only a render.</summary>
    public static Element Swatch(RenderContext ctx)
    {
        var dark = ctx.UseIsDarkTheme();
        return Border(TextBlock("The accent, resolved in a render").Foreground(Theme.Ref("TextOnAccentFillColorPrimaryBrush")))
            .Background(ThemeRef.Resolve(Theme.Accent.ResourceKey, dark))
            .Padding(12, 6)
            .AutomationId("AccentSwatch");
    }
}
