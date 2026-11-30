using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace Isotope.UI.Core;

// Reactor's ContentDialog (#144; upstream's OverlayLifecycle and ContentDialogHandler): the dialog's lifecycle. As
// upstream's, the body is a subtree owned off to the side: mounted when the dialog opens (in the render that opens it,
// with that render's context), reconciled in place on every update while it is open, unmounted when it closes or its
// placeholder is unmounted. The walks that must see the body as part of its owner (the dirty path, the context check) go
// through the placeholder, as an element tooltip's go through its owner (Reconciler.ToolTip.cs).
//
// IsOpen follows upstream's semantics: a rising edge opens a dialog, a falling edge closes the open one and reports
// None; a dialog a button closed stays closed while the app keeps IsOpen true, until the next rising edge.
public sealed partial class Reconciler
{
    private sealed class DialogOwner;

    // On the body's control, its placeholder: the body isn't the placeholder's child.
    private static readonly AttachedProperty<Control?> DialogOwnerProperty =
        AvaloniaProperty.RegisterAttached<DialogOwner, Control, Control?>("IsotopeDialogOwner");

    /// <summary>The body of the dialog <paramref name="control"/> has open, if it is a dialog's placeholder.</summary>
    internal static Control? OwnedDialogBodyOf(UIElement control) => (control as ContentDialogPlaceholder)?.Live?.Body;

    internal ContentDialogPlaceholder MountContentDialog(ContentDialogElement element, Action requestRerender)
    {
        var placeholder = new ContentDialogPlaceholder { Current = element };
        if (element.IsOpen) OpenContentDialog(placeholder, element, requestRerender);
        return placeholder;
    }

    internal void UpdateContentDialog(ContentDialogElement oldEl, ContentDialogElement newEl, ContentDialogPlaceholder placeholder,
        Action requestRerender)
    {
        // First, so a callback raised from here on is this render's.
        placeholder.Current = newEl;
        var live = placeholder.Live;
        if (live is null)
        {
            // Never opened, or closed: only a rising edge opens it again.
            if (newEl.IsOpen && !oldEl.IsOpen) OpenContentDialog(placeholder, newEl, requestRerender);
            return;
        }
        if (!newEl.IsOpen)
        {
            CloseContentDialog(live, ContentDialogResult.None, ContentDialogCloseReason.Declared);
            return;
        }
        live.Apply(newEl);
        ReconcileDialogBody(live, oldEl.Content, newEl.Content, requestRerender);
    }

    /// <summary>The placeholder is being unmounted: its dialog closes without <c>OnClosed</c>.</summary>
    internal void UnmountContentDialog(ContentDialogPlaceholder placeholder)
    {
        placeholder.Current = null;
        if (placeholder.Live is { } live) CloseContentDialog(live, ContentDialogResult.None, ContentDialogCloseReason.Teardown);
    }

    private void OpenContentDialog(ContentDialogPlaceholder placeholder, ContentDialogElement element, Action requestRerender)
    {
        var surface = new ContentDialogSurface(this, placeholder);
        // The body first: a body that fails to mount leaves nothing open.
        ReconcileDialogBody(surface, null, element.Content, requestRerender);
        surface.Apply(element);
        placeholder.Live = surface;
        surface.ShowWhenAttached();
    }

    // Mounts, updates or replaces the body, as an element tooltip's slot.
    private void ReconcileDialogBody(ContentDialogSurface surface, Element? oldContent, Element newContent, Action requestRerender)
    {
        var owned = surface.Body;
        var next = ReconcileSlot(owned is null ? null : oldContent, newContent, owned, requestRerender);
        if (ReferenceEquals(owned, next)) return;
        owned?.ClearValue(DialogOwnerProperty);
        next?.SetValue(DialogOwnerProperty, surface.Placeholder);
        surface.Body = next;
        surface.BodyHost.Child = next;
    }

    /// <summary>
    /// Closes <paramref name="surface"/> if it is still its placeholder's open dialog: takes it off the overlay layer,
    /// unmounts its body, and raises <c>OnClosed</c> as <paramref name="reason"/> says.
    /// </summary>
    internal void CloseContentDialog(ContentDialogSurface surface, ContentDialogResult result, ContentDialogCloseReason reason)
    {
        var placeholder = surface.Placeholder;
        if (!ReferenceEquals(placeholder.Live, surface)) return;
        placeholder.Live = null;
        // The body first, while it is still shown: a dialog opened from it closes first and gives the focus back into
        // this one, which then gives it back to the page.
        if (surface.Body is { } body)
        {
            surface.Body = null;
            body.ClearValue(DialogOwnerProperty);
            UnmountChild(body);
        }
        surface.Hide();
        surface.BodyHost.Child = null;
        switch (reason)
        {
            case ContentDialogCloseReason.User:
                placeholder.Current?.OnClosed?.Invoke(result);
                break;
            case ContentDialogCloseReason.Declared:
                // After the render that closed it, through the element current then; not once the placeholder is unmounted
                // or a later render opened the dialog again (as upstream's, whose close completes after the render).
                Dispatcher.UIThread.Post(() =>
                {
                    if (placeholder.Current is { } current && placeholder.Live is null) current.OnClosed?.Invoke(result);
                });
                break;
        }
    }

    internal void LogNoOverlayLayer() =>
        _logger?.LogWarning("A ContentDialog can't be shown: its window has no overlay layer (Avalonia's VisualLayerManager).");

    /// <summary>Tests only: the dialogs open on the overlay layer of <paramref name="visual"/>'s window, bottom first.</summary>
    internal static IReadOnlyList<ContentDialogOverlay> OpenDialogs(Visual visual) =>
        OverlayLayer.GetOverlayLayer(visual)?.Children.OfType<ContentDialogOverlay>().ToList() ?? [];
}
