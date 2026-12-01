using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The popup (#225): upstream's PopupElement (src/Reactor/Core/Element.cs) and its lifecycle (OverlayLifecycle's MountPopup
// and UpdatePopup), as an Avalonia Popup. Unlike upstream's, which puts WinUI's Popup in a StackPanel, the element mounts
// the Popup itself in the tree: it takes no room, and its child is a mounted child, reconciled in place on every update
// (open or closed), as a border's child is. The descriptor is generated: IsOpen and the other members are written when
// they change, as upstream's descriptors write theirs.

/// <summary>
/// Content shown above the page, at the popup's place in the tree (Reactor's Popup), as an Avalonia
/// <see cref="Avalonia.Controls.Primitives.Popup"/>: <see cref="IsOpen"/> shows and hides it, and its child's top left
/// corner is where the popup is laid out, moved by <see cref="HorizontalOffset"/> and <see cref="VerticalOffset"/>, as
/// WinUI's. The popup itself takes no room. Its child is reconciled in place on every render, open or closed, so a
/// component inside keeps its state.
/// <para>
/// <see cref="IsOpen"/> is written when it changes, as the other members are: a popup the user closed (with
/// <see cref="IsLightDismissEnabled"/>) stays closed while the app's value stays true, so set it false in
/// <see cref="OnClosed"/>, which the user's close raises. <c>.Set(p => ...)</c> reaches Avalonia's other members, such as
/// <c>Placement</c> and <c>PlacementTarget</c> (the popup itself, by default).
/// </para>
/// </summary>
/// <param name="Child">The popup's content.</param>
[GenerateIsotopeDescriptor(typeof(Popup))]
[WrapContent("Child")]
[WrapManual("OnOpened")]
[WrapManual("OnClosed")]
public partial record PopupElement(Element Child) : Element
{
    /// <summary>Whether the popup is shown, written when it changes.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Whether a click outside the popup closes it. Off by default, as Avalonia's and WinUI's.</summary>
    public bool IsLightDismissEnabled { get; init; }

    /// <summary>How far right of its place the popup's child is shown, in DIPs.</summary>
    public double HorizontalOffset { get; init; }

    /// <summary>How far down from its place the popup's child is shown, in DIPs.</summary>
    public double VerticalOffset { get; init; }

    /// <summary>Raised when the popup has opened.</summary>
    public Action? OnOpened { get; init; }

    /// <summary>
    /// Raised when the popup has closed: the user closed it (<see cref="IsLightDismissEnabled"/>), the app set
    /// <see cref="IsOpen"/> to false, or a setter closed it. Not when it goes because its element was unmounted.
    /// </summary>
    public Action? OnClosed { get; init; }

    internal Action<Popup>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnOpened is not null || OnClosed is not null;

    // Set while the popup is mounted: an unmounted popup closes as it leaves the tree, and that close isn't the app's.
    // Registered at the first mount (on the UI thread), not when a record is made, which may be on another thread.
    private sealed class Owner;

    private static class Mounted
    {
        static Mounted() { } // no beforefieldinit: registered at the first read, never earlier
        internal static readonly AttachedProperty<bool> Property =
            AvaloniaProperty.RegisterAttached<Owner, Popup, bool>("IsotopePopupMounted");
    }

    private static AttachedProperty<bool> MountedProperty => Mounted.Property;

    private static partial ControlDescriptor<PopupElement, Popup> Customize(ControlDescriptor<PopupElement, Popup> d) =>
        d.ImperativeBridged(
            mount: static (ctx, c, e) =>
            {
                // At its place in the tree, as WinUI's: the popup takes no room, so its child's top left corner is the
                // popup's, below it with the left edges aligned. Written first, so a setter's own placement wins.
                c.PlacementTarget = c;
                c.Placement = PlacementMode.BottomEdgeAlignedLeft;
                c.SetValue(MountedProperty, true);
                // Through the element the popup was last rendered with, so the current render's callbacks are called.
                c.Opened += static (s, _) =>
                {
                    if (s is Popup p && p.GetValue(MountedProperty)) (Reconciler.GetElementTag(p) as PopupElement)?.OnOpened?.Invoke();
                };
                c.Closed += static (s, _) =>
                {
                    if (s is not Popup p || !p.GetValue(MountedProperty)) return;
                    if (FlyoutSlots.IsInTree(p))
                    {
                        (Reconciler.GetElementTag(p) as PopupElement)?.OnClosed?.Invoke();
                        return;
                    }
                    // Avalonia closes it when it leaves the tree, which a render that removes it does before it unmounts
                    // it: raised after that render, through the element current then, unless it unmounted it.
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (p.GetValue(MountedProperty)) (Reconciler.GetElementTag(p) as PopupElement)?.OnClosed?.Invoke();
                    });
                };
            },
            update: static (ctx, c, oldEl, newEl) => { },
            unmount: static (ctx, c) =>
            {
                c.SetValue(MountedProperty, false);
                if (c.IsOpen) c.IsOpen = false;
            });
}
