using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Isotope.UI.Core.V1Protocol.Descriptor;

/// <summary>
/// Items and a controlled selection for a descriptor over an <see cref="ItemsControl"/>, as Isotope's own
/// <c>TabControl</c> and <c>Carousel</c> have them (#281). A control library calls these in its record's
/// <c>Customize</c>, with the members marked <c>[WrapManual]</c>.
/// </summary>
/// <remarks>
/// Each edit the items host makes is in an echo-suppression scope, so the selection Avalonia moves in answer to it
/// isn't reported as the user's. On a <see cref="SelectingItemsControl"/> the selected item is kept across the edits,
/// where Avalonia would select the first one when the selected one was taken out (a keyed move, a page closed):
/// <see cref="ControlledSelectedIndex"/> selects it again once the items are in place.
/// </remarks>
public static class ItemsDescriptor
{
    /// <summary>
    /// Items as elements, each mounted as the control's item and reconciled as a panel's children are: matched by key
    /// (give them <c>.WithKey(id)</c> when they move), so an item that moves keeps its control and a component's state.
    /// On a <see cref="SelectingItemsControl"/>, call <see cref="ControlledSelectedIndex"/> too: it keeps the selection
    /// across the edits.
    /// </summary>
    public static ControlDescriptor<TElement, TControl> ElementItems<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> descriptor,
        Func<TElement, IReadOnlyList<Element>> getItems)
        where TElement : Element
        where TControl : ItemsControl, new()
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(getItems);
        descriptor.Children = new ItemsHost<TElement, TControl>(getItems, static c => Collection(c));
        return descriptor;
    }

    /// <summary>
    /// Items built from data, each in a container the library makes (a pivot item with its header, say) whose content
    /// is the item's element, reconciled in place. As upstream's tab host, items match by position, keys or not: a
    /// container stays at its index, and each index's content is reconciled against the item now there. On a
    /// <see cref="SelectingItemsControl"/>, call <see cref="ControlledSelectedIndex"/> too: it keeps the selection across
    /// the edits.
    /// </summary>
    /// <param name="descriptor">The record's descriptor.</param>
    /// <param name="getItems">The element's items.</param>
    /// <param name="getContent">An item's content element.</param>
    /// <param name="createContainer">The container for an item, given the mounted content (null for no content), which
    /// it sets as the container's <c>Content</c> as it is: the content is reconciled and torn down through it.</param>
    /// <param name="updateContainer">Updates a container from its old item to the new one (its header, say); the
    /// content is reconciled before it runs.</param>
    /// <exception cref="InvalidOperationException">A container's <c>Content</c> isn't the mounted content (thrown when
    /// the item mounts).</exception>
    public static ControlDescriptor<TElement, TControl> ContainerItems<TElement, TControl, TItem>(
        this ControlDescriptor<TElement, TControl> descriptor,
        Func<TElement, IReadOnlyList<TItem>> getItems,
        Func<TItem, Element> getContent,
        Func<TItem, Control?, ContentControl> createContainer,
        Action<TItem, TItem, ContentControl>? updateContainer = null)
        where TElement : Element
        where TControl : ItemsControl, new()
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(getItems);
        ArgumentNullException.ThrowIfNull(getContent);
        ArgumentNullException.ThrowIfNull(createContainer);
        // Upstream's host reconciles and tears down an item's content through its container's Content, so a container
        // that wraps the content (or isn't a ContentControl) would leave it stale and its effects never cleaned up.
        descriptor.Children = new TabItemsHost<TElement, TControl, TItem>(
            getItems, static c => Collection(c), getContent,
            (item, mounted) =>
            {
                var container = createContainer(item, mounted);
                if (container is null || !ReferenceEquals(container.Content, mounted))
                    throw new InvalidOperationException(
                        $"The container {typeof(TControl).Name}'s items host made for an item must be a ContentControl whose Content is the mounted content, as it is.");
                return container;
            },
            updateContainer is null ? null : (oldItem, newItem, container) => updateContainer(oldItem, newItem, (ContentControl)container));
        return descriptor;
    }

    /// <summary>
    /// The selected index, controlled: <see cref="Optional{T}.Unset"/> leaves the selection to the control, and a value
    /// is written when it differs from the last render's. <paramref name="onSelectedIndexChanged"/> reports the user's
    /// changes only: a <c>SelectionChanged</c> from a list inside an item, or one Avalonia raises while the engine edits
    /// the items or writes the index, isn't reported. Call it after <see cref="ElementItems"/> or
    /// <see cref="ContainerItems"/>. When the items change and the control owns its selection, the item selected before
    /// is selected again where it went, or, when it left, the item now at its index (the last, when past the end), and
    /// the new index is reported.
    /// </summary>
    /// <param name="descriptor">The record's descriptor.</param>
    /// <param name="getSelectedIndex">The element's index. Map a value the control can't take to Unset (a carousel's
    /// -1, as it always shows a page); any value it returns is the state's, and the selection isn't kept for it.</param>
    /// <param name="onSelectedIndexChanged">The element's callback, or null.</param>
    public static ControlDescriptor<TElement, TControl> ControlledSelectedIndex<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> descriptor,
        Func<TElement, Optional<int>> getSelectedIndex,
        Func<TElement, Action<int>?> onSelectedIndexChanged)
        where TElement : Element
        where TControl : SelectingItemsControl, new()
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(getSelectedIndex);
        ArgumentNullException.ThrowIfNull(onSelectedIndexChanged);
        // SelectionChanged bubbles on Avalonia: a list inside an item raises it on this control too, so only the
        // control's own is reported.
        EventHandler<SelectionChangedEventArgs> trampoline = (s, args) =>
        {
            var control = (TControl)s!;
            if (!ReferenceEquals(args.Source, control)) return;
            if (!Reconciler.TryGetReactorState(control, out var state)) return;
            if (ChangeEchoSuppressor.ShouldSuppressEcho(state, control.SelectedIndex)) return;
            if (state.Element is TElement element) onSelectedIndexChanged(element)?.Invoke(control.SelectedIndex);
        };
        // The restore runs once the items are in place (the items host binds before these entries) and before the
        // controlled write, which corrects the selection when the state holds an index.
        return descriptor
            .Imperative(
                mount:  static (c, _) => Reconciler.GetOrCreateControlEventPayload<ItemsSelectionPayload>(c).EditPending = false,
                update: (c, _, n) => SelectionKeptItems.Restore(c, getSelectedIndex(n).HasValue, onSelectedIndexChanged(n)))
            .HandCodedControlled<ItemsSelectionPayload, int, EventHandler<SelectionChangedEventArgs>>(
                get:           getSelectedIndex,
                set:           static (c, v) => c.SelectedIndex = v,
                readBack:      static c => c.SelectedIndex,
                subscribe:     static (c, h) => c.SelectionChanged += h,
                callback:      onSelectedIndexChanged,
                trampoline:    trampoline,
                slotIsNull:    static p => p.SelectionChangedTrampoline is null,
                setSlot:       static (p, h) => p.SelectionChangedTrampoline = h,
                valueDiffEcho: true);
    }

    /// <summary>
    /// The control's items as the helpers' items hosts edit them: each edit in an echo-suppression scope, and on a
    /// <see cref="SelectingItemsControl"/> the selected item kept across the edits, for <see cref="ControlledSelectedIndex"/>
    /// to select again. For a descriptor that builds its own <see cref="ItemsHost{TElement, TControl}"/> (the generator's,
    /// for a record whose <c>Items</c> holds strings as well as elements) as its <c>GetCollection</c>; call
    /// <see cref="ControlledSelectedIndex"/> after it on a selecting control.
    /// </summary>
    public static IList<object> EditableItems(ItemsControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return Collection(control);
    }

    // Each edit in an echo-suppression scope, and on a selecting control the selected item kept across them.
    private static IList<object> Collection(ItemsControl control)
    {
        IList<object> items = new EchoScopedItems(control, ItemsList.Of(control.Items));
        return control is SelectingItemsControl selecting ? new SelectionKeptItems(selecting, items) : items;
    }
}
