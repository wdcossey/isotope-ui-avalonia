using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// The lazy stacks (#121): a VirtualList of a hundred thousand rows, of which only those in view are built and mounted,
/// with its scroll handle and visible range and a star per row kept above the list; a keyed LazyVStack whose rows are
/// components with their own counts, kept while a row moves in view and lost when it scrolls away; and a LazyHStack of
/// tags. Self-contained: one function component, with no other page's helpers.
/// </summary>
public static class LongListsPage
{
    public const int Count = 100_000;

    public sealed record Task(string Id, string Title);

    /// <summary>The counted rows' items, as the page starts.</summary>
    public static readonly Task[] Tasks = Enumerable.Range(1, 1000).Select(i => new Task("t" + i, "Task " + i)).ToArray();

    /// <summary>The tags of the horizontal stack: built once.</summary>
    public static readonly string[] Tags = Enumerable.Range(1, 200).Select(i => "tag " + i).ToArray();

    public static Element Render(RenderContext ctx)
    {
        var (starred, setStarred) = ctx.UseState(System.Collections.Immutable.ImmutableHashSet<int>.Empty);
        var (range, setRange) = ctx.UseState((First: 0, Last: 0));
        var (tasks, setTasks) = ctx.UseState<IReadOnlyList<Task>>(Tasks);
        var list = ctx.UseRef<VirtualListRef?>(null);

        return VStack(10,
            TextBlock($"A hundred thousand rows: only those in view are built and mounted. A star is kept above the list, so it survives scrolling.")
                .TextWrapping(),
            HStack(8,
                Button("Top", () => list.Current?.ScrollToIndex(0)),
                Button("Middle", () => list.Current?.ScrollToIndex(Count / 2)),
                Button("End", () => list.Current?.ScrollToIndex(Count - 1)),
                TextBlock($"Showing {range.First:N0} to {range.Last:N0} of {Count:N0}, {starred.Count} starred")
                    .VerticalAlignment(global::Avalonia.Layout.VerticalAlignment.Center)),
            VirtualList(Count, i => HStack(8,
                    CheckBox(starred.Contains(i), on => setStarred(on ? starred.Add(i) : starred.Remove(i)), ""),
                    TextBlock($"{i:N0}").Width(70).VerticalAlignment(global::Avalonia.Layout.VerticalAlignment.Center),
                    TextBlock(i % 2 == 0 ? "Even" : "Odd").VerticalAlignment(global::Avalonia.Layout.VerticalAlignment.Center)),
                itemHeight: 32,
                spacing: 1,
                @ref: r => list.Current = r,
                onVisibleRangeChanged: (first, last) => setRange((first, last))).Height(190),
            TextBlock("A thousand rows, each a component with its own count: a row keeps it while it moves in view, and loses it when it scrolls away (it is unmounted).")
                .TextWrapping(),
            HStack(8,
                Button("Swap the first two", () => setTasks([tasks[1], tasks[0], .. tasks.Skip(2)])),
                Button("Reset", () => setTasks(Tasks))),
            LazyVStack(tasks, t => t.Id, (t, _) => Component(c => TaskRow(c, t))).Height(150),
            LazyHStack(Tags, t => t, (t, _) => TextBlock(t).Padding(8, 4).WithBorder("Gray", 1).CornerRadius(4)).Height(44))
            .Margin(12);
    }

    private static Element TaskRow(RenderContext ctx, Task task)
    {
        var (count, setCount) = ctx.UseState(0);
        return HStack(8,
            TextBlock(task.Title).Width(90).VerticalAlignment(global::Avalonia.Layout.VerticalAlignment.Center),
            TextBlock($"counted {count}").VerticalAlignment(global::Avalonia.Layout.VerticalAlignment.Center),
            Button("+1", () => setCount(count + 1)));
    }
}
