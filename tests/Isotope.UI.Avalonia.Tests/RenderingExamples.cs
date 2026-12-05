using Avalonia;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The example of docs/guide/how-isotope-renders.md: its region is a snippet of the page (DocSnippetTests checks they
/// match) and RenderingGuideTests renders it.
/// </summary>
internal static class RenderingExamples
{
    #region rendering-sources
    public static Element SaveCard(RenderContext ctx)
    {
        var (saved, setSaved) = ctx.UseState(false);
        var card = Border(
                VStack(8,
                    TextBlock(saved ? "Saved" : "Not saved yet"),
                    Button("Save", () => setSaved(true))))
            with { Padding = new Thickness(8), CornerRadius = 4 }; // the record's own members
        return card
            .Padding(16)                       // a modifier: wins over the member's 8
            .Background(Theme.CardBackground)  // a theme token: under any value set here
            .Set(b => b.ClipToBounds = true);  // a setter: runs last, whenever the element updates
    }
    #endregion
}
