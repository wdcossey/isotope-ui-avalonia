using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Isotope.UI.Core.Diagnostics;
using Avalonia.Threading;
using Isotope.UI.Input;

namespace Isotope.UI.Core;

// Drag and drop (#188), our version of upstream's DragDropDispatch (src/Reactor/Core/DragDropDispatch.cs), over Avalonia's
// DragDrop. A source starts a drag when its left press (or touch, or pen) moves past Avalonia's tap distance: it asks for
// its data, puts it in an IDataTransfer (the DragData itself, in process, and its text for other apps), and calls
// DragDrop.DoDragDropAsync, whose result is its OnEnd. A target allows drops (DragDrop.AllowDrop) and turns Avalonia's
// DragEnter, DragOver, DragLeave and Drop into upstream's DragTargetArgs, negotiating the operation as upstream does.
internal sealed partial class InputEventHandlers
{
    /// <summary>
    /// How a source starts a drag: Avalonia's <c>DragDrop.DoDragDropAsync</c>. The headless platform has no drag source
    /// (the call returns none at once), so tests put theirs here.
    /// </summary>
    internal static Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> DoDragDrop =
        DragDrop.DoDragDropAsync;

    // The drag's data in its transfer, for a target in the same app.
    private static readonly DataFormat<DragData> s_dragDataFormat = DataFormat.CreateInProcessFormat<DragData>("isotope-drag-data");

    private DragSourceSlot? _dragSource;
    private DropTargetSlot? _dropTarget;

    /// <summary>Points the drag source and drop target at <paramref name="m"/>'s; whether either is set.</summary>
    private bool ApplyDragDrop(ElementModifiers? m)
    {
        if (m?.DragSource is { } source) (_dragSource ??= new DragSourceSlot(this)).Set(source);
        else _dragSource?.Unsubscribe();
        if (m?.DropTarget is { } target) (_dropTarget ??= new DropTargetSlot(this)).Set(target);
        else _dropTarget?.Unsubscribe();
        return m?.DragSource is not null || m?.DropTarget is not null;
    }

    // The DragData of a transfer from another app, read once per drag.
    private static readonly ConditionalWeakTable<IDataTransfer, DragData> s_fromOutside = new();

    /// <summary>
    /// The transfer a drag carries: its <see cref="DragData"/> in process, and its text for other apps, read from the data
    /// only when one asks for it.
    /// </summary>
    internal static IDataTransfer ToTransfer(DragData data)
    {
        var item = new DataTransferItem();
        item.Set(s_dragDataFormat, data);
        if (data.HasFormat(DragData.TextFormatId)) item.Set(DataFormat.Text, () => data.TryGetText(out var text) ? text : null);
        var transfer = new DataTransfer();
        transfer.Add(item);
        return transfer;
    }

    /// <summary>The <see cref="DragData"/> of a transfer: the source's own, or, from another app, its text.</summary>
    internal static DragData FromTransfer(IDataTransfer transfer)
    {
        if (transfer.TryGetValue(s_dragDataFormat) is { } data) return data;
        return s_fromOutside.GetValue(transfer, static t =>
        {
            var fromOutside = new DragData();
            if (t.TryGetText() is { } text) fromOutside.WithText(text);
            return fromOutside;
        });
    }

    /// <summary>
    /// <c>OnDragStart</c>: a left press (a touch, a pen) on the element that moves past Avalonia's tap distance starts a
    /// drag, once per press: <c>CanDrag</c> may refuse it, then <c>GetData</c> gives its data, and <c>OnEnd</c> is called
    /// with the operation the target took (none: cancelled).
    /// </summary>
    private sealed class DragSourceSlot(InputEventHandlers owner)
    {
        private DragSourceConfig? _config;
        private EventHandler<PointerPressedEventArgs>? _pressed;
        private EventHandler<PointerEventArgs>? _moved;
        private EventHandler<PointerReleasedEventArgs>? _released;
        private PointerPressedEventArgs? _press;
        private Point _pressPoint;

        public void Set(DragSourceConfig config)
        {
            _config = config;
            if (_pressed is not null) return;
            _pressed = OnPressed;
            _moved = OnMoved;
            _released = OnReleased;
            // Handled events too, so a press the element's own control handles (a button's) still starts its drag; a press
            // a control inside handles is that control's (OnPressed).
            owner.Subscribe(InputElement.PointerPressedEvent, _pressed, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerMovedEvent, _moved, handledEventsToo: true);
            owner.Subscribe(InputElement.PointerReleasedEvent, _released, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            _config = null;
            _press = null;
            if (_pressed is null) return;
            owner.Target.RemoveHandler(InputElement.PointerPressedEvent, _pressed);
            owner.Target.RemoveHandler(InputElement.PointerMovedEvent, _moved!);
            owner.Target.RemoveHandler(InputElement.PointerReleasedEvent, _released!);
            _pressed = null;
            _moved = null;
            _released = null;
        }

        private void OnPressed(object? sender, PointerPressedEventArgs e)
        {
            // A press a control inside handled (a button, a slider's thumb, a text box's selection) is that control's: it
            // doesn't start a drag of the element.
            _press = null;
            if ((e.Handled && !IsOwnControl(e.Source)) || !e.GetCurrentPoint(owner.Target).Properties.IsLeftButtonPressed) return;
            _press = e;
            _pressPoint = e.GetPosition(null);
        }

        private void OnMoved(object? sender, PointerEventArgs e)
        {
            if (_press is not { } press || !ReferenceEquals(e.Pointer, press.Pointer) || _config is not { } config) return;
            if (!e.GetCurrentPoint(owner.Target).Properties.IsLeftButtonPressed)
            {
                _press = null;
                return;
            }
            // Past Avalonia's tap distance, as its taps are measured: a shorter move is still a click.
            var tapSize = Avalonia.VisualTree.VisualExtensions.GetPlatformSettings(owner.Target)?.GetTapSize(e.Pointer.Type) ?? new Size(4, 4);
            var moved = e.GetPosition(null) - _pressPoint;
            if (Math.Abs(moved.X) < tapSize.Width && Math.Abs(moved.Y) < tapSize.Height) return;
            _press = null;
            if (config.CanDrag is { } canDrag && !canDrag()) return;
            // No data declines the drag, as upstream's.
            if (config.GetData() is not { } data) return;
            e.Handled = true;
            Start(press, data, config);
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (_press is { } press && ReferenceEquals(e.Pointer, press.Pointer)) _press = null;
        }

        // The element's own control, or a part of its template (a button's text).
        private bool IsOwnControl(object? source)
        {
            for (var c = source as StyledElement; c is not null; c = c.TemplatedParent as StyledElement)
                if (ReferenceEquals(c, owner.Sender) || ReferenceEquals(c, owner.Target)) return true;
            return false;
        }

        // Async void, as an event handler is: OnEnd runs on the UI thread when the drag ends, and what it throws goes to
        // the dispatcher. The OnEnd is the starting render's: a drop can re-render the source before the drag returns (a
        // platform's drag loop runs the dispatcher), and a reused control would have another item's by then.
        private static async void Start(PointerPressedEventArgs press, DragData data, DragSourceConfig config)
        {
            ReactorEventSource.Log.EventTrampolineDispatch("DragStart");
            DragDropEffects result;
            try
            {
                result = await DoDragDrop(press, ToTransfer(data), (DragDropEffects)(config.AllowedOperations ?? DragOperations.All));
            }
            catch
            {
                // The platform failed to drag: the source hears it was cancelled, then the error goes on.
                config.OnEnd?.Invoke(new DragEndContext(DragOperations.None, WasCancelled: true));
                throw;
            }
            var completed = (DragOperations)result & DragOperations.All;
            config.OnEnd?.Invoke(new DragEndContext(completed, completed == DragOperations.None));
        }
    }

    /// <summary>
    /// <c>OnDrop</c>, <c>OnDragEnter</c>, <c>OnDragOver</c>, <c>OnDragLeave</c>. The element allows drops while it has a
    /// target (unless it sets <c>DragDrop.AllowDrop</c> itself). It can take a drag when it has a raw drop handler, or a
    /// typed one whose payload the drag carries.
    /// <list type="bullet">
    /// <item>Enter and Leave are the element's own: crossing from one control inside it to another isn't leaving it.</item>
    /// <item>Enter and Over call every element's handler on the way out. The innermost element that has a handler or
    /// can take the drag decides the operation, as upstream negotiates it: the best both sides allow (move, copy,
    /// link), then the handler's choice.</item>
    /// <item>Drop goes to the innermost element that can take the drag, with the operation its Over left; an element
    /// that can't leaves it to the elements around, and with none the drop is refused.</item>
    /// </list>
    /// </summary>
    private sealed class DropTargetSlot(InputEventHandlers owner)
    {
        // A drag event whose operation an element inside already decided, and a drop an element inside took.
        private static readonly ConditionalWeakTable<DragEventArgs, object> s_decided = new();
        private static readonly object s_marker = new();

        // The operation the element that decided last chose for a drag, by its transfer: the drop's.
        private static readonly ConditionalWeakTable<IDataTransfer, StrongBox<DragOperations>> s_lastDecided = new();

        private DropTargetConfig? _config;
        private EventHandler<DragEventArgs>? _enter, _over, _leave, _drop;
        private bool _allowDropSet, _inside, _leavePending;

        public void Set(DropTargetConfig config)
        {
            _config = config;
            if (_enter is not null) return;
            if (!owner.Target.IsSet(DragDrop.AllowDropProperty))
            {
                DragDrop.SetAllowDrop(owner.Target, true);
                _allowDropSet = true;
            }
            _enter = OnEnter;
            _over = OnOver;
            _leave = OnLeave;
            _drop = OnDrop;
            // Handled events too, as upstream's: a control inside that handles a drag event doesn't keep it from the element.
            owner.Subscribe(DragDrop.DragEnterEvent, _enter, handledEventsToo: true);
            owner.Subscribe(DragDrop.DragOverEvent, _over, handledEventsToo: true);
            owner.Subscribe(DragDrop.DragLeaveEvent, _leave, handledEventsToo: true);
            owner.Subscribe(DragDrop.DropEvent, _drop, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            _config = null;
            _inside = false;
            _leavePending = false;
            if (_enter is null) return;
            if (_allowDropSet) owner.Target.ClearValue(DragDrop.AllowDropProperty);
            _allowDropSet = false;
            owner.Target.RemoveHandler(DragDrop.DragEnterEvent, _enter);
            owner.Target.RemoveHandler(DragDrop.DragOverEvent, _over!);
            owner.Target.RemoveHandler(DragDrop.DragLeaveEvent, _leave!);
            owner.Target.RemoveHandler(DragDrop.DropEvent, _drop!);
            _enter = _over = _leave = _drop = null;
        }

        private static bool CanTakeTyped(DropTargetConfig config, DragData data) =>
            config.TypedDrop is not null && config.TypedFormatId is { } format && data.HasFormat(format);

        private static bool CanTake(DropTargetConfig config, DragData data) => config.OnDrop is not null || CanTakeTyped(config, data);

        private DragTargetArgs Args(DragEventArgs e, DragData data, DragOperations allowed, DragOperations accepted) =>
            new(data, e.GetPosition((Visual)owner.Sender), allowed, e.KeyModifiers, e) { AcceptedOperation = accepted };

        // What the source allows: DragEffects as the event comes in (on the way out it is what the target accepts, and a
        // target inside may already have written it), read by the first element that sees the event.
        private static readonly ConditionalWeakTable<DragEventArgs, StrongBox<DragOperations>> s_allowed = new();

        private static DragOperations Allowed(DragEventArgs e) =>
            s_allowed.GetValue(e, static a => new StrongBox<DragOperations>((DragOperations)a.DragEffects & DragOperations.All)).Value!;

        private void OnEnter(object? sender, DragEventArgs e)
        {
            if (_inside)
            {
                // From one control inside to another: the Leave just before wasn't the element's.
                _leavePending = false;
                return;
            }
            _inside = true;
            Decide(e, _config?.OnDragEnter);
        }

        private void OnOver(object? sender, DragEventArgs e) => Decide(e, _config?.OnDragOver);

        private void Decide(DragEventArgs e, Action<DragTargetArgs>? handler)
        {
            if (_config is not { } config) return;
            var data = FromTransfer(e.DataTransfer);
            var canTake = CanTake(config, data);
            var allowed = Allowed(e);
            if (handler is null && !canTake)
            {
                // Not for this element: refused unless an element around wants it (Avalonia would answer what the source
                // allows, as the element allows drops).
                if (!s_decided.TryGetValue(e, out _)) e.DragEffects = DragDropEffects.None;
                return;
            }
            var accepted = DragOperationNegotiation.Negotiate(allowed, config.AcceptedOperations);
            if (handler is not null)
            {
                var args = Args(e, data, allowed, accepted);
                ReactorEventSource.Log.EventTrampolineDispatch(e.RoutedEvent?.Name ?? "Drag");
                handler(args);
                accepted = args.AcceptedOperation;
            }
            // An element inside decided first: its operation stands, though this one's handler ran.
            if (s_decided.TryGetValue(e, out _)) return;
            s_lastDecided.AddOrUpdate(e.DataTransfer, new StrongBox<DragOperations>(accepted));
            e.DragEffects = (DragDropEffects)accepted;
            e.Handled = true;
            s_decided.AddOrUpdate(e, s_marker);
        }

        private void OnLeave(object? sender, DragEventArgs e)
        {
            // Avalonia raises Leave on the control the drag leaves and Enter on the one it comes to, in the same turn: a
            // Leave followed by an Enter for this element was a crossing inside it. So the Leave is decided after the turn.
            if (!_inside || _leavePending) return;
            _leavePending = true;
            var args = Args(e, FromTransfer(e.DataTransfer), Allowed(e), DragOperations.None);
            Dispatcher.UIThread.Post(() =>
            {
                if (!_leavePending) return;
                _leavePending = false;
                _inside = false;
                if (_config?.OnDragLeave is not { } handler) return;
                ReactorEventSource.Log.EventTrampolineDispatch("DragLeave");
                handler(args);
            });
        }

        private void OnDrop(object? sender, DragEventArgs e)
        {
            _inside = false;
            _leavePending = false;
            if (_config is not { } config || s_decided.TryGetValue(e, out _)) return;
            var data = FromTransfer(e.DataTransfer);
            var allowed = Allowed(e);
            if (!CanTake(config, data))
            {
                // Not for this element: refused unless an element around takes it.
                e.DragEffects = DragDropEffects.None;
                return;
            }
            e.Handled = true;
            s_decided.AddOrUpdate(e, s_marker);
            // The operation the cursor showed: what the element that decided Over chose, which may have refused it.
            var accepted = s_lastDecided.TryGetValue(e.DataTransfer, out var decided)
                ? decided.Value
                : DragOperationNegotiation.Negotiate(allowed, config.AcceptedOperations);
            if (accepted == DragOperations.None)
            {
                e.DragEffects = DragDropEffects.None;
                return;
            }
            var args = Args(e, data, allowed, accepted);
            ReactorEventSource.Log.EventTrampolineDispatch("Drop");
            // The typed handler for its payload, the raw one for anything else.
            (CanTakeTyped(config, data) ? config.TypedDrop : config.OnDrop)!(args);
            e.DragEffects = (DragDropEffects)args.AcceptedOperation;
        }
    }
}
