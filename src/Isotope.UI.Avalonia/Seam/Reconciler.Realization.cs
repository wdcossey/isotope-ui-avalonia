using Avalonia;
using Avalonia.Controls;
using Microsoft.Extensions.Logging;

namespace Isotope.UI.Core;

// Items mounted outside the traversal (#102): a list box mounts an element item when Avalonia realises its container,
// during layout. As upstream's realization frame (Reconciler.EnterRealization, for its ListView and LazyVStack rows), the
// mount replays the provider stack the list box was last reconciled under, and sets aside the pass's error-boundary
// bookkeeping, so a row that throws gets its own in-tree fallback and isn't rolled back with an unrelated subtree.
public sealed partial class Reconciler
{
    private sealed class ItemsOwner;

    // On a control mounted for an item of a list box (#102): the list box. The item's control is shown by a container
    // Avalonia recycles, so it has no parent while it isn't realised: the dirty path goes on from the list box
    // (DirtyPathParent), which reaches the item's control through its items.
    internal static readonly AttachedProperty<Control?> ItemsOwnerProperty =
        AvaloniaProperty.RegisterAttached<ItemsOwner, Control, Control?>("IsotopeItemsOwner");

    /// <summary>Records the live provider stack in <paramref name="capture"/> (a host reached by the traversal does).</summary>
    internal void RefreshContextCapture(ContextCapture capture) => capture.Refresh(_contextScope);

    /// <summary>
    /// Opens a realization frame for mounting an item outside (or re-entrantly inside) the traversal: until it is disposed,
    /// the live provider stack is <paramref name="capture"/>'s, and the in-flight pass's error-boundary and provider-change
    /// state is set aside. A null capture leaves the provider stack as it is.
    /// </summary>
    internal RealizationFrame EnterRealization(ContextCapture? capture) => new(this, capture);

    /// <summary>
    /// Mounts an item outside the traversal (in a realization frame): a mount that throws, outside a component's render
    /// too (a handler, a setter), gets the in-tree fallback in the item's place, as a component's render does, rather than
    /// leaving the layout pass. An exception the app's handler asked to propagate (or a fatal one) still leaves.
    /// </summary>
    /// <remarks>
    /// The mount is recorded as a boundary records its child's (in the frame, which set the pass's lists aside), so what a
    /// mount that throws part-way left behind is torn down: the subtrees it completed, and the cleanups of components whose
    /// mount failed.
    /// </remarks>
    internal UIElement? MountItem(Element element, Action requestRerender)
    {
        Exception failure;
        var record = BeginBoundaryMount();
        try
        {
            return Mount(element, requestRerender);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            RollBackBoundaryMount(record, attachedChild: null);
            if (IsPropagating(ex)) throw;
            failure = ex;
        }
        finally
        {
            EndBoundaryMount(record);
        }
        _logger?.LogError(failure, "A list item threw when it was mounted: {ElementType}", element.GetType().Name);
        return Mount(BuildInTreeFallback(failure, inEffects: false, componentName: null), requestRerender);
    }

    /// <summary>
    /// The element shown for a list item whose template threw while it was realised (#121): the in-tree fallback, as an item
    /// whose mount throws gets. An exception the app's handler asked to propagate (or a fatal one) still leaves.
    /// </summary>
    internal Element FailedItem(Exception ex)
    {
        if (IsPropagating(ex)) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
        _logger?.LogError(ex, "A list item's template threw");
        return BuildInTreeFallback(ex, inEffects: false, componentName: null);
    }

    internal readonly struct RealizationFrame : IDisposable
    {
        private readonly Reconciler _owner;
        private readonly List<(ContextBase Context, object? Value)>? _previousStack;
        private readonly List<UIElement>? _previousRoots;
        private readonly List<ComponentNode>? _previousAbandoned;
        private readonly int _previousBoundaryDepth;
        private readonly int _previousProviderChangeDepth;
        private readonly Exception? _previousPropagating;
        private readonly Isotope.UI.Controls.Validation.ValidationRenderScope.Frame _validation;

        internal RealizationFrame(Reconciler owner, ContextCapture? capture)
        {
            _owner = owner;
            // #320: a frame of the validation render scope, as a reconcile pass has, so a rule mounted with a row announces
            // its change when the row is mounted; and a row's .Validate(...), whose claim the render's pass retired before
            // the row existed, is judged when its control mounts (Reconciler.Validation.cs).
            _validation = Isotope.UI.Controls.Validation.ValidationRenderScope.BeginReconcile();
            owner._realizationDepth++;
            _previousRoots = owner._boundaryMountRoots;
            _previousAbandoned = owner._boundaryAbandonedNodes;
            _previousBoundaryDepth = owner._errorBoundaryDepth;
            _previousProviderChangeDepth = owner._providerChangeDepth;
            _previousPropagating = owner._propagating;
            owner._boundaryMountRoots = null;
            owner._boundaryAbandonedNodes = null;
            owner._errorBoundaryDepth = 0;
            owner._providerChangeDepth = 0;
            _previousStack = capture is not null ? owner._contextScope.Replace(capture.Entries, capture.Generation) : null;
        }

        public void Dispose()
        {
            var owner = _owner;
            if (owner is null) return;
            if (_previousStack is not null) owner._contextScope.Restore(_previousStack);
            owner._boundaryMountRoots = _previousRoots;
            owner._boundaryAbandonedNodes = _previousAbandoned;
            owner._errorBoundaryDepth = _previousBoundaryDepth;
            owner._providerChangeDepth = _previousProviderChangeDepth;
            owner._propagating = _previousPropagating;
            owner._realizationDepth--;
            _validation.Dispose();
        }
    }
}
