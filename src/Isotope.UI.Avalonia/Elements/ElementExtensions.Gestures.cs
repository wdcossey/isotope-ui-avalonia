using Avalonia.Input;
using Isotope.UI.Core;
using Isotope.UI.Input;

namespace Isotope.UI;

// Our own version (tier 3) of upstream's gesture modifiers and key preview (#180; src/Reactor/Elements/ElementExtensions.cs,
// .OnPan, .OnPinch, .OnRotate, .OnPreviewKeyDown and .OnPreviewKeyUp), with upstream's shapes. Avalonia has no event by
// these names (a pan, pinch and rotation are gesture recognizers; key preview is a routing phase), so Reactor's names stay.
// Reactor's OnLongPress is .OnHolding (#172), and its mouse emulation .IsHoldWithMouseEnabled(), Avalonia's property.

public static partial class ElementExtensions
{
    /// <summary>
    /// Calls the handlers as a pointer pans over the element: the first pointer down (the mouse's main button, a touch or
    /// a pen) that moves past <paramref name="minimumDistance"/> and Avalonia's tap distance begins it
    /// (<paramref name="onBegan"/>, with <see cref="GesturePhase.Began"/>), each move after that is
    /// <paramref name="onChanged"/>, the release <paramref name="onEnded"/>, and a capture lost before then
    /// <paramref name="onCancelled"/>. <see cref="PanGesture.Translation"/> is the total since the pointer went down, along
    /// <paramref name="axis"/>, measured in the window, so a handler that moves the element (a dragged card) doesn't
    /// change it; the positions are in the element's coordinates. The pan captures the pointer, so it goes on outside the
    /// element, and marks its moves handled, so a scroll viewer around doesn't scroll with it. The latest render's
    /// handlers are the ones called.
    /// <para>Reactor's name: Avalonia has no pan event. Avalonia has no pan inertia either: <paramref name="withInertia"/>
    /// is accepted for Reactor's code and does nothing, and <see cref="PanGesture.IsInertial"/> is always false.</para>
    /// </summary>
    /// <example><c>Border(card).OnPan(onChanged: g =&gt; setDrag(g.Translation), onEnded: g =&gt; drop(g.Translation))</c></example>
    public static T OnPan<T>(this T el,
        Action<PanGesture> onChanged,
        Action<PanGesture>? onEnded = null,
        Action<PanGesture>? onBegan = null,
        Action<PanGesture>? onCancelled = null,
        double minimumDistance = 0.0,
        PanAxis axis = PanAxis.Both,
        bool withInertia = false) where T : Element =>
        el.WithModifiers(m => m with
        {
            Pan = new PanGestureConfig(onChanged)
            {
                OnBegan = onBegan,
                OnEnded = onEnded,
                OnCancelled = onCancelled,
                MinimumDistance = minimumDistance,
                Axis = axis,
                WithInertia = withInertia,
            },
        });

    /// <summary>
    /// Calls the handlers as two touch or pen contacts on the element pinch (Avalonia's <c>PinchGestureRecognizer</c>):
    /// the first change of their distance is <paramref name="onBegan"/> and <paramref name="onChanged"/>, the next ones
    /// <paramref name="onChanged"/>, and a contact going up (or lost) <paramref name="onEnded"/>.
    /// <see cref="PinchGesture.Scale"/> is the contacts' distance over theirs when the second came down. A mouse doesn't
    /// pinch. The latest render's handlers are the ones called.
    /// <para>Reactor's shape: Avalonia's event of this name, <c>Pinch</c>, gives a <c>PinchEventArgs</c> per change, from a
    /// recognizer the element adds to its control; this keeps Reactor's gesture, with its phases, built on it. Avalonia
    /// ends a pinch the same way whether a contact went up or was lost, so <paramref name="onCancelled"/> is never called;
    /// it has no inertia, so <paramref name="withInertia"/> does nothing.</para>
    /// </summary>
    /// <example><c>Image(photo).OnPinch(onChanged: g =&gt; setZoom(zoom * g.ScaleDelta))</c></example>
    public static T OnPinch<T>(this T el,
        Action<PinchGesture> onChanged,
        Action<PinchGesture>? onEnded = null,
        Action<PinchGesture>? onBegan = null,
        Action<PinchGesture>? onCancelled = null,
        bool withInertia = false) where T : Element =>
        el.WithModifiers(m => m with
        {
            Pinch = new PinchGestureConfig(onChanged)
            {
                OnBegan = onBegan,
                OnEnded = onEnded,
                OnCancelled = onCancelled,
                WithInertia = withInertia,
            },
        });

    /// <summary>
    /// Calls the handlers as two touch or pen contacts on the element turn (Avalonia's <c>PinchGestureRecognizer</c>,
    /// whose events carry the angle too): the first change is <paramref name="onBegan"/> and <paramref name="onChanged"/>,
    /// the next ones <paramref name="onChanged"/>, and a contact going up (or lost) <paramref name="onEnded"/>.
    /// <see cref="RotateGesture.Angle"/> is in degrees since the second contact came down, clockwise positive. A mouse
    /// doesn't rotate. The latest render's handlers are the ones called.
    /// <para>Reactor's name: Avalonia has no rotate event. <paramref name="onCancelled"/> is never called and
    /// <paramref name="withInertia"/> does nothing, as for <see cref="OnPinch{T}"/>.</para>
    /// </summary>
    public static T OnRotate<T>(this T el,
        Action<RotateGesture> onChanged,
        Action<RotateGesture>? onEnded = null,
        Action<RotateGesture>? onBegan = null,
        Action<RotateGesture>? onCancelled = null,
        bool withInertia = false) where T : Element =>
        el.WithModifiers(m => m with
        {
            Rotate = new RotateGestureConfig(onChanged)
            {
                OnBegan = onBegan,
                OnEnded = onEnded,
                OnCancelled = onCancelled,
                WithInertia = withInertia,
            },
        });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>KeyDown</c> in its tunnelling phase: from the window down to the
    /// focused control, so before the focused control (a text box) sees the key. Set <c>e.Handled</c> to keep the key from
    /// it. The latest render's handler is the one called.
    /// <para>Reactor's name: Avalonia has no <c>PreviewKeyDown</c> event; it is <c>KeyDown</c> with
    /// <c>RoutingStrategies.Tunnel</c>.</para>
    /// </summary>
    /// <example><c>TextBox(text, setText).OnPreviewKeyDown((_, e) =&gt; { if (e.Key == Key.Tab) { complete(); e.Handled = true; } })</c></example>
    public static T OnPreviewKeyDown<T>(this T el, Action<object, KeyEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPreviewKeyDown = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>KeyUp</c> in its tunnelling phase, before the focused control sees
    /// it. The latest render's handler is the one called.
    /// <para>Reactor's name: Avalonia has no <c>PreviewKeyUp</c> event; it is <c>KeyUp</c> with
    /// <c>RoutingStrategies.Tunnel</c>.</para>
    /// </summary>
    public static T OnPreviewKeyUp<T>(this T el, Action<object, KeyEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPreviewKeyUp = handler });

    /// <summary>
    /// Lets a mouse held still on the element hold, as a touch does: <see cref="OnHolding{T}"/> is then called for it
    /// (Avalonia's <c>InputElement.IsHoldWithMouseEnabled</c>, Reactor's <c>OnLongPress(enableMouseEmulation: true)</c>).
    /// Avalonia reads that property on the control the mouse presses, and doesn't pass it down, so here it holds for every
    /// control inside the element too, unless a control sets the property itself: <c>.IsHoldWithMouseEnabled(false)</c> on
    /// an element inside keeps its control out. The hold time is the platform's.
    /// </summary>
    /// <example><c>Border(card).IsHoldWithMouseEnabled().OnHolding((_, e) =&gt; showMenu())</c></example>
    public static T IsHoldWithMouseEnabled<T>(this T el, bool isHoldWithMouseEnabled = true) where T : Element =>
        el.WithModifiers(m => m with { IsHoldWithMouseEnabled = isHoldWithMouseEnabled });
}
