using Isotope.UI.Core;

namespace Isotope.UI;

// The dialog's modifiers (#144), from upstream's src/Reactor/Elements/ElementExtensions.Events.cs: upstream's names.

public static partial class ElementExtensions
{
    /// <summary>Wires the closed handler, which gets the button that closed the dialog. Passing <c>null</c> clears.</summary>
    public static ContentDialogElement Closed(this ContentDialogElement el, Action<ContentDialogResult>? handler) =>
        el with { OnClosed = handler };

    /// <summary>Wires the opened handler, raised once the dialog is shown. Passing <c>null</c> clears.</summary>
    public static ContentDialogElement Opened(this ContentDialogElement el, Action? handler) =>
        el with { OnOpened = handler };
}
