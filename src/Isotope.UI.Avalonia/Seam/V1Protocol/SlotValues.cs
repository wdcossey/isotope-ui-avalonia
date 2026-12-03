using Avalonia;
using Avalonia.Data;
using Avalonia.Diagnostics;

namespace Isotope.UI.Core.V1Protocol;

/// <summary>
/// What the generated element slots (<c>[WrapElementSlot]</c>, and the text-or-element slots of a full wrapper) read
/// from a control's property, in Avalonia's terms (#294). Upstream's generated code calls WinUI's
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
    /// (Avalonia reports it with no priority), so a slot puts it back, as a local value. A binding the control set on
    /// the property reads as its current value: Avalonia doesn't give the binding back, so a slot puts back the value,
    /// not the binding. A local value an animation is covering reads as <see cref="AvaloniaProperty.UnsetValue"/>
    /// (Avalonia reports the animation's priority), so a slot written while it runs clears the property on release.
    /// </summary>
    public static object? ReadLocalValue(AvaloniaObject target, AvaloniaProperty property)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(property);
        if (property.IsDirect) return target.GetValue(property);
        var value = target.GetDiagnostic(property);
        return value.Priority == BindingPriority.LocalValue
            || (value.Priority == BindingPriority.Unset && target.IsSet(property)) // SetCurrentValue on an unset property
            ? value.Value
            : AvaloniaProperty.UnsetValue;
    }
}
