using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI;
using Isotope.UI.Hosting;
using Isotope.UI.Platform;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The desktop package's platform services (#231): <c>UseIsotopePlatformServices</c> registers Windows' accessibility
/// preferences on Windows only, and never over an app's own. The service is process-wide, so these run alone and
/// restore it.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class DesktopPlatformServicesTests : IDisposable
{
    private readonly IAccessibilityPreferences _previous = IsotopePlatformServices.AccessibilityPreferences;

    public void Dispose() => IsotopePlatformServices.AccessibilityPreferences = _previous;

    private sealed class AppsOwn : IAccessibilityPreferences
    {
        public bool ReducedMotion => true;
        public string? HighContrastScheme => null;
        public IDisposable? Watch(TopLevel? topLevel, Action changed) => null;
    }

    [Fact]
    public void Registers_Windows_preferences_on_Windows_and_nothing_elsewhere()
    {
        IsotopePlatformServices.AccessibilityPreferences = null;
        var builder = AppBuilder.Configure<Application>();
        Assert.Same(builder, builder.UseIsotopePlatformServices());
        if (OperatingSystem.IsWindows())
            Assert.IsType<WindowsAccessibilityPreferences>(IsotopePlatformServices.AccessibilityPreferences);
        else
            Assert.IsType<NoAccessibilityPreferences>(IsotopePlatformServices.AccessibilityPreferences);
    }

    [Fact]
    public void The_default_builder_registers_them()
    {
        IsotopePlatformServices.AccessibilityPreferences = null;
        IsotopeApp.CreateDefaultAppBuilder();
        Assert.Equal(OperatingSystem.IsWindows(),
            IsotopePlatformServices.AccessibilityPreferences is not NoAccessibilityPreferences);
    }

    [Fact]
    public void An_apps_own_service_stays()
    {
        var own = new AppsOwn();
        IsotopePlatformServices.AccessibilityPreferences = own;
        AppBuilder.Configure<Application>().UseIsotopePlatformServices();
        Assert.Same(own, IsotopePlatformServices.AccessibilityPreferences);
        // On every OS: the platform's service replaces only the default.
        IsotopePlatformServicesExtensions.Register(new AppsOwn());
        Assert.Same(own, IsotopePlatformServices.AccessibilityPreferences);

        IsotopePlatformServices.AccessibilityPreferences = null;
        var platforms = new AppsOwn();
        IsotopePlatformServicesExtensions.Register(platforms);
        Assert.Same(platforms, IsotopePlatformServices.AccessibilityPreferences);
    }

    [AvaloniaFact]
    public void Windows_preferences_read_the_OS_and_watch_only_a_Win32_window()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows only");
            return;
        }
        var prefs = new WindowsAccessibilityPreferences();
        // Whatever this machine's settings are, both read without throwing.
        _ = prefs.ReducedMotion;
        _ = prefs.HighContrastScheme;
        // A headless window has no HWND: nothing to watch.
        var window = new Window();
        window.Show();
        try
        {
            Assert.Null(prefs.Watch(window, () => { }));
            Assert.Null(prefs.Watch(null, () => { }));
        }
        finally { window.Close(); }
    }
}
