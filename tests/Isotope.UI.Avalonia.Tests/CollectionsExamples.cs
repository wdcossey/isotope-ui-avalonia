using Avalonia.Controls;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The carousel, the grid view and the refresh container (#229), for docs/guide/writing-components.md (DocSnippetTests); CollectionsTests runs them.</summary>
internal static class CollectionsExamples
{
    #region carousel-grid-refresh
    public sealed record Photo(string Id, string Title);

    public static Element Gallery(RenderContext ctx, IReadOnlyList<Photo> photos, Action reload)
    {
        var (page, setPage) = ctx.UseState(0);
        return VStack(8,
            // One photo at a time, with buttons that move the controlled page (Avalonia's carousel has none).
            Carousel(photos, p => p.Id, (p, i) => TextBlock(p.Title)) with { SelectedIndex = page, OnSelectedIndexChanged = setPage },
            HStack(
                Button("Previous", () => setPage(Math.Max(page - 1, 0))),
                Button("Next", () => setPage(Math.Max(Math.Min(page + 1, photos.Count - 1), 0)))),
            // Every photo as a tile, wrapping onto rows, in a list the user pulls down to reload.
            RefreshContainer(
                GridView(photos, p => p.Id, (p, i) => TextBlock(p.Title).Width(120)) with { SelectedIndex = page, OnSelectedIndexChanged = setPage },
                reload));
    }
    #endregion
}
