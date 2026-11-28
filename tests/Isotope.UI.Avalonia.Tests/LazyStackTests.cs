using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The lazy stacks (#121, Reactor's LazyVStack, LazyHStack and VirtualList): only the rows Avalonia shows are built and
/// mounted, shown rows are reconciled in place and keep their state across keyed moves, a row scrolled out of view is
/// unmounted, and VirtualList's handle, visible range, item height and spacing, in a headless window.
/// </summary>
public sealed class LazyStackTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host, double width = 300, double height = 300)
    {
        var window = new Window { Width = width, Height = height, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Layout(window);
        return window;
    }

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static ItemsControl List(TestHost host) => host.All<ItemsControl>()[0];

    // The control a shown row's container holds, or null when the row isn't shown.
    private static Control? Row(ItemsControl list, int index) => (list.ContainerFromIndex(index) as ContentPresenter)?.Content as Control;

    private static string? TextOf(object? item) => item switch
    {
        TextBlock t => t.Text,
        Decorator d => TextOf(d.Child),
        Panel p => p.Children.Count > 0 ? TextOf(p.Children[0]) : null,
        _ => null,
    };

    // The texts of the shown rows, in order.
    private static List<string?> Shown(ItemsControl list) => list.GetRealizedContainers()
        .OrderBy(list.IndexFromContainer)
        .Select(c => TextOf(((ContentPresenter)c).Content))
        .ToList();

    private static int MountedRows(ItemsControl list) => LazyStackItemsHost.StateOf(list)!.Mounted.Count;

    private static void ScrollTo(Window window, ItemsControl list, int index)
    {
        list.ScrollIntoView(index);
        Layout(window);
    }

    private sealed record Person(string Id, string Name);

    [AvaloniaFact]
    public void A_hundred_thousand_items_build_and_mount_only_the_rows_in_view()
    {
        int built = 0;
        var host = new TestHost(() => VirtualList(100_000, i =>
        {
            built++;
            return TextBlock("Item " + i);
        }, itemHeight: 30));
        Show(host);
        var list = List(host);

        Assert.Equal(100_000, list.ItemCount);
        var shown = list.GetRealizedContainers().Count();
        Assert.InRange(shown, 10, 12); // 300 high, rows 30 high
        Assert.Equal(shown, built);
        Assert.Equal(shown, MountedRows(list));
        Assert.Equal("Item 0", TextOf(Row(list, 0)));
    }

    [AvaloniaFact]
    public void Shown_rows_are_reconciled_in_place_on_each_render()
    {
        var label = "a";
        var people = new[] { new Person("1", "Ann"), new Person("2", "Bo") };
        var host = new TestHost(() => LazyVStack(people, p => p.Id, (p, i) => TextBlock($"{label}:{p.Name}:{i}")));
        Show(host);
        var list = List(host);
        var first = Row(list, 0);
        Assert.Equal(["a:Ann:0", "a:Bo:1"], Shown(list));

        label = "b";
        host.Render();
        Assert.Equal(["b:Ann:0", "b:Bo:1"], Shown(list));
        Assert.Same(first, Row(list, 0));
    }

    [AvaloniaFact]
    public void A_shown_row_keeps_its_control_and_component_state_across_a_keyed_reorder()
    {
        string[] keys = ["a", "b", "c"];
        var setters = new Dictionary<string, Action<int>>();
        int mounts = 0, cleanups = 0;
        Element RowOf(string key) => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            setters[key] = setN;
            ctx.UseEffect(() =>
            {
                mounts++;
                return () => cleanups++;
            });
            return TextBlock(key + " " + n);
        });
        var host = new TestHost(() => LazyVStack(keys, k => k, (k, _) => RowOf(k)));
        var window = Show(host);
        var list = List(host);
        setters["b"](5);
        host.Flush();
        Layout(window);
        var b = Row(list, 1);
        Assert.Equal(["a 0", "b 5", "c 0"], Shown(list));

        keys = ["c", "b", "a"];
        host.Render();
        Layout(window);
        Assert.Equal(["c 0", "b 5", "a 0"], Shown(list));
        Assert.Same(b, Row(list, 1));
        Assert.Equal(3, mounts);
        Assert.Equal(0, cleanups);

        // The moved component re-renders itself in its new place: the dirty path goes through the list.
        setters["a"](7);
        host.Flush();
        Assert.Equal(["c 0", "b 5", "a 7"], Shown(list));

        host.Unmount();
        Assert.Equal(3, cleanups);
    }

    [AvaloniaFact]
    public void A_row_scrolled_out_of_view_is_unmounted_and_mounts_afresh_when_it_comes_back()
    {
        var setters = new Dictionary<int, Action<int>>();
        int cleanups = 0;
        var host = new TestHost(() => VirtualList(10_000, i => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            setters[i] = setN;
            ctx.UseEffect(() => () => cleanups++);
            return TextBlock(i + " " + n);
        }), itemHeight: 30));
        var window = Show(host);
        var list = List(host);
        setters[1](5);
        host.Flush();
        Assert.Equal("1 5", TextOf(Row(list, 1)));
        var shown = MountedRows(list);

        ScrollTo(window, list, 5000);
        Assert.Null(Row(list, 1));
        Assert.Equal(shown, cleanups); // every row that was in view, unmounted
        Assert.InRange(MountedRows(list), 1, shown + 1);

        ScrollTo(window, list, 0);
        Assert.Equal("1 0", TextOf(Row(list, 1))); // its state went with it
    }

    [AvaloniaFact]
    public void A_component_in_a_row_re_renders_itself_and_hears_a_context_change_when_the_list_is_unchanged()
    {
        Action<int>? set = null;
        var suffix = "1";
        // One element for every render: a row is reached only through the dirty path or the context check.
        var list = VirtualList(100, i => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            if (i == 0) set = setN;
            return TextBlock($"{i}:{n}{ctx.UseContext(Suffix)}");
        }));
        var host = new TestHost(() => VStack(list).Provide(Suffix, suffix));
        var window = Show(host);
        var items = List(host);
        Assert.Equal("0:01", TextOf(Row(items, 0)));

        set!(4);
        host.Flush();
        Assert.Equal("0:41", TextOf(Row(items, 0)));

        suffix = "2";
        host.Render();
        Assert.Equal("0:42", TextOf(Row(items, 0)));

        // A row first shown after the change reads the providers the list was last rendered under.
        ScrollTo(window, items, 99);
        Assert.Equal("99:02", TextOf(Row(items, 99)));
    }

    private static readonly Context<string> Suffix = new("-");

    [AvaloniaFact]
    public void A_removed_row_is_unmounted_at_once_and_an_inserted_one_mounts_when_shown()
    {
        var keys = new List<string> { "a", "b", "c" };
        var cleanups = new List<string>();
        var host = new TestHost(() => LazyVStack(keys.ToArray(), k => k, (k, _) => Component(ctx =>
        {
            ctx.UseEffect(() => () => cleanups.Add(k));
            return TextBlock(k);
        })));
        var window = Show(host);
        var list = List(host);

        keys = ["a", "x", "c"];
        host.Render();
        Assert.Equal(["b"], cleanups);
        Layout(window);
        Assert.Equal(["a", "x", "c"], Shown(list));
        Assert.Equal(3, MountedRows(list));
    }

    // The changes the list raises to Avalonia, as their actions.
    private static List<NotifyCollectionChangedAction> Changes(ItemsControl list)
    {
        var changes = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)list.ItemsSource!).CollectionChanged += (_, e) => changes.Add(e.Action);
        return changes;
    }

    [AvaloniaFact]
    public void A_few_edits_are_raised_one_at_a_time_and_a_reorder_of_many_rows_once_keeping_a_shown_row_s_state()
    {
        var keys = Enumerable.Range(0, 1000).Select(i => "k" + i).ToList();
        var setters = new Dictionary<string, Action<int>>();
        int cleanups = 0;
        var host = new TestHost(() => LazyVStack(keys.ToArray(), k => k, (k, _) => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            setters[k] = setN;
            ctx.UseEffect(() => () => cleanups++);
            return TextBlock(k + " " + n);
        })) with { Spacing = 0 });
        var window = Show(host);
        var list = List(host);
        var changes = Changes(list);
        setters["k0"](3);
        setters["k2"](4);
        setters["k3"](6);
        host.Flush();

        // A swap and an insertion in the middle: three edits (a move, an insertion, nothing else), raised as such.
        keys = ["k1", "k0", .. keys.Skip(2).Take(498), "new", .. keys.Skip(500)];
        host.Render();
        Layout(window);
        Assert.Equal([NotifyCollectionChangedAction.Move, NotifyCollectionChangedAction.Add], changes);
        Assert.Equal(["k1 0", "k0 3", "k2 4"], Shown(list).Take(3));
        Assert.Equal(0, cleanups);

        // k2, k0 and k1 first, and the rest reversed: past the edit limit, one Reset; the shown rows that stay in view keep
        // their state.
        changes.Clear();
        var shown = MountedRows(list);
        keys = ["k2", "k0", "k1", .. Enumerable.Reverse(keys.Skip(3))];
        host.Render();
        Layout(window);
        Assert.Equal([NotifyCollectionChangedAction.Reset], changes);
        Assert.Equal(["k2 4", "k0 3", "k1 0", "k999 0"], Shown(list).Take(4));
        Assert.Equal(shown - 3, cleanups); // the rest of the rows in view went out of it
        ScrollTo(window, list, 1000); // 1,001 rows since the insertion
        Assert.Equal("k3 0", TextOf(Row(list, 1000))); // k3 was scrolled away (unmounted), so its count went too // k2 was scrolled away (unmounted), so its count went too
    }

    [AvaloniaFact]
    public void Repeated_keys_are_matched_by_occurrence()
    {
        string[] keys = ["a", "a", "b"];
        var host = new TestHost(() => LazyVStack(keys, k => k, (k, i) => TextBlock($"{k}{i}")));
        var window = Show(host);
        var list = List(host);
        var firstA = Row(list, 0);
        var secondA = Row(list, 1);

        keys = ["b", "a", "a"];
        host.Render();
        Layout(window);
        Assert.Equal(["b0", "a1", "a2"], Shown(list));
        Assert.Same(firstA, Row(list, 1));
        Assert.Same(secondA, Row(list, 2));
        Assert.Equal(3, list.ItemCount);
    }

    [AvaloniaFact]
    public void A_positional_virtual_list_keeps_its_rows_when_the_count_is_unchanged_and_grows_at_the_end()
    {
        int count = 3, version = 0;
        var host = new TestHost(() => VirtualList(count, i => TextBlock($"{i}.{version}")));
        var window = Show(host);
        var list = List(host);
        var first = Row(list, 0);

        version = 1;
        host.Render();
        Assert.Equal(["0.1", "1.1", "2.1"], Shown(list));
        Assert.Same(first, Row(list, 0));

        count = 5;
        host.Render();
        Layout(window);
        Assert.Equal(["0.1", "1.1", "2.1", "3.1", "4.1"], Shown(list));
        Assert.Same(first, Row(list, 0));
    }

    [AvaloniaFact]
    public void Item_height_and_spacing_place_the_rows()
    {
        var host = new TestHost(() => VirtualList(100, i => TextBlock("Item " + i), itemHeight: 24, spacing: 6));
        Show(host);
        var list = List(host);
        var c0 = list.ContainerFromIndex(0)!;
        var c1 = list.ContainerFromIndex(1)!;
        var c2 = list.ContainerFromIndex(2)!;
        Assert.Equal(24, Row(list, 0)!.Bounds.Height);
        Assert.Equal(0, c0.Margin.Top);
        Assert.Equal(6, c1.Margin.Top);
        Assert.Equal(30, c2.Bounds.Top - c1.Bounds.Top);
    }

    [AvaloniaFact]
    public void A_lazy_vertical_stack_spaces_its_rows_8_apart_by_default_as_Reactor_s()
    {
        var host = new TestHost(() => LazyVStack(new[] { "a", "b" }, k => k, (k, _) => TextBlock(k).Height(20)));
        Show(host);
        var list = List(host);
        Assert.Equal(28, list.ContainerFromIndex(1)!.Bounds.Top - list.ContainerFromIndex(0)!.Bounds.Top);
    }

    [AvaloniaFact]
    public void The_ref_scrolls_to_an_index_and_saves_and_restores_the_offset()
    {
        VirtualListRef? handle = null;
        var host = new TestHost(() => VirtualList(10_000, i => TextBlock("Item " + i), itemHeight: 30, @ref: r => handle = r));
        var window = Show(host);
        var list = List(host);
        Assert.NotNull(handle);
        Assert.Same(list, handle!.ItemsControl);

        handle.ScrollToIndex(5000);
        Layout(window);
        Assert.Equal("Item 5000", TextOf(Row(list, 5000)));
        var saved = handle.ScrollOffset;
        Assert.True(saved > 0);

        handle.RestoreScrollOffset(0);
        Layout(window);
        Assert.Equal(0, handle.ScrollOffset);
        Assert.Equal("Item 0", TextOf(Row(list, 0)));

        handle.RestoreScrollOffset(saved);
        Layout(window);
        Assert.Equal("Item 5000", TextOf(Row(list, 5000)));
    }

    [AvaloniaFact]
    public void The_visible_range_is_reported_as_the_list_scrolls()
    {
        var ranges = new List<(int, int)>();
        var host = new TestHost(() => VirtualList(1000, i => TextBlock("Item " + i), itemHeight: 30,
            onVisibleRangeChanged: (first, last) => ranges.Add((first, last))));
        var window = Show(host);
        var list = List(host);
        Assert.Equal((0, 9), ranges[^1]); // 300 high: rows 0 to 9

        LazyStackItemsHost.ScrollViewerOf(list)!.Offset = new Vector(0, 3000);
        Layout(window);
        Assert.Equal((100, 109), ranges[^1]);
    }

    [AvaloniaFact]
    public void A_lazy_horizontal_stack_lays_out_and_scrolls_across()
    {
        var items = Enumerable.Range(0, 1000).Select(i => "k" + i).ToArray();
        var host = new TestHost(() => LazyHStack(items, k => k, (k, _) => TextBlock(k).Width(50)) with { Spacing = 0 });
        var window = Show(host);
        var list = List(host);
        Assert.InRange(list.GetRealizedContainers().Count(), 6, 8);
        Assert.Equal(50, list.ContainerFromIndex(1)!.Bounds.Left);
        var viewer = LazyStackItemsHost.ScrollViewerOf(list)!;
        Assert.Equal(global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, viewer.HorizontalScrollBarVisibility);
        Assert.Equal(global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, viewer.VerticalScrollBarVisibility);

        ScrollTo(window, list, 900);
        Assert.Equal("k900", TextOf(Row(list, 900)));
    }

    [AvaloniaFact]
    public void A_row_that_throws_when_it_is_shown_shows_the_fallback_in_its_place()
    {
        // A throw outside a component's render (a component's own render error is its node's): the row's mount fails.
        var host = new TestHost(() => VirtualList(3, i => i == 1
            ? TextBlock("Item 1").Set(_ => throw new InvalidOperationException("row 1 failed"))
            : TextBlock("Item " + i)));
        Show(host);
        var list = List(host);
        Assert.Equal("Item 0", TextOf(Row(list, 0)));
        Assert.Equal("Item 2", TextOf(Row(list, 2)));
        Assert.Contains(AllTexts(Row(list, 1)), t => t.Contains("row 1 failed", StringComparison.Ordinal));
    }

    // Every text under a control: its text blocks', its content's and its children's.
    private static IEnumerable<string> AllTexts(object? c) => c switch
    {
        TextBlock t => t.Text is { } s ? [s] : [],
        Decorator d => AllTexts(d.Child),
        Panel p => p.Children.SelectMany(AllTexts),
        ContentControl cc => AllTexts(cc.Content),
        _ => [],
    };

    [AvaloniaFact]
    public void A_null_item_is_refused_and_the_setter_runs_on_the_items_control()
    {
        ItemsControl? configured = null;
        var host = new TestHost(() => VirtualList(1, _ => TextBlock("x")).Set(c => configured = c));
        Show(host);
        Assert.Same(List(host), configured);

        var refused = new TestHost(() => VirtualList(1, _ => null!));
        Assert.Throws<InvalidOperationException>(() => Show(refused));
    }

    [AvaloniaFact]
    public void The_guide_s_example_keeps_a_star_across_scrolling_and_scrolls_to_the_middle()
    {
        var messages = Enumerable.Range(0, 500).Select(i => new LazyStackExamples.Message("m" + i, "From " + i, "Subject " + i)).ToArray();
        var host = new TestHost(() => Component(ctx => LazyStackExamples.Inbox(ctx, messages)));
        var window = Show(host, height: 700);
        var lists = host.All<ItemsControl>();
        var inbox = lists[0];
        var star = (CheckBox)((StackPanel)Row(inbox, 1)!).Children[0];
        star.IsChecked = true;
        host.Flush();
        Layout(window);

        ScrollTo(window, inbox, 499);
        Assert.Null(Row(inbox, 1));
        ScrollTo(window, inbox, 0);
        Assert.True(((CheckBox)((StackPanel)Row(inbox, 1)!).Children[0]).IsChecked); // the star lives above the list
        Assert.False(((CheckBox)((StackPanel)Row(inbox, 2)!).Children[0]).IsChecked);

        Assert.Contains("Showing 0 to 8", host.Texts()); // 240 high, rows 28 high
        host.All<Button>().Single().RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        Layout(window);
        host.Flush();
        Assert.Equal("Row 50,000", TextOf(Row(lists[1], 50_000)));
        Assert.Contains("Showing 50,000 to 50,008", host.Texts()); // a fixed height: to the top, as Reactor's
    }

    [AvaloniaFact]
    public void A_new_spacing_reaches_the_rows_shown_and_the_chrome_modifiers_show_on_its_border()
    {
        double spacing = 4;
        var host = new TestHost(() => VirtualList(100, i => TextBlock("Item " + i), itemHeight: 20, spacing: spacing)
            .Background("White").Padding(6).WithBorder("Gray", 2).CornerRadius(3));
        var window = Show(host);
        var list = List(host);
        Assert.Equal(4, list.ContainerFromIndex(1)!.Margin.Top);

        spacing = 10;
        host.Render();
        Layout(window);
        Assert.Equal(10, list.ContainerFromIndex(1)!.Margin.Top);
        Assert.Equal(30, list.ContainerFromIndex(2)!.Bounds.Top - list.ContainerFromIndex(1)!.Bounds.Top);

        var border = (Border)global::Avalonia.VisualTree.VisualExtensions.GetVisualChildren(list).Single();
        Assert.Equal(global::Avalonia.Media.Colors.White, ((global::Avalonia.Media.ISolidColorBrush)border.Background!).Color);
        Assert.Equal(new Thickness(6), border.Padding);
        Assert.Equal(new Thickness(2), border.BorderThickness);
        Assert.NotNull(border.BorderBrush);
        Assert.Equal(new CornerRadius(3), border.CornerRadius);
    }

    [AvaloniaFact]
    public void A_template_that_throws_when_a_row_is_shown_shows_the_fallback_in_the_row()
    {
        var logger = new ListLogger();
        var host = new TestHost(() => VirtualList(3, i => i == 1
            ? throw new InvalidOperationException("template 1 failed")
            : TextBlock("Item " + i)), logger);
        var window = Show(host);
        var list = List(host);
        Assert.Equal("Item 0", TextOf(Row(list, 0)));
        Assert.Contains(AllTexts(Row(list, 1)), t => t.Contains("template 1 failed", StringComparison.Ordinal));
        Assert.Equal("Item 2", TextOf(Row(list, 2)));
        Layout(window); // and again: nothing leaves the layout pass
        Assert.Single(logger.Entries, e => e.Message.Contains("template threw", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void Reactor_s_positional_estimated_item_height_is_accepted_so_spacing_keeps_its_place()
    {
        // Reactor's VirtualList(itemCount, renderItem, getItemKey, itemHeight, estimatedItemHeight, spacing).
        var host = new TestHost(() => VirtualList(10, i => TextBlock("Item " + i), null, 20, 50, 3));
        Show(host);
        var list = List(host);
        Assert.Equal(3, list.ContainerFromIndex(1)!.Margin.Top);
        Assert.Equal(50, ((VirtualListElement)LazyStackItemsHost.StateOf(list)!.Element).EstimatedItemHeight);
    }

    [AvaloniaFact]
    public void The_visible_range_is_reported_for_a_callback_added_later_and_as_minus_one_when_nothing_is_shown()
    {
        var ranges = new List<(int, int)>();
        int count = 100;
        bool listen = false;
        var host = new TestHost(() => VirtualList(count, i => TextBlock("Item " + i), itemHeight: 30,
            onVisibleRangeChanged: listen ? (first, last) => ranges.Add((first, last)) : null));
        var window = Show(host);

        listen = true;
        host.Render();
        Layout(window);
        Assert.Equal([(0, 9)], ranges); // without a scroll

        count = 0;
        host.Render();
        Layout(window);
        Assert.Equal((-1, -1), ranges[^1]);
    }

    [AvaloniaFact]
    public void Repeated_keys_are_reported_once_and_a_render_with_the_same_keys_reads_each_key_once()
    {
        var logger = new ListLogger();
        string[] keys = ["a", "a", "b"];
        int version = 0, keyReads = 0;
        var host = new TestHost(() => LazyVStack(keys, k => { keyReads++; return k; }, (k, i) => TextBlock($"{k}{i}.{version}")), logger);
        var window = Show(host);
        var list = List(host);
        var reported = logger.Entries.Count;
        Assert.True(reported > 0);

        for (version = 1; version <= 3; version++)
        {
            keyReads = 0;
            host.Render();
            Assert.Equal(keys.Length, keyReads); // the same-keys check alone: no second pass for the repeats
        }
        Layout(window);
        Assert.Equal(reported, logger.Entries.Count);
        Assert.Equal(["a0.3", "a1.3", "b2.3"], Shown(list));
    }

    [AvaloniaFact]
    public void The_ref_scrolls_from_the_first_render_and_a_fixed_height_scrolls_an_item_to_the_top()
    {
        bool restored = false;
        var host = new TestHost(() => VirtualList(10_000, i => TextBlock("Item " + i), itemHeight: 30, spacing: 2, @ref: r =>
        {
            if (restored) return;
            restored = true;
            r.RestoreScrollOffset(32 * 100); // before the list is laid out
        }));
        var window = Show(host);
        var list = List(host);
        Layout(window);
        Assert.Equal(3200, LazyStackItemsHost.ScrollViewerOf(list)!.Offset.Y);
        Assert.Equal("Item 100", TextOf(Row(list, 100)));

        new VirtualListRef(list).ScrollToIndex(5000);
        Layout(window);
        Assert.Equal(5000 * 32, LazyStackItemsHost.ScrollViewerOf(list)!.Offset.Y);
    }

    [AvaloniaFact]
    public void A_render_that_adds_the_range_callback_queues_a_layout_pass_for_its_report()
    {
        bool listen = false;
        var host = new TestHost(() => VirtualList(100, i => TextBlock("Item " + i), itemHeight: 30,
            onVisibleRangeChanged: listen ? (_, _) => { } : null));
        Show(host);
        var list = List(host);
        Assert.True(list.IsArrangeValid);

        listen = true;
        host.Render();
        Assert.False(list.IsArrangeValid); // nothing else changed: the report asked for the pass
    }

    [AvaloniaFact]
    public void A_failed_row_keeps_the_fixed_height_and_a_list_turned_positional_takes_the_fast_path()
    {
        Func<int, string>? key = i => "k" + i;
        var host = new TestHost(() => VirtualList(5, i => i == 1 ? throw new InvalidOperationException("no") : TextBlock("Item " + i),
            getItemKey: key is null ? null : i => i.ToString(System.Globalization.CultureInfo.InvariantCulture), itemHeight: 24));
        var window = Show(host);
        var list = List(host);
        Assert.Equal(24, Row(list, 1)!.Bounds.Height);
        Assert.False(LazyStackItemsHost.StateOf(list)!.Rows.Positional);

        key = null; // the same keys, "0" to "4", now by position
        host.Render();
        Assert.True(LazyStackItemsHost.StateOf(list)!.Rows.Positional);
    }

    [AvaloniaFact]
    public void A_detached_list_unmounts_its_recycled_rows_and_an_unmounted_list_leaves_no_row_in_a_container()
    {
        int cleanups = 0;
        var keys = Enumerable.Range(0, 1000).Select(i => "k" + i).ToArray();
        var host = new TestHost(() => LazyVStack(keys, k => k, (k, _) => Component(ctx =>
        {
            ctx.UseEffect(() => () => cleanups++);
            return TextBlock(k);
        })) with { Spacing = 0 });
        var window = Show(host);
        var list = List(host);
        var shown = MountedRows(list);

        keys = [.. Enumerable.Reverse(keys)]; // a Reset: every container recycled, the rows parked
        host.Render();
        Assert.Equal(0, cleanups);
        window.Content = null; // detached before any layout
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(shown, cleanups);

        window.Content = host.Root;
        Layout(window);
        var rows = list.GetRealizedContainers().Select(c => ((ContentPresenter)c).Content as Control).ToList();
        host.Unmount();
        Assert.All(rows, r => Assert.Null(r!.Parent));
    }

    [AvaloniaFact]
    public void Unmounting_the_list_unmounts_every_mounted_row()
    {
        int mounts = 0, cleanups = 0;
        var host = new TestHost(() => VirtualList(1000, i => Component(ctx =>
        {
            ctx.UseEffect(() =>
            {
                mounts++;
                return () => cleanups++;
            });
            return TextBlock("Item " + i);
        }), itemHeight: 30));
        Show(host);
        Assert.True(mounts > 0);

        host.Unmount();
        Assert.Equal(mounts, cleanups);
    }
}
