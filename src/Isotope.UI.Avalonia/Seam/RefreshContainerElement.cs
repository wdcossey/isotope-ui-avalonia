using Avalonia.Controls;
using Avalonia.Input;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// Pull to refresh (#229): upstream's RefreshContainerElement, as Avalonia's RefreshContainer (the same name in both). As
// upstream's, the descriptor is generated: the content is the control's single content slot, reconciled in place.
// OnRefreshRequested is hand-wired to RefreshRequested (the generator pairs an Action only with a RoutedEventArgs event).
// Reactor's callback is an Action, so the refresh indicator ends when it returns, as upstream's does (WinUI's, as
// Avalonia's, waits only for a deferral, which neither takes).

/// <summary>
/// Content the user pulls to refresh, as an Avalonia <see cref="Avalonia.Controls.RefreshContainer"/>: a pull past the
/// threshold, or <c>RequestRefresh()</c> on the control, calls <see cref="OnRefreshRequested"/>. Put a scrolling control
/// in it (a <c>ListBox</c>, a <c>ScrollViewer</c>): the pull starts when it is scrolled to the edge the pull comes from.
/// </summary>
[GenerateIsotopeDescriptor(typeof(RefreshContainer), ClearValueOnUnset = true, Exclude = new[] { "RefreshRequested" })]
[WrapManual("OnRefreshRequested")]
public partial record RefreshContainerElement(Element Content) : Element
{
    /// <summary>Called when the user pulls far enough to refresh; the indicator ends when it returns.</summary>
    public Action? OnRefreshRequested { get; init; }

    /// <summary>The direction the user pulls in; null keeps Avalonia's (<see cref="Avalonia.Input.PullDirection.TopToBottom"/>).</summary>
    public PullDirection? PullDirection { get; init; }

    /// <summary>Whether a mouse drag pulls too, as Avalonia's; null keeps Avalonia's (touch and pen only).</summary>
    public bool? IsMouseEnabled { get; init; }

    internal Action<RefreshContainer>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnRefreshRequested is not null;

    // RefreshRequested bubbles: a refresh container inside this one raises it here too, so only this one's is reported.
    private static readonly EventHandler<RefreshRequestedEventArgs> __RefreshRequestedTrampoline = (s, args) =>
    {
        if (!ReferenceEquals(args.Source, s)) return;
        (Reconciler.GetElementTag((RefreshContainer)s!) as RefreshContainerElement)?.OnRefreshRequested?.Invoke();
    };

    private static partial ControlDescriptor<RefreshContainerElement, RefreshContainer> Customize(ControlDescriptor<RefreshContainerElement, RefreshContainer> d)
        => d.HandCodedEvent<RefreshContainerEventPayload, EventHandler<RefreshRequestedEventArgs>>(
            subscribe:       static (c, h) => c.RefreshRequested += h,
            callbackPresent: static e => e.OnRefreshRequested,
            trampoline:      __RefreshRequestedTrampoline,
            slotIsNull:      static p => p.RefreshRequestedTrampoline is null,
            setSlot:         static (p, h) => p.RefreshRequestedTrampoline = h);
}
