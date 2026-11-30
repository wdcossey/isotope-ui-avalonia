using Isotope.UI.Core;

namespace Isotope.UI;

// The dialog's modifiers (#144), from upstream's src/Reactor/Elements/ElementExtensions.Events.cs and
// ElementExtensions.cs: upstream's names.

public static partial class ElementExtensions
{
    /// <summary>Wires the closed handler, which gets the button that closed the dialog. Passing <c>null</c> clears.</summary>
    public static ContentDialogElement Closed(this ContentDialogElement el, Action<ContentDialogResult>? handler) =>
        el with { OnClosed = handler };

    /// <summary>Enables or disables the primary button, also while the dialog is open.</summary>
    public static ContentDialogElement IsPrimaryButtonEnabled(this ContentDialogElement el, bool enabled = true) =>
        el with { IsPrimaryButtonEnabled = enabled };

    /// <summary>Enables or disables the secondary button, also while the dialog is open.</summary>
    public static ContentDialogElement IsSecondaryButtonEnabled(this ContentDialogElement el, bool enabled = true) =>
        el with { IsSecondaryButtonEnabled = enabled };

    /// <summary>Wires the opened handler, raised once the dialog is shown. Passing <c>null</c> clears.</summary>
    public static ContentDialogElement Opened(this ContentDialogElement el, Action? handler) =>
        el with { OnOpened = handler };
}
