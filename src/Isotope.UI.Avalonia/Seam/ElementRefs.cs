using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;

// Our own version (tier 3) of upstream's src/Reactor/Input/FocusManager.cs (#157): element refs and imperative focus, with
// Reactor's names (they have no Avalonia counterpart) and Avalonia's types: a ref holds a Control, and focus takes Avalonia's
// NavigationMethod where WinUI's took a FocusState. Upstream's internal CurrentChanged event serves its reference edges
// (XYFocus*Ref, LabeledBy), which aren't on Avalonia yet, so it is left out.
namespace Isotope.UI.Input;

/// <summary>
/// A ref to a mounted control. The reconciler writes the control an element is mounted as into the ref given to that
/// element's <c>.Ref(...)</c> modifier, keeps it right when the control is replaced, and clears it when the control is
/// unmounted; <see cref="FocusManager.Focus"/> and other imperative code read it. Null until the element mounts.
/// </summary>
/// <remarks>
/// The same instance lasts across renders (<c>ctx.UseElementRef&lt;T&gt;()</c>, <c>ctx.UseElementFocus()</c>). A component's
/// effects run after its render and before its children mount, as upstream's do, so on a component's first render an
/// effect sees its own children's refs still null. <c>.OnMount(...)</c> sees the ref set, but runs before the control is
/// put in its parent, so the control can't take focus there yet: focus from an event handler, or with
/// <c>UseElementFocus</c>'s <c>RequestFocus</c>, which runs after the pass.
/// </remarks>
public sealed class ElementRef
{
    internal Control? _current;

    /// <summary>
    /// The control type an <see cref="ElementRef{T}"/> around this ref expects, so a debug build of the library fails
    /// loudly when the ref is attached to a control of another type.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal Type? ExpectedType { get; set; }

    /// <summary>The mounted control, or null before the element mounts and after it unmounts.</summary>
    public Control? Current => _current;

    internal void SetCurrent(Control? value) => _current = value;
}

/// <summary>
/// A typed <see cref="ElementRef"/>: <see cref="Current"/> is the mounted control as <typeparamref name="T"/>, so no cast
/// is needed. Create one with <c>ctx.UseElementRef&lt;T&gt;()</c> and attach it with <c>.Ref(typedRef)</c>.
/// </summary>
/// <typeparam name="T">The control type the ref is attached to (a <see cref="TextBox"/> for a <c>TextBox(...)</c>).</typeparam>
[DebuggerDisplay("ElementRef<{typeof(T).Name,nq}> Current={Current}")]
public sealed class ElementRef<T> where T : Control
{
    private readonly ElementRef _inner;

    internal ElementRef(ElementRef inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _inner.ExpectedType = typeof(T);
    }

    /// <summary>
    /// The mounted control as <typeparamref name="T"/>, or null before the element mounts, after it unmounts, or when the
    /// control isn't a <typeparamref name="T"/> (which a debug build of the library reports when the ref is attached).
    /// </summary>
    public T? Current => _inner.Current as T;

    /// <summary>The untyped ref inside.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal ElementRef Inner => _inner;

    /// <summary>The untyped ref inside, so a typed ref goes wherever an <see cref="ElementRef"/> does.</summary>
    public static implicit operator ElementRef(ElementRef<T> typed) =>
        typed?._inner ?? throw new ArgumentNullException(nameof(typed));

    /// <inheritdoc />
    public override string ToString() => $"ElementRef<{typeof(T).Name}>";
}

/// <summary>Creates typed refs outside a render; in a component, use <c>ctx.UseElementRef&lt;T&gt;()</c>.</summary>
public static class TypedElementRef
{
    /// <summary>A new typed ref, attached to nothing.</summary>
    public static ElementRef<T> Create<T>() where T : Control => new(new ElementRef());
}

/// <summary>
/// Imperative focus through an <see cref="ElementRef"/>, for when a focus order isn't enough: focus a text box from a
/// button, or move focus to a field that failed validation.
/// </summary>
/// <remarks>
/// <para>Two other namespaces have a <c>FocusManager</c>: <c>Isotope.UI.Hooks</c> (the field order <c>UseFocus</c> returns,
/// as Reactor has both) and Avalonia's <c>Avalonia.Input</c>. A file that imports one of them as well names this one
/// <c>Isotope.UI.Input.FocusManager</c>, or aliases it: <c>using FocusManager = Isotope.UI.Input.FocusManager;</c>.</para>
/// WinUI's <c>FocusState</c> is Avalonia's <see cref="NavigationMethod"/>: <c>Programmatic</c> is
/// <see cref="NavigationMethod.Unspecified"/> (the default), <c>Keyboard</c> is <see cref="NavigationMethod.Tab"/> (which
/// shows the focus rectangle) and <c>Pointer</c> is <see cref="NavigationMethod.Pointer"/>.
/// </remarks>
public static class FocusManager
{
    /// <summary>
    /// Focuses the ref's control. Call it on the UI thread: it doesn't dispatch. False when the ref has no control, or the control can't take focus: it
    /// isn't focusable (a text block, a panel), isn't enabled or visible, or isn't in a window.
    /// </summary>
    public static bool Focus(ElementRef target, NavigationMethod state = NavigationMethod.Unspecified)
    {
        if (target?._current is not { } control) return false;
        return control.Focus(state);
    }

    /// <summary>
    /// <see cref="Focus"/>, as a task. Avalonia moves focus synchronously, so the task has completed when it is returned,
    /// with <see cref="Focus"/>'s answer; upstream's waits for WinUI's asynchronous focus. Call it on the UI thread, as
    /// upstream's: it doesn't dispatch.
    /// </summary>
    public static Task<bool> FocusAsync(ElementRef target, NavigationMethod state = NavigationMethod.Unspecified)
        => Task.FromResult(Focus(target, state));
}
