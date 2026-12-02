using Avalonia;
using Avalonia.Animation.Easings;
using Isotope.UI.Core;

namespace Isotope.UI;

// Basic animation (#235): Reactor's transform modifiers and their transitions, with Avalonia's value types. The names are
// Reactor's, since Avalonia has no member of its own for them, except RenderTransformOrigin (Reactor's TransformOrigin).
// The reconciler writes a ScaleTransform, a RotateTransform and a TranslateTransform in one TransformGroup as the
// control's RenderTransform, and a transition as Avalonia's DoubleTransition (Reconciler.Animation.cs).

public static partial class ElementExtensions
{
    /// <summary>
    /// Scales the control by <paramref name="uniform"/> in both directions, around its centre (or
    /// <see cref="RenderTransformOrigin{T}"/>). Layout doesn't change: the control draws, and takes input, scaled.
    /// </summary>
    public static T Scale<T>(this T el, double uniform) where T : Element => el.Scale(uniform, uniform);

    /// <summary>Scales the control by <paramref name="x"/> across and <paramref name="y"/> down, around its centre.</summary>
    public static T Scale<T>(this T el, double x, double y) where T : Element =>
        el.WithModifiers(m => m with { Scale = new Vector(x, y) });

    /// <summary>Turns the control by <paramref name="degrees"/>, clockwise, around its centre (or its origin).</summary>
    public static T Rotation<T>(this T el, double degrees) where T : Element =>
        el.WithModifiers(m => m with { Rotation = degrees });

    /// <summary>
    /// Moves the control by <paramref name="x"/> and <paramref name="y"/> from where layout puts it, without moving
    /// anything else. Reactor's third value, z, is gone: Avalonia draws in 2D.
    /// </summary>
    public static T Translation<T>(this T el, double x, double y) where T : Element =>
        el.WithModifiers(m => m with { Translation = new Vector(x, y) });

    /// <summary>
    /// The pivot of <see cref="Scale{T}(T, double)"/> and <see cref="Rotation{T}"/> (Avalonia's <c>RenderTransformOrigin</c>,
    /// Reactor's <c>TransformOrigin</c>): <c>RelativePoint.TopLeft</c> for Reactor's default, the leading top corner, or
    /// <c>new RelativePoint(0.5, 1, RelativeUnit.Relative)</c> for the middle of the bottom edge. Without it, the centre.
    /// </summary>
    public static T RenderTransformOrigin<T>(this T el, RelativePoint origin) where T : Element =>
        el.WithModifiers(m => m with { RenderTransformOrigin = origin });

    /// <summary>
    /// Animates a change of the opacity in a later render over <paramref name="duration"/> (300 ms by default) along
    /// <paramref name="easing"/> (by default Reactor's curve, <c>new SplineEasing(0.8, 0, 0.2, 1)</c>). The first render
    /// shows its opacity at once. A Button keeps its theme's own transitions beside it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration"/> is negative.</exception>
    public static T OpacityTransition<T>(this T el, TimeSpan? duration = null, Easing? easing = null) where T : Element
    {
        var timing = TransitionTiming.Of(duration, easing);
        return el.WithModifiers(m => m with { Transitions = (m.Transitions ?? VisualTransitions.None) with { Opacity = timing } });
    }

    /// <summary>Animates a change of the scale, as <see cref="OpacityTransition{T}"/> does the opacity.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration"/> is negative.</exception>
    public static T ScaleTransition<T>(this T el, TimeSpan? duration = null, Easing? easing = null) where T : Element
    {
        var timing = TransitionTiming.Of(duration, easing);
        return el.WithModifiers(m => m with { Transitions = (m.Transitions ?? VisualTransitions.None) with { Scale = timing } });
    }

    /// <summary>Animates a change of the rotation, as <see cref="OpacityTransition{T}"/> does the opacity.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration"/> is negative.</exception>
    public static T RotationTransition<T>(this T el, TimeSpan? duration = null, Easing? easing = null) where T : Element
    {
        var timing = TransitionTiming.Of(duration, easing);
        return el.WithModifiers(m => m with { Transitions = (m.Transitions ?? VisualTransitions.None) with { Rotation = timing } });
    }

    /// <summary>Animates a change of the translation, as <see cref="OpacityTransition{T}"/> does the opacity.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration"/> is negative.</exception>
    public static T TranslationTransition<T>(this T el, TimeSpan? duration = null, Easing? easing = null) where T : Element
    {
        var timing = TransitionTiming.Of(duration, easing);
        return el.WithModifiers(m => m with { Transitions = (m.Transitions ?? VisualTransitions.None) with { Translation = timing } });
    }
}
