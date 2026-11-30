using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// The command bar (#147): Reactor's CommandBar on Avalonia's. A title at its start, buttons with icons (one with a
/// shortcut, one disabled until there is something to undo), a toggle, a separator, and secondary commands in the overflow
/// menu. The page reads out the last command, and picks where the labels go and whether the overflow menu is kept open.
/// </summary>
public static class CommandBarPage
{
    // Shapes in a 24 by 24 box (Material Design's, as Avalonia's own CommandBar sample uses).
    public const string AddIcon = "M19,13H13V19H11V13H5V11H11V5H13V11H19V13Z";
    public const string SaveIcon = "M15,9H5V5H15M12,19A3,3 0 0,1 9,16A3,3 0 0,1 12,13A3,3 0 0,1 15,16A3,3 0 0,1 12,19M17,3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V7L17,3Z";
    public const string UndoIcon = "M12.5,8C9.85,8 7.45,9 5.6,10.6L2,7V16H11L7.38,12.38C8.77,11.22 10.54,10.5 12.5,10.5C16.04,10.5 19.05,12.81 20.1,16L22.47,15.22C21.08,11.03 17.15,8 12.5,8Z";
    public const string BoldIcon = "M13.5,15.5H10V12.5H13.5A1.5,1.5 0 0,1 15,14A1.5,1.5 0 0,1 13.5,15.5M10,6.5H13A1.5,1.5 0 0,1 14.5,8A1.5,1.5 0 0,1 13,9.5H10M15.6,10.79C16.57,10.11 17.25,9 17.25,8C17.25,5.74 15.5,4 13.25,4H7V18H14.04C16.14,18 17.75,16.3 17.75,14.21C17.75,12.69 16.89,11.39 15.6,10.79Z";

    public static readonly string[] PositionNames = ["Labels under the icons", "Labels beside the icons", "No labels"];

    private static readonly CommandBarDefaultLabelPosition[] Positions =
        [CommandBarDefaultLabelPosition.Bottom, CommandBarDefaultLabelPosition.Right, CommandBarDefaultLabelPosition.Collapsed];

    public static Element Render(RenderContext ctx)
    {
        var (last, setLast) = ctx.UseState("nothing yet");
        var (notes, setNotes) = ctx.UseState(0);
        var (bold, setBold) = ctx.UseState(false);
        var (wrap, setWrap) = ctx.UseState(true);
        var (position, setPosition) = ctx.UseState(0);
        var (keepOpen, setKeepOpen) = ctx.UseState(false);

        var save = ctx.UseCommand(new Command
        {
            Label = "Save",
            Execute = () => setLast("Saved"),
            Icon = PathIcon(SaveIcon),
            Accelerator = new(Key.S, KeyModifiers.Control),
            Description = "Save the notes (Ctrl+S)",
        });

        return VStack(12,
            TextBlock("A command bar: its commands on the right, more in the menu its \"...\" button opens.")
                with { TextWrapping = TextWrapping.Wrap },
            (CommandBar(
                [
                    CommandBarButton("New", () => { setNotes(notes + 1); setLast("New note"); }, PathIcon(AddIcon))
                        with { Description = "Add a note" },
                    CommandBarButton(save),
                    CommandBarButton("Undo", () => { setNotes(notes - 1); setLast("Undone"); }, PathIcon(UndoIcon))
                        with { IsEnabled = notes > 0, Description = "Remove the last note" },
                    CommandBarSeparator(),
                    CommandBarToggleButton("Bold", bold, b => { setBold(b); setLast(b ? "Bold on" : "Bold off"); }, PathIcon(BoldIcon)),
                ],
                [
                    CommandBarToggleButton("Word wrap", wrap, w => { setWrap(w); setLast(w ? "Word wrap on" : "Word wrap off"); }),
                    CommandBarSeparator(),
                    CommandBarButton("Settings", () => setLast("Settings")),
                    CommandBarButton("Help", () => setLast("Help")),
                ]) with
            {
                Content = Border(TextBlock("notes.txt")) with { Padding = new Thickness(8, 0) },
                DefaultLabelPosition = Positions[position],
                // Kept open: the overflow menu opens, and stays open when a command in it is chosen or the page is clicked. Its
                // "..." button still closes it, which the bar doesn't report, so the box opens it again only after a change.
                IsOpen = keepOpen,
            }).Set(b => b.IsSticky = keepOpen),
            TextBlock($"Last command: {last}").AutomationId("CommandReadout"),
            TextBlock($"Notes: {notes}. Bold: {(bold ? "on" : "off")}. Word wrap: {(wrap ? "on" : "off")}.").AutomationId("CommandState"),
            SampleApp.Row(
                ComboBox(PositionNames, position, i => { if (i >= 0) setPosition(i); }),
                CheckBox(keepOpen, setKeepOpen, "Keep the overflow menu open")));
    }
}
