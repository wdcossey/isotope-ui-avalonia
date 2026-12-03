using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>A library's pivot: pages as items, one always selected, and a plain .NET event.</summary>
public sealed class TestPivot : SelectingItemsControl
{
    public TestPivot() => SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected;

    public event EventHandler? Refreshed;

    public void Refresh() => Refreshed?.Invoke(this, EventArgs.Empty);
}

/// <summary>A pivot's page container: a header and the page's content.</summary>
public sealed class TestPivotItem : HeaderedContentControl;

/// <summary>A page of a <see cref="TestPivotElement"/>.</summary>
public sealed record TestPivotPage(string Header, Element Content);

/// <summary>
/// A pivot record as a library writes one (#281): container pages and a controlled selection through
/// <see cref="ItemsDescriptor"/>, beside an event the generator wires.
/// </summary>
[GenerateIsotopeDescriptor(typeof(TestPivot))]
[WrapManual("Items")]
[WrapManual("SelectedIndex")]
[WrapEvent("Refreshed")]
public partial record TestPivotElement(TestPivotPage[] Items) : Element
{
    public Optional<int> SelectedIndex { get; init; }

    public Action<int>? OnSelectedIndexChanged { get; init; }

    public Action<EventArgs>? OnRefreshed { get; init; }

    internal Action<TestPivot>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<TestPivotElement, TestPivot> Customize(ControlDescriptor<TestPivotElement, TestPivot> d)
        => d.ContainerItems(
                getItems:        static e => e.Items,
                getContent:      static page => page.Content,
                createContainer: static (page, content) => new TestPivotItem { Header = page.Header, Content = content },
                updateContainer: static (_, page, container) => ((TestPivotItem)container).Header = page.Header)
            .ControlledSelectedIndex(static e => e.SelectedIndex, static e => e.OnSelectedIndexChanged);
}

/// <summary>A plain items control whose items are elements, through <see cref="ItemsDescriptor.ElementItems"/>.</summary>
[GenerateIsotopeDescriptor(typeof(ItemsControl))]
[WrapManual("Items")]
public partial record TestItemsElement(Element[] Items) : Element
{
    internal Action<ItemsControl>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<TestItemsElement, ItemsControl> Customize(ControlDescriptor<TestItemsElement, ItemsControl> d)
        => d.ElementItems(static e => e.Items);
}

/// <summary>A library's list: element items, a selection it may have none of.</summary>
public sealed class TestList : SelectingItemsControl;

/// <summary>A <see cref="TestList"/>, through <see cref="ItemsDescriptor.ElementItems"/> and a controlled selection.</summary>
[GenerateIsotopeDescriptor(typeof(TestList))]
[WrapManual("Items")]
[WrapManual("SelectedIndex")]
public partial record TestListElement(Element[] Items) : Element
{
    public Optional<int> SelectedIndex { get; init; }

    public Action<int>? OnSelectedIndexChanged { get; init; }

    internal Action<TestList>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<TestListElement, TestList> Customize(ControlDescriptor<TestListElement, TestList> d)
        => d.ElementItems(static e => e.Items).ControlledSelectedIndex(static e => e.SelectedIndex, static e => e.OnSelectedIndexChanged);
}

/// <summary>A library's list with a multiple selection.</summary>
public sealed class TestMultiList : SelectingItemsControl
{
    public TestMultiList() => SelectionMode = SelectionMode.Multiple;

    public new global::Avalonia.Controls.Selection.ISelectionModel Selection => base.Selection;
}

/// <summary>A <see cref="TestMultiList"/>, through the helper.</summary>
[GenerateIsotopeDescriptor(typeof(TestMultiList))]
[WrapManual("Items")]
[WrapManual("SelectedIndex")]
[WrapManual("Selection")]
public partial record TestMultiListElement(Element[] Items) : Element
{
    public Optional<int> SelectedIndex { get; init; }

    public Action<int>? OnSelectedIndexChanged { get; init; }

    internal Action<TestMultiList>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<TestMultiListElement, TestMultiList> Customize(ControlDescriptor<TestMultiListElement, TestMultiList> d)
        => d.ElementItems(static e => e.Items).ControlledSelectedIndex(static e => e.SelectedIndex, static e => e.OnSelectedIndexChanged);
}

/// <summary>A pivot whose containers wrap their content, which the items host can't reconcile through.</summary>
[GenerateIsotopeDescriptor(typeof(TestPivot))]
[WrapManual("Items")]
public partial record WrappingPivotElement(TestPivotPage[] Items) : Element
{
    internal Action<TestPivot>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<WrappingPivotElement, TestPivot> Customize(ControlDescriptor<WrappingPivotElement, TestPivot> d)
        => d.ContainerItems(static e => e.Items, static page => page.Content,
            static (page, content) => new TestPivotItem { Header = page.Header, Content = new Border { Child = content } });
}

/// <summary>
/// The items helper a control library uses (#281): pages in containers, matched by position as upstream's tab host;
/// a controlled selection that reports the user's changes only; the selection kept when a page closes; element items
/// matched by key; and a generated event beside the helper's, each with its own payload on the control.
/// </summary>
public sealed class ItemsDescriptorTests
{
    private static TestPivotElement Pivot(Optional<int> selectedIndex, Action<int>? onChanged, params string[] pages)
        => new(pages.Select(p => new TestPivotPage(p, TextBlock(p).WithKey(p))).ToArray())
        {
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onChanged,
        };

    private static string? TextOf(object? item) => (item as TestPivotItem)?.Content switch
    {
        TextBlock t => t.Text,
        Border { Child: TextBlock t } => t.Text, // a component's wrapper
        _ => null,
    };

    [AvaloniaFact]
    public void A_pivots_pages_mount_in_its_containers_and_update_in_place()
    {
        var log = new List<string>();
        Action? bump = null;
        var header = "First";
        var counter = Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = () => setN(n + 1);
            ctx.UseEffect(() => () => log.Add("cleanup"), Array.Empty<object>());
            return TextBlock("count " + n);
        });
        var host = new TestHost(() => new TestPivotElement([new(header, counter), new("Second", TextBlock("two"))]));
        var pivot = host.All<TestPivot>()[0];
        var containers = pivot.Items.Cast<TestPivotItem>().ToList();
        Assert.Equal(["First", "Second"], containers.Select(c => c.Header));

        bump!();
        host.Flush();
        header = "One";
        host.Render();
        Assert.Equal(containers, pivot.Items.Cast<TestPivotItem>());
        Assert.Equal("One", containers[0].Header);
        Assert.Equal("count 1", TextOf(containers[0]));
        Assert.Empty(log);
    }

    [AvaloniaFact]
    public void The_users_selection_is_reported_once_and_the_engines_write_does_not_echo()
    {
        var reported = new List<int>();
        var index = 1;
        var host = new TestHost(() => Pivot(index, reported.Add, "A", "B", "C"));
        var pivot = host.All<TestPivot>()[0];
        Assert.Equal(1, pivot.SelectedIndex);

        index = 2; // the engine's write
        host.Render();
        Assert.Equal(2, pivot.SelectedIndex);
        Assert.Empty(reported);

        pivot.SelectedIndex = 0; // the user's
        Assert.Equal([0], reported);
    }

    [AvaloniaFact]
    public void Closing_the_page_after_the_selected_one_keeps_the_selection_near_and_reports_it()
    {
        // The pages match by position and the surplus goes from the end, so closing a page while the last one is
        // selected takes the selected container: the pivot, always selected, would select the first page.
        var reported = new List<int>();
        string[] pages = ["A", "B", "C"];
        var host = new TestHost(() => Pivot(Optional<int>.Unset, reported.Add, pages));
        var pivot = host.All<TestPivot>()[0];
        pivot.SelectedIndex = 2;
        reported.Clear();

        pages = ["B", "C"];
        host.Render();
        Assert.Equal(1, pivot.SelectedIndex);
        Assert.Equal("C", TextOf(pivot.SelectedItem));
        Assert.Equal([1], reported);
    }

    [AvaloniaFact]
    public void A_generated_event_and_the_selection_each_keep_their_handler_across_renders()
    {
        // The generated event and the helper's selection keep their handlers in different payloads on the one control:
        // a store that held one would drop the other's on each render and subscribe it again.
        var selected = new List<int>();
        var refreshed = 0;
        var label = "A";
        var host = new TestHost(() => Pivot(Optional<int>.Unset, selected.Add, label, "B") with { OnRefreshed = _ => refreshed++ });
        var pivot = host.All<TestPivot>()[0];
        for (var i = 0; i < 3; i++)
        {
            label = "A" + i;
            host.Render();
        }

        pivot.SelectedIndex = 1;
        pivot.Refresh();
        Assert.Equal([1], selected);
        Assert.Equal(1, refreshed);
    }

    [AvaloniaFact]
    public void A_list_that_can_have_no_selection_keeps_the_selected_item_where_it_moves_and_none_when_it_leaves()
    {
        // Only a control that always keeps an item selected gets the item now at the index: one that can have none
        // keeps Avalonia's cleared selection, reported as -1.
        var reported = new List<int>();
        string[] items = ["a", "b", "c", "d"];
        var host = new TestHost(() => new TestListElement(items.Select(k => (Element)TextBlock(k).WithKey(k)).ToArray())
        {
            OnSelectedIndexChanged = reported.Add,
        });
        var list = host.All<TestList>()[0];
        list.SelectedIndex = 2; // the user's click on c
        reported.Clear();

        items = ["c", "a", "b", "d"]; // c moves to the front, still selected
        host.Render();
        Assert.Equal(0, list.SelectedIndex);
        Assert.Equal([0], reported);

        items = ["a", "b", "d"]; // c leaves: the selection is cleared, and that is reported
        host.Render();
        Assert.Equal(-1, list.SelectedIndex);
        Assert.Equal([0, -1], reported);
    }

    [AvaloniaFact]
    public void A_multiple_selection_is_left_as_avalonia_makes_it()
    {
        // With a and c selected, a leaves and Avalonia keeps c. Writing an index (the item now at a's, b) would
        // deselect c, so a multiple selection isn't restored or reported.
        var reported = new List<int>();
        string[] items = ["a", "b", "c"];
        var host = new TestHost(() => new TestMultiListElement(items.Select(k => (Element)TextBlock(k).WithKey(k)).ToArray())
        {
            OnSelectedIndexChanged = reported.Add,
        });
        var list = host.All<TestMultiList>()[0];
        list.Selection.Select(0);
        list.Selection.Select(2);
        reported.Clear();

        items = ["b", "c"];
        host.Render();
        Assert.Equal([1], list.Selection.SelectedIndexes);
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_container_whose_content_is_not_the_mounted_content_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new TestHost(() => new WrappingPivotElement([new("A", TextBlock("a"))])));
        Assert.Contains("ContentControl whose Content is the mounted content", error.Message);
    }

    [AvaloniaFact]
    public void Element_items_move_by_key_and_keep_their_controls()
    {
        string[] order = ["a", "b", "c"];
        var host = new TestHost(() => new TestItemsElement(order.Select(k => (Element)TextBlock(k).WithKey(k)).ToArray()));
        var items = host.All<ItemsControl>()[0];
        var before = items.Items.Cast<TextBlock>().ToDictionary(t => t.Text!);

        order = ["c", "a", "b"];
        host.Render();
        var after = items.Items.Cast<TextBlock>().ToList();
        Assert.Equal(["c", "a", "b"], after.Select(t => t.Text));
        Assert.All(after, t => Assert.Same(before[t.Text!], t));
    }
}
