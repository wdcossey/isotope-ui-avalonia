using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Isotope.UI.Core.Diagnostics;

namespace Isotope.UI.Core;

// Reconciler partial: the input-event modifiers (#172), our version of upstream's ModifierEvents.ApplyEventHandlers and its
// Ensure*Subscribed trampolines (src/Reactor/Core/ModifierEvents.cs). As upstream's: each event a control has a handler for
// is subscribed once, by a trampoline that calls the latest render's handler, so a render with a new closure only swaps the
// delegate. Unlike upstream's, which keeps its trampolines for the control's lifetime (WinUI's event subscriptions cost a
// COM call), a handler the element drops is unsubscribed, and so is every handler when the control unmounts.
public sealed partial class Reconciler
{
    /// <summary>
    /// Points the control's input-event subscriptions at the element's handlers: subscribes an event that gets one,
    /// unsubscribes one that lost it, and swaps the delegate of one that keeps it.
    /// </summary>
    private void ApplyInputEventModifiers(UIElement control, ElementModifiers? newM)
    {
        var state = control.GetValue(ReactorAttached.StateProperty);
        if (state?.InputEvents is null && newM is not { HasInputEventHandlers: true }) return;
        state ??= GetOrCreateReactorState(control);
        // Subscribed on the control in the slot, so a panel's chrome border (#49), which holds its background, padding and
        // border, takes input as the panel would; the handler's sender is the element's own control, the panel, as its ref is.
        var events = state.InputEvents ??= new InputEventHandlers(control);
        // The reconciler that last wrote them owns them: another one's unmount of this control (a control kept by the app
        // and mounted by another reconciler) leaves them, as it leaves the .OnUnmount it didn't record.
        events.Owner = this;
        events.Sender = HandlerControl(control);
        events.Apply(newM);
        if (!events.HasSubscriptions) state.InputEvents = null;
        // As upstream's: a shape with no fill isn't hit inside, so one with a pointer handler gets a transparent fill. It
        // stays when the handler goes, as upstream's does.
        if (control is Avalonia.Controls.Shapes.Shape { Fill: null } shape && newM is { HasPointerEventHandlers: true })
            shape.Fill = Avalonia.Media.Brushes.Transparent;
    }

    /// <summary>The unmount half: unsubscribes every input event the control's element had a handler for.</summary>
    private void ReleaseInputEventModifiers(UIElement control)
    {
        if (control.GetValue(ReactorAttached.StateProperty) is not { InputEvents: { } events } state) return;
        if (!ReferenceEquals(events.Owner, this)) return;
        state.InputEvents = null;
        events.Apply(null);
    }
}

/// <summary>
/// A control's input-event subscriptions (#172): one trampoline per event with a handler, which calls the latest render's
/// handler (upstream's ModifierEventHandlerState).
/// </summary>
internal sealed class InputEventHandlers(Control target)
{
    /// <summary>The control the events are subscribed on.</summary>
    internal Control Target { get; } = target;

    /// <summary>The handlers' first argument: the element's own control.</summary>
    internal object Sender = target;

    /// <summary>The reconciler that last applied the handlers, the only one whose unmount releases them.</summary>
    internal object? Owner;

    /// <summary>How many times an event was subscribed on the control, over its lifetime (for tests).</summary>
    internal int SubscribeCount;

    private Slot<PointerPressedEventArgs>? _pointerPressed;
    private Slot<PointerReleasedEventArgs>? _pointerReleased;
    private Slot<PointerEventArgs>? _pointerMoved;
    private Slot<PointerEventArgs>? _pointerEntered;
    private Slot<PointerEventArgs>? _pointerExited;
    private Slot<PointerCaptureLostEventArgs>? _pointerCaptureLost;
    private Slot<PointerWheelEventArgs>? _pointerWheelChanged;
    private TapSlot? _taps;
    private RightTapSlot? _rightTapped;
    private Slot<HoldingRoutedEventArgs>? _holding;
    private Slot<KeyEventArgs>? _keyDown;
    private Slot<KeyEventArgs>? _keyUp;
    private Slot<TextInputEventArgs>? _textInput;
    private Slot<FocusChangedEventArgs>? _gotFocus;
    private Slot<FocusChangedEventArgs>? _lostFocus;
    private Slot<SizeChangedEventArgs>? _sizeChanged;

    /// <summary>Whether any event is subscribed.</summary>
    internal bool HasSubscriptions { get; private set; }

    /// <summary>Points each event's subscription at <paramref name="m"/>'s handler; null unsubscribes them all.</summary>
    internal void Apply(ElementModifiers? m)
    {
        var any = false;
        any |= Bind(ref _pointerPressed, InputElement.PointerPressedEvent, m?.OnPointerPressed);
        any |= Bind(ref _pointerReleased, InputElement.PointerReleasedEvent, m?.OnPointerReleased);
        any |= Bind(ref _pointerMoved, InputElement.PointerMovedEvent, m?.OnPointerMoved);
        any |= Bind(ref _pointerEntered, InputElement.PointerEnteredEvent, m?.OnPointerEntered);
        any |= Bind(ref _pointerExited, InputElement.PointerExitedEvent, m?.OnPointerExited);
        any |= Bind(ref _pointerCaptureLost, InputElement.PointerCaptureLostEvent, m?.OnPointerCaptureLost);
        any |= Bind(ref _pointerWheelChanged, InputElement.PointerWheelChangedEvent, m?.OnPointerWheelChanged);
        if (m?.OnTapped is not null || m?.OnDoubleTapped is not null) (_taps ??= new TapSlot(this)).Set(m.OnTapped, m.OnDoubleTapped);
        else _taps?.Unsubscribe();
        any |= m?.OnTapped is not null || m?.OnDoubleTapped is not null;
        if (m?.OnRightTapped is { } rightTapped) (_rightTapped ??= new RightTapSlot(this)).Set(rightTapped);
        else _rightTapped?.Unsubscribe();
        any |= m?.OnRightTapped is not null;
        any |= Bind(ref _holding, InputElement.HoldingEvent, m?.OnHolding);
        any |= Bind(ref _keyDown, InputElement.KeyDownEvent, m?.OnKeyDown);
        any |= Bind(ref _keyUp, InputElement.KeyUpEvent, m?.OnKeyUp);
        // #181: text input a control handled too (a text box takes its own), as WinUI's CharacterReceived reaches it.
        any |= Bind(ref _textInput, InputElement.TextInputEvent, m?.OnTextInput, handledEventsToo: true);
        any |= Bind(ref _gotFocus, InputElement.GotFocusEvent, m?.OnGotFocus);
        any |= Bind(ref _lostFocus, InputElement.LostFocusEvent, m?.OnLostFocus);
        any |= Bind(ref _sizeChanged, Control.SizeChangedEvent, m?.OnSizeChanged);
        HasSubscriptions = any;
    }

    private bool Bind<TArgs>(ref Slot<TArgs>? slot, RoutedEvent<TArgs> routedEvent, Action<object, TArgs>? handler,
        bool handledEventsToo = false) where TArgs : RoutedEventArgs
    {
        if (handler is null)
        {
            slot?.Unsubscribe();
            return false;
        }
        (slot ??= new Slot<TArgs>(this, routedEvent, handledEventsToo)).Set(handler);
        return true;
    }

    /// <summary>Subscribes <paramref name="handler"/> to <paramref name="routedEvent"/> on the control.</summary>
    private void Subscribe<TArgs>(RoutedEvent<TArgs> routedEvent, EventHandler<TArgs> handler, bool handledEventsToo = false)
        where TArgs : RoutedEventArgs
    {
        // As a CLR event's += does (Direct | Bubble), unless asked for handled events too.
        Target.AddHandler(routedEvent, handler, RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo);
        SubscribeCount++;
        ReactorEventSource.Log.EventTrampolineAttached(routedEvent.Name, Target.GetType().Name);
    }

    /// <summary>One event's trampoline and the latest handler it calls.</summary>
    private sealed class Slot<TArgs>(InputEventHandlers owner, RoutedEvent<TArgs> routedEvent, bool handledEventsToo)
        where TArgs : RoutedEventArgs
    {
        private static readonly object s_marker = new();
        private Action<object, TArgs>? _current;
        private EventHandler<TArgs>? _trampoline;

        // Events an element's handler handled, when the slot sees handled events too (#181, text input): they stop the
        // handlers of the elements around it, as an unhandled routed event's Handled would.
        private static readonly ConditionalWeakTable<TArgs, object> s_handledByHandler = new();

        public void Set(Action<object, TArgs> handler)
        {
            _current = handler;
            if (_trampoline is not null) return;
            _trampoline = (_, e) =>
            {
                if (_current is not { } current) return;
                ReactorEventSource.Log.EventTrampolineDispatch(routedEvent.Name);
                if (!handledEventsToo)
                {
                    current(owner.Sender, e);
                    return;
                }
                if (s_handledByHandler.TryGetValue(e, out _)) return;
                // Handled by a control (a text box takes its text): the handler sees it unhandled, and what it sets is its own.
                var byControl = e.Handled;
                e.Handled = false;
                try
                {
                    current(owner.Sender, e);
                }
                finally
                {
                    if (e.Handled) s_handledByHandler.AddOrUpdate(e, s_marker);
                    e.Handled |= byControl;
                }
            };
            owner.Subscribe(routedEvent, _trampoline, handledEventsToo);
        }

        public void Unsubscribe()
        {
            _current = null;
            if (_trampoline is null) return;
            owner.Target.RemoveHandler(routedEvent, _trampoline);
            _trampoline = null;
        }
    }

    /// <summary>
    /// <c>OnTapped</c> and <c>OnDoubleTapped</c> for a mouse (#181): a tap on each left click, and a double tap on the
    /// second press of a double-click, each click recognised against its own press. Avalonia's own recognizer measures a
    /// second click inside the double-click time against the first press, so when the first click replaced the control
    /// under the pointer (a click that re-renders it), it raises neither Tapped nor DoubleTapped for the second; and it
    /// raises no Tapped for the second click of a double-click. Here a double-click is a tap, a double tap, and a tap, in
    /// that order, on whatever the clicks land on inside the element. Touch and pen keep Avalonia's Tapped and DoubleTapped.
    /// As the right tap's, the events are shared by the elements nested in one another: a handled one stops the
    /// OnTapped or OnDoubleTapped handlers of the elements around it.
    /// </summary>
    private sealed class TapSlot(InputEventHandlers owner)
    {
        // One recognised tap per release and one double tap per press, shared by every element on the route.
        private static readonly ConditionalWeakTable<PointerReleasedEventArgs, TappedEventArgs> s_taps = new();
        private static readonly ConditionalWeakTable<PointerPressedEventArgs, TappedEventArgs> s_doubleTaps = new();

        private Action<object, TappedEventArgs>? _tapped, _doubleTapped;
        private EventHandler<PointerPressedEventArgs>? _pressed;
        private EventHandler<PointerReleasedEventArgs>? _released;
        private EventHandler<TappedEventArgs>? _avaloniaTapped, _avaloniaDoubleTapped;
        private EventHandler<HoldingRoutedEventArgs>? _holding;
        private IPointer? _pressPointer;
        private Point _pressPoint;
        // Whether the current left press became a hold (a mouse hold, where the control allows one): its release is no tap.
        private bool _held;
        // The last mouse press this element saw, any button (for a double tap), and the last press and release it decided,
        // with the tap or double tap it raised for them, whose Handled Avalonia's own event for them takes.
        private (IPointer Pointer, int ClickCount, ulong Timestamp, bool Left)? _lastPress;
        private (IPointer Pointer, ulong Timestamp, TappedEventArgs? Raised)? _decidedPress, _decidedRelease;

        public void Set(Action<object, TappedEventArgs>? tapped, Action<object, TappedEventArgs>? doubleTapped)
        {
            _tapped = tapped;
            _doubleTapped = doubleTapped;
            if (_pressed is not null) return;
            _pressed = OnPressed;
            _released = OnReleased;
            _avaloniaTapped = OnAvaloniaTapped;
            _avaloniaDoubleTapped = OnAvaloniaDoubleTapped;
            _holding = OnHolding;
            // Handled presses, releases and holds too, as Avalonia's recognizer sees them.
            owner.Subscribe(InputElement.PointerPressedEvent, _pressed, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerReleasedEvent, _released, handledEventsToo: true);
            owner.Subscribe(InputElement.TappedEvent, _avaloniaTapped);
            owner.Subscribe(InputElement.DoubleTappedEvent, _avaloniaDoubleTapped);
            owner.Subscribe(InputElement.HoldingEvent, _holding, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            _tapped = _doubleTapped = null;
            _pressPointer = null;
            _lastPress = null;
            _held = false;
            _decidedPress = _decidedRelease = null;
            if (_pressed is null) return;
            owner.Target.RemoveHandler(InputElement.PointerPressedEvent, _pressed);
            owner.Target.RemoveHandler(InputElement.PointerReleasedEvent, _released!);
            owner.Target.RemoveHandler(InputElement.TappedEvent, _avaloniaTapped!);
            owner.Target.RemoveHandler(InputElement.DoubleTappedEvent, _avaloniaDoubleTapped!);
            owner.Target.RemoveHandler(InputElement.HoldingEvent, _holding!);
            _pressed = null;
            _released = null;
            _avaloniaTapped = _avaloniaDoubleTapped = null;
            _holding = null;
        }

        private void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Pointer.Type != PointerType.Mouse) return;
            var left = e.GetCurrentPoint(null).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed;
            var last = _lastPress;
            _lastPress = (e.Pointer, e.ClickCount, e.Timestamp, left);
            if (!left) return;
            _pressPointer = e.Pointer;
            _pressPoint = e.GetPosition(null);
            _held = false;
            // The second press of a double-click (Avalonia's click count): the press before it, which this element saw,
            // was the first, a left press inside the double-click time. One whose first press it didn't see (the handler
            // came with a render in between) is left to Avalonia's DoubleTapped.
            var doubleClickTime = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(owner.Target)?.GetDoubleTapTime(e.Pointer.Type)
                ?? TimeSpan.FromMilliseconds(500);
            var second = e.ClickCount % 2 == 0 && last is { Left: true } first && ReferenceEquals(first.Pointer, e.Pointer)
                && first.ClickCount == e.ClickCount - 1 && e.Timestamp - first.Timestamp <= (ulong)doubleClickTime.TotalMilliseconds;
            if (!second)
            {
                if (e.ClickCount % 2 == 1) _decidedPress = (e.Pointer, e.Timestamp, null);
                return;
            }
            var doubleTap = s_doubleTaps.GetValue(e, static p => new TappedEventArgs(InputElement.DoubleTappedEvent, p) { Source = p.Source });
            _decidedPress = (e.Pointer, e.Timestamp, doubleTap);
            if (doubleTap.Handled || _doubleTapped is not { } handler) return;
            ReactorEventSource.Log.EventTrampolineDispatch(InputElement.DoubleTappedEvent.Name);
            handler(owner.Sender, doubleTap);
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (e.Pointer.Type != PointerType.Mouse || e.InitialPressMouseButton != MouseButton.Left) return;
            var pressed = _pressPointer;
            _pressPointer = null;
            // A release whose press this didn't see (the handler came with a render in between) is left to Avalonia's Tapped.
            if (!ReferenceEquals(pressed, e.Pointer)) return;
            _decidedRelease = (e.Pointer, e.Timestamp, null);
            // A press that became a hold ends the hold, not in a tap, as Avalonia's.
            if (_held) return;
            // Avalonia's tap distance: a release that moved further from its press is a drag, not a tap.
            var tapSize = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(owner.Target)?.GetTapSize(e.Pointer.Type) ?? new Size(4, 4);
            var tapRect = new Rect(_pressPoint, default(Size)).Inflate(new Thickness(tapSize.Width, tapSize.Height));
            if (!tapRect.ContainsExclusive(e.GetPosition(null))) return;
            var tap = s_taps.GetValue(e, static r => new TappedEventArgs(InputElement.TappedEvent, r) { Source = r.Source });
            _decidedRelease = (e.Pointer, e.Timestamp, tap);
            if (tap.Handled || _tapped is not { } handler) return;
            ReactorEventSource.Log.EventTrampolineDispatch(InputElement.TappedEvent.Name);
            handler(owner.Sender, tap);
        }

        private void OnHolding(object? sender, HoldingRoutedEventArgs e)
        {
            if (e.PointerType == PointerType.Mouse && e.HoldingState == HoldingState.Started) _held = true;
        }

        private void OnAvaloniaTapped(object? sender, TappedEventArgs e)
        {
            // A mouse release decided above, tap or drag; a touch or pen tap is Avalonia's. A tap handled here is handled
            // for Avalonia's event too, so the controls around that handle Avalonia's own don't see it either.
            if (_decidedRelease is { } d && ReferenceEquals(d.Pointer, e.Pointer) && d.Timestamp == e.Timestamp)
            {
                if (d.Raised is { Handled: true }) e.Handled = true;
                return;
            }
            if (_tapped is not { } handler) return;
            ReactorEventSource.Log.EventTrampolineDispatch(InputElement.TappedEvent.Name);
            handler(owner.Sender, e);
        }

        private void OnAvaloniaDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (_decidedPress is { } d && ReferenceEquals(d.Pointer, e.Pointer) && d.Timestamp == e.Timestamp)
            {
                if (d.Raised is { Handled: true }) e.Handled = true;
                return;
            }
            if (_doubleTapped is not { } handler) return;
            ReactorEventSource.Log.EventTrampolineDispatch(InputElement.DoubleTappedEvent.Name);
            handler(owner.Sender, e);
        }
    }

    /// <summary>
    /// <c>OnRightTapped</c>: a right-button press and release over the control, on every click, as WinUI raises
    /// <c>RightTapped</c>. Avalonia's own gesture recognizer doesn't raise it for a second click inside the double-click
    /// time when the control under the pointer changed since the first (a click that re-renders it), or when the pointer
    /// moved past the tap distance from the first press: it measures a second click against the first. So a right-button
    /// release is recognised here, against its own press; Avalonia's <c>RightTapped</c> is still taken for what isn't a
    /// right-button release (the end of a touch or pen hold). Elements nested in one another share one event per click: a
    /// handler that marks it handled stops the OnRightTapped handlers of the elements around it. A control inside that
    /// handles Avalonia's own RightTapped can't stop a right-click's: Avalonia raises that after the release's route.
    /// </summary>
    private sealed class RightTapSlot(InputEventHandlers owner)
    {
        // One recognised right tap per release, shared by every element on the release's route.
        private static readonly ConditionalWeakTable<PointerReleasedEventArgs, TappedEventArgs> s_taps = new();

        private Action<object, TappedEventArgs>? _current;
        private EventHandler<PointerPressedEventArgs>? _pressed;
        private EventHandler<PointerReleasedEventArgs>? _released;
        private EventHandler<TappedEventArgs>? _rightTapped;
        private IPointer? _pressPointer;
        private Point _pressPoint;
        private (IPointer Pointer, ulong Timestamp)? _lastRightRelease;

        public void Set(Action<object, TappedEventArgs> handler)
        {
            _current = handler;
            if (_pressed is not null) return;
            _pressed = OnPressed;
            _released = OnReleased;
            _rightTapped = OnAvaloniaRightTapped;
            // Handled presses and releases too, as Avalonia's recognizer sees them: a control inside that handles its
            // press (a button) still gets its right-tap.
            owner.Subscribe(InputElement.PointerPressedEvent, _pressed, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerReleasedEvent, _released, handledEventsToo: true);
            owner.Subscribe(InputElement.RightTappedEvent, _rightTapped);
        }

        public void Unsubscribe()
        {
            _current = null;
            _pressPointer = null;
            _lastRightRelease = null;
            if (_pressed is null) return;
            owner.Target.RemoveHandler(InputElement.PointerPressedEvent, _pressed);
            owner.Target.RemoveHandler(InputElement.PointerReleasedEvent, _released!);
            owner.Target.RemoveHandler(InputElement.RightTappedEvent, _rightTapped!);
            _pressed = null;
            _released = null;
            _rightTapped = null;
        }

        private void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(null).Properties.PointerUpdateKind != PointerUpdateKind.RightButtonPressed) return;
            _pressPointer = e.Pointer;
            _pressPoint = e.GetPosition(null);
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (e.InitialPressMouseButton != MouseButton.Right) return;
            var pressed = _pressPointer;
            _pressPointer = null;
            // A release whose press this didn't see (the handler came with a render in between) is left to Avalonia's
            // RightTapped; one whose press it saw is decided here, tap or drag, and Avalonia's for it is ignored.
            if (!ReferenceEquals(pressed, e.Pointer)) return;
            _lastRightRelease = (e.Pointer, e.Timestamp);
            // Avalonia's tap distance: a release that moved further from its press is a drag, not a tap.
            var tapSize = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(owner.Target)?.GetTapSize(e.Pointer.Type) ?? new Size(4, 4);
            var tapRect = new Rect(_pressPoint, default(Size)).Inflate(new Thickness(tapSize.Width, tapSize.Height));
            if (!tapRect.ContainsExclusive(e.GetPosition(null))) return;
            var tap = s_taps.GetValue(e, static r => new TappedEventArgs(InputElement.RightTappedEvent, r) { Source = r.Source });
            if (tap.Handled || _current is not { } handler) return;
            ReactorEventSource.Log.EventTrampolineDispatch(InputElement.RightTappedEvent.Name);
            handler(owner.Sender, tap);
        }

        private void OnAvaloniaRightTapped(object? sender, TappedEventArgs e)
        {
            // A right-button release decided above, whether it made a tap or not.
            if (_lastRightRelease is { } last && ReferenceEquals(last.Pointer, e.Pointer) && last.Timestamp == e.Timestamp) return;
            if (_current is not { } handler) return;
            ReactorEventSource.Log.EventTrampolineDispatch(InputElement.RightTappedEvent.Name);
            handler(owner.Sender, e);
        }
    }
}
