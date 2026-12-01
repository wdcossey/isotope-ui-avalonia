using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The drop-down and split buttons (#226), for docs/guide/writing-components.md (DocSnippetTests); SplitButtonTests runs it.</summary>
internal static class SplitButtonExamples
{
    #region split-buttons
    public static Element MailToolbar(RenderContext ctx, Action<string> run)
    {
        var (bold, setBold) = ctx.UseState(false);
        return HStack(
            DropDownButton("Sort", MenuItems(
                MenuItem("By name", () => run("sort by name")),
                MenuItem("By date", () => run("sort by date")))),
            SplitButton("Send", () => run("send"), MenuItems(
                MenuItem("Send later", () => run("send later")))),
            ToggleSplitButton("Bold", bold, setBold, MenuItems(
                MenuItem("Italic", () => run("italic")))));
    }
    #endregion
}
