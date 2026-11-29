using Isotope.UI.Core;

namespace Isotope.UI;

// The dialog factory (#144), as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs: upstream's
// name, parameters and record.

public static partial class Factories
{
    /// <summary>
    /// A modal dialog with a title, a body and a primary button, drawn inside the window over the page (Isotope's own:
    /// Avalonia's core has no dialog). Show it from state:
    /// <c>ContentDialog("Delete?", TextBlock("This can't be undone."), "Delete") with { IsOpen = open, SecondaryButtonText = "Cancel", OnClosed = r => { setOpen(false); ... } }</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="title"/>, <paramref name="content"/> or
    /// <paramref name="primaryButtonText"/> is null.</exception>
    public static ContentDialogElement ContentDialog(string title, Element content, string primaryButtonText = "OK")
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(primaryButtonText);
        return new(title, content, primaryButtonText);
    }
}
