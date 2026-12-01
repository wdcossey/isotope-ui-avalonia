using Avalonia.Controls;
using Avalonia.Styling;

namespace Isotope.UI.Core;

// A subtree's theme variant (#199): upstream's RequestedTheme modifier (WinUI's FrameworkElement.RequestedTheme), as
// Avalonia's RequestedThemeVariant. The reconciler writes it (Reconciler.ApplyRequestedThemeVariant).

public partial record ElementModifiers
{
    /// <summary>
    /// The theme variant the control and its subtree use (Avalonia's <c>RequestedThemeVariant</c>; upstream's
    /// <c>RequestedTheme</c>): <see cref="ThemeVariant.Light"/>, <see cref="ThemeVariant.Dark"/>, a custom variant, or
    /// <see cref="ThemeVariant.Default"/> to inherit the parent's again.
    /// </summary>
    public ThemeVariant? RequestedThemeVariant { get; init; }
}

public sealed partial class Reconciler
{
    /// <summary>
    /// Writes <see cref="ElementModifiers.RequestedThemeVariant"/> on the element's own control (#199), with the property a
    /// <see cref="ThemeVariantScope"/> has. Avalonia registers that property on every styled element, and a scope only
    /// adds itself as an owner of it: the control is then the scope of its subtree, and its own resources, theme
    /// dictionaries and bound tokens resolve for the variant. So there is no scope control around it, and adding or
    /// removing the modifier on a later render writes or clears the property on the same control, which stays mounted.
    /// <see cref="ThemeVariant.Default"/> is written as itself, which Avalonia reads as "inherit": the control's actual
    /// variant is its parent's again. Only a modifier taken off clears the property.
    /// </summary>
    private static void ApplyRequestedThemeVariant(UIElement control, ElementModifiers? oldM, ElementModifiers? newM)
        => SetRef(control, ThemeVariantScope.RequestedThemeVariantProperty, oldM?.RequestedThemeVariant, newM?.RequestedThemeVariant);
}
