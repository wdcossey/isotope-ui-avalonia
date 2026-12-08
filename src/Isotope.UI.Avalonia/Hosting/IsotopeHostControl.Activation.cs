using Avalonia.Controls;
using Isotope.UI.Core;

namespace Isotope.UI.Hosting;

// Window activation refetches stale resources that opted in (#286): as upstream's host, from the window's Activated event
// when IsotopeFeatureFlags.FocusRevalidation is on.
public sealed partial class IsotopeHostControl
{
    private WindowBase? _activationWindow;

    /// <summary>Watches the window the host is shown in (none in a host without a window).</summary>
    private void WatchActivation()
    {
        UnwatchActivation();
        if (_disposed || TopLevel.GetTopLevel(this) is not WindowBase window) return;
        _activationWindow = window;
        window.Activated += OnWindowActivated;
    }

    private void UnwatchActivation()
    {
        if (_activationWindow is null) return;
        _activationWindow.Activated -= OnWindowActivated;
        _activationWindow = null;
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (_disposed || !IsotopeFeatureFlags.FocusRevalidation) return;
        AppContexts.FocusRevalidation.DefaultValue?.RevalidateNow();
    }
}
