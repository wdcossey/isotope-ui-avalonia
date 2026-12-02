using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;

namespace Isotope.UI.Hosting;

// The accessibility preferences Avalonia 12 doesn't report (#231): reduced motion, and the high contrast scheme's name
// (Avalonia reports only whether contrast is high: PlatformColorValues.ContrastPreference). The core reads no OS: a
// platform service answers, registered at startup (Isotope.UI.Avalonia.Desktop registers Windows' own), and with none
// registered nothing is reported. Tier 3, written for Avalonia; the hooks are in RenderContext.PlatformHooks.cs.

/// <summary>
/// The accessibility preferences Avalonia doesn't report, read from the platform: whether the user asked for less
/// motion, and the high contrast scheme's name. <c>UseReducedMotion</c> and <c>UseHighContrastScheme</c> read the one
/// registered as <see cref="IsotopePlatformServices.AccessibilityPreferences"/>. Implement it to read a platform Isotope
/// doesn't, and register it at startup. Called on the UI thread.
/// </summary>
public interface IAccessibilityPreferences
{
    /// <summary>Whether the user asked for less motion; <c>false</c> where the platform doesn't say.</summary>
    bool ReducedMotion { get; }

    /// <summary>
    /// The high contrast scheme's name while high contrast is on, or <c>null</c> when it's off or the platform names
    /// none. Whether high contrast is on comes from Avalonia: <c>UseHighContrastScheme</c> reads this only then.
    /// </summary>
    string? HighContrastScheme { get; }

    /// <summary>
    /// Calls <paramref name="changed"/> when either preference may have changed, until the result is disposed, from any
    /// thread (the hooks move it to the UI thread); a call with nothing changed is allowed (the hooks re-render only on
    /// a real change). <paramref name="topLevel"/> is the
    /// top level the watching component is in, for a platform that signals a change through a window, or <c>null</c>
    /// for a component outside one. Returns <c>null</c> when no change can be followed.
    /// </summary>
    IDisposable? Watch(TopLevel? topLevel, Action changed);
}

/// <summary>
/// The platform services Isotope reads what Avalonia doesn't report through. Each has a default that reports nothing;
/// a platform package registers its own at startup (<c>IsotopeApp.CreateDefaultAppBuilder()</c> in
/// Isotope.UI.Avalonia.Desktop, or its <c>UseIsotopePlatformServices()</c> on an app's own builder), and an app may
/// register its own. Set them before the first window opens: a component watches the one registered when its host
/// joined its window, until the host moves to another.
/// </summary>
public static class IsotopePlatformServices
{
    private static IAccessibilityPreferences s_accessibility = NoAccessibilityPreferences.Instance;

    /// <summary>
    /// The default accessibility preferences, which report nothing (no reduced motion, no scheme name, no change). A
    /// platform package compares <see cref="AccessibilityPreferences"/> with it to register its own only over the
    /// default, not over an app's.
    /// </summary>
    public static IAccessibilityPreferences DefaultAccessibilityPreferences => NoAccessibilityPreferences.Instance;

    /// <summary>
    /// The accessibility preferences <c>UseReducedMotion</c> and <c>UseHighContrastScheme</c> read. The default reports
    /// nothing (no reduced motion, no scheme name); setting <c>null</c> restores it.
    /// </summary>
    [AllowNull]
    public static IAccessibilityPreferences AccessibilityPreferences
    {
        get => Volatile.Read(ref s_accessibility);
        set => Volatile.Write(ref s_accessibility, value ?? NoAccessibilityPreferences.Instance);
    }
}

/// <summary>The default: with no service registered, no reduced motion and no scheme name are reported.</summary>
internal sealed class NoAccessibilityPreferences : IAccessibilityPreferences
{
    public static readonly NoAccessibilityPreferences Instance = new();

    public bool ReducedMotion => false;
    public string? HighContrastScheme => null;
    public IDisposable? Watch(TopLevel? topLevel, Action changed) => null;
}
