using Isotope.UI.Core;

namespace Isotope.UI;

// The drop-down and split button factories (#226), as part of our own version (tier 3) of upstream's
// src/Reactor/Elements/Dsl.cs: upstream's names and parameter order, returning the same records, with Avalonia's member
// names as parameter names (#31) and Avalonia's value types. Each takes a string or any element as its content, and its
// drop-down as a menu, MenuItems(...), as .ContextFlyout(...) does.

public static partial class Factories
{
    /// <summary>
    /// A button that opens a menu when clicked, as an Avalonia <see cref="Avalonia.Controls.DropDownButton"/>:
    /// <c>DropDownButton("Sort", MenuItems(MenuItem("By name", byName), MenuItem("By date", byDate)))</c>.
    /// </summary>
    public static DropDownButtonElement DropDownButton(string content, MenuFlyoutContentElement? flyout = null)
        => new(content, flyout);

    /// <summary>A drop-down button with any element as its content.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
    public static DropDownButtonElement DropDownButton(Element content, MenuFlyoutContentElement? flyout = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new(content, flyout);
    }

    /// <summary>
    /// A button of two parts, as an Avalonia <see cref="Avalonia.Controls.SplitButton"/>: a click on the primary part
    /// calls <paramref name="onClick"/>, and the arrow opens <paramref name="flyout"/>:
    /// <c>SplitButton("Send", send, MenuItems(MenuItem("Send later", sendLater)))</c>.
    /// </summary>
    public static SplitButtonElement SplitButton(string content, Action? onClick = null, MenuFlyoutContentElement? flyout = null)
        => new(content, onClick, flyout);

    /// <summary>A split button with any element as its primary part's content.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
    public static SplitButtonElement SplitButton(Element content, Action? onClick = null, MenuFlyoutContentElement? flyout = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new(content, onClick, flyout);
    }

    /// <summary>
    /// A split button whose primary part stays pressed, as an Avalonia <see cref="Avalonia.Controls.ToggleSplitButton"/>.
    /// <paramref name="isChecked"/> defaults to <see cref="Optional{T}.Unset"/>: omit it to let the control own its state,
    /// or pass the state's value and <paramref name="onIsCheckedChanged"/> to control it. The arrow opens
    /// <paramref name="flyout"/>.
    /// </summary>
    public static ToggleSplitButtonElement ToggleSplitButton(string content, Optional<bool> isChecked = default,
        Action<bool>? onIsCheckedChanged = null, MenuFlyoutContentElement? flyout = null)
        => new(content, isChecked, onIsCheckedChanged, flyout);

    /// <summary>A toggle split button with any element as its primary part's content.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
    public static ToggleSplitButtonElement ToggleSplitButton(Element content, Optional<bool> isChecked = default,
        Action<bool>? onIsCheckedChanged = null, MenuFlyoutContentElement? flyout = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new(content, isChecked, onIsCheckedChanged, flyout);
    }

    /// <summary>
    /// A split button driven by a command: its label is the command's, a click on the primary part runs it, and the whole
    /// button, its arrow too, is disabled while the command can't run (Avalonia's). The arrow opens <paramref name="flyout"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    public static SplitButtonElement SplitButton(Core.Command command, MenuFlyoutContentElement? flyout = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new(command.Label, null, flyout) { Command = command };
    }

    /// <summary>
    /// A toggle split button driven by a command: each toggle (on and off) runs it. <paramref name="isChecked"/> is
    /// controlled as in <see cref="ToggleSplitButton(string, Optional{bool}, Action{bool}?, MenuFlyoutContentElement?)"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    public static ToggleSplitButtonElement ToggleSplitButton(Core.Command command, Optional<bool> isChecked = default,
        MenuFlyoutContentElement? flyout = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new(command.Label, isChecked, null, flyout) { Command = command };
    }
}
