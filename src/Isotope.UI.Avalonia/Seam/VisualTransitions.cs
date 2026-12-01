using Avalonia;
using Avalonia.Animation.Easings;

namespace Isotope.UI.Core;

// Basic animation (#235, spike L): the render transform channels and their transitions, as ElementModifiers members.
// The reconciler writes them (Reconciler.Animation.cs).

public partial record ElementModifiers
{
    /// <summary>
    /// The control's scale, x and y (<c>.Scale(...)</c>; Reactor's <c>Scale</c>), around its
    /// <see cref="RenderTransformOrigin"/>: a <c>ScaleTransform</c> in the control's <c>RenderTransform</c>.
    /// </summary>
    public Vector? Scale { get; init; }

    /// <summary>
    /// The control's rotation in degrees, clockwise (<c>.Rotation(...)</c>; Reactor's <c>Rotation</c>), around its
    /// <see cref="RenderTransformOrigin"/>: a <c>RotateTransform</c> in the control's <c>RenderTransform</c>.
    /// </summary>
    public double? Rotation { get; init; }

    /// <summary>
    /// The control's offset from where layout put it, x and y (<c>.Translation(...)</c>; Reactor's <c>Translation</c>,
    /// without its z): a <c>TranslateTransform</c> in the control's <c>RenderTransform</c>. Layout doesn't move.
    /// </summary>
    public Vector? Translation { get; init; }

    /// <summary>
    /// The pivot of <see cref="Scale"/> and <see cref="Rotation"/> (Avalonia's <c>RenderTransformOrigin</c>; Reactor's
    /// <c>TransformOrigin</c>). Unset, it is Avalonia's default, the centre.
    /// </summary>
    public RelativePoint? RenderTransformOrigin { get; init; }

    /// <summary>
    /// The transitions that animate <see cref="ElementModifiers.Opacity"/>, <see cref="Scale"/>, <see cref="Rotation"/>
    /// and <see cref="Translation"/> when a later render changes them (<c>.OpacityTransition()</c>,
    /// <c>.ScaleTransition()</c>…). Only the channels with a transition animate.
    /// </summary>
    public VisualTransitions? Transitions { get; init; }
}

/// <summary>
/// The transition of each animated channel of an element (#235): its opacity, scale, rotation and translation. A channel
/// without one changes at once. Equal declarations compare equal (their easings by value, <see cref="TransitionTiming"/>),
/// so a render that declares the same transitions again keeps the running ones.
/// </summary>
public sealed record VisualTransitions
{
    internal static readonly VisualTransitions None = new();

    /// <summary>The transition of the control's <c>Opacity</c>.</summary>
    public TransitionTiming? Opacity { get; init; }

    /// <summary>The transition of the scale, x and y.</summary>
    public TransitionTiming? Scale { get; init; }

    /// <summary>The transition of the rotation.</summary>
    public TransitionTiming? Rotation { get; init; }

    /// <summary>The transition of the translation, x and y.</summary>
    public TransitionTiming? Translation { get; init; }

    /// <summary>Whether any of the transform channels (scale, rotation, translation) has a transition.</summary>
    internal bool HasTransform => Scale is not null || Rotation is not null || Translation is not null;

    /// <summary><paramref name="outer"/>'s channels, with <paramref name="inner"/>'s set ones taking precedence.</summary>
    internal static VisualTransitions? Merge(VisualTransitions? outer, VisualTransitions? inner)
    {
        if (outer is null) return inner;
        if (inner is null) return outer;
        return new VisualTransitions
        {
            Opacity = inner.Opacity ?? outer.Opacity,
            Scale = inner.Scale ?? outer.Scale,
            Rotation = inner.Rotation ?? outer.Rotation,
            Translation = inner.Translation ?? outer.Translation,
        };
    }
}

/// <summary>
/// How a channel animates: its <paramref name="Duration"/>, not negative, and <paramref name="Easing"/> (Avalonia's
/// easings: <c>new CubicEaseOut()</c>, <c>new SplineEasing(...)</c>, <c>new SpringEasing(...)</c>…; null for Reactor's
/// curve, the one the modifiers give when it is left out).
/// </summary>
/// <remarks>
/// Two timings are equal when their durations are, and their easings are the same object, or Avalonia's
/// <see cref="SplineEasing"/> or <see cref="SpringEasing"/> with the same values, or the same type among Avalonia's
/// easings that take no values (<see cref="LinearEasing"/>, <see cref="CubicEaseOut"/>…). So an easing created in each
/// render keeps the running animation; an easing type of another library is compared by reference, and one created in
/// each render rebuilds the transition, which ends the running animation at its target.
/// </remarks>
public readonly record struct TransitionTiming(TimeSpan Duration, Easing? Easing)
{
    /// <summary>How long the transition runs.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The duration is negative.</exception>
    public TimeSpan Duration { get; init; } = Duration >= TimeSpan.Zero ? Duration
        : throw new ArgumentOutOfRangeException(nameof(Duration), Duration, "A transition's duration can't be negative.");

    /// <summary>Reactor's default duration for a transition: 300 ms.</summary>
    internal static readonly TimeSpan DefaultDuration = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Reactor's default curve for a transition, the cubic bezier (0.8, 0, 0.2, 1) that upstream measured WinUI's
    /// transitions to follow: a slow start, a fast middle and a slow end.
    /// </summary>
    internal static SplineEasing DefaultEasing() => new(0.8, 0, 0.2, 1);

    /// <summary>A timing with Reactor's defaults for what is null.</summary>
    internal static TransitionTiming Of(TimeSpan? duration, Easing? easing)
    {
        if (duration is { } d && d < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration), d, "A transition's duration can't be negative.");
        return new TransitionTiming(duration ?? DefaultDuration, easing ?? DefaultEasing());
    }

    public bool Equals(TransitionTiming other) => Duration == other.Duration && EasingEquals(Easing, other.Easing);

    public override int GetHashCode() => HashCode.Combine(Duration, Easing?.GetType());

    internal static bool EasingEquals(Easing? a, Easing? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.GetType() != b.GetType()) return false;
        return (a, b) switch
        {
            (SplineEasing x, SplineEasing y) when a.GetType() == typeof(SplineEasing)
                => x.X1 == y.X1 && x.Y1 == y.Y1 && x.X2 == y.X2 && x.Y2 == y.Y2,
            (SpringEasing x, SpringEasing y) when a.GetType() == typeof(SpringEasing)
                => x.Mass == y.Mass && x.Stiffness == y.Stiffness && x.Damping == y.Damping && x.InitialVelocity == y.InitialVelocity,
            _ => IsParameterless(a.GetType()),
        };
    }

    // Avalonia's own easings other than the spline and the spring take no values (Avalonia 12.1): two of one type behave
    // the same. A type derived from one, or another library's, may hold values: compared by reference.
    private static readonly HashSet<Type> s_parameterless =
    [
        typeof(LinearEasing),
        typeof(BackEaseIn), typeof(BackEaseInOut), typeof(BackEaseOut),
        typeof(BounceEaseIn), typeof(BounceEaseInOut), typeof(BounceEaseOut),
        typeof(CircularEaseIn), typeof(CircularEaseInOut), typeof(CircularEaseOut),
        typeof(CubicEaseIn), typeof(CubicEaseInOut), typeof(CubicEaseOut),
        typeof(ElasticEaseIn), typeof(ElasticEaseInOut), typeof(ElasticEaseOut),
        typeof(ExponentialEaseIn), typeof(ExponentialEaseInOut), typeof(ExponentialEaseOut),
        typeof(QuadraticEaseIn), typeof(QuadraticEaseInOut), typeof(QuadraticEaseOut),
        typeof(QuarticEaseIn), typeof(QuarticEaseInOut), typeof(QuarticEaseOut),
        typeof(QuinticEaseIn), typeof(QuinticEaseInOut), typeof(QuinticEaseOut),
        typeof(SineEaseIn), typeof(SineEaseInOut), typeof(SineEaseOut),
    ];

    private static bool IsParameterless(Type type) => s_parameterless.Contains(type);
}
