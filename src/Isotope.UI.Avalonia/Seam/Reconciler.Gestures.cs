using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Isotope.UI.Core.Diagnostics;
using Isotope.UI.Input;

namespace Isotope.UI.Core;

// The gesture modifiers (#180), our version of upstream's GestureDispatch (src/Reactor/Core/GestureDispatch.cs), which
// recognizes them from WinUI's manipulation events. Avalonia has none: a pan is recognized here from the pointer's own
// presses, moves and releases (any pointer: mouse, touch or pen), and a pinch and a rotation from Avalonia's
// PinchGestureRecognizer, which takes two touch or pen contacts. As upstream's, Began comes once, before the first Changed,
// and Ended (or Cancelled) once, only after Began. Avalonia has no inertia, so a gesture ends when its pointers go up.
// Also here: key preview (KeyDown and KeyUp in their tunnelling phase) and a mouse hold (IsHoldWithMouseEnabled).
internal sealed partial class InputEventHandlers
{
    private Slot<KeyEventArgs>? _previewKeyDown;
    private Slot<KeyEventArgs>? _previewKeyUp;
    private PanSlot? _pan;
    private PinchSlot? _pinch;
    private HoldWithMouseSlot? _holdWithMouse;

    /// <summary>Points the gestures and the mouse hold at <paramref name="m"/>'s; whether any is set.</summary>
    private bool ApplyGestures(ElementModifiers? m)
    {
        if (m?.Pan is { } pan) (_pan ??= new PanSlot(this)).Set(pan);
        else _pan?.Unsubscribe();
        if (m?.Pinch is not null || m?.Rotate is not null) (_pinch ??= new PinchSlot(this)).Set(m.Pinch, m.Rotate);
        else _pinch?.Unsubscribe();
        if (m?.IsHoldWithMouseEnabled is true) (_holdWithMouse ??= new HoldWithMouseSlot(this)).Set();
        else _holdWithMouse?.Unsubscribe();
        var dragDrop = ApplyDragDrop(m); // #188, Reconciler.DragDrop.cs
        return m?.Pan is not null || m?.Pinch is not null || m?.Rotate is not null || m?.IsHoldWithMouseEnabled is true || dragDrop;
    }

    /// <summary>
    /// <c>OnPan</c>: a pointer (the first one down, with its main button) that moves past the pan's minimum distance and
    /// Avalonia's tap distance begins a pan, which captures it to the control; its moves are Changed, its release Ended,
    /// and a capture lost before that Cancelled. Translation is measured from where the pointer went down, along the
    /// pan's axis, in the window, so a handler that moves the element doesn't change it. A move once the pan has begun is marked handled, so a scroll viewer around doesn't scroll with it.
    /// </summary>
    private sealed class PanSlot(InputEventHandlers owner)
    {
        private PanGestureConfig? _config;
        private EventHandler<PointerPressedEventArgs>? _pressed;
        private EventHandler<PointerEventArgs>? _moved;
        private EventHandler<PointerReleasedEventArgs>? _released;
        private EventHandler<PointerCaptureLostEventArgs>? _captureLost;
        private IPointer? _pointer;
        private Point _start, _startInRoot, _position, _translation, _velocity;
        private ulong _lastTime;
        private bool _began;

        public void Set(PanGestureConfig config)
        {
            _config = config;
            if (_pressed is not null) return;
            _pressed = OnPressed;
            _moved = OnMoved;
            _released = OnReleased;
            _captureLost = OnCaptureLost;
            // Handled events too: a control inside that handles its press (a button) can still be panned over, as a
            // WinUI manipulation can.
            owner.Subscribe(InputElement.PointerPressedEvent, _pressed, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerMovedEvent, _moved, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerReleasedEvent, _released, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerCaptureLostEvent, _captureLost, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            _config = null;
            var pointer = _pointer;
            var began = _began;
            Reset();
            // A pan in progress when the element drops it stops, with no more calls, and gives its capture back.
            if (began && pointer?.Captured == owner.Target) pointer.Capture(null);
            if (_pressed is null) return;
            owner.Target.RemoveHandler(InputElement.PointerPressedEvent, _pressed);
            owner.Target.RemoveHandler(InputElement.PointerMovedEvent, _moved!);
            owner.Target.RemoveHandler(InputElement.PointerReleasedEvent, _released!);
            owner.Target.RemoveHandler(InputElement.PointerCaptureLostEvent, _captureLost!);
            _pressed = null;
            _moved = null;
            _released = null;
            _captureLost = null;
        }

        private void Reset()
        {
            _pointer = null;
            _began = false;
        }

        private PanGesture Snapshot(GesturePhase phase, Point delta) =>
            new(_translation, delta, _velocity, _position, _start, phase, IsInertial: false);

        private void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            // A pan in progress keeps its pointer (a second finger doesn't take over); a press still waiting to begin is
            // replaced, since its capture may have gone where its release never reaches this element.
            if (_pointer is not null && _began) return;
            var point = e.GetCurrentPoint(owner.Target);
            if (!point.Properties.IsLeftButtonPressed) return;
            _pointer = e.Pointer;
            _start = _position = point.Position;
            _startInRoot = e.GetPosition(null);
            _translation = _velocity = default;
            _lastTime = e.Timestamp;
            _began = false;
        }

        private void OnMoved(object? sender, PointerEventArgs e)
        {
            if (!ReferenceEquals(e.Pointer, _pointer) || _config is not { } config) return;
            // A press whose release went elsewhere (its capture was taken first): a move with the button up ends it.
            if (!e.GetCurrentPoint(owner.Target).Properties.IsLeftButtonPressed)
            {
                Reset();
                return;
            }
            var position = e.GetPosition(owner.Target);
            // The translation is the window's: a handler that moves the element (a dragged card) doesn't move the origin.
            var raw = e.GetPosition(null) - _startInRoot;
            var translation = config.Axis switch
            {
                PanAxis.Horizontal => new Point(raw.X, 0),
                PanAxis.Vertical => new Point(0, raw.Y),
                _ => new Point(raw.X, raw.Y),
            };
            var delta = new Point(translation.X - _translation.X, translation.Y - _translation.Y);
            var elapsed = e.Timestamp > _lastTime ? (e.Timestamp - _lastTime) / 1000.0 : 0;
            if (elapsed > 0) _velocity = new Point(delta.X / elapsed, delta.Y / elapsed);
            _translation = translation;
            _position = position;
            _lastTime = e.Timestamp;
            if (!_began)
            {
                // A move already handled (a pan inside began with it, a slider's thumb) doesn't begin this one.
                if (e.Handled) return;
                // Past Avalonia's tap distance along the pan's axis, as its taps are measured, so a move is a tap or a pan,
                // never both, and a single-axis pan doesn't begin on a move across it; then its minimum distance.
                var tapSize = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(owner.Target)?.GetTapSize(e.Pointer.Type) ?? new Size(4, 4);
                var pastTap = config.Axis switch
                {
                    PanAxis.Horizontal => Math.Abs(raw.X) >= tapSize.Width,
                    PanAxis.Vertical => Math.Abs(raw.Y) >= tapSize.Height,
                    _ => Math.Abs(raw.X) >= tapSize.Width || Math.Abs(raw.Y) >= tapSize.Height,
                };
                var length = Math.Sqrt(translation.X * translation.X + translation.Y * translation.Y);
                if (!pastTap || length < config.MinimumDistance) return;
                // Capture first: the capture the press gave the control inside is lost then, and that isn't this pan's.
                e.Pointer.Capture(owner.Target);
                _began = true;
                Dispatch(config.OnBegan, Snapshot(GesturePhase.Began, default));
            }
            e.Handled = true;
            if (_config is { } current) Dispatch(current.OnChanged, Snapshot(GesturePhase.Changed, delta));
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            // The pan's own button: a mouse's other buttons going up don't end it.
            if (!ReferenceEquals(e.Pointer, _pointer) || e.InitialPressMouseButton != MouseButton.Left) return;
            var began = _began;
            var ended = Snapshot(GesturePhase.Ended, default);
            Reset();
            if (!began) return;
            e.Handled = true;
            // The capture first, so a handler that throws doesn't leave the pointer held.
            if (e.Pointer.Captured == owner.Target) e.Pointer.Capture(null);
            Dispatch(_config?.OnEnded, ended);
        }

        private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            if (!ReferenceEquals(e.Pointer, _pointer)) return;
            // Before the pan began: the press's capture went elsewhere (a recognizer, a popup), so its release may not come
            // here; the press is forgotten.
            if (!_began)
            {
                Reset();
                return;
            }
            // The control's own capture, lost while the pan is in progress (another control took the pointer).
            if (!ReferenceEquals(e.Source, owner.Target)) return;
            var cancelled = Snapshot(GesturePhase.Cancelled, default);
            Reset();
            Dispatch(_config?.OnCancelled, cancelled);
        }

        private static void Dispatch(Action<PanGesture>? handler, PanGesture gesture)
        {
            if (handler is null) return;
            ReactorEventSource.Log.EventTrampolineDispatch("Pan");
            handler(gesture);
        }
    }

    /// <summary>
    /// <c>OnPinch</c> and <c>OnRotate</c>, from Avalonia's PinchGestureRecognizer on the control: two touch or pen contacts.
    /// Its first Pinch event is Began and Changed, the next ones Changed, and its PinchEnded (a contact up or lost) Ended.
    /// Scale is the recognizer's (the contacts' distance over theirs at the start); the angle adds up its angle deltas.
    /// </summary>
    private sealed class PinchSlot(InputEventHandlers owner)
    {
        private PinchGestureConfig? _pinchConfig;
        private RotateGestureConfig? _rotateConfig;
        private PinchGestureRecognizer? _recognizer;
        private EventHandler<PinchEventArgs>? _onPinch;
        private EventHandler<PinchEndedEventArgs>? _onEnded;
        private bool _active;
        private double _scale = 1, _angle;
        private Point _center;

        public void Set(PinchGestureConfig? pinch, RotateGestureConfig? rotate)
        {
            _pinchConfig = pinch;
            _rotateConfig = rotate;
            if (_recognizer is not null) return;
            _recognizer = new PinchGestureRecognizer();
            owner.Target.GestureRecognizers.Add(_recognizer);
            _onPinch = OnPinch;
            _onEnded = OnPinchEnded;
            owner.Subscribe(InputElement.PinchEvent, _onPinch);
            owner.Subscribe(InputElement.PinchEndedEvent, _onEnded);
        }

        public void Unsubscribe()
        {
            _pinchConfig = null;
            _rotateConfig = null;
            _active = false;
            if (_recognizer is null) return;
            owner.Target.GestureRecognizers.Remove(_recognizer);
            owner.Target.RemoveHandler(InputElement.PinchEvent, _onPinch!);
            owner.Target.RemoveHandler(InputElement.PinchEndedEvent, _onEnded!);
            _recognizer = null;
            _onPinch = null;
            _onEnded = null;
        }

        private void OnPinch(object? sender, PinchEventArgs e)
        {
            // This control's recognizer's, not one inside whose event bubbled here.
            if (!ReferenceEquals(e.Source, owner.Target)) return;
            e.Handled = true;
            var began = !_active;
            if (began)
            {
                _active = true;
                _scale = 1;
                _angle = 0;
                _center = e.ScaleOrigin;
            }
            var scaleDelta = _scale == 0 ? 1 : e.Scale / _scale;
            _scale = e.Scale;
            // Avalonia's AngleDelta is negative for a clockwise turn on screen (measured: a contact moved from east of the
            // other to south of it gives -90), whatever its doc says; WinUI's rotation, and this one, is clockwise positive.
            var angleDelta = Normalize(-e.AngleDelta);
            _angle += angleDelta;
            var pinch = new PinchGesture(_scale, scaleDelta, _center, GesturePhase.Changed, IsInertial: false);
            var rotate = new RotateGesture(_angle, angleDelta, _center, GesturePhase.Changed, IsInertial: false);
            if (began)
            {
                Dispatch(_pinchConfig?.OnBegan, pinch with { Phase = GesturePhase.Began });
                Dispatch(_rotateConfig?.OnBegan, rotate with { Phase = GesturePhase.Began });
            }
            Dispatch(_pinchConfig?.OnChanged, pinch);
            Dispatch(_rotateConfig?.OnChanged, rotate);
        }

        private void OnPinchEnded(object? sender, PinchEndedEventArgs e)
        {
            // The recognizer ends on any contact's release, a pinch begun or not: only a begun one ends here.
            if (!ReferenceEquals(e.Source, owner.Target) || !_active) return;
            _active = false;
            Dispatch(_pinchConfig?.OnEnded, new PinchGesture(_scale, 1, _center, GesturePhase.Ended, IsInertial: false));
            Dispatch(_rotateConfig?.OnEnded, new RotateGesture(_angle, 0, _center, GesturePhase.Ended, IsInertial: false));
        }

        // Avalonia's angle runs 0 to 360, so a delta across 0 is the short way round: -180 to 180.
        private static double Normalize(double degrees) => ((degrees + 180) % 360 + 360) % 360 - 180;

        private static void Dispatch<T>(Action<T>? handler, T gesture)
        {
            if (handler is null) return;
            ReactorEventSource.Log.EventTrampolineDispatch(typeof(T).Name);
            handler(gesture);
        }
    }

    /// <summary>
    /// <c>.IsHoldWithMouseEnabled()</c>: Avalonia's recognizer reads <c>InputElement.IsHoldWithMouseEnabled</c> on the
    /// control the mouse pressed, which isn't inherited. So it is set on that control (the press's source and the control
    /// that has its capture) for the press, unless the control sets it itself, and cleared when the mouse goes up or presses
    /// again.
    /// </summary>
    private sealed class HoldWithMouseSlot(InputEventHandlers owner)
    {
        private EventHandler<PointerPressedEventArgs>? _pressed;
        private EventHandler<PointerReleasedEventArgs>? _released;
        private List<InputElement>? _set;

        public void Set()
        {
            if (_pressed is not null) return;
            _pressed = OnPressed;
            _released = OnReleased;
            owner.Subscribe(InputElement.PointerPressedEvent, _pressed, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerReleasedEvent, _released, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            Restore();
            if (_pressed is null) return;
            owner.Target.RemoveHandler(InputElement.PointerPressedEvent, _pressed);
            owner.Target.RemoveHandler(InputElement.PointerReleasedEvent, _released!);
            _pressed = null;
            _released = null;
        }

        private void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            Restore();
            if (e.Pointer.Type != PointerType.Mouse) return;
            Enable(e.Source as InputElement);
            Enable(e.Pointer.Captured as InputElement);
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (e.Pointer.Type == PointerType.Mouse) Restore();
        }

        private void Enable(InputElement? control)
        {
            if (control is null || control.IsSet(InputElement.IsHoldWithMouseEnabledProperty)) return;
            control.SetValue(InputElement.IsHoldWithMouseEnabledProperty, true);
            (_set ??= []).Add(control);
        }

        private void Restore()
        {
            if (_set is null) return;
            foreach (var control in _set) control.ClearValue(InputElement.IsHoldWithMouseEnabledProperty);
            _set = null;
        }
    }
}
