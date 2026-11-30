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
    /// are written, with the control; not on later renders.
    /// </summary>
    public Action<Control>? OnMountAction
    {
        get => _onMountAction.Value;
        init => _onMountAction = new(value);
    }

    /// <summary>
    /// Runs once when the element's control unmounts (<c>.OnUnmount(...)</c>), with the control, before its children
    /// unmount; the latest render's delegate is the one that runs.
    /// </summary>
    public Action<Control>? OnUnmountAction { get; init; }

    /// <summary>A value the record's equality ignores: two of them are always equal.</summary>
    private readonly struct NotCompared<T>(T? value) : IEquatable<NotCompared<T>> where T : class
    {
        public T? Value { get; } = value;
        public bool Equals(NotCompared<T> other) => true;
        public override bool Equals(object? obj) => obj is NotCompared<T>;
        public override int GetHashCode() => 0;
    }
}
