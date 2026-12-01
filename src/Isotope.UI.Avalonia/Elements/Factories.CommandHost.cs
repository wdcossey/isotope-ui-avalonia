using Isotope.UI.Core;

namespace Isotope.UI;

// The command host factory (#205), as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs:
// upstream's name and parameters.

public static partial class Factories
{
    /// <summary>
    /// Scopes the shortcuts of <paramref name="commands"/> to <paramref name="child"/>: a command's
    /// <see cref="Command.Accelerator"/> runs it only while keyboard focus is inside the child, before a host further out
    /// and before any button's or menu item's shortcut on the same key. Only commands with an accelerator do anything.
    /// <c>CommandHost([StandardCommand.Save(save)], Editor())</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="commands"/> or <paramref name="child"/> is null.</exception>
    public static CommandHostElement CommandHost(Command[] commands, Element child)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(child);
        return new(commands, child);
    }
}
