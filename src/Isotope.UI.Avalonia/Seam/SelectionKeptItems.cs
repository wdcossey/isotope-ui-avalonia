using Avalonia.Controls.Primitives;

namespace Isotope.UI.Core;

/// <summary>
/// The per-control payload of an items control's controlled selection (<see cref="V1Protocol.Descriptor.ItemsDescriptor"/>):
/// the trampoline subscribed to <c>SelectionChanged</c>, and what <see cref="SelectionKeptItems"/> keeps while the items
/// host edits the items.
/// </summary>
internal sealed class ItemsSelectionPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectionChangedTrampoline;

    /// <summary>The items host is editing the items: the item selected before and its index are kept below.</summary>
    public bool EditPending;

    public int IndexBeforeEdit = -1;

    public object? ItemBeforeEdit;
}

/// <summary>
/// The items of a selecting control (Avalonia's Carousel and TabControl, a library's pivot) as an items host edits
/// them: before the first edit of a render, the selected item and its index are kept, for <see cref="Restore"/> once the
/// items are in place. Avalonia selects the first item when the selected one is taken out, where the item was moved
/// (a keyed host's RemoveAt and Insert) or a tab closed (#229, #280).
/// </summary>
internal sealed class SelectionKeptItems : IList<object>
{
    private readonly SelectingItemsControl owner;
    private readonly IList<object> inner;

    // The items host asks for the collection once per bind, before its edits: what an earlier bind kept (one whose
    // update threw before Restore ran) is dropped.
    public SelectionKeptItems(SelectingItemsControl owner, IList<object> inner)
    {
        this.owner = owner;
        this.inner = inner;
        if (Reconciler.TryGetControlEventPayload<ItemsSelectionPayload>(owner) is { } payload)
        {
            payload.EditPending = false;
            payload.ItemBeforeEdit = null;
        }
    }

    private void Before()
    {
        var payload = Reconciler.GetOrCreateControlEventPayload<ItemsSelectionPayload>(owner);
        if (payload.EditPending) return;
        payload.EditPending = true;
        payload.IndexBeforeEdit = owner.SelectedIndex;
        payload.ItemBeforeEdit = owner.SelectedIndex >= 0 && owner.SelectedIndex < inner.Count ? inner[owner.SelectedIndex] : null;
    }

    /// <summary>
    /// Selects the item selected before the render's edits again, at its new index, or, when it left and the control
    /// always keeps an item selected, the item now at its old index (the last, when the items got shorter), and reports
    /// the index when it changed. Only for a control that owns
    /// its selection: a <paramref name="controlled"/> one selects the state's index, written next (the state changed the
    /// items, so it says which one to select).
    /// </summary>
    internal static void Restore(SelectingItemsControl control, bool controlled, Action<int>? onSelectedIndexChanged)
    {
        if (Reconciler.TryGetControlEventPayload<ItemsSelectionPayload>(control) is not { EditPending: true } payload) return;
        payload.EditPending = false;
        var before = payload.IndexBeforeEdit;
        var item = payload.ItemBeforeEdit;
        payload.ItemBeforeEdit = null;
        var count = control.ItemCount;
        if (before < 0 || count == 0 || controlled) return;
        var index = item is not null ? control.Items.IndexOf(item) : -1;
        if (index < 0)
        {
            // The item left. A control that always keeps one selected (Avalonia moved it to the first) shows the item
            // now at its index; one that can have none cleared its selection, which is left as Avalonia made it.
            if (control.SelectedIndex < 0) return;
            index = Math.Min(before, count - 1);
        }
        if (control.SelectedIndex != index)
        {
            var state = Reconciler.GetOrCreateReactorState(control);
            state.EchoSuppressScopeDepth++;
            try { control.SelectedIndex = index; }
            finally { state.EchoSuppressScopeDepth--; }
        }
        if (index != before) onSelectedIndexChanged?.Invoke(index);
    }

    public object this[int index] { get => inner[index]; set { Before(); inner[index] = value; } }
    public int Count => inner.Count;
    public bool IsReadOnly => inner.IsReadOnly;
    public void Add(object item) { Before(); inner.Add(item); }
    public void Clear() { Before(); inner.Clear(); }
    public bool Contains(object item) => inner.Contains(item);
    public void CopyTo(object[] array, int arrayIndex) => inner.CopyTo(array, arrayIndex);
    public IEnumerator<object> GetEnumerator() => inner.GetEnumerator();
    public int IndexOf(object item) => inner.IndexOf(item);
    public void Insert(int index, object item) { Before(); inner.Insert(index, item); }
    public bool Remove(object item) { Before(); return inner.Remove(item); }
    public void RemoveAt(int index) { Before(); inner.RemoveAt(index); }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
