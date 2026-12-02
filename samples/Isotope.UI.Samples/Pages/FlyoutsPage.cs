using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Flyouts and the buttons that open them (#225, #226, #256): a flyout of elements on a button, a menu flyout, a
/// right-click flyout of elements with its own state, a popup, and the drop-down, split and toggle split buttons. What
/// was chosen last shows under them.
/// </summary>
public static class FlyoutsPage
{
    public static Element Render(RenderContext ctx)
    {
        var tips = ctx.UseContext(SampleApp.ShowTips);
        var (last, setLast) = ctx.UseState("nothing yet");
        var (onlyUnread, setOnlyUnread) = ctx.UseState(false);
        var (descending, setDescending) = ctx.UseState(false);
        var (name, setName) = ctx.UseState("notes.txt");
        var (saved, setSaved) = ctx.UseState(false);
        var (bold, setBold) = ctx.UseState(false);
        var (zoom, setZoom) = ctx.UseState(100);

        return VStack(12,
            TextBlock("Each button opens a flyout; right-click the file name to rename it."),
            SampleApp.Row(
                // A flyout of elements: its check box is reconciled in place, so a click shows while it stays open.
                (Flyout(
                    Button(onlyUnread ? "Filter: unread" : "Filter"),
                    VStack(8,
                        TextBlock("Show"),
                        CheckBox(onlyUnread, setOnlyUnread, "Only unread")))
                    with { Placement = PlacementMode.Bottom }).Tip(tips, "Opens a flyout of elements"),
                MenuFlyout(Button("Sort"),
                    MenuItem("By name", () => setLast("Sorted by name")),
                    MenuItem("By date", () => setLast("Sorted by date")),
                    MenuSeparator(),
                    ToggleMenuItem("Descending", descending, on =>
                    {
                        setDescending(on);
                        setLast(on ? "Descending" : "Ascending");
                    })),
                (Border(TextBlock(name)) with
                {
                    Background = Brushes.Transparent, // so a right-click anywhere on it finds it
                    BorderBrush = Brushes.Gray, BorderThickness = 1, CornerRadius = 3, Padding = new Thickness(8, 4),
                })
                    // A component inside the flyout keeps its own state (the text being typed) for as long as it is
                    // mounted: dismissed and opened again, the flyout still holds what was typed.
                    .ContextFlyout(ContentFlyout(Component(c =>
                    {
                        var (text, setText) = c.UseState(name);
                        return HStack(8, TextBox(text, setText).Width(140), Button("Rename", () =>
                        {
                            setName(text);
                            setLast("Renamed to " + text);
                        }));
                    })))
                    .Tip(tips, "Right-click to rename")),
            SampleApp.Row(
                DropDownButton("Export", MenuItems(
                    MenuItem("As PDF", () => setLast("Exported as PDF")),
                    MenuItem("As text", () => setLast("Exported as text")))),
                SplitButton("Send", () => setLast("Sent"), MenuItems(
                    MenuItem("Send later", () => setLast("Sending later")))),
                ToggleSplitButton("Bold", bold, on =>
                {
                    setBold(on);
                    setLast(on ? "Bold on" : "Bold off");
                }, MenuItems(MenuItem("Italic", () => setLast("Italic")))),
                // A split button's flyout of elements: the slider moves the zoom while the flyout is open.
                SplitButton($"Zoom {zoom}%", () => setLast($"Zoomed to {zoom}%"), ContentFlyout(
                    VStack(8,
                        Slider(zoom, 25, 400, v => setZoom((int)v)).Width(160),
                        Button("Actual size", () => setZoom(100)).IsEnabled(zoom != 100))))),
            VStack(4,
                Button("Save", () => setSaved(true)),
                // A popup: shown while the state says so; a click outside closes it (light dismiss), and onClosed says so.
                Popup(
                    Border(TextBlock("Saved")).Padding(12).Background("#F0F0F0").CornerRadius(4),
                    saved,
                    () => setSaved(false))
                    .IsLightDismissEnabled()
                    .Offset(0, 4)),
            TextBlock("Last: " + last))
            .Margin(12);
    }
}
