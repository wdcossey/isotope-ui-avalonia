using Avalonia.Controls;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The command host (#205): upstream's CommandHostElement, our own code (tier 3: upstream's host is a WinUI Grid with
// WinUI KeyboardAccelerators). The child is an Avalonia Decorator's single content slot, reconciled in place, as a
// Border's; the commands' shortcuts run through AcceleratorScope, as every Isotope shortcut does (#254, #255).

/// <summary>
/// Scopes the keyboard shortcuts of a set of commands to a subtree (upstream's record): a command's
/// <see cref="Command.Accelerator"/> runs it only while keyboard focus is inside <see cref="Child"/>. The host is an
/// Avalonia <see cref="Decorator"/> around the child; the commands draw nothing.
/// </summary>
/// <remarks>
/// A host's shortcut follows Isotope's other shortcuts (<c>AcceleratorScope</c>): it runs only when the key reaches the
/// window unhandled (a focused text box keeps the keys it uses and the characters it types), and while a dialog is open
/// only a host inside the dialog runs. The host nearest the focus goes first, then the hosts around it, then the
/// shortcuts of the controls on screen (a <c>Button(command)</c> anywhere in the window, the focused one's too). As
/// upstream's, the first host command on the key takes it even when it can't run (disabled, still running, or with no
/// action): the key doesn't go on to a shortcut further out.
/// </remarks>
/// <param name="Commands">The commands whose shortcuts the host runs; one with no <see cref="Command.Accelerator"/> is ignored.</param>
/// <param name="Child">The subtree the shortcuts are scoped to.</param>
[GenerateIsotopeDescriptor(typeof(Decorator))]
[WrapContent("Child")]
[WrapManual("Commands")]
public partial record CommandHostElement(Command[] Commands, Element Child) : Element
{
    // The commands are written on every render (the element has no shallow-equal arm, so it always updates), so a key
    // runs the current render's.
    private static partial ControlDescriptor<CommandHostElement, Decorator> Customize(ControlDescriptor<CommandHostElement, Decorator> d)
        => d.ImperativeBridged(
            mount: static (_, c, e) => AcceleratorScope.SetHost(c, e.Commands),
            update: static (_, c, _, n) => AcceleratorScope.SetHost(c, n.Commands));
}
