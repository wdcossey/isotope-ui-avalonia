using Isotope.UI.Core;

namespace Isotope.UI;

// The flyouts' and the popup's factories (#225), as part of our own version (tier 3) of upstream's
// src/Reactor/Elements/Dsl.cs: upstream's names, parameters and records, with Avalonia's member names (Flyout's content is
// Content, as Avalonia's Flyout has it) and value types.

public static partial class Factories
{
    /// <summary>
    /// A flyout that pops <paramref name="content"/> up from <paramref name="target"/>, as an Avalonia
    /// <see cref="Avalonia.Controls.Flyout"/>: a button opens it when clicked, any other target when the record's
    /// <c>IsOpen</c> becomes true. <c>Flyout(Button("Options"), VStack(TextBlock("Sort by"), ...))</c>.
    /// </summary>
    /// <remarks>A key on <paramref name="target"/> is the flyout's too, so a keyed target in a list moves with its flyout.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="content"/> is null.</exception>
    public static FlyoutElement Flyout(Element target, Element content)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(content);
        // The target's key is the flyout's: the child diff matches the element in the list, the flyout, by its own key.
        return new(target, content) { Key = target.Key };
    }

    /// <summary>
    /// A flyout of elements for a flyout slot, as an Avalonia <see cref="Avalonia.Controls.Flyout"/>:
    /// <c>TextBlock(name).ContextFlyout(ContentFlyout(VStack(...)))</c>, or a drop-down or split button's,
    /// <c>SplitButton("Apply", apply, ContentFlyout(VStack(...)))</c>. <paramref name="placement"/> is where it opens
    /// relative to its control; null keeps Avalonia's default.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
    public static ContentFlyoutElement ContentFlyout(Element content, Avalonia.Controls.PlacementMode? placement = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new(content) { Placement = placement };
    }

    /// <summary>
    /// A menu that pops up from <paramref name="target"/>, as an Avalonia <see cref="Avalonia.Controls.MenuFlyout"/>: a
    /// button opens it when clicked. <c>MenuFlyout(Button("Sort"), MenuItem("Name", byName), MenuItem("Date", byDate))</c>.
    /// </summary>
    /// <remarks>A key on <paramref name="target"/> is the flyout's too, so a keyed target in a list moves with its flyout.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="items"/> is null.</exception>
    public static MenuFlyoutElement MenuFlyout(Element target, params MenuFlyoutItemBase[] items)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(items);
        return new(target, items) { Key = target.Key };
    }

    /// <summary>
    /// Content shown above the page at the popup's place in the tree, as an Avalonia
    /// <see cref="Avalonia.Controls.Primitives.Popup"/>, while <paramref name="isOpen"/> is true.
    /// <paramref name="onClosed"/> is raised when it closes (set the state back to false there):
    /// <c>Popup(Border(TextBlock("Saved")), open, () => setOpen(false)).IsLightDismissEnabled()</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="child"/> is null.</exception>
    public static PopupElement Popup(Element child, bool isOpen = false, Action? onClosed = null)
    {
        ArgumentNullException.ThrowIfNull(child);
        return new(child) { IsOpen = isOpen, OnClosed = onClosed };
    }
}
