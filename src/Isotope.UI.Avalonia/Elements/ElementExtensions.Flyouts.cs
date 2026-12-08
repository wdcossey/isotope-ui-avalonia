using Isotope.UI.Core;

namespace Isotope.UI;

// The flyout's and the popup's modifiers (#225), from upstream's src/Reactor/Elements/ElementExtensions.Events.cs and
// ElementExtensions.cs: upstream's names, Avalonia's value types.

public static partial class ElementExtensions
{
    /// <summary>
    /// A flyout of elements the control opens on a right-click or the menu key, as an Avalonia
    /// <see cref="Avalonia.Controls.Flyout"/> on the control's <c>ContextFlyout</c>:
    /// <c>TextBlock(name).ContextFlyout(ContentFlyout(VStack(TextBlock("Rename"), TextBox(text, setText))))</c>.
    /// </summary>
    public static T ContextFlyout<T>(this T el, ContentFlyoutElement contextFlyout) where T : Element =>
        el.WithModifiers(m => m with { ContextFlyout = contextFlyout });

    /// <summary>
    /// Any element as the content of a flyout the control opens on a right-click or the menu key (upstream's: an element
    /// that isn't a <c>ContentFlyout</c> or <c>MenuItems</c> is a flyout's content): <c>.ContextFlyout(TextBlock("Details"))</c>.
    /// </summary>
    public static T ContextFlyout<T>(this T el, Element contextFlyout) where T : Element =>
        el.WithModifiers(m => m with { ContextFlyout = contextFlyout });

    /// <summary>
    /// The control's flyout (Reactor's <c>.WithFlyout(...)</c>, #250), as Avalonia's <c>FlyoutBase.AttachedFlyout</c>: on a
    /// button it is the button's own <c>Flyout</c>, which a click opens,
    /// <c>Button("Filter").AttachedFlyout(ContentFlyout(VStack(...)))</c>; on any other control
    /// <c>FlyoutBase.ShowAttachedFlyout(control)</c> opens it. <c>MenuItems(...)</c> makes it a menu and
    /// <c>ContentFlyout(...)</c> a flyout of elements; any other element is a flyout's content. Its content is reconciled in
    /// place on every render. A <c>Flyout(...)</c>, <c>MenuFlyout(...)</c> or <c>CommandBarFlyout(...)</c> around the element
    /// writes the same slot and wins.
    /// </summary>
    public static T AttachedFlyout<T>(this T el, Element flyout) where T : Element =>
        el.WithModifiers(m => m with { AttachedFlyout = flyout });

    /// <summary>Wires the opened handler, raised when the flyout has opened. Passing <c>null</c> clears.</summary>
    public static FlyoutElement Opened(this FlyoutElement el, Action? handler) =>
        el with { OnOpened = handler };

    /// <summary>Wires the closed handler, raised when the flyout has closed. Passing <c>null</c> clears.</summary>
    public static FlyoutElement Closed(this FlyoutElement el, Action? handler) =>
        el with { OnClosed = handler };

    /// <summary>How the flyout reacts to the pointer outside it (Avalonia's <c>FlyoutShowMode</c>).</summary>
    public static FlyoutElement ShowMode(this FlyoutElement el, Avalonia.Controls.FlyoutShowMode mode) =>
        el with { ShowMode = mode };

    /// <summary>Wires the opened handler, raised when the popup has opened. Passing <c>null</c> clears.</summary>
    public static PopupElement Opened(this PopupElement el, Action? handler) =>
        el with { OnOpened = handler };

    /// <summary>Wires the closed handler, raised when the popup has closed. Passing <c>null</c> clears.</summary>
    public static PopupElement Closed(this PopupElement el, Action? handler) =>
        el with { OnClosed = handler };

    /// <summary>Whether a click outside the popup closes it.</summary>
    public static PopupElement IsLightDismissEnabled(this PopupElement el, bool enabled = true) =>
        el with { IsLightDismissEnabled = enabled };

    /// <summary>How far right of and down from its place the popup's child is shown, in DIPs.</summary>
    public static PopupElement Offset(this PopupElement el, double horizontal, double vertical) =>
        el with { HorizontalOffset = horizontal, VerticalOffset = vertical };
}
