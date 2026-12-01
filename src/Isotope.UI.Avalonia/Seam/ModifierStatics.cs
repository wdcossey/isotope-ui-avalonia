namespace Isotope.UI.Core;

// Upstream moved its Reconciler's static helpers into internal static classes (#1712, #1725): the vendored engine now
// calls GestureDispatch and ModifierEvents. Ours keep upstream's names on that seam (CLAUDE.md) and forward to the
// Reconciler's members, which the seam files call as before.

/// <summary>
/// Upstream's gesture and drag dispatch (src/Reactor/Core/GestureDispatch.cs). Its pan, pinch, rotate, long-press and drag
/// recognizers are tier 3: none yet. The input-event modifiers (<c>.OnTapped</c>, <c>.OnHolding</c>, …, #172) aren't
/// slots of these: their handlers compare by reference, so a render with a new one is updated, not skipped
/// (Reconciler.InputEvents.cs).
/// </summary>
internal static class GestureDispatch
{
    /// <summary>Whether a modifier set has a pan, pinch, rotate, long-press, drag or drop slot. Not on Avalonia yet: never.</summary>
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
