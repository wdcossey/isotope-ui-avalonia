using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The theme tokens' examples, for docs/guide/theme-tokens.md: each region is a snippet of the page (DocSnippetTests
/// checks they match) and ThemeTokenTests runs it in a headless window.
/// </summary>
internal static class ThemeTokenExamples
{
    #region theme-card
    public static Element Card(RenderContext ctx)
    {
        var (count, setCount) = ctx.UseState(0);
        return Border(
                VStack(8,
                    TextBlock("Theme tokens").Foreground(Theme.PrimaryText),
                    TextBlock($"Clicked {count} times").Foreground(Theme.SecondaryText),
                    Button("Click", () => setCount(count + 1))))
            .Background(Theme.CardBackground)
            .WithBorder(Theme.CardStroke);
    }
    #endregion

    #region theme-resolve
    public static Element Swatch(RenderContext ctx)
    {
        // A brush read in the render: the theme hook re-renders the component when the theme changes.
        var dark = ctx.UseIsDarkTheme();
        IBrush? accent = ThemeRef.Resolve(Theme.Accent.ResourceKey, dark);
        return TextBlock(dark ? "Accent on dark" : "Accent on light").Background(accent);
    }
    #endregion

    #region theme-resources
    public static Element BrandButtons(RenderContext ctx) =>
        VStack(8,
            // A brand-coloured button: its theme uses the values in every state it styles.
            Button("Submit", () => { }).Resources(r => r
                .Set("ButtonBackground", "#0078D4")
                .Set("ButtonBackgroundPointerOver", "#106EBE")
                .Set("ButtonBackgroundPressed", "#005A9E")
                .Set("ButtonForeground", "#FFFFFF")),
            // Set on a panel, the values reach the buttons inside it. A token follows the theme.
            HStack(8,
                    Button("Accent", () => { }),
                    Button("Thick border", () => { }))
                .Resources(r => r
                    .Set("ButtonBackground", Theme.Accent)
                    .Set("ButtonForeground", Theme.Ref("TextOnAccentFillColorPrimaryBrush"))
                    .Set("ButtonBorderThemeThickness", 3.0)));
    #endregion
}
