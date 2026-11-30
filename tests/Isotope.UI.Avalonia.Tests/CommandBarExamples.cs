using Avalonia.Controls;
using Avalonia.Input;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The command bar (#147) and its flyout (#149), for docs/guide/writing-components.md (DocSnippetTests); CommandBarTests runs it.</summary>
internal static class CommandBarExamples
{
    #region command-bar
    public static Element Toolbar(RenderContext ctx, Action save)
    {
        var (bold, setBold) = ctx.UseState(false);
        var saveCommand = ctx.UseCommand(new Command
        {
            Label = "Save", Execute = save, Icon = PathIcon("M5,3H17L21,7V21H3V3H5M7,5V9H15V5H7Z"),
            Accelerator = new(Key.S, KeyModifiers.Control), Description = "Save the file",
        });
        return CommandBar(
            [
                CommandBarButton(saveCommand),
                CommandBarSeparator(),
                CommandBarToggleButton("Bold", bold, setBold, PathIcon("M7,4H13A4,4 0 0,1 13,12H7V4M7,12H14A4,4 0 0,1 14,20H7V12Z")),
            ],
            [CommandBarButton("Settings", () => { })]) with
        {
            Content = TextBlock("notes.txt"),
            DefaultLabelPosition = CommandBarDefaultLabelPosition.Right,
        };
    }
    #endregion

    #region command-bar-flyout
    public static Element EditButton(Action<string> edit) =>
        CommandBarFlyout(Button("Edit"),
            [CommandBarButton("Cut", () => edit("cut")), CommandBarButton("Copy", () => edit("copy"))],
            [CommandBarButton("Select all", () => edit("select all"))]);
    #endregion
}
