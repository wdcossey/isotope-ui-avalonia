using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Isotope.UI.Core.Diagnostics;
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

    /// <summary>The transfer a drag carries: its <see cref="DragData"/> in process, and its text for other apps.</summary>
    internal static IDataTransfer ToTransfer(DragData data)
    {
        var item = new DataTransferItem();
        item.Set(s_dragDataFormat, data);
        if (data.TryGetText(out var text)) item.SetText(text);
        var transfer = new DataTransfer();
        transfer.Add(item);
        return transfer;
    }

    /// <summary>The <see cref="DragData"/> of a transfer: the source's own, or, from another app, its text.</summary>
    internal static DragData FromTransfer(IDataTransfer transfer)
    {
        if (transfer.TryGetValue(s_dragDataFormat) is { } data) return data;
        var fromOutside = new DragData();
        if (transfer.TryGetText() is { } text) fromOutside.WithText(text);
        return fromOutside;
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
            // Handled events too: a control inside that handles its press (a button) can still be dragged, as in WinUI.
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
            if (!e.GetCurrentPoint(owner.Target).Properties.IsLeftButtonPressed) return;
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
            var data = config.GetData();
            e.Handled = true;
            Start(press, data, config.AllowedOperations ?? DragOperations.All);
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (_press is { } press && ReferenceEquals(e.Pointer, press.Pointer)) _press = null;
        }

        // Async void, as an event handler is: OnEnd runs on the UI thread when the drag ends, and what it throws goes to
        // the dispatcher.
        private async void Start(PointerPressedEventArgs press, DragData data, DragOperations allowed)
        {
            ReactorEventSource.Log.EventTrampolineDispatch("DragStart");
            var result = await DoDragDrop(press, ToTransfer(data), (DragDropEffects)allowed);
            var completed = (DragOperations)result & DragOperations.All;
            // The latest render's OnEnd: the drag may have outlived the render that started it.
            _config?.OnEnd?.Invoke(new DragEndContext(completed, completed == DragOperations.None));
        }
    }

    /// <summary>
    /// <c>OnDrop</c>, <c>OnDragEnter</c>, <c>OnDragOver</c>, <c>OnDragLeave</c>: the element allows drops while it has a
    /// target (unless it sets <c>DragDrop.AllowDrop</c> itself), and each of Avalonia's drag events is turned into a
    /// <see cref="DragTargetArgs"/>. As upstream's: the accepted operation starts as the best one both sides allow, a
    /// handler may change it, and Enter and Over with no handler negotiate it alone. A target that handled an event keeps it
    /// from the targets around it (they would overwrite its accepted operation).
    /// </summary>
    private sealed class DropTargetSlot(InputEventHandlers owner)
    {
        // An event a target inside handled.
        private static readonly ConditionalWeakTable<DragEventArgs, object> s_handled = new();
        private static readonly object s_marker = new();

        private DropTargetConfig? _config;
        private EventHandler<DragEventArgs>? _enter, _over, _leave, _drop;
        private bool _allowDropSet;

        public void Set(DropTargetConfig config)
        {
            _config = config;
            if (_enter is not null) return;
            if (!owner.Target.IsSet(DragDrop.AllowDropProperty))
            {
                DragDrop.SetAllowDrop(owner.Target, true);
                _allowDropSet = true;
            }
            _enter = (_, e) => OnEvent(e, c => c.OnDragEnter, negotiateAlone: true);
            _over = (_, e) => OnEvent(e, c => c.OnDragOver, negotiateAlone: true);
            _leave = (_, e) => OnEvent(e, c => c.OnDragLeave, negotiateAlone: false);
            // A drop with no handler takes the operation Over accepted, as WinUI's does.
            _drop = (_, e) => OnEvent(e, c => c.TypedDrop ?? c.OnDrop, negotiateAlone: true);
            // Handled events too, as upstream's: a control inside that handles a drag event (a text box) doesn't keep the
            // element from it.
            owner.Subscribe(DragDrop.DragEnterEvent, _enter, handledEventsToo: true);
            owner.Subscribe(DragDrop.DragOverEvent, _over, handledEventsToo: true);
            owner.Subscribe(DragDrop.DragLeaveEvent, _leave, handledEventsToo: true);
            owner.Subscribe(DragDrop.DropEvent, _drop, handledEventsToo: true);
        }

        public void Unsubscribe()
        {
            _config = null;
            if (_enter is null) return;
            if (_allowDropSet) owner.Target.ClearValue(DragDrop.AllowDropProperty);
            _allowDropSet = false;
            owner.Target.RemoveHandler(DragDrop.DragEnterEvent, _enter);
            owner.Target.RemoveHandler(DragDrop.DragOverEvent, _over!);
            owner.Target.RemoveHandler(DragDrop.DragLeaveEvent, _leave!);
            owner.Target.RemoveHandler(DragDrop.DropEvent, _drop!);
            _enter = _over = _leave = _drop = null;
        }

        private void OnEvent(DragEventArgs e, Func<DropTargetConfig, Action<DragTargetArgs>?> handlerOf, bool negotiateAlone)
        {
            if (_config is not { } config || s_handled.TryGetValue(e, out _)) return;
            // On the way in, DragEffects is what the source allows; on the way out, what the target accepts.
            var allowed = (DragOperations)e.DragEffects & DragOperations.All;
            var accepted = DragOperationNegotiation.Negotiate(allowed, config.AcceptedOperations);
            if (handlerOf(config) is { } handler)
            {
                var args = new DragTargetArgs(FromTransfer(e.DataTransfer), e.GetPosition((Visual)owner.Sender), allowed, e.KeyModifiers, e)
                {
                    AcceptedOperation = accepted,
                };
                ReactorEventSource.Log.EventTrampolineDispatch(e.RoutedEvent?.Name ?? "Drag");
                handler(args);
                accepted = args.AcceptedOperation;
            }
            else if (!negotiateAlone)
            {
                return;
            }
            e.DragEffects = (DragDropEffects)accepted;
            e.Handled = true;
            s_handled.AddOrUpdate(e, s_marker);
        }
    }
}
