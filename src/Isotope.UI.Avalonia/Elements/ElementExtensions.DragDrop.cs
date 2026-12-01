using Isotope.UI.Core;
using Isotope.UI.Input;

namespace Isotope.UI;

// Our own version (tier 3) of upstream's drag-and-drop modifiers (#188; src/Reactor/Elements/ElementExtensions.cs,
// .OnDragStart, .DraggableWhen, .OnDrop, .OnDragEnter, .OnDragOver, .OnDragLeave), with upstream's shapes over Avalonia's
// DragDrop (Reconciler.DragDrop.cs). The target modifiers have the names of Avalonia's DragDrop events; OnDragStart and
// DraggableWhen keep Reactor's names, since Avalonia has no drag-start event (a drag is started with DoDragDropAsync).

public static partial class ElementExtensions
{
    /// <summary>
    /// Makes the element a drag source with a typed payload: a press (the mouse's main button, a touch, a pen) that moves
    /// past Avalonia's tap distance starts a drag (a press a control inside the element handles, a button's or a
    /// slider's, doesn't; the element's own control's does),
    /// <paramref name="getPayload"/> gives its payload, which a target's
    /// <see cref="OnDrop{T, TPayload}(T, Action{TPayload}, DragOperations)"/> of the same type gets, and
    /// <paramref name="onEnd"/> is called when the drag ends, with the operation the target took (none: cancelled); it is
    /// the starting render's, as the drag may outlive it.
    /// <paramref name="allowedOperations"/> are the operations the drag allows (all by default). The latest render's
    /// <paramref name="getPayload"/> is the one called.
    /// <para>Reactor's name: Avalonia has no drag-start event; this starts Avalonia's <c>DragDrop.DoDragDropAsync</c>.</para>
    /// </summary>
    /// <example><c>Border(TextBlock(card.Title)).OnDragStart(() =&gt; card.Id, onEnd: e =&gt; { if (!e.WasCancelled) remove(card.Id); })</c></example>
    public static T OnDragStart<T, TPayload>(this T el, Func<TPayload> getPayload, DragOperations? allowedOperations = null,
        Action<DragEndContext>? onEnd = null) where T : Element =>
        el.WithModifiers(m => m with
        {
            DragSource = new DragSourceConfig(() => DragData.Typed(getPayload()))
            {
                AllowedOperations = allowedOperations,
                OnEnd = onEnd,
                CanDrag = m.DragSource?.CanDrag,
            },
        });

    /// <summary>
    /// Makes the element a drag source whose data <paramref name="getData"/> builds: several formats, or text another app
    /// can take; null declines the drag. Otherwise as
    /// <see cref="OnDragStart{T, TPayload}(T, Func{TPayload}, DragOperations?, Action{DragEndContext}?)"/>.
    /// </summary>
    public static T OnDragStart<T>(this T el, Func<DragData?> getData, DragOperations? allowedOperations = null,
        Action<DragEndContext>? onEnd = null) where T : Element =>
        el.WithModifiers(m => m with
        {
            DragSource = new DragSourceConfig(getData)
            {
                AllowedOperations = allowedOperations,
                OnEnd = onEnd,
                CanDrag = m.DragSource?.CanDrag,
            },
        });

    /// <summary>
    /// Lets the element's drag start only when <paramref name="canDrag"/> returns true, asked as each drag would start.
    /// Keeps the drag source the element has; an element with no <c>.OnDragStart</c> starts no drag.
    /// <para>Reactor's name: Avalonia has no counterpart.</para>
    /// </summary>
    public static T DraggableWhen<T>(this T el, Func<bool> canDrag) where T : Element =>
        el.WithModifiers(m => m with
        {
            DragSource = (m.DragSource ?? new DragSourceConfig(() => null)) with { CanDrag = canDrag },
        });

    /// <summary>
    /// Makes the element a drop target for a typed payload: <paramref name="onDrop"/> gets the payload of a drag whose data
    /// has one of <typeparamref name="TPayload"/>; another drag isn't for it (an element around may take it, or it is
    /// refused). The operation is the best one the source allows and <paramref name="acceptedOps"/> accept: move, then
    /// copy, then link. An element has one typed drop: a second replaces the first. A raw
    /// <see cref="OnDrop{T}(T, Action{DragTargetArgs}, DragOperations)"/> beside it gets the drags of other data. The element allows drops while it has a target (Avalonia's <c>DragDrop.AllowDrop</c>). The latest
    /// render's handler is the one called.
    /// <para>Avalonia's <c>Drop</c> event, with Reactor's typed payload.</para>
    /// </summary>
    /// <example><c>Border(column).OnDrop&lt;BorderElement, string&gt;(id =&gt; moveCard(id, column))</c></example>
    public static T OnDrop<T, TPayload>(this T el, Action<TPayload> onDrop, DragOperations acceptedOps = DragOperations.All)
        where T : Element =>
        el.WithModifiers(m => m with
        {
            DropTarget = (m.DropTarget ?? new DropTargetConfig()) with
            {
                TypedDrop = args =>
                {
                    if (args.Data.TryGetTypedPayload<TPayload>(out var payload)) onDrop(payload);
                },
                TypedFormatId = DragData.TypedFormatId<TPayload>(),
                AcceptedOperations = acceptedOps,
            },
        });

    /// <summary>
    /// Makes the element a drop target: <paramref name="onDrop"/> gets the drop's <see cref="DragTargetArgs"/>, its data in
    /// every format and the operation, which it may change (<see cref="DragTargetArgs.AcceptedOperation"/>). Otherwise as
    /// <see cref="OnDrop{T, TPayload}(T, Action{TPayload}, DragOperations)"/>.
    /// </summary>
    public static T OnDrop<T>(this T el, Action<DragTargetArgs> onDrop, DragOperations acceptedOps = DragOperations.All)
        where T : Element =>
        el.WithModifiers(m => m with
        {
            DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDrop = onDrop, AcceptedOperations = acceptedOps },
        });

    /// <summary>
    /// Calls <paramref name="handler"/> when a drag comes over the element (Avalonia's <c>DragEnter</c>): it may refuse the
    /// drop or choose its operation with <see cref="DragTargetArgs.AcceptedOperation"/>. Makes the element a drop target.
    /// </summary>
    public static T OnDragEnter<T>(this T el, Action<DragTargetArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDragEnter = handler } });

    /// <summary>
    /// Calls <paramref name="handler"/> as a drag moves over the element (Avalonia's <c>DragOver</c>), with its position:
    /// for a highlight that follows it, or an operation that depends on it. Makes the element a drop target.
    /// </summary>
    public static T OnDragOver<T>(this T el, Action<DragTargetArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDragOver = handler } });

    /// <summary>
    /// Calls <paramref name="handler"/> when a drag leaves the element without dropping (Avalonia's <c>DragLeave</c>).
    /// Makes the element a drop target.
    /// </summary>
    public static T OnDragLeave<T>(this T el, Action<DragTargetArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDragLeave = handler } });
}
