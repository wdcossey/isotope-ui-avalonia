using Avalonia;

namespace Isotope.UI.Input;

// Our own version (tier 3) of upstream's gesture types (#180; src/Reactor/Input/Gestures.cs and GestureConfigs.cs), with
// upstream's names and Avalonia's Point for WinUI's. The reconciler recognizes the gestures (Reconciler.Gestures.cs): a
// pan from a pointer's own moves, a pinch and a rotation from Avalonia's PinchGestureRecognizer. Avalonia has no inertia
// for them, so IsInertial is always false.

/// <summary>
/// Phase of a continuous gesture (pan, pinch, rotate). <see cref="Began"/> comes exactly once at the start,
/// <see cref="Changed"/> zero or more times as the gesture goes on, then <see cref="Ended"/> or <see cref="Cancelled"/>
/// exactly once.
/// </summary>
public enum GesturePhase
{
    /// <summary>The gesture has just been recognized.</summary>
    Began,
    /// <summary>The gesture is in progress.</summary>
    Changed,
    /// <summary>The gesture completed normally.</summary>
    Ended,
    /// <summary>The gesture was cancelled (the pointer's capture was lost).</summary>
    Cancelled,
}

/// <summary>The translation axes <c>.OnPan</c> tracks.</summary>
public enum PanAxis
{
    /// <summary>Horizontal and vertical.</summary>
    Both,
    /// <summary>Horizontal (X) only: the vertical part of a move is ignored.</summary>
    Horizontal,
    /// <summary>Vertical (Y) only: the horizontal part of a move is ignored.</summary>
    Vertical,
}

/// <summary>A pan gesture update, in the element's own coordinates.</summary>
/// <param name="Translation">Total translation since the pointer went down (along the pan's axis), measured in the window, so a handler that moves the element doesn't change it.</param>
/// <param name="Delta">Translation since the last update (zero on <see cref="GesturePhase.Began"/> and <see cref="GesturePhase.Ended"/>).</param>
/// <param name="Velocity">Velocity of the last move, in device-independent pixels per second.</param>
/// <param name="Position">Current pointer position.</param>
/// <param name="StartPosition">Pointer position when it went down.</param>
/// <param name="Phase">Current gesture phase.</param>
/// <param name="IsInertial">Always false: Avalonia has no pan inertia.</param>
public readonly record struct PanGesture(
    Point Translation,
    Point Delta,
    Point Velocity,
    Point Position,
    Point StartPosition,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>A pinch (scale) gesture update.</summary>
/// <param name="Scale">Scale relative to 1.0 when the gesture began: the distance between the two contacts over theirs then.</param>
/// <param name="ScaleDelta">Scale change since the last update, as a ratio (1.0 is no change).</param>
/// <param name="Center">The point between the two contacts when the gesture began, in the element's coordinates.</param>
/// <param name="Phase">Current gesture phase.</param>
/// <param name="IsInertial">Always false: Avalonia has no pinch inertia.</param>
public readonly record struct PinchGesture(
    double Scale,
    double ScaleDelta,
    Point Center,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>A rotate gesture update.</summary>
/// <param name="Angle">Rotation in degrees since the gesture began, clockwise positive.</param>
/// <param name="AngleDelta">Rotation since the last update, in degrees, clockwise positive.</param>
/// <param name="Center">The point between the two contacts when the gesture began, in the element's coordinates.</param>
/// <param name="Phase">Current gesture phase.</param>
/// <param name="IsInertial">Always false: Avalonia has no rotation inertia.</param>
public readonly record struct RotateGesture(
    double Angle,
    double AngleDelta,
    Point Center,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>The configuration of an element's <c>.OnPan</c> (<see cref="Core.ElementModifiers.Pan"/>).</summary>
/// <param name="OnChanged">Called on each move once the pan has begun.</param>
public sealed record PanGestureConfig(Action<PanGesture> OnChanged)
{
    /// <summary>Called once the pointer has moved <see cref="MinimumDistance"/> (and the tap distance), before the first Changed.</summary>
    public Action<PanGesture>? OnBegan { get; init; }

    /// <summary>Called when the pointer goes up after the pan began.</summary>
    public Action<PanGesture>? OnEnded { get; init; }

    /// <summary>Called when the pointer's capture is lost after the pan began. A pan that never began calls nothing.</summary>
    public Action<PanGesture>? OnCancelled { get; init; }

    /// <summary>
    /// The translation, in device-independent pixels, before the pan begins. Avalonia's tap distance is the least: a
    /// shorter move is still a tap.
    /// </summary>
    public double MinimumDistance { get; init; }

    /// <summary>The axes the pan tracks.</summary>
    public PanAxis Axis { get; init; } = PanAxis.Both;

    /// <summary>Accepted for Reactor's code: Avalonia has no pan inertia, so the pan ends when the pointer goes up.</summary>
    public bool WithInertia { get; init; }
}

/// <summary>The configuration of an element's <c>.OnPinch</c> (<see cref="Core.ElementModifiers.Pinch"/>).</summary>
/// <param name="OnChanged">Called on each change of the two contacts' distance once the pinch has begun.</param>
public sealed record PinchGestureConfig(Action<PinchGesture> OnChanged)
{
    /// <summary>Called once, when the second contact first moves, before the first Changed.</summary>
    public Action<PinchGesture>? OnBegan { get; init; }

    /// <summary>Called when one of the two contacts goes up or loses its capture.</summary>
    public Action<PinchGesture>? OnEnded { get; init; }

    /// <summary>Never called: Avalonia's pinch recognizer ends a pinch the same way whether a contact went up or was lost.</summary>
    public Action<PinchGesture>? OnCancelled { get; init; }

    /// <summary>Accepted for Reactor's code: Avalonia has no pinch inertia.</summary>
    public bool WithInertia { get; init; }
}

/// <summary>The configuration of an element's <c>.OnRotate</c> (<see cref="Core.ElementModifiers.Rotate"/>).</summary>
/// <param name="OnChanged">Called on each change of the two contacts' angle once the rotation has begun.</param>
public sealed record RotateGestureConfig(Action<RotateGesture> OnChanged)
{
    /// <summary>Called once, when the second contact first moves, before the first Changed.</summary>
    public Action<RotateGesture>? OnBegan { get; init; }

    /// <summary>Called when one of the two contacts goes up or loses its capture.</summary>
    public Action<RotateGesture>? OnEnded { get; init; }

    /// <summary>Never called: Avalonia's pinch recognizer ends a gesture the same way whether a contact went up or was lost.</summary>
    public Action<RotateGesture>? OnCancelled { get; init; }

    /// <summary>Accepted for Reactor's code: Avalonia has no rotation inertia.</summary>
    public bool WithInertia { get; init; }
}
