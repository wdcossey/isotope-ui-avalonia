using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>Flyouts and the popup (#225), for docs/guide/writing-components.md (DocSnippetTests); FlyoutExampleTests runs them.</summary>
internal static class FlyoutExamples
{
    #region flyout
    public static Element FilterButton(RenderContext ctx)
    {
        var (onlyUnread, setOnlyUnread) = ctx.UseState(false);
        return Flyout(
            Button(onlyUnread ? "Filter: unread" : "Filter"),
            VStack(8,
                TextBlock("Show"),
                CheckBox(onlyUnread, setOnlyUnread, "Only unread")))
            with { Placement = PlacementMode.Bottom };
    }
    #endregion

    #region menu-flyout
    public static Element SortButton(Action<string> sort) =>
        MenuFlyout(Button("Sort"),
            MenuItem("By name", () => sort("name")),
            MenuItem("By date", () => sort("date")),
            MenuSeparator(),
            ToggleMenuItem("Descending"));
    #endregion

    #region attached-flyout
    public static Element Total(decimal total, string breakdown) =>
        TextBlock($"Total: {total:0.00}")
            .Background(Brushes.Transparent) // the whole block takes the tap, not only its letters
            .AttachedFlyout(ContentFlyout(TextBlock(breakdown)))
            .OnTapped((sender, _) => FlyoutBase.ShowAttachedFlyout((Control)sender));
    #endregion

    #region content-flyout
    public static Element Row(string name, Action<string> rename) =>
        TextBlock(name).ContextFlyout(ContentFlyout(
            Component(ctx =>
            {
                var (text, setText) = ctx.UseState(name);
                return HStack(8, TextBox(text, setText), Button("Rename", () => rename(text)));
            })));
    #endregion

    #region popup
    public static Element SavedNotice(RenderContext ctx)
    {
        var (open, setOpen) = ctx.UseState(false);
        return VStack(
            Button("Save", () => setOpen(true)),
            Popup(
                Border(TextBlock("Saved")).Padding(12).Background("#F0F0F0").CornerRadius(4),
                open,
                () => setOpen(false))
                .IsLightDismissEnabled()
                .Offset(0, 4));
    }
    #endregion
}
