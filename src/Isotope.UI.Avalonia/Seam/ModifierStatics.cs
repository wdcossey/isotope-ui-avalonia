namespace Isotope.UI.Core;

// Upstream moved its Reconciler's static helpers into internal static classes (#1712, #1725): the vendored engine now
// calls GestureDispatch and ModifierEvents. Ours keep upstream's names on that seam (CLAUDE.md) and forward to the
// Reconciler's members, which the seam files call as before.

/// <summary>
/// Upstream's gesture and drag dispatch (src/Reactor/Core/GestureDispatch.cs). The pan, pinch and rotate recognizers are
/// ours (#180, Reconciler.InputEvents.cs); drag and drop aren't on Avalonia yet, and a long press is <c>.OnHolding</c>.
/// The input-event modifiers (<c>.OnTapped</c>, <c>.OnHolding</c>, …, #172) aren't slots of these.
/// </summary>
internal static class GestureDispatch
{
    /// <summary>Whether a modifier set has a pan, pinch or rotate slot (drag and drop aren't on Avalonia yet).</summary>
    internal static bool HasGestureOrDragSlots(ElementModifiers? m) => Reconciler.HasGestureOrDragSlots(m);
}

/// <summary>Upstream's per-control event payloads (src/Reactor/Core/ModifierEvents.cs), on the Reconciler's.</summary>
internal static class ModifierEvents
{
    internal static T GetOrCreateControlEventPayload<T>(FrameworkElement fe) where T : class, new()
        => Reconciler.GetOrCreateControlEventPayload<T>(fe);

    internal static T? TryGetControlEventPayload<T>(FrameworkElement fe) where T : class
        => Reconciler.TryGetControlEventPayload<T>(fe);

    internal static T? TryGetControlEventPayload<T>(Reconciler.ReactorState state) where T : class
        => Reconciler.TryGetControlEventPayload<T>(state);
}
