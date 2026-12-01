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
        if (control is Avalonia.Controls.Shapes.Shape { Fill: null } shape
            && newM is { HasPointerEventHandlers: true } or { Pan: not null } or { Pinch: not null } or { Rotate: not null }
                or { IsHoldWithMouseEnabled: true } or { DragSource: not null } or { DropTarget: not null })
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
internal sealed partial class InputEventHandlers(Control target)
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
        // #181: text input the element's own control handled too (a text box takes its own), as WinUI's CharacterReceived
        // reaches it; the elements around it see it only unhandled, as Avalonia's routing has it.
        any |= Bind(ref _textInput, InputElement.TextInputEvent, m?.OnTextInput, handledEventsToo: true);
        any |= Bind(ref _gotFocus, InputElement.GotFocusEvent, m?.OnGotFocus);
        any |= Bind(ref _lostFocus, InputElement.LostFocusEvent, m?.OnLostFocus);
        any |= Bind(ref _sizeChanged, Control.SizeChangedEvent, m?.OnSizeChanged);
        // #180: key preview, the gestures and the mouse hold (Reconciler.Gestures.cs).
        any |= Bind(ref _previewKeyDown, InputElement.KeyDownEvent, m?.OnPreviewKeyDown, routes: RoutingStrategies.Tunnel);
        any |= Bind(ref _previewKeyUp, InputElement.KeyUpEvent, m?.OnPreviewKeyUp, routes: RoutingStrategies.Tunnel);
        any |= ApplyGestures(m);
        HasSubscriptions = any;
    }

    private bool Bind<TArgs>(ref Slot<TArgs>? slot, RoutedEvent<TArgs> routedEvent, Action<object, TArgs>? handler,
        bool handledEventsToo = false, RoutingStrategies routes = RoutingStrategies.Direct | RoutingStrategies.Bubble)
        where TArgs : RoutedEventArgs
    {
        if (handler is null)
        {
            slot?.Unsubscribe();
            return false;
        }
        (slot ??= new Slot<TArgs>(this, routedEvent, handledEventsToo, routes)).Set(handler);
        return true;
    }

    /// <summary>Subscribes <paramref name="handler"/> to <paramref name="routedEvent"/> on the control.</summary>
    private void Subscribe<TArgs>(RoutedEvent<TArgs> routedEvent, EventHandler<TArgs> handler, bool handledEventsToo = false,
        RoutingStrategies routes = RoutingStrategies.Direct | RoutingStrategies.Bubble) where TArgs : RoutedEventArgs
    {
        // As a CLR event's += does (Direct | Bubble), unless asked for handled events too or another phase (key preview).
        Target.AddHandler(routedEvent, handler, routes, handledEventsToo);
        SubscribeCount++;
        ReactorEventSource.Log.EventTrampolineAttached(routedEvent.Name, Target.GetType().Name);
    }

    /// <summary>One event's trampoline and the latest handler it calls.</summary>
    private sealed class Slot<TArgs>(InputEventHandlers owner, RoutedEvent<TArgs> routedEvent, bool handledEventsToo,
        RoutingStrategies routes) where TArgs : RoutedEventArgs
    {
        private Action<object, TArgs>? _current;
        private EventHandler<TArgs>? _trampoline;

        public void Set(Action<object, TArgs> handler)
        {
            _current = handler;
            if (_trampoline is not null) return;
            _trampoline = (_, e) =>
            {
                // Seeing handled events too (#181, text input): only those the element's own control handled, itself or a part
                // of its template (a numeric box's text box).
                if (handledEventsToo && e.Handled && !IsOwnControl(e.Source)) return;
                ReactorEventSource.Log.EventTrampolineDispatch(routedEvent.Name);
                _current?.Invoke(owner.Sender, e);
            };
            owner.Subscribe(routedEvent, _trampoline, handledEventsToo, routes);
        }

        private bool IsOwnControl(object? source)
        {
            for (var c = source as Avalonia.StyledElement; c is not null; c = c.TemplatedParent as Avalonia.StyledElement)
                if (ReferenceEquals(c, owner.Sender) || ReferenceEquals(c, owner.Target)) return true;
            return false;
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
    /// <c>OnTapped</c> and <c>OnDoubleTapped</c> (#181): a double tap on the second press of a double-click whose first press
    /// this element saw, and a tap on every other left click, so a double-click is a tap and a double tap, as in WinUI.
    /// Avalonia's own recognizer measures a second click inside the double-click time against the first press, so when the
    /// first click replaced the control under the pointer (a click that re-renders it), it raises neither Tapped nor
    /// DoubleTapped for the second. Here, an element that saw the first press gets the double tap; one that didn't (the
    /// replacing control's own) gets a tap. So each mouse click is decided here, against its own press, while
    /// its press or release goes by; then, when the click's route has finished: where Avalonia raised its own event for it,
    /// that routed event was the one handlers got (so a control inside that handles it stops the elements around it, and
    /// a handler's Handled stops the controls around it); where Avalonia raised nothing, the click's own event goes to the
    /// elements that decided it, innermost first, a handled one stopping those around it. Touch and pen are Avalonia's.
    /// </summary>
    private sealed class TapSlot(InputEventHandlers owner)
    {
        private InputEventHandlers Owner { get; } = owner;

        // A click decided as a tap (on its release) or a double tap (on its press): the elements that decided it, in route
        // order, and whether Avalonia raised its own event for it. Gestures, Avalonia's recognizer, raises its events from
        // the press's and release's RouteFinished, which it subscribed when InputElement was first used, before these.
        private sealed class Pending(TappedEventArgs args)
        {
            public TappedEventArgs Args { get; } = args;
            public List<TapSlot> Slots { get; } = [];
            public bool RaisedByAvalonia;
        }

        private static readonly ConditionalWeakTable<PointerEventArgs, Pending> s_pending = new();
        private static PointerEventArgs? s_currentPress, s_currentRelease;

        static TapSlot()
        {
            InputElement.PointerPressedEvent.RouteFinished.Subscribe(new RouteFinished(OnPressRouteFinished));
            InputElement.PointerReleasedEvent.RouteFinished.Subscribe(new RouteFinished(OnReleaseRouteFinished));
        }

        private Action<object, TappedEventArgs>? _tapped, _doubleTapped;
        private EventHandler<PointerPressedEventArgs>? _pressed;
        private EventHandler<PointerReleasedEventArgs>? _released;
        private EventHandler<TappedEventArgs>? _avaloniaTapped, _avaloniaDoubleTapped;
        private EventHandler<HoldingRoutedEventArgs>? _holding;
        private IPointer? _pressPointer;
        private Point _pressPoint;
        // Whether the current left press is held (a mouse hold, where the control allows one): its release is no tap.
        private bool _held;
        // Whether the current left press was a double tap's: its release is no tap, as in WinUI and Avalonia.
        private bool _doublePress;
        // The last mouse press this element saw, any button (for a double tap), and the press and release it last decided.
        private (IPointer Pointer, int ClickCount, ulong Timestamp, bool Left)? _lastPress;
        private PointerEventArgs? _decidedPress, _decidedRelease;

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
            Owner.Subscribe(InputElement.PointerPressedEvent, _pressed, handledEventsToo: true);
            Owner.Subscribe(InputElement.PointerReleasedEvent, _released, handledEventsToo: true);
            // Avalonia's own events handled too, to know it raised one, which a control inside may have handled.
            Owner.Subscribe(InputElement.TappedEvent, _avaloniaTapped, handledEventsToo: true);
            Owner.Subscribe(InputElement.DoubleTappedEvent, _avaloniaDoubleTapped, handledEventsToo: true);
            Owner.Subscribe(InputElement.HoldingEvent, _holding, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            _tapped = _doubleTapped = null;
            _pressPointer = null;
            _lastPress = null;
            _held = false;
            _doublePress = false;
            _decidedPress = _decidedRelease = null;
            if (_pressed is null) return;
            Owner.Target.RemoveHandler(InputElement.PointerPressedEvent, _pressed);
            Owner.Target.RemoveHandler(InputElement.PointerReleasedEvent, _released!);
            Owner.Target.RemoveHandler(InputElement.TappedEvent, _avaloniaTapped!);
            Owner.Target.RemoveHandler(InputElement.DoubleTappedEvent, _avaloniaDoubleTapped!);
            Owner.Target.RemoveHandler(InputElement.HoldingEvent, _holding!);
            _pressed = null;
            _released = null;
            _avaloniaTapped = _avaloniaDoubleTapped = null;
            _holding = null;
        }

        private void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            s_currentPress = e;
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
            var doubleClickTime = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(Owner.Target)?.GetDoubleTapTime(e.Pointer.Type)
                ?? TimeSpan.FromMilliseconds(500);
            var second = e.ClickCount % 2 == 0 && last is { Left: true } first && ReferenceEquals(first.Pointer, e.Pointer)
                && first.ClickCount == e.ClickCount - 1 && e.Timestamp - first.Timestamp <= (ulong)doubleClickTime.TotalMilliseconds;
            _doublePress = second;
            if (!second && e.ClickCount % 2 == 0) return;
            _decidedPress = e;
            if (second) Join(e, InputElement.DoubleTappedEvent);
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            s_currentRelease = e;
            if (e.Pointer.Type != PointerType.Mouse || e.InitialPressMouseButton != MouseButton.Left) return;
            var pressed = _pressPointer;
            _pressPointer = null;
            // A release whose press this didn't see (the handler came with a render in between) is left to Avalonia's Tapped.
            if (!ReferenceEquals(pressed, e.Pointer)) return;
            _decidedRelease = e;
            // A held press ends in the hold, and a double tap's press is the double tap, not a tap, as Avalonia's.
            if (_held || _doublePress) return;
            // Avalonia's tap distance: a release that moved further from its press is a drag, not a tap.
            var tapSize = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(Owner.Target)?.GetTapSize(e.Pointer.Type) ?? new Size(4, 4);
            var tapRect = new Rect(_pressPoint, default(Size)).Inflate(new Thickness(tapSize.Width, tapSize.Height));
            if (!tapRect.ContainsExclusive(e.GetPosition(null))) return;
            Join(e, InputElement.TappedEvent);
        }

        // This element decided the click is a tap or a double tap: it gets it when the route has finished.
        private void Join(PointerEventArgs e, RoutedEvent routedEvent) =>
            s_pending.GetValue(e, p => new Pending(new TappedEventArgs(routedEvent, p) { Source = p.Source })).Slots.Add(this);

        private void OnHolding(object? sender, HoldingRoutedEventArgs e)
        {
            if (e.PointerType != PointerType.Mouse) return;
            if (e.HoldingState == HoldingState.Started) _held = true;
            else if (e.HoldingState == HoldingState.Canceled) _held = false; // a cancelled hold's release can be a tap again
        }

        private void OnAvaloniaTapped(object? sender, TappedEventArgs e) =>
            OnAvaloniaEvent(e, s_currentRelease, _decidedRelease, _tapped, InputElement.TappedEvent);

        private void OnAvaloniaDoubleTapped(object? sender, TappedEventArgs e) =>
            OnAvaloniaEvent(e, s_currentPress, _decidedPress, _doubleTapped, InputElement.DoubleTappedEvent);

        // Avalonia's own Tapped or DoubleTapped, raised from the route-finished of the press or release it is for.
        private void OnAvaloniaEvent(TappedEventArgs e, PointerEventArgs? current, PointerEventArgs? decided,
            Action<object, TappedEventArgs>? handler, RoutedEvent routedEvent)
        {
            var forCurrent = current is not null && ReferenceEquals(current.Pointer, e.Pointer) && current.Timestamp == e.Timestamp;
            if (forCurrent && ReferenceEquals(decided, current))
            {
                // A click this element decided: Avalonia's routed event is the one handlers get, and the click's own isn't
                // sent; this element gets it only if it decided a tap (not a drag, a hold, a lone press).
                if (!s_pending.TryGetValue(current!, out var pending)) return;
                pending.RaisedByAvalonia = true;
                if (!pending.Slots.Contains(this)) return;
            }
            // Avalonia's double tap for a press this element didn't decide (it didn't see the first): the press is the double
            // tap, so its release is no tap.
            if (forCurrent && ReferenceEquals(routedEvent, InputElement.DoubleTappedEvent)) _doublePress = true;
            // Handled by a control inside, or an element inside: not for this one, as Avalonia's routing has it.
            if (e.Handled || handler is null) return;
            ReactorEventSource.Log.EventTrampolineDispatch(routedEvent.Name);
            handler(Owner.Sender, e);
        }

        private static void OnPressRouteFinished(RoutedEventArgs e)
        {
            if (ReferenceEquals(s_currentPress, e)) s_currentPress = null;
            Dispatch(e, static slot => slot._doubleTapped, InputElement.DoubleTappedEvent);
        }

        private static void OnReleaseRouteFinished(RoutedEventArgs e)
        {
            if (ReferenceEquals(s_currentRelease, e)) s_currentRelease = null;
            Dispatch(e, static slot => slot._tapped, InputElement.TappedEvent);
        }

        // Avalonia raised nothing for a click elements decided: the click's own event, innermost element first.
        private static void Dispatch(RoutedEventArgs e, Func<TapSlot, Action<object, TappedEventArgs>?> handlerOf, RoutedEvent routedEvent)
        {
            if (e is not PointerEventArgs p || !s_pending.TryGetValue(p, out var pending)) return;
            s_pending.Remove(p);
            if (pending.RaisedByAvalonia) return;
            foreach (var slot in pending.Slots)
            {
                if (pending.Args.Handled) return;
                if (handlerOf(slot) is not { } handler) continue;
                ReactorEventSource.Log.EventTrampolineDispatch(routedEvent.Name);
                handler(slot.Owner.Sender, pending.Args);
            }
        }

        private sealed class RouteFinished(Action<RoutedEventArgs> onNext) : IObserver<RoutedEventArgs>
        {
            public void OnNext(RoutedEventArgs value) => onNext(value);
            public void OnCompleted() { }
            public void OnError(Exception error) { }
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
