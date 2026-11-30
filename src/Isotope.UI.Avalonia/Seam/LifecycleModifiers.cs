using Avalonia.Controls;
using Isotope.UI.Input;

namespace Isotope.UI.Core;

// The ref and lifecycle modifiers (#157): upstream's Ref, OnMountAction and OnUnmountAction, with Avalonia's Control for
// WinUI's FrameworkElement. The reconciler applies them (Reconciler.Lifecycle.cs). Upstream's OnUpdateAction is internal
// there, used by its charts, and isn't here.

public partial record ElementModifiers
{
    /// <summary>
    /// The ref the reconciler writes this element's control into (<c>.Ref(...)</c>): set when the control mounts, moved
    /// to a replacement control, cleared when the control unmounts. On a stack, grid or wrap panel mounted inside a border
    /// for its padding, border or corners (<see cref="HasPanelChrome"/>), the ref holds the panel.
    /// </summary>
    public ElementRef? Ref { get; init; }

    // Not compared, as upstream's (ModifierEquality): it runs once, when the control mounts, so a later render's delegate
    // changes nothing, and comparing it would make an element whose render makes a new closure never skip.
    private readonly NotCompared<Action<Control>> _onMountAction;

    /// <summary>
    /// Runs once when the element's control mounts (<c>.OnMount(...)</c>), after its children have mounted and its modifiers
    /// are written, with the control; not on later renders. It runs before the control is put in its parent, so the
    /// control isn't in a window yet: it can't take focus and has no size there.
    /// </summary>
    public Action<Control>? OnMountAction
    {
        get => _onMountAction.Value;
        init => _onMountAction = new(value);
    }

    // Compared by reference, as upstream's: an update records the latest delegate, so a render with another instance
    // mustn't skip, or a later render that drops it wouldn't recognise the one recorded (record equality would call two
    // instances of one method on one target equal).
    private readonly ByReference<Action<Control>> _onUnmountAction;

    /// <summary>
    /// Runs once when the element's control unmounts (<c>.OnUnmount(...)</c>), with the control, before its children
    /// unmount; the latest render's delegate is the one that runs.
    /// </summary>
    public Action<Control>? OnUnmountAction
    {
        get => _onUnmountAction.Value;
        init => _onUnmountAction = new(value);
    }

    /// <summary>A value the record's equality ignores: two of them are always equal.</summary>
    private readonly struct NotCompared<T>(T? value) : IEquatable<NotCompared<T>> where T : class
    {
        public T? Value { get; } = value;
        public bool Equals(NotCompared<T> other) => true;
        public override bool Equals(object? obj) => obj is NotCompared<T>;
        public override int GetHashCode() => 0;
    }

    /// <summary>A value the record's equality compares by reference.</summary>
    private readonly struct ByReference<T>(T? value) : IEquatable<ByReference<T>> where T : class
    {
        public T? Value { get; } = value;
        public bool Equals(ByReference<T> other) => ReferenceEquals(Value, other.Value);
        public override bool Equals(object? obj) => obj is ByReference<T> other && Equals(other);
        public override int GetHashCode() => Value is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Value);
    }
}
