using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;

namespace Isotope.UI.Core;

// Tab cycling for upstream's UseFocusTrap (#230), which the transform rules focus-trap-tab-cycle-on and -off call from its
// Attach and Detach. Upstream's docs say Tab and Shift+Tab cycle inside an active trap, but its LosingFocus handler only
// cancels the move out, so the focus stops at the first or last control. Avalonia cycles a container's Tab order itself
// when its KeyboardNavigation.TabNavigation is Cycle (as our ContentDialog keeps Tab in its card), so while a trap is
// attached its container's TabNavigation is Cycle. The LosingFocus handler still refuses every other way out (a click, a
// programmatic Focus()).
//
// The value is set above the local value (BindingPriority.Animation) and removed when the last trap on the container
// detaches, so the container's own TabNavigation (local, from a style, or the default) is back as it was, and one the app
// sets meanwhile takes effect then.
internal static class FocusTrapTabCycle
{
    // Per container: the handles that hold it (two traps may share one), and the Cycle value they set.
    private sealed class Held
    {
        public readonly HashSet<object> Owners = new(ReferenceEqualityComparer.Instance);
        public IDisposable? Cycle;
    }

    private static readonly ConditionalWeakTable<Control, Held> s_held = new();

    /// <summary>Makes Tab cycle inside <paramref name="container"/> until <paramref name="owner"/>'s <see cref="End"/>.</summary>
    public static void Begin(Control container, object owner)
    {
        var held = s_held.GetOrCreateValue(container);
        if (!held.Owners.Add(owner) || held.Owners.Count > 1) return;
        held.Cycle = container.SetValue(KeyboardNavigation.TabNavigationProperty, KeyboardNavigationMode.Cycle,
            BindingPriority.Animation);
    }

    /// <summary>
    /// Undoes <paramref name="owner"/>'s <see cref="Begin"/>: when no other trap holds <paramref name="container"/>, its
    /// TabNavigation is its own again. An owner that didn't begin on it (an inactive handle detaching) changes nothing.
    /// </summary>
    public static void End(Control container, object owner)
    {
        if (!s_held.TryGetValue(container, out var held) || !held.Owners.Remove(owner) || held.Owners.Count > 0) return;
        s_held.Remove(container);
        held.Cycle?.Dispose();
    }
}
