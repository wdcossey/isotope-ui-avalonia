using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.VisualTree;

namespace Isotope.UI.Core.V1Protocol;

/// <summary>
/// What the generated element slots (<c>[WrapElementSlot]</c>, and the text-or-element slots of a full wrapper) read
/// from and put back in a control's property, in Avalonia's terms (#294). Upstream's generated code calls WinUI's
/// <c>ReadLocalValue</c>: a slot remembers the control's own local value (a default its constructor set) before its
/// first write, and puts it back on release.
/// </summary>
/// <remarks>Public because the code the generator writes into a control library's assembly calls it.</remarks>
public static class SlotValues
{
    /// <summary>
    /// The property's local value on <paramref name="target"/>, or <see cref="AvaloniaProperty.UnsetValue"/> when it has
    /// none (a style, an inherited value or the default). A direct property has no priorities, so its value counts as
    /// local. A value the control set with <c>SetCurrentValue</c> on a property with no other value counts as local too
    /// (Avalonia reports it with no priority). A binding the control set on the property reads as its current value. A
    /// local value an animation is covering reads as <see cref="AvaloniaProperty.UnsetValue"/> (Avalonia reports the
    /// animation's priority).
    /// </summary>
    public static object? ReadLocalValue(AvaloniaObject target, AvaloniaProperty property)
    {
        var value = Snapshot(target, property);
        return value is CurrentValue current ? current.Value : value;
    }

    /// <summary>
    /// What a slot remembers before its first write: <see cref="ReadLocalValue"/>'s value, marked when the control set it
    /// with <c>SetCurrentValue</c>, so that <see cref="Restore"/> puts it back the same way and a style can still
    /// override it. A binding is remembered as its value: Avalonia doesn't give the binding back, so after release the
    /// property no longer follows the binding's source.
    /// </summary>
    public static object? Snapshot(AvaloniaObject target, AvaloniaProperty property)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(property);
        if (property.IsDirect) return target.GetValue(property);
        var value = target.GetDiagnostic(property);
        if (value.Priority == BindingPriority.LocalValue) return value.Value;
        if (value.Priority == BindingPriority.Unset && target.IsSet(property)) return new CurrentValue(value.Value);
        return AvaloniaProperty.UnsetValue;
    }

    /// <summary>
    /// Puts back what <see cref="Snapshot"/> remembered, when a slot that holds the property lets go: as a local value,
    /// or as a current value when the control had set it that way. Clears the property instead when nothing was
    /// remembered (so a style's value shows), or when the remembered value is a control that now has another visual or
    /// logical parent (it can't have two).
    /// </summary>
    public static void Restore(AvaloniaObject target, AvaloniaProperty property, object? snapshot)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(property);
        var current = snapshot as CurrentValue;
        var value = current is not null ? current.Value : snapshot;
        if (value == AvaloniaProperty.UnsetValue
            || value is StyledElement { Parent: not null }
            || value is Visual visual && visual.GetVisualParent() is not null)
            target.ClearValue(property);
        else if (current is not null)
        {
            // SetCurrentValue keeps the priority of the value there (the slot's own, local), so clear that first.
            target.ClearValue(property);
            target.SetCurrentValue(property, value);
        }
        else
            target.SetValue(property, value);
    }

    /// <summary>
    /// Records that an element slot of <paramref name="owner"/> holds <paramref name="child"/>, in the slot's own
    /// attached property <paramref name="slot"/> (#295). The engine then sees the child as part of its owner, whatever
    /// the property does with it: a component inside re-renders on its own state change, or on a context value it read,
    /// even when its owner's element is unchanged. For the code the generator writes for <c>[WrapElementSlot]</c>; public
    /// because that code lives in the control library's assembly.
    /// </summary>
    public static void Own(Control owner, AttachedProperty<object?> slot, Control? child)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(slot);
        var old = owner.GetValue(slot) as Control;
        owner.SetValue(slot, child);
        if (ReferenceEquals(old, child)) return;
        if (old is not null) Reconciler.ReleaseSlotChild(owner, old);
        if (child is not null) Reconciler.HoldSlotChild(owner, child);
    }

    /// <summary>
    /// Records that the element slot <paramref name="slot"/> of <paramref name="owner"/> holds nothing (#295), for generated
    /// code as <see cref="Own"/> is. It doesn't unmount the control the slot held: the caller does that.
    /// </summary>
    public static void Disown(Control owner, AttachedProperty<object?> slot)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(slot);
        var old = owner.GetValue(slot) as Control;
        owner.ClearValue(slot);
        if (old is not null) Reconciler.ReleaseSlotChild(owner, old);
    }

    /// <summary>A value the control set with <c>SetCurrentValue</c>, as <see cref="Snapshot"/> remembers it.</summary>
    private sealed class CurrentValue(object? value)
    {
        public object? Value { get; } = value;
    }
}
