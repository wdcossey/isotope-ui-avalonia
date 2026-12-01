using Avalonia.Controls;
using Avalonia.Input;

namespace Isotope.UI.Core;

// The input-event modifiers (#172): upstream's declarative event handlers (ElementModifiers.OnPointerPressed and the rest,
// src/Reactor/Core/Element.cs), named after Avalonia's events and taking Avalonia's event args. As upstream's, a handler is
// compared by reference (ModifierEquality), so a render with a new closure isn't skipped and the control's one subscription
// dispatches to the latest render's handler; the reconciler subscribes and unsubscribes (Reconciler.InputEvents.cs). The
// handler's first argument is the element's control, as upstream's sender is.

public partial record ElementModifiers
{
    private readonly ByReference<Action<object, PointerPressedEventArgs>> _onPointerPressed;
    private readonly ByReference<Action<object, PointerReleasedEventArgs>> _onPointerReleased;
    private readonly ByReference<Action<object, PointerEventArgs>> _onPointerMoved;
    private readonly ByReference<Action<object, PointerEventArgs>> _onPointerEntered;
    private readonly ByReference<Action<object, PointerEventArgs>> _onPointerExited;
    private readonly ByReference<Action<object, PointerCaptureLostEventArgs>> _onPointerCaptureLost;
    private readonly ByReference<Action<object, PointerWheelEventArgs>> _onPointerWheelChanged;
    private readonly ByReference<Action<object, TappedEventArgs>> _onTapped;
    private readonly ByReference<Action<object, TappedEventArgs>> _onDoubleTapped;
    private readonly ByReference<Action<object, TappedEventArgs>> _onRightTapped;
    private readonly ByReference<Action<object, HoldingRoutedEventArgs>> _onHolding;
    private readonly ByReference<Action<object, KeyEventArgs>> _onKeyDown;
    private readonly ByReference<Action<object, KeyEventArgs>> _onKeyUp;
    private readonly ByReference<Action<object, TextInputEventArgs>> _onTextInput;
    private readonly ByReference<Action<object, FocusChangedEventArgs>> _onGotFocus;
    private readonly ByReference<Action<object, FocusChangedEventArgs>> _onLostFocus;
    private readonly ByReference<Action<object, SizeChangedEventArgs>> _onSizeChanged;

    /// <summary>Called on Avalonia's <c>PointerPressed</c> on the control or inside it (<c>.OnPointerPressed(...)</c>).</summary>
    public Action<object, PointerPressedEventArgs>? OnPointerPressed { get => _onPointerPressed.Value; init => _onPointerPressed = new(value); }

    /// <summary>Called on Avalonia's <c>PointerReleased</c> on the control or inside it (<c>.OnPointerReleased(...)</c>).</summary>
    public Action<object, PointerReleasedEventArgs>? OnPointerReleased { get => _onPointerReleased.Value; init => _onPointerReleased = new(value); }

    /// <summary>Called on Avalonia's <c>PointerMoved</c> on the control or inside it (<c>.OnPointerMoved(...)</c>).</summary>
    public Action<object, PointerEventArgs>? OnPointerMoved { get => _onPointerMoved.Value; init => _onPointerMoved = new(value); }

    /// <summary>Called on Avalonia's <c>PointerEntered</c>, when the pointer comes over the control (<c>.OnPointerEntered(...)</c>).</summary>
    public Action<object, PointerEventArgs>? OnPointerEntered { get => _onPointerEntered.Value; init => _onPointerEntered = new(value); }

    /// <summary>Called on Avalonia's <c>PointerExited</c>, when the pointer leaves the control (<c>.OnPointerExited(...)</c>).</summary>
    public Action<object, PointerEventArgs>? OnPointerExited { get => _onPointerExited.Value; init => _onPointerExited = new(value); }

    /// <summary>Called on Avalonia's <c>PointerCaptureLost</c> on the control or inside it (<c>.OnPointerCaptureLost(...)</c>).</summary>
    public Action<object, PointerCaptureLostEventArgs>? OnPointerCaptureLost { get => _onPointerCaptureLost.Value; init => _onPointerCaptureLost = new(value); }

    /// <summary>Called on Avalonia's <c>PointerWheelChanged</c> on the control or inside it (<c>.OnPointerWheelChanged(...)</c>).</summary>
    public Action<object, PointerWheelEventArgs>? OnPointerWheelChanged { get => _onPointerWheelChanged.Value; init => _onPointerWheelChanged = new(value); }

    /// <summary>
    /// Called on a left click on the control or inside it, but for a double-click's second, and on a touch or pen tap
    /// (<c>.OnTapped(...)</c>); see
    /// <see cref="Isotope.UI.ElementExtensions.OnTapped{T}"/> for how it differs from Avalonia's raw event.
    /// </summary>
    public Action<object, TappedEventArgs>? OnTapped { get => _onTapped.Value; init => _onTapped = new(value); }

    /// <summary>
    /// Called on the second press of a double-click on the control or inside it, and on a touch or pen double tap
    /// (<c>.OnDoubleTapped(...)</c>).
    /// </summary>
    public Action<object, TappedEventArgs>? OnDoubleTapped { get => _onDoubleTapped.Value; init => _onDoubleTapped = new(value); }

    /// <summary>
    /// Called on every right-click on the control or inside it, as WinUI's <c>RightTapped</c> is (<c>.OnRightTapped(...)</c>);
    /// see <see cref="Isotope.UI.ElementExtensions.OnRightTapped{T}"/> for how it differs from Avalonia's raw event.
    /// </summary>
    public Action<object, TappedEventArgs>? OnRightTapped { get => _onRightTapped.Value; init => _onRightTapped = new(value); }

    /// <summary>Called on Avalonia's <c>Holding</c> on the control or inside it (<c>.OnHolding(...)</c>).</summary>
    public Action<object, HoldingRoutedEventArgs>? OnHolding { get => _onHolding.Value; init => _onHolding = new(value); }

    /// <summary>Called on Avalonia's <c>KeyDown</c> on the control or inside it (<c>.OnKeyDown(...)</c>).</summary>
    public Action<object, KeyEventArgs>? OnKeyDown { get => _onKeyDown.Value; init => _onKeyDown = new(value); }

    /// <summary>Called on Avalonia's <c>KeyUp</c> on the control or inside it (<c>.OnKeyUp(...)</c>).</summary>
    public Action<object, KeyEventArgs>? OnKeyUp { get => _onKeyUp.Value; init => _onKeyUp = new(value); }

    /// <summary>
    /// Called on Avalonia's <c>TextInput</c> on the control or inside it, handled or not (<c>.OnTextInput(...)</c>).
    /// </summary>
    public Action<object, TextInputEventArgs>? OnTextInput { get => _onTextInput.Value; init => _onTextInput = new(value); }

    /// <summary>Called on Avalonia's <c>GotFocus</c> on the control or inside it (<c>.OnGotFocus(...)</c>).</summary>
    public Action<object, FocusChangedEventArgs>? OnGotFocus { get => _onGotFocus.Value; init => _onGotFocus = new(value); }

    /// <summary>Called on Avalonia's <c>LostFocus</c> on the control or inside it (<c>.OnLostFocus(...)</c>).</summary>
    public Action<object, FocusChangedEventArgs>? OnLostFocus { get => _onLostFocus.Value; init => _onLostFocus = new(value); }

    /// <summary>Called on Avalonia's <c>SizeChanged</c> of the control (<c>.OnSizeChanged(...)</c>).</summary>
    public Action<object, SizeChangedEventArgs>? OnSizeChanged { get => _onSizeChanged.Value; init => _onSizeChanged = new(value); }

    private readonly ByReference<Action<object, KeyEventArgs>> _onPreviewKeyDown;
    private readonly ByReference<Action<object, KeyEventArgs>> _onPreviewKeyUp;
    private readonly ByReference<Isotope.UI.Input.PanGestureConfig> _pan;
    private readonly ByReference<Isotope.UI.Input.PinchGestureConfig> _pinch;
    private readonly ByReference<Isotope.UI.Input.RotateGestureConfig> _rotate;

    /// <summary>
    /// Called on Avalonia's <c>KeyDown</c> in its tunnelling phase, before the focused control sees it
    /// (<c>.OnPreviewKeyDown(...)</c>, #180).
    /// </summary>
    public Action<object, KeyEventArgs>? OnPreviewKeyDown { get => _onPreviewKeyDown.Value; init => _onPreviewKeyDown = new(value); }

    /// <summary>
    /// Called on Avalonia's <c>KeyUp</c> in its tunnelling phase, before the focused control sees it
    /// (<c>.OnPreviewKeyUp(...)</c>, #180).
    /// </summary>
    public Action<object, KeyEventArgs>? OnPreviewKeyUp { get => _onPreviewKeyUp.Value; init => _onPreviewKeyUp = new(value); }

    /// <summary>The element's pan gesture (<c>.OnPan(...)</c>, #180); compared by reference, as a handler is.</summary>
    public Isotope.UI.Input.PanGestureConfig? Pan { get => _pan.Value; init => _pan = new(value); }

    /// <summary>The element's pinch gesture (<c>.OnPinch(...)</c>, #180); compared by reference, as a handler is.</summary>
    public Isotope.UI.Input.PinchGestureConfig? Pinch { get => _pinch.Value; init => _pinch = new(value); }

    /// <summary>The element's rotate gesture (<c>.OnRotate(...)</c>, #180); compared by reference, as a handler is.</summary>
    public Isotope.UI.Input.RotateGestureConfig? Rotate { get => _rotate.Value; init => _rotate = new(value); }

    /// <summary>
    /// Whether a mouse held still on the control or inside it holds (Avalonia's <c>InputElement.IsHoldWithMouseEnabled</c>,
    /// for every control the mouse presses inside the element; <c>.IsHoldWithMouseEnabled(...)</c>, #180).
    /// </summary>
    public bool? IsHoldWithMouseEnabled { get; init; }

    private readonly ByReference<Isotope.UI.Input.DragSourceConfig> _dragSource;
    private readonly ByReference<Isotope.UI.Input.DropTargetConfig> _dropTarget;

    /// <summary>The element's drag source (<c>.OnDragStart(...)</c>, #188); compared by reference, as a handler is.</summary>
    public Isotope.UI.Input.DragSourceConfig? DragSource { get => _dragSource.Value; init => _dragSource = new(value); }

    /// <summary>
    /// The element's drop target (<c>.OnDrop(...)</c>, <c>.OnDragEnter(...)</c>, …, #188); compared by reference, as a
    /// handler is.
    /// </summary>
    public Isotope.UI.Input.DropTargetConfig? DropTarget { get => _dropTarget.Value; init => _dropTarget = new(value); }

    /// <summary>Whether any input-event handler is set, or a gesture, a mouse hold, a drag source or a drop target.</summary>
    internal bool HasInputEventHandlers => DragSource is not null || DropTarget is not null ||
        HasPointerEventHandlers || OnKeyDown is not null || OnKeyUp is not null || OnTextInput is not null
        || OnGotFocus is not null || OnLostFocus is not null || OnSizeChanged is not null
        || OnPreviewKeyDown is not null || OnPreviewKeyUp is not null
        || Pan is not null || Pinch is not null || Rotate is not null || IsHoldWithMouseEnabled is true;

    /// <summary>Whether a pointer, tap or hold handler is set (upstream's HasAnyPointerHandler).</summary>
    internal bool HasPointerEventHandlers =>
        OnPointerPressed is not null || OnPointerReleased is not null || OnPointerMoved is not null
        || OnPointerEntered is not null || OnPointerExited is not null || OnPointerCaptureLost is not null
        || OnPointerWheelChanged is not null || OnTapped is not null || OnDoubleTapped is not null
        || OnRightTapped is not null || OnHolding is not null;
}
