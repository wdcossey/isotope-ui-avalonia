using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The lazy stacks (#121), for docs/guide/writing-components.md (DocSnippetTests); LazyStackTests runs them.</summary>
internal static class LazyStackExamples
{
    #region lazy-stacks
    public sealed record Message(string Id, string From, string Subject);

    public static Element Inbox(RenderContext ctx, IReadOnlyList<Message> messages)
    {
        var (starred, setStarred) = ctx.UseState(System.Collections.Immutable.ImmutableHashSet<string>.Empty);
        var (range, setRange) = ctx.UseState((First: 0, Last: 0));
        var list = ctx.UseRef<VirtualListRef?>(null);
        return VStack(8,
            // Data items: only the rows in view are built and mounted. A row's state that must outlive scrolling (here,
            // which messages are starred) lives above the list, since a row scrolled out of view is unmounted.
            LazyVStack(messages, m => m.Id, (m, i) => HStack(8,
                CheckBox(starred.Contains(m.Id), on => setStarred(on ? starred.Add(m.Id) : starred.Remove(m.Id)), ""),
                TextBlock(m.From).Width(120),
                TextBlock(m.Subject))).Height(240),
            // An item count and a builder: for items that come a page at a time, or are too many to build up front.
            VirtualList(100_000, i => TextBlock($"Row {i:N0}"), itemHeight: 28,
                @ref: r => list.Current = r,
                onVisibleRangeChanged: (first, last) => setRange((first, last))).Height(240),
            HStack(8,
                Button("Middle", () => list.Current?.ScrollToIndex(50_000)),
                TextBlock($"Showing {range.First:N0} to {range.Last:N0}")));
    }
    #endregion
}
