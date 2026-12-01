using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Isotope.UI.Core;

namespace Isotope.UI;

// The collections of #229, as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs, with upstream's
// overloads and parameter order. Reactor's FlipView is Avalonia's Carousel, and its ItemsView a ListBox of data items
// (tools/naming/renames.json). GridView keeps Reactor's name over Avalonia's ListBox with a WrapPanel (the developer's
// rule, #228): no new control or element type. RefreshContainer has the same name in both.

public static partial class Factories
{
    /// <summary>A WrapPanel as a list box's items panel: GridView's. One instance, so it is written once (by reference).</summary>
    internal static readonly ITemplate<Panel?> WrapItemsPanel = new FuncTemplate<Panel?>(static () => new WrapPanel());

    // ── Carousel (Reactor's FlipView) ───────────────────────────────

    /// <summary>
    /// Pages of elements shown one at a time, as an Avalonia <see cref="Avalonia.Controls.Carousel"/> (Reactor's FlipView):
    /// <c>Carousel(Image("a.png"), Image("b.png"))</c>. Every page is mounted with the carousel; give the pages keys
    /// (<c>.WithKey(id)</c>) when they move. A null page is left out.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static CarouselElement Carousel(params Element?[] items) => new(Items(items));

    /// <summary>
    /// Pages with a controlled page: <paramref name="selectedIndex"/> is written when it changes, and
    /// <paramref name="onSelectedIndexChanged"/> is called with each page the user moves to.
    /// </summary>
    public static CarouselElement Carousel(int selectedIndex, Action<int>? onSelectedIndexChanged = null, params Element?[] items)
        => new(Items(items)) { SelectedIndex = selectedIndex, OnSelectedIndexChanged = onSelectedIndexChanged };

    /// <summary>Pages whose page is controlled only when <paramref name="selectedIndex"/> has a value.</summary>
    public static CarouselElement Carousel(int? selectedIndex, Action<int>? onSelectedIndexChanged = null, params Element?[] items)
        => new(Items(items))
        {
            SelectedIndex = selectedIndex is { } index ? index : Optional<int>.Unset,
            OnSelectedIndexChanged = onSelectedIndexChanged,
        };

    /// <summary>Pages whose page is controlled only when <paramref name="selectedIndex"/> is set.</summary>
    public static CarouselElement Carousel(Optional<int> selectedIndex, Action<int>? onSelectedIndexChanged = null, params Element?[] items)
        => new(Items(items)) { SelectedIndex = selectedIndex, OnSelectedIndexChanged = onSelectedIndexChanged };

    /// <summary>
    /// Pages of data items, as an Avalonia <see cref="Avalonia.Controls.Carousel"/> (Reactor's typed FlipView&lt;T&gt;):
    /// <paramref name="itemTemplate"/> builds each item's page from the item and its index, keyed by
    /// <paramref name="keySelector"/>. <c>Carousel(photos, p =&gt; p.Id, (p, i) =&gt; Image(p.Path))</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static CarouselElement<T> Carousel<T>(IReadOnlyList<T> items, Func<T, string> keySelector, Func<T, int, Element> itemTemplate)
        => new(items, keySelector, itemTemplate);

    /// <summary>Pages of data items that carry their own key (<see cref="IIsotopeKeyed"/>).</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static CarouselElement<T> Carousel<T>(IReadOnlyList<T> items, Func<T, int, Element> itemTemplate) where T : IIsotopeKeyed
        => new(items, static t => t.Key, itemTemplate);

    // ── GridView: a ListBox over a WrapPanel ────────────────────────

    /// <summary>
    /// A grid of elements to select from: Reactor's GridView, which Avalonia expresses as a
    /// <see cref="Avalonia.Controls.ListBox"/> whose items panel is a <see cref="WrapPanel"/> (#229). It builds a
    /// <see cref="ListBoxElement"/>, so every list box member and modifier applies; the items run across and wrap onto the
    /// next row. The panel doesn't virtualize, so every item is mounted when the grid is first shown.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static ListBoxElement GridView(params Element?[] items) => ListBox(items) with { ItemsPanel = WrapItemsPanel };

    /// <summary>A grid of elements with a controlled selection, as <see cref="ListBox(int, Action{int}?, Element?[])"/>.</summary>
    public static ListBoxElement GridView(int selectedIndex, Action<int>? onSelectedIndexChanged = null, params Element?[] items)
        => ListBox(selectedIndex, onSelectedIndexChanged, items) with { ItemsPanel = WrapItemsPanel };

    /// <summary>A grid of elements whose selection is controlled only when <paramref name="selectedIndex"/> has a value.</summary>
    public static ListBoxElement GridView(int? selectedIndex, Action<int>? onSelectedIndexChanged = null, params Element?[] items)
        => ListBox(selectedIndex, onSelectedIndexChanged, items) with { ItemsPanel = WrapItemsPanel };

    /// <summary>A grid of elements whose selection is controlled only when <paramref name="selectedIndex"/> is set.</summary>
    public static ListBoxElement GridView(Optional<int> selectedIndex, Action<int>? onSelectedIndexChanged = null, params Element?[] items)
        => ListBox(selectedIndex, onSelectedIndexChanged, items) with { ItemsPanel = WrapItemsPanel };

    /// <summary>
    /// A grid of data items: Reactor's typed GridView&lt;T&gt;, a <see cref="ListBox{T}(IReadOnlyList{T}, Func{T, string}, Func{T, int, Element})"/>
    /// whose items panel is a <see cref="WrapPanel"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static ListBoxElement<T> GridView<T>(IReadOnlyList<T> items, Func<T, string> keySelector, Func<T, int, Element> itemTemplate)
        => ListBox(items, keySelector, itemTemplate) with { ItemsPanel = WrapItemsPanel };

    /// <summary>A grid of data items that carry their own key (<see cref="IIsotopeKeyed"/>).</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static ListBoxElement<T> GridView<T>(IReadOnlyList<T> items, Func<T, int, Element> itemTemplate) where T : IIsotopeKeyed
        => ListBox(items, itemTemplate) with { ItemsPanel = WrapItemsPanel };

    // ── RefreshContainer ────────────────────────────────────────────

    /// <summary>
    /// <paramref name="content"/> that the user pulls to refresh, as an Avalonia
    /// <see cref="Avalonia.Controls.RefreshContainer"/>: <paramref name="onRefreshRequested"/> is called when the pull goes
    /// far enough. Put a scrolling control in it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
    public static RefreshContainerElement RefreshContainer(Element content, Action? onRefreshRequested = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new(content) { OnRefreshRequested = onRefreshRequested };
    }
}
