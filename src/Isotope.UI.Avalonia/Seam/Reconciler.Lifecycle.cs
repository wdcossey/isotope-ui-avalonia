using System.Diagnostics;
using Isotope.UI.Input;

namespace Isotope.UI.Core;

// Reconciler partial: the ref and lifecycle modifiers (#157), our version of upstream's ApplyLifecycleCallbackModifiers and
// ApplyRefModifier (Reconciler.Modifiers.cs) and of their unmount half (Reconciler.Unmount.cs, ClearTrackedProducerRefs and
// RunUnmountAction). As upstream's: a control's modifiers are written after its children mount, so its .OnMount runs after
// theirs, and after the effects of the component that rendered it (a component's effects run after its render, before its
// output mounts); on unmount, a control's refs are cleared and its .OnUnmount runs before its component's effect cleanups
// and before its children unmount. A control that replaces another (another kind of element, or another key) in a child
// list takes the ref before the old one unmounts, and the old one clears it only while it still holds that control; in a
// slot that holds one control, and for a flyout's target, the old one unmounts first and the replacement takes the ref
// after (#284). A keyed move keeps the control, so it keeps its ref and runs neither callback.
public sealed partial class Reconciler
{
    // Whose .OnUnmount a control carries: a control kept by the app and mounted by another reconciler doesn't run this
    // one's callback there (upstream's UnmountActionOwner).
    private readonly object _unmountActionOwner = new();

    /// <summary>
    /// Writes the ref, runs <c>.OnMount</c> when <paramref name="mounting"/>, and records the latest <c>.OnUnmount</c>, for
    /// the control of an element mounted or updated in place. Called last, after the control's other modifiers.
    /// </summary>
    private void ApplyLifecycleModifiers(UIElement control, ElementModifiers? oldM, ElementModifiers? newM, bool mounting)
    {
        var oldRef = oldM?.Ref;
        var newRef = newM?.Ref;
        var onMount = mounting ? newM?.OnMountAction : null;
        if (oldRef is null && newRef is null && onMount is null && oldM?.OnUnmountAction is null && newM?.OnUnmountAction is null)
            return;
        // The element's own control: the panel inside a chrome border (#49), not the border.
        var target = HandlerControl(control);
        var state = GetOrCreateReactorState(target);

        // The ref first, so .OnMount can read it (upstream writes it after .OnMount). A ref the element no longer carries is
        // cleared while it still holds this control.
        if (oldRef is not null && !ReferenceEquals(oldRef, newRef))
        {
            if (ReferenceEquals(oldRef.Current, target)) oldRef.SetCurrent(null);
            if (ReferenceEquals(state.Ref, oldRef)) state.Ref = null;
        }
        if (newRef is not null)
        {
            state.Ref = newRef;
            newRef.SetCurrent(target);
            AssertTypedRefMatch(newRef, target);
        }

        if (onMount is not null)
        {
            try
            {
                onMount(target);
            }
            catch
            {
                // The control won't reach the tree: the ref doesn't keep it (its .OnUnmount isn't recorded, as upstream's).
                if (newRef is not null && ReferenceEquals(newRef.Current, target)) newRef.SetCurrent(null);
                if (ReferenceEquals(state.Ref, newRef)) state.Ref = null;
                throw;
            }
        }

        // The latest delegate is the one that runs; one the element dropped is forgotten, unless another reconciler's is
        // recorded.
        if (newM?.OnUnmountAction is { } onUnmount)
        {
            state.UnmountAction = onUnmount;
            state.UnmountActionOwner = _unmountActionOwner;
        }
        else if (oldM?.OnUnmountAction is { } dropped && ReferenceEquals(state.UnmountAction, dropped)
            && ReferenceEquals(state.UnmountActionOwner, _unmountActionOwner))
        {
            state.UnmountAction = null;
            state.UnmountActionOwner = null;
        }
    }

    /// <summary>
    /// The unmount half: clears the ref that holds <paramref name="control"/> and runs its <c>.OnUnmount</c>, once. Inside
    /// an isolated teardown, a callback that throws is reported and the teardown goes on, as an effect cleanup is.
    /// </summary>
    private void ReleaseLifecycleModifiers(UIElement control)
    {
        if (!TryGetReactorState(control, out var state)) return;
        if (state.Ref is { } elementRef)
        {
            state.Ref = null;
            if (ReferenceEquals(elementRef.Current, control)) elementRef.SetCurrent(null);
        }
        if (state.UnmountAction is not { } onUnmount || !ReferenceEquals(state.UnmountActionOwner, _unmountActionOwner))
            return;
        state.UnmountAction = null;
        state.UnmountActionOwner = null;
        if (_unmountCleanupFailures is not { } onFailure)
        {
            onUnmount(control);
            return;
        }
        try
        {
            onUnmount(control);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            onFailure(ex);
        }
    }

    // As upstream's ReferenceEdgeWiring.AssertTypedRefMatch: a typed ref attached to a control of another type fails loudly
    // in a debug build of the library; otherwise its Current is null.
    [Conditional("DEBUG")]
    private static void AssertTypedRefMatch(ElementRef elementRef, UIElement control)
    {
        if (elementRef.ExpectedType is { } expected && !expected.IsInstanceOfType(control))
            Debug.Fail($"ElementRef<{expected.Name}> attached to a {control.GetType().Name}. " +
                $"Use ElementRef<{control.GetType().Name}> or untyped ElementRef.");
    }
}
