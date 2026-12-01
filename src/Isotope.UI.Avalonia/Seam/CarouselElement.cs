using Avalonia.Animation;
using Avalonia.Controls;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// Reactor's FlipView is Avalonia's Carousel (#229): one item shown at a time, selected by index. The record mirrors
// upstream's FlipViewElement, with Avalonia's member names (#31) and value types. As upstream's, every item is mounted up
// front (upstream's FlipView pre-mounts its items) and reconciled in place by upstream's items host (vendored), keyed, so
// a component in a page keeps its state; Avalonia's containers show the mounted controls. The selection is TabControl's:
// Avalonia's Carousel always keeps an item selected, so the selection it moves while the engine edits the items is the
// engine's, not the user's, and isn't reported.

/// <summary>
/// Pages shown one at a time, as an Avalonia <see cref="Avalonia.Controls.Carousel"/> (Reactor's FlipView).
/// <see cref="SelectedIndex"/> defaults to <see cref="Optional{T}.Unset"/>, so the control owns its page until one is
/// given. Every item is mounted when the carousel is, and reconciled as a panel's children are: give the items keys
/// (<c>.WithKey(id)</c>) when they move.
/// </summary>
/// <remarks>
/// Avalonia's carousel has no previous and next buttons, where WinUI's FlipView shows them on hover: put buttons beside it
/// that change the controlled index, or turn on <see cref="IsSwipeEnabled"/> for swipes (with the mouse too).
/// </remarks>
[GenerateIsotopeDescriptor(typeof(Carousel), ClearValueOnUnset = true, Exclude = new[] { "SelectionChanged" })]
[WrapManual("Items")]
[WrapManual("SelectedIndex")]
public partial record CarouselElement(Element[] Items) : Element
{
    /// <summary>
    /// The page shown, from 0; <see cref="Optional{T}.Unset"/> (the default) leaves it to the control, and so does a
    /// negative index: a carousel always shows a page (Reactor's -1, no selection, has no counterpart).
    /// </summary>
    public Optional<int> SelectedIndex { get; init; } = default;

    /// <summary>Called with the page the user moves to (a swipe, or a key).</summary>
    public Action<int>? OnSelectedIndexChanged { get; init; }

    /// <summary>Whether a swipe (touch, pen, or the mouse) moves between pages, as Avalonia's; null keeps Avalonia's (off).</summary>
    public bool? IsSwipeEnabled { get; init; }

    /// <summary>The transition between pages (Avalonia's <c>PageSlide</c>, <c>CrossFade</c>…); null keeps the theme's.</summary>
    public IPageTransition? PageTransition { get; init; }

    /// <summary>
    /// The part of the carousel each page fills, as Avalonia's: 1 shows one page; below 1 shows the next pages' edges.
    /// Null keeps Avalonia's (1).
    /// </summary>
    public double? ViewportFraction { get; init; }

    internal Action<Carousel>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnSelectedIndexChanged is not null;

    // SelectionChanged bubbles on Avalonia: a list box or combo box on a page raises it on the carousel too, so only the
    // carousel's own is reported.
    private static readonly EventHandler<SelectionChangedEventArgs> __SelectionChangedTrampoline = (s, args) =>
    {
        var carousel = (Carousel)s!;
        if (!ReferenceEquals(args.Source, carousel)) return;
        if (!Reconciler.TryGetReactorState(carousel, out var state)) return;
        if (ChangeEchoSuppressor.ShouldSuppressEcho(state, carousel.SelectedIndex)) return;
        (state.Element as CarouselElement)?.OnSelectedIndexChanged?.Invoke(carousel.SelectedIndex);
    };

    // The items through upstream's items host, each change in an echo-suppression scope (CarouselItems), and the
    // controlled SelectedIndex on the value-diff channel, as TabControl's: the write arms the value it expects to read
    // back. The host edits a plain list with RemoveAt and Insert (a Move only on an ObservableCollection), and Avalonia's
    // carousel, always selected, picks the first page when the shown one is taken out: once the items are in place, an
    // uncontrolled carousel shows the page shown before again where it went (or, when it left, the page now at its
    // index), and a new index is reported; a controlled one shows the state's page. A negative controlled index is left to
    // the control: a carousel always shows a page (Avalonia would select the first one and report it).
    private static partial ControlDescriptor<CarouselElement, Carousel> Customize(ControlDescriptor<CarouselElement, Carousel> d)
    {
        d.Children = new ItemsHost<CarouselElement, Carousel>(
            GetItems:      static e => e.Items,
            GetCollection: static c => new CarouselItems(c, new EchoScopedItems(c, ItemsList.Of(c.Items))));
        return d.Imperative(
                mount:  static (c, _) => Reconciler.GetOrCreateControlEventPayload<CarouselEventPayload>(c).EditPending = false,
                update: static (c, _, n) => CarouselItems.RestorePage(c, n))
            .HandCodedControlled<CarouselEventPayload, int, EventHandler<SelectionChangedEventArgs>>(
            get:         static e => e.SelectedIndex is { HasValue: true, Value: < 0 } ? Optional<int>.Unset : e.SelectedIndex,
            set:         static (c, v) => c.SelectedIndex = v,
            readBack:    static c => c.SelectedIndex,
            subscribe:   static (c, h) => c.SelectionChanged += h,
            callback:    static e => e.OnSelectedIndexChanged,
            trampoline:  __SelectionChangedTrampoline,
            slotIsNull:  static p => p.SelectionChangedTrampoline is null,
            setSlot:     static (p, h) => p.SelectionChangedTrampoline = h,
            valueDiffEcho: true);
    }
}

/// <summary>
/// A carousel's pages as the items host edits them: before the first edit of a render, the page shown and its index are
/// kept, for <see cref="RestorePage"/> once the items are in place.
/// </summary>
internal sealed class CarouselItems : IList<object>
{
    private readonly Carousel owner;
    private readonly IList<object> inner;

    // The items host asks for the collection once per bind, before its edits: what an earlier bind kept (one whose
    // update threw before RestorePage ran) is dropped.
    public CarouselItems(Carousel owner, IList<object> inner)
    {
        this.owner = owner;
        this.inner = inner;
        if (Reconciler.TryGetControlEventPayload<CarouselEventPayload>(owner) is { } payload)
        {
            payload.EditPending = false;
            payload.PageBeforeEdit = null;
        }
    }

    private void Before()
    {
        var payload = Reconciler.GetOrCreateControlEventPayload<CarouselEventPayload>(owner);
        if (payload.EditPending) return;
        payload.EditPending = true;
        payload.IndexBeforeEdit = owner.SelectedIndex;
        payload.PageBeforeEdit = owner.SelectedIndex >= 0 && owner.SelectedIndex < inner.Count ? inner[owner.SelectedIndex] : null;
    }

    /// <summary>
    /// Shows the page shown before the render's edits again, at its new index, or the page now at its old index when it
    /// left, and reports the index when it changed. Only for a carousel that owns its page: a controlled one shows the
    /// state's page, written next (the state reorders its pages, so it says which one to show).
    /// </summary>
    internal static void RestorePage(Carousel carousel, CarouselElement element)
    {
        if (Reconciler.TryGetControlEventPayload<CarouselEventPayload>(carousel) is not { EditPending: true } payload) return;
        payload.EditPending = false;
        var before = payload.IndexBeforeEdit;
        var page = payload.PageBeforeEdit;
        payload.PageBeforeEdit = null;
        var count = carousel.ItemCount;
        if (before < 0 || count == 0 || element.SelectedIndex is { HasValue: true, Value: >= 0 }) return;
        var index = page is not null ? carousel.Items.IndexOf(page) : -1;
        if (index < 0) index = Math.Min(before, count - 1);
        if (carousel.SelectedIndex != index)
        {
            var state = Reconciler.GetOrCreateReactorState(carousel);
            state.EchoSuppressScopeDepth++;
            try { carousel.SelectedIndex = index; }
            finally { state.EchoSuppressScopeDepth--; }
        }
        if (index != before) element.OnSelectedIndexChanged?.Invoke(index);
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

/// <summary>
/// Pages of data items, each shown by the element its item template builds from it, as an Avalonia
/// <see cref="Avalonia.Controls.Carousel"/> (Reactor's typed FlipView&lt;T&gt;): <see cref="CarouselElement.Items"/> holds an
/// element per item of <see cref="ItemsSource"/>, keyed by its key selector, so a page that moves keeps its controls and
/// a component's state. An item whose template returns Empty() has no page, so the indexes (<see cref="CarouselElement.SelectedIndex"/>
/// and the callback's) count pages, not items of <see cref="ItemsSource"/>.
/// </summary>
public sealed record CarouselElement<T> : CarouselElement
{
    /// <summary>
    /// The pages of <paramref name="itemsSource"/>: <paramref name="itemTemplate"/> builds each item's element from the item
    /// and its index, keyed by <paramref name="keySelector"/> (its key wins over one the element has).
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="itemTemplate"/> returned null or a Group for an item. An
    /// item it returns Empty() for isn't shown.</exception>
    public CarouselElement(IReadOnlyList<T> itemsSource, Func<T, string> keySelector, Func<T, int, Element> itemTemplate)
        : base(KeyedItems.Build(itemsSource, keySelector, itemTemplate))
    {
        ItemsSource = itemsSource;
    }

    /// <summary>The data items, in order; <see cref="CarouselElement.Items"/> holds the element built for each.</summary>
    public IReadOnlyList<T> ItemsSource { get; }
}

/// <summary>The elements a typed items control (a carousel's pages) builds from its data items, each keyed.</summary>
internal static class KeyedItems
{
    public static Element[] Build<T>(IReadOnlyList<T> itemsSource, Func<T, string> keySelector, Func<T, int, Element> itemTemplate)
    {
        ArgumentNullException.ThrowIfNull(itemsSource);
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(itemTemplate);
        var items = new List<Element>(itemsSource.Count);
        for (int i = 0; i < itemsSource.Count; i++)
        {
            var item = itemsSource[i];
            switch (itemTemplate(item, i))
            {
                case null:
                    throw new InvalidOperationException($"The item template returned null for the item at {i}: return an element, Empty() for none.");
                case EmptyElement:
                    continue;
                case GroupElement:
                    throw new InvalidOperationException($"The item template returned a Group for the item at {i}: return one element per item (a VStack or HStack for several).");
                case var element:
                    items.Add(element.WithKey(keySelector(item)));
                    break;
            }
        }
        return items.ToArray();
    }
}
