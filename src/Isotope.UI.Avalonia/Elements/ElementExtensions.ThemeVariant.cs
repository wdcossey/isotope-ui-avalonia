using Avalonia.Styling;
using Isotope.UI.Core;

namespace Isotope.UI;

// Our own version (tier 3, #199) of upstream's .RequestedTheme(ElementTheme) modifier (src/Reactor/Elements/ElementExtensions.cs),
// with Avalonia's name and value type (tools/naming/renames.json).

public static partial class ElementExtensions
{
    /// <summary>
    /// Renders the element and everything inside it in <paramref name="variant"/>, whatever its window's or the app's
    /// theme: <c>VStack(children).RequestedThemeVariant(ThemeVariant.Dark)</c> for a dark sidebar beside light content.
    /// <see cref="ThemeVariant.Default"/> inherits the parent's variant again. The controls' Fluent look, their
    /// resources and bound theme tokens (<c>.Background(Theme.CardBackground)</c>) follow it without a re-render; the
    /// theme hooks (<c>UseIsDarkTheme()</c>) keep reporting the host's theme, as upstream's report the app's.
    /// It is Avalonia's <c>RequestedThemeVariant</c> (upstream's <c>RequestedTheme</c>), written on the element's own
    /// control, which is the scope of its subtree, as a <c>ThemeVariantScope</c> is.
    /// </summary>
    /// <param name="el">The element.</param>
    /// <param name="variant">The variant; <see cref="ThemeVariant.Default"/> inherits the parent's. <c>null</c> takes the
    /// modifier off, as if it weren't called: the element has no variant of its own (and a wrapper's modifier applies).</param>
    public static T RequestedThemeVariant<T>(this T el, ThemeVariant? variant) where T : Element
        => el.WithModifiers(m => m with { RequestedThemeVariant = variant });
}
