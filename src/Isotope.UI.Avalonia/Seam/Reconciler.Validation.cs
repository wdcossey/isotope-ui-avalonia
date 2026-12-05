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

    // Upstream: the mount and update arms that call CompositeLifecycle.TrackElementValidation, gated on the validation
    // attachment of either side, so an element without one costs a dictionary lookup.
    private static void TrackValidation(UIElement control, Element? oldInner, Element newInner)
    {
        var attached = newInner.GetAttached<ValidationAttached>();
        var previous = oldInner?.GetAttached<ValidationAttached>();
        if (attached is null && previous is null) return;
        ValidationBindings.TrackElementValidation(control, attached, previous);
    }
}
