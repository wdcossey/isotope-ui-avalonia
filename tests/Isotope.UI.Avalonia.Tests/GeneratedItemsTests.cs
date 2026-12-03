using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Wrappers;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>A page of <see cref="GeneratedPivotElement"/>: the container's header, and the page's content.</summary>
public sealed record GeneratedPivotPage(string? Header, Element Content);

/// <summary>A pivot record with nothing hand-written (#281): the generator makes the containers and wires the selection.</summary>
[GenerateIsotopeDescriptor(typeof(TestPivot))]
[WrapItemContainer(typeof(TestPivotItem))]
public partial record GeneratedPivotElement(GeneratedPivotPage[] Items) : Element
{
    public Optional<int> SelectedIndex { get; init; }
    public Action<int>? OnSelectedIndexChanged { get; init; }
}

/// <summary>A pivot whose items are elements, each shown in a container with nothing else written.</summary>
[GenerateIsotopeDescriptor(typeof(TestPivot))]
[WrapItemContainer(typeof(TestPivotItem))]
public partial record GeneratedElementPivotElement(Element[] Items) : Element;

/// <summary>A list record with nothing hand-written: element (or string) items, and an index null leaves to the list.</summary>
[GenerateIsotopeDescriptor(typeof(TestList))]
public partial record GeneratedListElement(IReadOnlyList<object> Items) : Element
{
    public int? SelectedIndex { get; init; }
    public Action<int>? OnSelectedIndexChanged { get; init; }
}

/// <summary>
/// A library's item controls through the generator (#281, part 2): the records above declare only their members, and
/// the generated descriptors go through <c>ItemsDescriptor</c>, as the hand-written ones in <see cref="ItemsDescriptorTests"/>.
/// </summary>
public sealed class GeneratedItemsTests
{
    private static GeneratedPivotElement Pivot(Optional<int> selectedIndex, Action<int>? onChanged, params string[] pages)
        => new(pages.Select(p => new GeneratedPivotPage(p, TextBlock(p).WithKey(p))).ToArray())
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
    public void A_generated_pivot_makes_its_containers_and_updates_them_in_place()
    {
        var log = new List<string>();
        Action? bump = null;
        string? header = "First";
        var counter = Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = () => setN(n + 1);
            ctx.UseEffect(() => () => log.Add("cleanup"), Array.Empty<object>());
            return TextBlock("count " + n);
        });
        var host = new TestHost(() => new GeneratedPivotElement([new(header, counter), new("Second", TextBlock("two"))]));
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

        header = null; // a header the item no longer has is cleared, not written as null
        host.Render();
        Assert.False(containers[0].IsSet(HeaderedContentControl.HeaderProperty));
    }

    [AvaloniaFact]
    public void A_generated_pivot_reports_the_users_selection_once_and_not_the_engines()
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
    public void A_generated_pivot_keeps_the_selection_near_a_closed_page()
    {
        // Positional containers: closing a page while the last is selected takes the selected container.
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
    public void A_generated_pivot_of_elements_shows_each_in_a_container()
    {
        var host = new TestHost(() => new GeneratedElementPivotElement([TextBlock("a"), TextBlock("b")]));
        var pivot = host.All<TestPivot>()[0];
        Assert.Equal(["a", "b"], pivot.Items.Select(TextOf));
    }

    [AvaloniaFact]
    public void A_generated_list_keeps_the_selected_item_where_it_moves_and_reports_it()
    {
        var reported = new List<int>();
        string[] items = ["a", "b", "c", "d"];
        var host = new TestHost(() => new GeneratedListElement(items.Select(k => (object)TextBlock(k).WithKey(k)).ToArray())
        {
            OnSelectedIndexChanged = reported.Add,
        });
        var list = host.All<TestList>()[0];
        var c = list.Items[2];
        list.SelectedIndex = 2; // the user's click on c
        Assert.Equal([2], reported);
        reported.Clear();

        items = ["c", "a", "b", "d"]; // c moves to the front by key, still selected
        host.Render();
        Assert.Same(c, list.Items[0]);
        Assert.Equal(0, list.SelectedIndex);
        Assert.Equal([0], reported);

        items = ["a", "b", "d"]; // c leaves: the list clears its selection, and that is reported
        host.Render();
        Assert.Equal(-1, list.SelectedIndex);
        Assert.Equal([0, -1], reported);
    }

    [AvaloniaFact]
    public void A_generated_lists_index_is_written_when_set_and_left_to_the_list_when_null()
    {
        int? index = 1;
        var host = new TestHost(() => new GeneratedListElement(["a", "b", "c"]) { SelectedIndex = index });
        var list = host.All<TestList>()[0];
        Assert.Equal(["a", "b", "c"], list.Items.Cast<object>());
        Assert.Equal(1, list.SelectedIndex);

        index = null;
        host.Render();
        list.SelectedIndex = 2;
        host.Render();
        Assert.Equal(2, list.SelectedIndex);
    }
}
