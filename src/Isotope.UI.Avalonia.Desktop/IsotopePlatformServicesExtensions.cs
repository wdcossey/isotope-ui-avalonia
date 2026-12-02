using Avalonia;
using Isotope.UI.Hosting;
using Isotope.UI.Platform;

namespace Isotope.UI;

/// <summary>
/// Registers the desktop platforms' services with <see cref="IsotopePlatformServices"/>: what Isotope reads from the OS
/// where Avalonia doesn't report it. <c>IsotopeApp.CreateDefaultAppBuilder()</c> calls it; an app that builds its own
/// <see cref="AppBuilder"/> adds <c>.UseIsotopePlatformServices()</c>.
/// </summary>
public static class IsotopePlatformServicesExtensions
{
    /// <summary>
    /// Registers the services of the platform the app runs on. Today: on Windows, the accessibility preferences
    /// (reduced motion and the high contrast scheme's name, for <c>UseReducedMotion</c> and
    /// <c>UseHighContrastScheme</c>). On macOS and Linux nothing is registered yet, so the defaults report nothing.
    /// Leaves a service the app registered itself in place.
    /// </summary>
    public static AppBuilder UseIsotopePlatformServices(this AppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        RegisterPlatformServices();
        return builder;
    }

    internal static void RegisterPlatformServices() =>
        Register(OperatingSystem.IsWindows() ? new WindowsAccessibilityPreferences() : null);

    // The platform's service, if it has one, over the default only: an app's own stays.
    internal static void Register(IAccessibilityPreferences? accessibility)
    {
        if (accessibility is not null && ReferenceEquals(IsotopePlatformServices.AccessibilityPreferences,
                IsotopePlatformServices.DefaultAccessibilityPreferences))
            IsotopePlatformServices.AccessibilityPreferences = accessibility;
    }
}
