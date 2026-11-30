using Avalonia.Controls;
using Avalonia.Layout;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The lazy stacks (#121): Reactor's LazyVStack, LazyHStack and VirtualList, as an Avalonia ItemsControl whose template is
// a ScrollViewer over a VirtualizingStackPanel. Upstream's are a ScrollViewer over an ItemsRepeater with an element
// factory; here the items are upstream's keyed rows (ReactorListState, edited by KeyedListDiff), and a row's element is
// built and mounted only when Avalonia realises a container for it (LazyStackItemsHost). Records keep Reactor's type
// names (#27) and take Avalonia's member names where Avalonia has the member (ItemsSource and ItemTemplate, as
// ListBoxElement<T>'s; StackPanel's Spacing).

/// <summary>
/// A scrolling stack of items that builds and mounts only the items Avalonia shows (Reactor's lazy stacks and
/// <c>VirtualList</c>), as an Avalonia <see cref="ItemsControl"/> whose template is a <see cref="ScrollViewer"/> over a
/// <see cref="VirtualizingStackPanel"/>. An item's element is built from its index when Avalonia realises a container
/// for it, and reconciled in place on each render while it stays shown. An item that scrolls out of view is unmounted:
/// state that must outlive scrolling belongs to the app, above the list. Items are matched across renders by key, so a
/// shown item that moves keeps its controls and a component's state.
/// </summary>
/// <remarks>
/// The Avalonia items control's own <c>ItemsSource</c> holds Isotope's internal rows, not the item controls.
/// </remarks>
[GenerateIsotopeDescriptor(typeof(ItemsControl))]
[WrapManual("Orientation")]
[WrapManual("Spacing")]
public abstract partial record LazyStackElementBase : Element
{
    /// <summary>The direction the items are stacked in, and scroll: the virtualizing panel's orientation.</summary>
    public abstract Orientation Orientation { get; }

    /// <summary>The space between two items, in DIPs (StackPanel's Spacing).</summary>
    public abstract double Spacing { get; init; }

    /// <summary>How many items there are.</summary>
    internal abstract int RowCount { get; }

    /// <summary>
    /// The key of the item at <paramref name="index"/>: items are matched across renders by key. Null matches the item
    /// by its position.
    /// </summary>
    internal abstract string? GetKeyAt(int index);

    /// <summary>Builds the element of the item at <paramref name="index"/>, when the item is shown.</summary>
    internal abstract Element BuildItemView(int index);

    /// <summary>A fixed height (vertical) or width (horizontal) every item is given, or null for the item's own.</summary>
    internal virtual double? FixedItemSize => null;

    /// <summary>Whether the keys are the items' positions (VirtualList with no key function): no keyed diff is needed.</summary>
    internal virtual bool PositionalKeys => false;

    /// <summary>Called with a handle for scrolling the list after each render (VirtualList's <c>Ref</c>).</summary>
    internal virtual Action<VirtualListRef>? RefCallback => null;

    /// <summary>Called with the first and last visible item when they change (VirtualList's).</summary>
    internal virtual Action<int, int>? VisibleRangeCallback => null;

    internal Action<ItemsControl>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => RefCallback is not null || VisibleRangeCallback is not null;

    private static partial ControlDescriptor<LazyStackElementBase, ItemsControl> Customize(ControlDescriptor<LazyStackElementBase, ItemsControl> d)
    {
        d.Children = LazyStackItemsHost.Instance;
        return d;
    }
}

/// <summary>
/// A vertical stack of data items that builds and mounts only the items Avalonia shows (Reactor's
/// <c>LazyVStack&lt;T&gt;</c>): <see cref="ItemTemplate"/> builds an item's element from the item and its index, keyed by
/// <see cref="KeySelector"/>. See <see cref="LazyStackElementBase"/>.
/// </summary>
/// <param name="ItemsSource">The data items, in order (Reactor's <c>Items</c>).</param>
/// <param name="KeySelector">Each item's key: unique among the items, and the same across renders for the same item.</param>
/// <param name="ItemTemplate">Builds an item's element from the item and its index (Reactor's <c>ViewBuilder</c>).</param>
public sealed record LazyVStackElement<T>(
    IReadOnlyList<T> ItemsSource,
    Func<T, string> KeySelector,
    Func<T, int, Element> ItemTemplate) : LazyStackElementBase
{
    public override Orientation Orientation => Orientation.Vertical;

    /// <summary>The space between two items, in DIPs; 8 by default, as Reactor's.</summary>
    public override double Spacing { get; init; } = 8;

    /// <summary>
    /// Unused, kept for Reactor code: Avalonia's virtualizing panel estimates an item's size from the items it has measured.
    /// </summary>
    public double EstimatedItemSize { get; init; } = 40;

    /// <summary>How many items there are.</summary>
    public int ItemCount => ItemsSource.Count;

    internal override int RowCount => ItemsSource.Count;

    internal override string? GetKeyAt(int index) => KeySelector(ItemsSource[index]);

    internal override Element BuildItemView(int index) => ItemTemplate(ItemsSource[index], index);
}

/// <summary>
/// A horizontal stack of data items that builds and mounts only the items Avalonia shows (Reactor's
/// <c>LazyHStack&lt;T&gt;</c>). See <see cref="LazyVStackElement{T}"/>.
/// </summary>
/// <param name="ItemsSource">The data items, in order (Reactor's <c>Items</c>).</param>
/// <param name="KeySelector">Each item's key: unique among the items, and the same across renders for the same item.</param>
/// <param name="ItemTemplate">Builds an item's element from the item and its index (Reactor's <c>ViewBuilder</c>).</param>
public sealed record LazyHStackElement<T>(
    IReadOnlyList<T> ItemsSource,
    Func<T, string> KeySelector,
    Func<T, int, Element> ItemTemplate) : LazyStackElementBase
{
    public override Orientation Orientation => Orientation.Horizontal;

    /// <summary>The space between two items, in DIPs; 8 by default, as Reactor's.</summary>
    public override double Spacing { get; init; } = 8;

    /// <summary>
    /// Unused, kept for Reactor code: Avalonia's virtualizing panel estimates an item's size from the items it has measured.
    /// </summary>
    public double EstimatedItemSize { get; init; } = 100;

    /// <summary>How many items there are.</summary>
    public int ItemCount => ItemsSource.Count;

    internal override int RowCount => ItemsSource.Count;

    internal override string? GetKeyAt(int index) => KeySelector(ItemsSource[index]);

    internal override Element BuildItemView(int index) => ItemTemplate(ItemsSource[index], index);
}

/// <summary>
/// A vertical list of <see cref="ItemCount"/> items, each built on demand from its index by <see cref="RenderItem"/>
/// (Reactor's <c>VirtualList</c>): for lists whose items come from a data source a page at a time, or are too many to
/// build up front. See <see cref="LazyStackElementBase"/>.
/// </summary>
/// <remarks>
/// Reactor's <c>VirtualList</c> is a component over a <c>LazyVStack</c>; here it is the lazy stack itself, so it is one
/// control and no component.
/// </remarks>
public sealed record VirtualListElement : LazyStackElementBase
{
    /// <summary>How many items there are.</summary>
    public required int ItemCount { get; init; }

    /// <summary>Builds the element of the item at an index; called only for the items Avalonia shows.</summary>
    public required Func<int, Element> RenderItem { get; init; }

    /// <summary>
    /// Each item's key, from its index, for items that move or are inserted: a shown item whose key stays keeps its
    /// controls and state. Null (the default) matches items by position: item 5 is always item 5.
    /// </summary>
    public Func<int, string>? GetItemKey { get; init; }

    /// <summary>
    /// The height every item is given, in DIPs, or null (the default) for each item's own: a fixed height lets Avalonia
    /// place an item it hasn't measured exactly.
    /// </summary>
    public double? ItemHeight { get; init; }

    /// <summary>
    /// Unused, kept for Reactor code: Avalonia's virtualizing panel estimates an item's height from the items it has measured.
    /// </summary>
    public double EstimatedItemHeight { get; init; } = 40;

    /// <summary>The space between two items, in DIPs; 0 by default, as Reactor's.</summary>
    public override double Spacing { get; init; }

    /// <summary>Called after each render with a handle for scrolling the list.</summary>
    public Action<VirtualListRef>? Ref { get; init; }

    /// <summary>
    /// Called with the first and last item at least partly in view when either changes, as the list scrolls, resizes or
    /// renders; (-1, -1) when no item is in view.
    /// </summary>
    public Action<int, int>? OnVisibleRangeChanged { get; init; }

    public override Orientation Orientation => Orientation.Vertical;

    internal override int RowCount => ItemCount;

    internal override string? GetKeyAt(int index) =>
        GetItemKey is { } key ? key(index) : index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal override Element BuildItemView(int index) => RenderItem(index);

    internal override double? FixedItemSize => ItemHeight;

    internal override bool PositionalKeys => GetItemKey is null;

    internal override Action<VirtualListRef>? RefCallback => Ref;

    internal override Action<int, int>? VisibleRangeCallback => OnVisibleRangeChanged;
}

/// <summary>
/// A handle for scrolling a <see cref="VirtualListElement"/>, as its <c>Ref</c> callback receives it (Reactor's
/// <c>VirtualListRef</c>).
/// </summary>
public sealed class VirtualListRef
{
    private readonly ItemsControl _list;

    internal VirtualListRef(ItemsControl list) => _list = list;

    /// <summary>The Avalonia items control the list is (Reactor's <c>Repeater</c>, an ItemsRepeater).</summary>
    public ItemsControl ItemsControl => _list;

    /// <summary>
    /// Scrolls the item at <paramref name="index"/> into view, and mounts it: with an <c>ItemHeight</c> to the top of the
    /// list, as Reactor's does, else as little as brings it in. Called from the <c>Ref</c> callback before the list is laid
    /// out (its first render), it scrolls once it is.
    /// </summary>
    public void ScrollToIndex(int index) => LazyStackItemsHost.ScrollToIndex(_list, index);

    /// <summary>How far the list is scrolled, in DIPs, along its orientation.</summary>
    public double ScrollOffset => LazyStackItemsHost.ScrollViewerOf(_list) is { } viewer ? viewer.Offset.Y : 0;

    /// <summary>
    /// Scrolls the list to <paramref name="offset"/> DIPs, as <see cref="ScrollOffset"/> read it; called before the list is
    /// laid out, once it is.
    /// </summary>
    public void RestoreScrollOffset(double offset) => LazyStackItemsHost.RestoreScrollOffset(_list, offset);
}
