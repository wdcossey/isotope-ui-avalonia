using Isotope.UI.Core;

namespace Isotope.UI;

// The list box's modifiers (#94, #120), from upstream's ListView modifiers in src/Reactor/Elements/ElementExtensions.cs, with
// Avalonia's value type: Avalonia's SelectionMode is a flags enum.

public static partial class ElementExtensions
{
    /// <summary>
    /// How the user selects: <c>.SelectionMode(SelectionMode.Multiple)</c>. Avalonia's flags: Single (the default),
    /// Multiple (Ctrl and Shift add to the selection; Reactor's Extended), Toggle (a tap selects or deselects; with
    /// Multiple, Reactor's Multiple) and AlwaysSelected.
    /// </summary>
    public static T SelectionMode<T>(this T el, Avalonia.Controls.SelectionMode selectionMode) where T : ListBoxElement =>
        el with { SelectionMode = selectionMode };

    /// <summary>
    /// Mounts every element item when the list renders, rather than when Avalonia first shows it (#120; lazy is the
    /// default): <c>ListBox(items).MountAllItems()</c>. See <see cref="ListBoxElement.MountAllItems"/>.
    /// </summary>
    public static T MountAllItems<T>(this T el, bool mountAll = true) where T : ListBoxElement =>
        el with { MountAllItems = mountAll };
}
