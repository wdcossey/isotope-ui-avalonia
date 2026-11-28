using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Isotope.UI.Core.Internal;
using Isotope.UI.Core.V1Protocol;

namespace Isotope.UI.Core;

// A lazy stack's items (#121). Upstream's LazyVStack binds an ItemsRepeater to its keyed rows (ReactorListState, edited
// by KeyedListDiff on each render) and builds a row's element in its element factory when the repeater realises the
// row; a recycled container is reused for the next row by reconciling the old row's element against the new one's.
// Here the same keyed rows are an ItemsControl's ItemsSource, over a VirtualizingStackPanel: a row's element is built
// and mounted when Avalonia prepares a container for it (PreparingContainer), reconciled in place on each render while
// it is shown, and unmounted when Avalonia recycles its container (ContainerClearing). The unmount waits for the end of
// the layout pass: Avalonia recycles a moved row's container and prepares one for it again in the next measure, so a
// shown row that moves (a keyed reorder) keeps its controls and state, and only the rows still not shown after the pass
// are unmounted.

/// <summary>A row of a lazy stack that is mounted: shown, or recycled and waiting for the end of the layout pass.</summary>
internal sealed class LazyStackMountedRow
{
    /// <summary>The element the control was last reconciled to.</summary>
    public required Element Element;

    /// <summary>The list's element it was built from: a row realised again in the same render isn't built again.</summary>
    public required LazyStackElementBase BuiltFrom;

    /// <summary>The index it was built at: a row whose index changed since (an edit before it) is built again.</summary>
    public int BuiltIndex;

    public bool IsBuiltFrom(LazyStackElementBase el, int index) => ReferenceEquals(BuiltFrom, el) && BuiltIndex == index;

    /// <summary>The mounted control; null for an element that mounts nothing.</summary>
    public UIElement? Control;

    /// <summary>The container that shows it, or null once Avalonia has recycled the container.</summary>
    public ContentPresenter? Container;
}

/// <summary>What a lazy stack keeps between renders (<see cref="Reconciler.ReactorState.LazyStack"/>).</summary>
internal sealed class LazyStackState
{
    /// <summary>The keyed rows: the items control's ItemsSource.</summary>
    public LazyStackRows Rows { get; } = new();

    /// <summary>The rows that are mounted.</summary>
    public Dictionary<ReactorRow, LazyStackMountedRow> Mounted { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>The row each realised container shows.</summary>
    public Dictionary<ContentPresenter, ReactorRow> Realised { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Mounted rows whose container was recycled, to unmount after the layout pass unless they were shown again.</summary>
    public HashSet<ReactorRow> Parked { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>The providers the list was last reconciled under, which a row mounted during layout reads.</summary>
    public ContextCapture Context { get; } = new();

    public LazyStackElementBase Element { get; set; } = null!;

    public Reconciler Reconciler { get; set; } = null!;

    public Action RequestRerender { get; set; } = null!;

    public ScrollViewer? Viewer { get; set; }

    /// <summary>The visible range last reported to OnVisibleRangeChanged.</summary>
    public (int First, int Last)? ReportedRange { get; set; }

    /// <summary>The pending end-of-layout handler (the sweep, the visible-range report, a scroll), if one is scheduled.</summary>
    public EventHandler? AfterLayout { get; set; }

    /// <summary>Whether the end-of-layout handler reports the visible range.</summary>
    public bool RangeReportPending { get; set; }

    /// <summary>A scroll asked for before the list could scroll (its template not applied, or not laid out yet).</summary>
    public Action? PendingScroll { get; set; }
}

/// <summary>
/// The lazy stacks' items (#121): upstream's keyed rows, each row's element built and mounted when Avalonia realises a
/// container for it, and unmounted after the layout pass that recycled its container. See the file's comment.
/// </summary>
internal sealed record LazyStackItemsHost : ChildrenStrategy<LazyStackElementBase, ItemsControl>, IItemsBinderStrategy
{
    internal static readonly LazyStackItemsHost Instance = new();

    // As Avalonia's ItemsControl template, a border that shows the control's background, border, corners and padding (the
    // modifiers write them on the control), around a scroll viewer over the items presenter.
    private static FuncControlTemplate<ItemsControl> Template(Orientation orientation) => new((owner, scope) =>
    {
        var presenter = new ItemsPresenter { Name = "PART_ItemsPresenter" };
        presenter[!ItemsPresenter.ItemsPanelProperty] = owner[!ItemsControl.ItemsPanelProperty];
        var viewer = new ScrollViewer
        {
            Name = "PART_ScrollViewer",
            Content = presenter,
            HorizontalScrollBarVisibility = orientation == Orientation.Horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = orientation == Orientation.Vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        };
        var border = new Border { Name = "PART_Border", Child = viewer };
        border[!Border.BackgroundProperty] = owner[!TemplatedControl.BackgroundProperty];
        border[!Border.BorderBrushProperty] = owner[!TemplatedControl.BorderBrushProperty];
        border[!Border.BorderThicknessProperty] = owner[!TemplatedControl.BorderThicknessProperty];
        border[!Border.CornerRadiusProperty] = owner[!TemplatedControl.CornerRadiusProperty];
        border[!Decorator.PaddingProperty] = owner[!TemplatedControl.PaddingProperty];
        presenter.RegisterInNameScope(scope);
        viewer.RegisterInNameScope(scope);
        border.RegisterInNameScope(scope);
        return border;
    });

    private static readonly FuncControlTemplate<ItemsControl> s_vertical = Template(Orientation.Vertical);
    private static readonly FuncControlTemplate<ItemsControl> s_horizontal = Template(Orientation.Horizontal);

    private static readonly FuncTemplate<Panel?> s_verticalPanel = new(static () => new VirtualizingStackPanel { Orientation = Orientation.Vertical });
    private static readonly FuncTemplate<Panel?> s_horizontalPanel = new(static () => new VirtualizingStackPanel { Orientation = Orientation.Horizontal });

    private static readonly EventHandler<ContainerPreparedEventArgs> s_preparing = static (sender, e) =>
    {
        var list = (ItemsControl)sender!;
        if (StateOf(list) is not { } state || e.Container is not ContentPresenter container) return;
        if ((uint)e.Index >= (uint)state.Rows.Count) return;
        Realise(list, state, state.Rows[e.Index], container, e.Index);
    };

    // Avalonia makes a container's item (the internal row) its data context once PreparingContainer has run: a row keeps
    // the list's, as a panel's child does.
    private static readonly EventHandler<ContainerPreparedEventArgs> s_prepared = static (_, e) =>
    {
        if (e.Container.DataContext is ReactorRow) e.Container.ClearValue(StyledElement.DataContextProperty);
    };

    private static readonly EventHandler<ContainerIndexChangedEventArgs> s_indexChanged = static (sender, e) =>
    {
        if (StateOf((ItemsControl)sender!) is { } state && e.Container is ContentPresenter container)
            SetSpacing(state.Element, container, e.NewIndex);
    };

    private static readonly EventHandler<ContainerClearingEventArgs> s_clearing = static (sender, e) =>
    {
        var list = (ItemsControl)sender!;
        if (StateOf(list) is not { } state || e.Container is not ContentPresenter container) return;
        if (!state.Realised.Remove(container, out var row)) return;
        if (state.Mounted.TryGetValue(row, out var mounted) && ReferenceEquals(mounted.Container, container))
        {
            mounted.Container = null;
            state.Parked.Add(row);
            ScheduleSweep(list, state);
        }
        // Avalonia clears the container's content after this; the row's control stays mounted until the sweep.
        container.ClearValue(ContentPresenter.ContentProperty);
    };

    private static readonly EventHandler<TemplateAppliedEventArgs> s_templateApplied = static (sender, e) =>
    {
        var list = (ItemsControl)sender!;
        if (StateOf(list) is not { } state) return;
        if (state.Viewer is { } old) old.ScrollChanged -= s_scrollChanged;
        state.Viewer = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
        if (state.Viewer is { } viewer) viewer.ScrollChanged += s_scrollChanged;
    };

    // A list taken out of the window lays out no more until it is back: its recycled rows are unmounted now.
    private static readonly EventHandler<VisualTreeAttachmentEventArgs> s_detached = static (sender, _) =>
    {
        if (StateOf((ItemsControl)sender!) is { } state) SweepParked(state);
    };

    private static readonly EventHandler<ScrollChangedEventArgs> s_scrollChanged = static (sender, _) =>
    {
        if (((ScrollViewer)sender!).TemplatedParent is ItemsControl list && StateOf(list) is { } state) ReportVisibleRange(state);
    };

    internal static LazyStackState? StateOf(ItemsControl list) =>
        list.GetValue(Reconciler.ReactorAttached.StateProperty)?.LazyStack;

    /// <summary>The scroll viewer in <paramref name="list"/>'s template, once it has been applied.</summary>
    internal static ScrollViewer? ScrollViewerOf(ItemsControl list) => StateOf(list)?.Viewer;

    void IItemsBinderStrategy.Bind(FrameworkElement control, Element? oldElement, Element element, Reconciler reconciler,
        Action requestRerender, bool isMount)
    {
        var list = (ItemsControl)control;
        var el = (LazyStackElementBase)element;
        var reactorState = Reconciler.GetOrCreateReactorState(list);
        var state = reactorState.LazyStack;
        if (isMount || state is null)
        {
            state = reactorState.LazyStack = new LazyStackState();
            reactorState.Element = element;
            var vertical = el.Orientation == Orientation.Vertical;
            list.Template = vertical ? s_vertical : s_horizontal;
            list.ItemsPanel = vertical ? s_verticalPanel : s_horizontalPanel;
            list.PreparingContainer += s_preparing;
            list.ContainerPrepared += s_prepared;
            list.ContainerIndexChanged += s_indexChanged;
            list.ContainerClearing += s_clearing;
            list.TemplateApplied += s_templateApplied;
            list.DetachedFromVisualTree += s_detached;
        }
        state.Element = el;
        state.Reconciler = reconciler;
        state.RequestRerender = requestRerender;
        reconciler.RefreshContextCapture(state.Context);

        if (isMount || list.ItemsSource is null)
        {
            state.Rows.Seed(Keys(el, list, reconciler));
            state.Rows.Positional = el.PositionalKeys;
            list.ItemsSource = state.Rows;
        }
        else
        {
            ApplyKeyedDiff(list, state, el, reconciler);
            RefreshShownRows(list, state, el, reconciler, requestRerender);
        }

        // A new spacing: the containers shown take it now (the others when they are prepared).
        if (oldElement is LazyStackElementBase old && old.Spacing != el.Spacing)
            foreach (var container in state.Realised.Keys) SetSpacing(el, container, list.IndexFromContainer(container));

        if (el.RefCallback is { } refCallback) refCallback(new VirtualListRef(list));
        if (el.VisibleRangeCallback is null) state.ReportedRange = null;
        // The rows in view can change without a scroll (new items, a new callback): reported after the next layout.
        else ScheduleRangeReport(list, state);
    }

    void IItemsBinderStrategy.Unbind(FrameworkElement control, Reconciler reconciler)
    {
        var list = (ItemsControl)control;
        list.PreparingContainer -= s_preparing;
        list.ContainerPrepared -= s_prepared;
        list.ContainerIndexChanged -= s_indexChanged;
        list.ContainerClearing -= s_clearing;
        list.TemplateApplied -= s_templateApplied;
        list.DetachedFromVisualTree -= s_detached;
        var reactorState = Reconciler.GetOrCreateReactorState(list);
        if (reactorState.LazyStack is not { } state) return;
        reactorState.LazyStack = null;
        if (state.Viewer is { } viewer) viewer.ScrollChanged -= s_scrollChanged;
        if (state.AfterLayout is { } after) list.LayoutUpdated -= after;
        // Each row's control leaves its container too, so the recycled containers don't hold it.
        foreach (var mounted in state.Mounted.Values)
        {
            if (mounted.Container is { } container && ReferenceEquals(container.Content, mounted.Control))
                container.ClearValue(ContentPresenter.ContentProperty);
            if (mounted.Control is { } row) reconciler.UnmountChild(row);
        }
        state.Mounted.Clear();
        state.Parked.Clear();
        state.Realised.Clear();
        list.ItemsSource = null;
        reactorState.Element = null;
    }

    // The rows' new order (inserted, removed, moved: Avalonia recycles the containers of rows that leave or move), then
    // the rows that left are unmounted at once.
    private static void ApplyKeyedDiff(ItemsControl list, LazyStackState state, LazyStackElementBase el, Reconciler reconciler)
    {
        var rows = state.Rows;
        // VirtualList with no key function and the same count: the same rows, in the same places.
        if (el.PositionalKeys && rows.Positional && rows.Count == el.RowCount) return;
        List<ReactorRow>? gone;
        if (el.PositionalKeys && rows.Positional)
            gone = rows.ResizePositional(el.RowCount); // a new count: rows added or taken at the end, with no keys to build
        else if (SameKeys(rows, el))
        {
            rows.Positional = el.PositionalKeys;
            return;
        }
        else
            gone = rows.Apply(Keys(el, list, reconciler));
        rows.Positional = el.PositionalKeys;
        if (gone is null) return;
        foreach (var row in gone)
            if (state.Mounted.ContainsKey(row)) Unmount(state, row, reconciler);
    }

    // Whether the items' keys are the rows' (the common render: the same items, or the same keys): one pass, with no set
    // unless a key repeats (Keys' "\0#n:key" for its nth repeat).
    private static bool SameKeys(LazyStackRows rows, LazyStackElementBase el)
    {
        if (rows.Count != el.RowCount) return false;
        Dictionary<string, int>? repeats = null;
        for (int i = 0; i < rows.Count; i++)
        {
            var stored = rows[i].Key;
            var key = KeyedListDiff.StateKey(el.GetKeyAt(i), i);
            if (stored.Length > 1 && stored[0] == '\0' && stored[1] == '#')
            {
                int colon = stored.IndexOf(':');
                repeats ??= new(StringComparer.Ordinal);
                var n = repeats[key] = repeats.GetValueOrDefault(key) + 1;
                if (!stored.AsSpan(colon + 1).SequenceEqual(key)
                    || !stored.AsSpan(2, colon - 2).SequenceEqual(n.ToString(System.Globalization.CultureInfo.InvariantCulture))) return false;
            }
            else if (!string.Equals(stored, key, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    // The items' keys, as upstream's lazy stack holds them (a null key is a placeholder for its position, and both are
    // reported, as upstream reports them), with each repeat of a key made distinct by its occurrence: rows are matched by
    // key, so the second "a" is matched with the last render's second "a".
    private static (int Index, string Key)[] Keys(LazyStackElementBase el, ItemsControl list, Reconciler reconciler)
    {
        var keys = KeyedListDiff.SeedKeys(el, el.RowCount, static (l, i) => l.GetKeyAt(i), reconciler._logger,
            nameof(ItemsControl), list, default);
        HashSet<string>? seen = null;
        Dictionary<string, int>? repeats = null;
        for (int i = 0; i < keys.Length; i++)
        {
            seen ??= new HashSet<string>(keys.Length, StringComparer.Ordinal);
            var key = keys[i].Key;
            if (seen.Add(key)) continue;
            repeats ??= new(StringComparer.Ordinal);
            var n = repeats[key] = repeats.GetValueOrDefault(key) + 1;
            // '\0' then '#': no authored key (escaped to "\0\0...") nor null placeholder ("\0" and digits) starts so.
            keys[i] = (i, "\0#" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + key);
        }
        return keys;
    }

    // The rows still shown are built again from a new element and reconciled in place; a recycled row waiting for the
    // sweep is built again only if it is shown again.
    private static void RefreshShownRows(ItemsControl list, LazyStackState state, LazyStackElementBase el, Reconciler reconciler,
        Action requestRerender)
    {
        if (state.Realised.Count == 0) return;
        // Copied: a row's reconcile can run app code, which doesn't change the realised set, but stay safe.
        foreach (var (container, row) in state.Realised.ToArray())
        {
            if (!state.Mounted.TryGetValue(row, out var mounted) || !ReferenceEquals(mounted.Container, container)) continue;
            Update(list, state, row, mounted, el, reconciler, requestRerender);
        }
    }

    private static void Update(ItemsControl list, LazyStackState state, ReactorRow row, LazyStackMountedRow mounted,
        LazyStackElementBase el, Reconciler reconciler, Action requestRerender)
    {
        // The same list element at the same index (a component in a row re-renders itself, or reads a context value that
        // changed): the row's element is reconciled against itself, so the reconciler descends only where it must.
        var next = mounted.IsBuiltFrom(el, row.Index) ? mounted.Element : Build(el, row.Index, reconciler);
        var old = mounted.Element;
        mounted.Element = next;
        mounted.BuiltFrom = el;
        mounted.BuiltIndex = row.Index;
        var existing = mounted.Control;
        var value = reconciler.ReconcileV1Child(old, next, existing, requestRerender);
        if (ReferenceEquals(existing, value)) return;
        mounted.Control = value;
        value?.SetValue(Reconciler.ItemsOwnerProperty, list);
        if (mounted.Container is { } shownIn) shownIn.Content = value;
    }

    // A row's container is being prepared: the row is mounted (or, mounted and recycled, taken back from the sweep and
    // brought up to date), and its control becomes the container's content before Avalonia's preparation, which then
    // leaves the content alone.
    private static void Realise(ItemsControl list, LazyStackState state, ReactorRow row, ContentPresenter container, int index)
    {
        if (state.Realised.TryGetValue(container, out var shown) && !ReferenceEquals(shown, row)
            && state.Mounted.TryGetValue(shown, out var previous) && ReferenceEquals(previous.Container, container))
        {
            previous.Container = null;
            state.Parked.Add(shown);
            ScheduleSweep(list, state);
        }
        state.Realised[container] = row;
        SetSpacing(state.Element, container, index);
        var reconciler = state.Reconciler;
        if (state.Mounted.TryGetValue(row, out var mounted))
        {
            state.Parked.Remove(row);
            if (mounted.Container is { } other && !ReferenceEquals(other, container))
            {
                if (state.Realised.TryGetValue(other, out var shownThere) && ReferenceEquals(shownThere, row)) state.Realised.Remove(other);
                if (ReferenceEquals(other.Content, mounted.Control)) other.ClearValue(ContentPresenter.ContentProperty);
            }
            mounted.Container = container;
            if (!mounted.IsBuiltFrom(state.Element, row.Index))
            {
                using (reconciler.EnterRealization(state.Context))
                    Update(list, state, row, mounted, state.Element, reconciler, state.RequestRerender);
            }
        }
        else
        {
            // Recorded before the build, so a build or mount that leaves (an exception the app asked to propagate, a refused
            // item) isn't tried again on every layout pass: the row is mounted, with nothing to show.
            mounted = new LazyStackMountedRow { Element = Factories.Empty(), BuiltFrom = state.Element, BuiltIndex = row.Index, Container = container };
            state.Mounted[row] = mounted;
            Element element;
            using (reconciler.EnterRealization(state.Context))
                element = Build(state.Element, row.Index, reconciler);
            mounted.Element = element;
            using (reconciler.EnterRealization(state.Context))
                mounted.Control = reconciler.MountItem(element, state.RequestRerender);
            mounted.Control?.SetValue(Reconciler.ItemsOwnerProperty, list);
        }
        container.Content = mounted.Control;
    }

    // The row's element from the item template. A template that throws shows the in-tree fallback in the row, as a row
    // whose mount throws does (during layout no error boundary is rendering); a null or a Group is the app's mistake, refused.
    private static Element Build(LazyStackElementBase el, int index, Reconciler reconciler)
    {
        Element element;
        try
        {
            element = el.BuildItemView(index);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            return Sized(el, reconciler.FailedItem(ex));
        }
        switch (element)
        {
            case null:
                throw new InvalidOperationException($"The item template returned null for the item at {index}: return an element, Empty() for none.");
            case GroupElement:
                throw new InvalidOperationException($"The item template returned a Group for the item at {index}: return one element per item (a VStack or HStack for several).");
        }
        return Sized(el, element);
    }

    // A fixed item size (VirtualList's ItemHeight) on the row's element, as upstream's.
    private static Element Sized(LazyStackElementBase el, Element element) => el.FixedItemSize is { } size
        ? el.Orientation == Orientation.Vertical ? element.Height(size) : element.Width(size)
        : element;

    // StackPanel's spacing, as a margin before every item but the first.
    private static void SetSpacing(LazyStackElementBase el, ContentPresenter container, int index)
    {
        var gap = index > 0 ? el.Spacing : 0;
        container.Margin = el.Orientation == Orientation.Vertical ? new Thickness(0, gap, 0, 0) : new Thickness(gap, 0, 0, 0);
    }

    private static void ScheduleRangeReport(ItemsControl list, LazyStackState state)
    {
        state.RangeReportPending = true;
        ScheduleAfterLayout(list, state);
    }

    private static void ScheduleSweep(ItemsControl list, LazyStackState state) => ScheduleAfterLayout(list, state);

    // One handler for the end of the next layout pass: the sweep of recycled rows, the visible-range report and a scroll
    // asked for before the list could scroll. A pass is queued (the arrange invalidated), as a render that changes nothing
    // the layout reads would queue none.
    private static void ScheduleAfterLayout(ItemsControl list, LazyStackState state)
    {
        if (state.AfterLayout is not null) return;
        EventHandler after = null!;
        after = (_, _) =>
        {
            list.LayoutUpdated -= after;
            if (!ReferenceEquals(state.AfterLayout, after)) return;
            state.AfterLayout = null;
            SweepParked(state);
            if (state.PendingScroll is { } scroll && state.Viewer is not null && list.ItemsPanelRoot is not null)
            {
                state.PendingScroll = null;
                scroll();
            }
            if (state.RangeReportPending)
            {
                state.RangeReportPending = false;
                ReportVisibleRange(state);
            }
            if (state.PendingScroll is not null) ScheduleAfterLayout(list, state);
        };
        state.AfterLayout = after;
        list.LayoutUpdated += after;
        list.InvalidateArrange();
    }

    /// <summary>
    /// Scrolls the item at <paramref name="index"/> into view: with a fixed item size to the top, as upstream's VirtualList
    /// does (index × (size + spacing)), else as little as brings it in (Avalonia's ScrollIntoView). Asked before the list
    /// can scroll (a Ref callback on the first render), it scrolls after the next layout.
    /// </summary>
    internal static void ScrollToIndex(ItemsControl list, int index)
    {
        if (StateOf(list) is not { } state || index < 0 || index >= state.Rows.Count) return;
        if (state.Viewer is not { } viewer || list.ItemsPanelRoot is null)
        {
            state.PendingScroll = () => ScrollToIndex(list, index);
            ScheduleAfterLayout(list, state);
            return;
        }
        var el = state.Element;
        if (el.FixedItemSize is { } size)
        {
            var offset = index * (size + el.Spacing);
            viewer.Offset = el.Orientation == Orientation.Vertical ? viewer.Offset.WithY(offset) : viewer.Offset.WithX(offset);
        }
        else
            list.ScrollIntoView(index);
    }

    /// <summary>Scrolls to <paramref name="offset"/> DIPs along the list; asked before the list can scroll, after the next layout.</summary>
    internal static void RestoreScrollOffset(ItemsControl list, double offset)
    {
        if (StateOf(list) is not { } state) return;
        if (state.Viewer is not { } viewer || list.ItemsPanelRoot is null)
        {
            state.PendingScroll = () => RestoreScrollOffset(list, offset);
            ScheduleAfterLayout(list, state);
            return;
        }
        viewer.Offset = state.Element.Orientation == Orientation.Vertical ? viewer.Offset.WithY(offset) : viewer.Offset.WithX(offset);
    }

    // The recycled rows that weren't shown again in the layout pass: unmounted.
    private static void SweepParked(LazyStackState state)
    {
        if (state.Parked.Count == 0) return;
        var parked = state.Parked.ToArray();
        state.Parked.Clear();
        foreach (var row in parked)
            if (state.Mounted.TryGetValue(row, out var mounted) && mounted.Container is null)
                Unmount(state, row, state.Reconciler);
    }

    private static void Unmount(LazyStackState state, ReactorRow row, Reconciler reconciler)
    {
        if (!state.Mounted.Remove(row, out var mounted)) return;
        state.Parked.Remove(row);
        if (mounted.Container is { } container)
        {
            state.Realised.Remove(container);
            if (ReferenceEquals(container.Content, mounted.Control)) container.ClearValue(ContentPresenter.ContentProperty);
        }
        if (mounted.Control is { } control) reconciler.UnmountChild(control);
    }

    // The first and last item at least partly in the viewport, reported when they change.
    private static void ReportVisibleRange(LazyStackState state)
    {
        if (state.Element.VisibleRangeCallback is not { } callback || state.Viewer is not { } viewer) return;
        var vertical = state.Element.Orientation == Orientation.Vertical;
        double start = vertical ? viewer.Offset.Y : viewer.Offset.X;
        double end = start + (vertical ? viewer.Viewport.Height : viewer.Viewport.Width);
        int first = int.MaxValue, last = -1;
        foreach (var (container, row) in state.Realised)
        {
            var bounds = container.Bounds;
            double lo = vertical ? bounds.Top : bounds.Left, hi = vertical ? bounds.Bottom : bounds.Right;
            if (hi <= start || lo >= end) continue;
            first = Math.Min(first, row.Index);
            last = Math.Max(last, row.Index);
        }
        // No item in view (no items, or a list too small to show one): (-1, -1).
        if (last < 0) first = -1;
        if (state.ReportedRange == (first, last)) return;
        state.ReportedRange = (first, last);
        callback(first, last);
    }
}
