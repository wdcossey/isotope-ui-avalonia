using Isotope.UI.Core;

namespace Isotope.UI;

// The .Command modifiers (#29), from upstream's src/Reactor/Elements/ElementExtensions.cs: upstream's names. Each binds a
// command to a button with any content, and clears its explicit callback, so the command takes the click over.

public static partial class ElementExtensions
{
    /// <summary>
    /// Binds a command to a button: <c>Button(HStack(Image("run.png"), TextBlock("Run"))).Command(run)</c> runs it on a
    /// click and is disabled while it can't run. Clears <see cref="ButtonElement.OnClick"/>.
    /// </summary>
    public static ButtonElement Command(this ButtonElement el, Core.Command command) =>
        el with { Command = command, OnClick = null };

    /// <summary>Binds a command to a hyperlink button. Clears <see cref="HyperlinkButtonElement.OnClick"/>.</summary>
    public static HyperlinkButtonElement Command(this HyperlinkButtonElement el, Core.Command command) =>
        el with { Command = command, OnClick = null };

    /// <summary>Binds a command to a repeat button. Clears <see cref="RepeatButtonElement.OnClick"/>.</summary>
    public static RepeatButtonElement Command(this RepeatButtonElement el, Core.Command command) =>
        el with { Command = command, OnClick = null };

    /// <summary>Binds a command to a toggle button: each toggle runs it. Clears <see cref="ToggleButtonElement.OnIsCheckedChanged"/>.</summary>
    public static ToggleButtonElement Command(this ToggleButtonElement el, Core.Command command) =>
        el with { Command = command, OnIsCheckedChanged = null };

    /// <summary>
    /// Binds a command to a split button's primary part (#226): a click on it runs the command, and the button is disabled
    /// while it can't run. Clears <see cref="SplitButtonElement.OnClick"/>.
    /// </summary>
    public static SplitButtonElement Command(this SplitButtonElement el, Core.Command command) =>
        el with { Command = command, OnClick = null };

    /// <summary>
    /// Binds a command to a toggle split button (#226): each toggle runs it. Clears
    /// <see cref="ToggleSplitButtonElement.OnIsCheckedChanged"/>.
    /// </summary>
    public static ToggleSplitButtonElement Command(this ToggleSplitButtonElement el, Core.Command command) =>
        el with { Command = command, OnIsCheckedChanged = null };
}
