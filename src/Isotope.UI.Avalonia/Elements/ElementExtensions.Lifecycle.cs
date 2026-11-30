using Avalonia.Controls;
using Isotope.UI.Core;
using Isotope.UI.Input;

namespace Isotope.UI;

// Our own version (tier 3) of upstream's .Ref, .OnMount, .OnMountAdd, .OnUnmount and .OnUnmountAdd (#157), with Reactor's
// names (Avalonia has no counterpart) and Avalonia's Control for WinUI's FrameworkElement.

public static partial class ElementExtensions
{
    /// <summary>
    /// Points <paramref name="target"/> at this element's control while it is mounted, for imperative code: focus it with
    /// <see cref="FocusManager.Focus"/>, read its size, scroll it. Get the ref from <c>ctx.UseElementRef&lt;T&gt;()</c> or
    /// <c>ctx.UseElementFocus()</c>.
    /// </summary>
    /// <example><c>TextBox(text, setText).Ref(inputRef)</c></example>
    public static T Ref<T>(this T el, ElementRef target) where T : Element =>
        el.WithModifiers(m => m with { Ref = target });

    /// <summary>
    /// <see cref="Ref{T}(T, ElementRef)"/> with a typed ref, whose <c>Current</c> is the control as
    /// <typeparamref name="TControl"/>.
    /// </summary>
    public static T Ref<T, TControl>(this T el, ElementRef<TControl> target) where T : Element where TControl : Control =>
        el.WithModifiers(m => m with { Ref = target });

    /// <summary>
    /// Runs <paramref name="action"/> once, with the control, when the element's control mounts: after its children have
    /// mounted and its modifiers are written, not on later renders. For setup the element's members don't cover, such
    /// as subscribing to one of the control's events; undo it in <see cref="OnUnmount{T}"/>. It runs before the control is
    /// put in its parent, so the control isn't in a window yet: it can't take focus and has no size there.
    /// </summary>
    /// <example><c>Border(child).OnMount(c => c.SizeChanged += OnSize).OnUnmount(c => c.SizeChanged -= OnSize)</c></example>
    public static T OnMount<T>(this T el, Action<Control> action) where T : Element =>
        el.WithModifiers(m => m with { OnMountAction = action });

    /// <summary>
    /// <see cref="OnMount{T}"/> after the mount action the element already has, instead of in its place: the earlier one
    /// runs first.
    /// </summary>
    public static T OnMountAdd<T>(this T el, Action<Control> action) where T : Element
    {
        var existing = el.Modifiers?.OnMountAction;
        Action<Control> combined = existing is null ? action : c => { existing(c); action(c); };
        return el.WithModifiers(m => m with { OnMountAction = combined });
    }

    /// <summary>
    /// Runs <paramref name="action"/> once, with the control, when the element's control unmounts (removed from the tree,
    /// replaced by another kind of control, or its host disposed), before its children unmount; not on re-renders. The
    /// teardown half of <see cref="OnMount{T}"/>: the latest render's delegate is the one that runs.
    /// </summary>
    public static T OnUnmount<T>(this T el, Action<Control> action) where T : Element =>
        el.WithModifiers(m => m with { OnUnmountAction = action });

    /// <summary>
    /// <see cref="OnUnmount{T}"/> after the unmount action the element already has, instead of in its place: the earlier
    /// one runs first.
    /// </summary>
    public static T OnUnmountAdd<T>(this T el, Action<Control> action) where T : Element
    {
        var existing = el.Modifiers?.OnUnmountAction;
        Action<Control> combined = existing is null ? action : c => { existing(c); action(c); };
        return el.WithModifiers(m => m with { OnUnmountAction = combined });
    }
}
