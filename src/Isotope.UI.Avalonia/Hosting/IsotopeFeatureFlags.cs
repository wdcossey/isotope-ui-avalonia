namespace Isotope.UI.Core;

/// <summary>
/// Switches for behaviour that is off by default. Reactor's <c>ReactorFeatureFlags</c>, with the one switch Isotope acts
/// on (#286).
/// </summary>
public static class IsotopeFeatureFlags
{
    /// <summary>
    /// When true, a window's activation refetches the stale resources that opted in with
    /// <see cref="Hooks.ResourceOptions.RefetchOnWindowFocus"/>: each host asks
    /// <see cref="AppContexts.FocusRevalidation"/> to revalidate when its window is activated (at most once per its
    /// <see cref="FocusRevalidationService.ThrottleWindow"/>). Off by default, as upstream's: refetching on Alt+Tab
    /// surprises in a desktop app.
    /// </summary>
    public static bool FocusRevalidation { get; set; }
}
