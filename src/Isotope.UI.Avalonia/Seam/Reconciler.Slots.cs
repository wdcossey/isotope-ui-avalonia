using Avalonia;
using Avalonia.Controls;

namespace Isotope.UI.Core;

public sealed partial class Reconciler
{
    private sealed class SlotOwner;

    // On a control a generated element slot holds ([WrapElementSlot], #295), the control whose property holds it: a
    // property need not make its value a logical child (a plain object property doesn't), so the walks that must see the
    // slot's control as part of its owner (the dirty path, the context check) go through this, as a flyout's content does.
    private static readonly AttachedProperty<Control?> SlotOwnerProperty =
        AvaloniaProperty.RegisterAttached<SlotOwner, Control, Control?>("IsotopeSlotOwner");

    // On the owner, the controls its element slots hold now.
    private static readonly AttachedProperty<List<Control>?> SlotChildrenProperty =
        AvaloniaProperty.RegisterAttached<SlotOwner, Control, List<Control>?>("IsotopeSlotChildren");

    /// <summary>The controls the generated element slots of <paramref name="control"/> hold: usually none.</summary>
    internal static IReadOnlyList<Control> SlotChildrenOf(UIElement control)
        => control.GetValue(SlotChildrenProperty) ?? (IReadOnlyList<Control>)[];

    /// <summary>Records that <paramref name="owner"/>'s element slot now holds <paramref name="child"/>.</summary>
    internal static void HoldSlotChild(Control owner, Control child)
    {
        // A control has one owner: one another owner still records (its slot let go without saying) is taken off its list.
        if (child.GetValue(SlotOwnerProperty) is { } previous && !ReferenceEquals(previous, owner))
            ReleaseSlotChild(previous, child);
        child.SetValue(SlotOwnerProperty, owner);
        var children = owner.GetValue(SlotChildrenProperty);
        if (children is null) owner.SetValue(SlotChildrenProperty, children = new List<Control>(1));
        if (!children.Contains(child)) children.Add(child);
    }

    /// <summary>Records that <paramref name="owner"/>'s element slot no longer holds <paramref name="child"/>.</summary>
    internal static void ReleaseSlotChild(Control owner, Control child)
    {
        if (ReferenceEquals(child.GetValue(SlotOwnerProperty), owner)) child.ClearValue(SlotOwnerProperty);
        if (owner.GetValue(SlotChildrenProperty) is { } children && children.Remove(child) && children.Count == 0)
            owner.ClearValue(SlotChildrenProperty);
    }
}
