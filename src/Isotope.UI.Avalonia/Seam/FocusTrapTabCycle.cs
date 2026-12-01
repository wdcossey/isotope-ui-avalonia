using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;

namespace Isotope.UI.Core;

// Tab cycling for upstream's UseFocusTrap (#230), which the transform rules focus-trap-tab-cycle-on and -off call from its
// Attach and Detach. Upstream's docs say Tab and Shift+Tab cycle inside an active trap, but its LosingFocus handler only
// cancels the move out, so the focus stops at the first or last control. Avalonia cycles a container's Tab order itself
// when its KeyboardNavigation.TabNavigation is Cycle (as our ContentDialog keeps Tab in its card), so while a trap is
// attached its container is set to Cycle, and put back as it was when the trap detaches. The LosingFocus handler still
// refuses every other way out (a click, an arrow key, a programmatic Focus()).
internal static class FocusTrapTabCycle
{
    // Per container: how many traps hold it (two handles may share one), and its own TabNavigation before the first.
    private sealed class Held
    {
        public int Count;
        public bool WasSet;
        public KeyboardNavigationMode Value;
    }

    private static readonly ConditionalWeakTable<Control, Held> s_held = new();

    /// <summary>Makes Tab cycle inside <paramref name="container"/> until the matching <see cref="End"/>.</summary>
    public static void Begin(Control container)
    {
        if (s_held.TryGetValue(container, out var held))
        {
            held.Count++;
            return;
        }
        s_held.Add(container, new Held
        {
            Count = 1,
            WasSet = container.IsSet(KeyboardNavigation.TabNavigationProperty),
            Value = KeyboardNavigation.GetTabNavigation(container),
        });
        KeyboardNavigation.SetTabNavigation(container, KeyboardNavigationMode.Cycle);
    }

    /// <summary>
    /// Undoes one <see cref="Begin"/>: after the last, <paramref name="container"/>'s TabNavigation is what it was. A call
    /// with no <see cref="Begin"/> (a trap that detaches before it attached) does nothing.
    /// </summary>
    public static void End(Control container)
    {
        if (!s_held.TryGetValue(container, out var held)) return;
        if (--held.Count > 0) return;
        s_held.Remove(container);
        if (held.WasSet) KeyboardNavigation.SetTabNavigation(container, held.Value);
        else container.ClearValue(KeyboardNavigation.TabNavigationProperty);
    }
}
