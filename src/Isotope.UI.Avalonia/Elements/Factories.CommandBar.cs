using Isotope.UI.Core;

namespace Isotope.UI;

// The command bar's factories (#147) and its flyout's (#149), as part of our own version (tier 3) of upstream's
// src/Reactor/Elements/Dsl.cs: upstream's parameters and records, under the names of Avalonia's controls (AppBarButton is CommandBarButton), with
// Isotope's icon data in place of upstream's WinUI symbol name. CommandBarButton(Command) is in Factories.Commands.cs.

public static partial class Factories
{
    /// <summary>
    /// A bar of commands, as an Avalonia <see cref="Avalonia.Controls.CommandBar"/>: the primary commands in the bar, the
    /// secondary ones in the overflow menu its "..." button opens.
    /// <c>CommandBar([CommandBarButton("Add", add, PathIcon(plus)), CommandBarSeparator()], [CommandBarButton("Settings", open)])</c>.
    /// </summary>
    public static CommandBarElement CommandBar(CommandBarItemBase[]? primaryCommands = null, CommandBarItemBase[]? secondaryCommands = null)
        => new(primaryCommands, secondaryCommands);

    /// <summary>A button of a command bar: its label under (or beside) its icon, running <paramref name="onClick"/> when clicked.</summary>
    public static CommandBarButtonData CommandBarButton(string label, Action? onClick = null, IconData? icon = null) => new(label, onClick, icon);

    /// <summary>
    /// A button of a command bar that stays pressed: a click toggles it and calls <paramref name="onIsCheckedChanged"/>;
    /// <paramref name="isChecked"/> is written when it changes.
    /// </summary>
    public static CommandBarToggleButtonData CommandBarToggleButton(string label, bool isChecked = false, Action<bool>? onIsCheckedChanged = null,
        IconData? icon = null) => new(label, isChecked, onIsCheckedChanged, icon);

    /// <summary>A line between the commands of a command bar.</summary>
    public static CommandBarSeparatorData CommandBarSeparator() => new();

    /// <summary>
    /// A command bar that pops up from <paramref name="target"/> (#149), as an Avalonia <see cref="Avalonia.Controls.Flyout"/>
    /// holding an Avalonia <see cref="Avalonia.Controls.CommandBar"/>: a button opens it when clicked, any other target when
    /// the record's <c>IsOpen</c> becomes true.
    /// <c>CommandBarFlyout(Button("Edit"), [CommandBarButton("Cut", cut), CommandBarButton("Copy", copy)], [CommandBarButton("Select all", selectAll)])</c>.
    /// </summary>
    /// <remarks>A key on <paramref name="target"/> is the flyout's too, so a keyed target in a list moves with its flyout.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    public static CommandBarFlyoutElement CommandBarFlyout(Element target, CommandBarItemBase[]? primaryCommands = null,
        CommandBarItemBase[]? secondaryCommands = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        // The target's key is the flyout's: the child diff matches the element in the list, the flyout, by its own key.
        return new(target, primaryCommands, secondaryCommands) { Key = target.Key };
    }
}
