using Avalonia;
using Avalonia.Controls;

namespace Isotope.UI.Core.V1Protocol.Descriptor;

/// <summary>
/// Content for the button family (#26): a real child subtree or the string, as upstream's
/// <c>Core/V1Protocol/Descriptor/ContentControlContent.cs</c> (tier 3: it registers a WinUI attached property). The
/// owned child is recorded on the control, in an Avalonia attached property, so the next update reconciles it in place
/// and a component inside keeps its state.
/// </summary>
/// <remarks>
/// Unlike upstream's, it doesn't tag controls for teardown: this reconciler records the element on every control it
/// mounts, so the strategy's <c>Unmount</c> always runs; and there are no mount, update or unmount action modifiers on
/// Avalonia yet to displace the child.
/// </remarks>
internal static class ContentControlContent
{
    private sealed class ContentState
    {
        internal Control? Child;
    }

    private static readonly AttachedProperty<ContentState?> OwnedContentProperty =
        AvaloniaProperty.RegisterAttached<ContentState, ContentControl, ContentState?>("ReactorOwnedContent");

    private static ContentState? GetOwnedContent(ContentControl control) => control.GetValue(OwnedContentProperty);

    /// <summary>
    /// The control's content, as Avalonia's <c>Content</c> (#31): an element is mounted and reconciled as a child, and any
    /// other value (a string) is written as it is. A record using it marks its content member <c>[WrapManual]</c>.
    /// </summary>
    internal static ControlDescriptor<TElement, TControl> WithContent<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> descriptor,
        Func<TElement, object?> getContent)
        where TElement : Element
        where TControl : ContentControl, new()
        => descriptor.WithContent(
            e => getContent(e) as Element,
            e => getContent(e) is Element ? null : getContent(e));

    /// <summary>
    /// The control's content: <paramref name="getChild"/>'s element when there is one, mounted and reconciled as a child,
    /// else <paramref name="getText"/>'s value (a string). A record using it marks its content members <c>[WrapManual]</c>.
    /// </summary>
    internal static ControlDescriptor<TElement, TControl> WithContent<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> descriptor,
        Func<TElement, Element?> getChild,
        Func<TElement, object?> getText)
        where TElement : Element
        where TControl : ContentControl, new()
    {
        // As upstream's: the strategy owns reconciliation and removal of the declared child. The setters run after it
        // (#304), so a setter's content replaces a declared element as it does text, and an undeclared slot leaves it alone.
        // A setter that writes Content on every render takes it back from the declared child each time.
        descriptor.Children = new Imperative<TElement, TControl>((ctx, oldElement, newElement, control) =>
        {
            if (getChild(newElement) is not { } newChild) return;
            var state = GetOwnedContent(control);
            var hadContent = state is not null;
            if (state is null)
            {
                state = new ContentState();
                control.SetValue(OwnedContentProperty, state);
            }
            state.Child = ctx.ReconcileChild(hadContent ? getChild(oldElement) : null, newChild, state.Child);
            if (!ReferenceEquals(control.Content, state.Child)) control.Content = state.Child;
        })
        {
            Unmount = static (ctx, control) => UnmountOwnedContent(ctx.Reconciler, control),
        };

        return descriptor.ImperativeBridged(
            mount: (_, control, element) =>
            {
                control.ClearValue(OwnedContentProperty);
                if (getChild(element) is null) WriteValue(control, getText(element));
            },
            update: (ctx, control, oldElement, newElement) =>
            {
                var oldChild = getChild(oldElement);
                var newChild = getChild(newElement);
                if (newChild is not null)
                {
                    // A declared child may render no control: clear the old string before the reconcile, keeping an
                    // existing subtree.
                    if (oldChild is null && control.Content is not Control)
                        control.ClearValue(ContentControl.ContentProperty);
                    return;
                }
                if (oldChild is not null)
                {
                    // Tear down a declared child before the text takes its slot.
                    UnmountOwnedContent(ctx.Reconciler, control);
                    WriteValue(control, getText(newElement));
                }
                else if (!Equals(getText(oldElement), getText(newElement)))
                {
                    WriteValue(control, getText(newElement));
                }
            });
    }

    // A null content is cleared rather than written, so a style or theme that gives the control content still can, as
    // the ClearValue channel does for the other members.
    private static void WriteValue(ContentControl control, object? value)
    {
        if (value is null) control.ClearValue(ContentControl.ContentProperty);
        else control.Content = value;
    }

    private static void UnmountOwnedContent(Reconciler reconciler, ContentControl control)
    {
        if (GetOwnedContent(control) is not { } state) return;
        control.ClearValue(OwnedContentProperty);
        if (state.Child is not { } child) return;
        reconciler.UnmountChild(child);
        if (ReferenceEquals(control.Content, child)) control.Content = null;
    }
}
