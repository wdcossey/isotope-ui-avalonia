using Avalonia.Controls;
using Isotope.UI.Controls.Validation;

namespace Isotope.UI.Core;

// Validation's wiring (#320), our own version (tier 3) of what upstream's reconciler and hosts do for its validation
// engine (vendored by #319): a frame of the render scope around each component render and each reconcile pass, and the
// verdict of a `.Validate(field, value, …)` tied to the control it produced (upstream's Reconciler.Mount/Update/Unmount
// and CompositeLifecycle.TrackElementValidation). The elements' handlers are in ValidationElements.cs.

public sealed partial class Reconciler
{
    /// <summary>The value of <paramref name="context"/> at the point of the tree being mounted or updated (upstream's).</summary>
    internal T ReadContext<T>(Context<T> context) => _contextScope.Read(context);

    /// <summary>
    /// Opens the render scope's frame for one component render: a <c>UseValidationContext()</c> in it publishes its
    /// context, a <c>.Validate(...)</c> in it runs its validators, and a context's <c>Changed</c> waits until the frame
    /// closes. The inherited context is the one the tree above provides.
    /// </summary>
    private ValidationRenderScope.Frame BeginValidationRender()
        => ValidationRenderScope.Begin(_contextScope.Read(ValidationContexts.Current));

    /// <summary>
    /// The control a component or error boundary renders, past their wrapper borders: what a form field styles and
    /// watches for focus.
    /// </summary>
    internal UIElement NativeControlOf(UIElement control)
    {
        while (control is Border { Child: { } child } wrapper
               && (_componentNodes.ContainsKey(wrapper) || _errorBoundaryNodes.ContainsKey(wrapper)))
            control = child;
        return control;
    }

    // Depth of realization frames (items mounted outside the traversal, #102 and #121).
    private int _realizationDepth;

    // Upstream: the mount and update arms that call CompositeLifecycle.TrackElementValidation, gated on the validation
    // attachment of either side, so an element without one costs a dictionary lookup. The flyout wrappers' own
    // attachments that the target's slot doesn't hold have a slot each (Unwrap).
    private void TrackValidation(UIElement control, Element? oldInner, Element newInner)
    {
        var attached = newInner.GetAttached<ValidationAttached>();
        var previous = oldInner?.GetAttached<ValidationAttached>();
        if (attached is not null || previous is not null)
            ValidationBindings.TrackElementValidation(control, attached, previous, ValidationBindings.OwnSlot, this, _realizationDepth > 0);
        var wrappers = newInner.GetAttached<WrapperValidation>()?.Attached;
        var previousWrappers = oldInner?.GetAttached<WrapperValidation>()?.Attached;
        int count = Math.Max(wrappers?.Length ?? 0, previousWrappers?.Length ?? 0);
        for (int i = 0; i < count; i++)
        {
            var wrapper = wrappers is not null && i < wrappers.Length ? wrappers[i] : null;
            var previousWrapper = previousWrappers is not null && i < previousWrappers.Length ? previousWrappers[i] : null;
            ValidationBindings.TrackElementValidation(control, wrapper, previousWrapper, ValidationBindings.WrapperSlot(i), this, _realizationDepth > 0);
        }
    }

    /// <summary>
    /// The flyout wrappers' <c>.Validate(...)</c> calls carried to their target beyond the one its own slot holds (Unwrap),
    /// outermost first: the target's control holds every verdict. Equal when the attachments are, in order, so an equal
    /// element is still skipped.
    /// </summary>
    internal sealed class WrapperValidation(ValidationAttached[] attached) : IEquatable<WrapperValidation>
    {
        public ValidationAttached[] Attached { get; } = attached;

        public bool Equals(WrapperValidation? other) => other is not null && Attached.AsSpan().SequenceEqual(other.Attached);

        public override bool Equals(object? obj) => Equals(obj as WrapperValidation);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            foreach (var a in Attached) hash.Add(a);
            return hash.ToHashCode();
        }
    }
}
