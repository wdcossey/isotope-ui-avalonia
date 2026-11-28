using Isotope.UI.Core;

namespace Isotope.UI;

// The lazy stack factories (#121), as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs
// (LazyVStack, LazyHStack) and src/Reactor/Controls/Virtualization/VirtualListFactories.cs (VirtualList), with upstream's
// overloads and parameter order, and Avalonia's parameter names as ListBox<T>'s (itemTemplate for Reactor's viewBuilder).
// VirtualList's estimatedItemHeight (and the lazy stacks' EstimatedItemSize) is kept and unused: Avalonia's virtualizing
// panel estimates from the items it has measured. It stays in Reactor's place, so Reactor's positional arguments after it
// keep their meaning.

public static partial class Factories
{
    /// <summary>
    /// A vertical, scrolling stack of data items that builds and mounts only the items Avalonia shows (Reactor's
    /// LazyVStack): <paramref name="itemTemplate"/> builds an item's element from the item and its index, keyed by
    /// <paramref name="keySelector"/>. <c>LazyVStack(people, p =&gt; p.Id, (p, i) =&gt; TextBlock(p.Name))</c>. An item that
    /// scrolls out of view is unmounted; one that moves while shown keeps its state.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static LazyVStackElement<T> LazyVStack<T>(IReadOnlyList<T> items, Func<T, string> keySelector, Func<T, int, Element> itemTemplate)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(itemTemplate);
        return new(items, keySelector, itemTemplate);
    }

    /// <summary>
    /// A vertical lazy stack of data items that carry their own key (<see cref="IReactorKeyed"/>). See
    /// <see cref="LazyVStack{T}(IReadOnlyList{T}, Func{T, string}, Func{T, int, Element})"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static LazyVStackElement<T> LazyVStack<T>(IReadOnlyList<T> items, Func<T, int, Element> itemTemplate) where T : IReactorKeyed
        => LazyVStack(items, static t => t.Key, itemTemplate);

    /// <summary>
    /// A horizontal, scrolling stack of data items that builds and mounts only the items Avalonia shows (Reactor's
    /// LazyHStack). See <see cref="LazyVStack{T}(IReadOnlyList{T}, Func{T, string}, Func{T, int, Element})"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static LazyHStackElement<T> LazyHStack<T>(IReadOnlyList<T> items, Func<T, string> keySelector, Func<T, int, Element> itemTemplate)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(itemTemplate);
        return new(items, keySelector, itemTemplate);
    }

    /// <summary>
    /// A horizontal lazy stack of data items that carry their own key (<see cref="IReactorKeyed"/>). See
    /// <see cref="LazyHStack{T}(IReadOnlyList{T}, Func{T, string}, Func{T, int, Element})"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static LazyHStackElement<T> LazyHStack<T>(IReadOnlyList<T> items, Func<T, int, Element> itemTemplate) where T : IReactorKeyed
        => LazyHStack(items, static t => t.Key, itemTemplate);

    /// <summary>
    /// A vertical, scrolling list of <paramref name="itemCount"/> items (Reactor's VirtualList): <paramref name="renderItem"/>
    /// builds an item's element from its index, only for the items Avalonia shows.
    /// <c>VirtualList(10_000, i =&gt; TextBlock($"Item {i}"), itemHeight: 32)</c>.
    /// </summary>
    /// <param name="itemCount">How many items there are.</param>
    /// <param name="renderItem">Builds the element of the item at an index.</param>
    /// <param name="getItemKey">Each item's key, from its index, for items that move or are inserted; null (the default)
    /// matches items by position.</param>
    /// <param name="itemHeight">The height every item is given, in DIPs; null (the default) for each item's own.</param>
    /// <param name="estimatedItemHeight">Unused: Avalonia's virtualizing panel estimates an item's height from the items it
    /// has measured. Kept in Reactor's place, so the arguments after it keep their meaning.</param>
    /// <param name="spacing">The space between two items, in DIPs.</param>
    /// <param name="ref">Called after each render with a handle for scrolling the list.</param>
    /// <param name="onVisibleRangeChanged">Called with the first and last visible item's index when either changes; (-1, -1)
    /// when none is in view.</param>
    /// <exception cref="ArgumentNullException"><paramref name="renderItem"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="itemCount"/> is negative.</exception>
    public static VirtualListElement VirtualList(
        int itemCount,
        Func<int, Element> renderItem,
        Func<int, string>? getItemKey = null,
        double? itemHeight = null,
        double estimatedItemHeight = 40,
        double spacing = 0,
        Action<VirtualListRef>? @ref = null,
        Action<int, int>? onVisibleRangeChanged = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        ArgumentNullException.ThrowIfNull(renderItem);
        return new VirtualListElement
        {
            ItemCount = itemCount,
            RenderItem = renderItem,
            GetItemKey = getItemKey,
            ItemHeight = itemHeight,
            EstimatedItemHeight = estimatedItemHeight,
            Spacing = spacing,
            Ref = @ref,
            OnVisibleRangeChanged = onVisibleRangeChanged,
        };
    }
}
