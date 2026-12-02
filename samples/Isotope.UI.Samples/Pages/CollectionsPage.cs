using Avalonia;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// The collections (#229): a carousel (Reactor's FlipView) showing one photo at a time, and a grid view of every photo
/// in a refresh container. Both share one selected index, so choosing a tile turns the carousel to it.
/// </summary>
public static class CollectionsPage
{
    public sealed record Photo(string Id, string Title, IBrush Colour);

    public static readonly Photo[] Photos =
    [
        new("p1", "Harbour", Brushes.SteelBlue),
        new("p2", "Forest", Brushes.SeaGreen),
        new("p3", "Desert", Brushes.Peru),
        new("p4", "Glacier", Brushes.LightSkyBlue),
        new("p5", "Sunset", Brushes.Coral),
        new("p6", "Meadow", Brushes.YellowGreen),
    ];

    public static Element Render(RenderContext ctx)
    {
        var (page, setPage) = ctx.UseState(0);
        var (reloads, setReloads) = ctx.UseState(0);
        // A Ctrl+click on the selected tile clears the grid's selection (-1): the page keeps the photo it shows. (The grid
        // isn't given the index again: a controlled value equal to the last render's isn't re-applied. AlwaysSelected
        // isn't the answer either: Avalonia then selects the first tile.)
        void Show(int index) { if (index >= 0) setPage(index); }

        Element Tile(Photo p, double width, double height) =>
            Border(TextBlock(p.Title).Foreground(Brushes.White))
                .Size(width, height)
                .Background(p.Colour)
                .Padding(8);

        return VStack(10,
            TextBlock("Previous and Next turn the carousel; a tile in the grid turns it to that photo."),
            Carousel(Photos, p => p.Id, (p, _) => Tile(p, 300, 120)) with { SelectedIndex = page, OnSelectedIndexChanged = Show },
            SampleApp.Row(
                Button("Previous", () => setPage(Math.Max(page - 1, 0))).IsEnabled(page > 0),
                Button("Next", () => setPage(Math.Min(page + 1, Photos.Length - 1))).IsEnabled(page < Photos.Length - 1),
                TextBlock($"Photo {page + 1} of {Photos.Length}: {Photos[page].Title}")),
            // With touch, pull the grid down to reload it.
            RefreshContainer(
                GridView(Photos, p => p.Id, (p, _) => Tile(p, 110, 60)) with { SelectedIndex = page, OnSelectedIndexChanged = Show },
                () => setReloads(reloads + 1))
                .Height(170),
            TextBlock($"Reloaded {reloads} times"))
            .Margin(12);
    }
}
