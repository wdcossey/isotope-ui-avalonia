using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Isotope.UI.Core;

namespace Isotope.UI;

// Accessibility modifiers (#115), from upstream's src/Reactor/Elements/ElementExtensions.cs, on Avalonia's
// AutomationProperties: upstream's names where they are Avalonia's (AutomationId, HelpText, AccessibilityView), else
// Avalonia's (LandmarkType for Landmark, LiveSetting for LiveRegion, HelpText for FullDescription), and upstream's
// AccessibilityHidden shortcut.

public static partial class ElementExtensions
{
    /// <summary>
    /// The control's identifier for UI automation and tests (Avalonia's <c>AutomationProperties.AutomationId</c>):
    /// <c>Button("Go", onGo).AutomationId("GoButton")</c>.
    /// </summary>
    public static T AutomationId<T>(this T el, string id) where T : Element =>
        el.WithModifiers(m => m with { AutomationId = id });

    /// <summary>
    /// Supplemental text assistive technology reads after the name (Avalonia's <c>AutomationProperties.HelpText</c>):
    /// <c>TextBox(email, setEmail).HelpText("Your work email address")</c>. It is also where Reactor's
    /// <c>FullDescription</c> goes, since Avalonia has no full description.
    /// </summary>
    public static T HelpText<T>(this T el, string text) where T : Element =>
        el.WithModifiers(m => m with { HelpText = text });

    /// <summary>
    /// The landmark region the control is, for assistive technology to jump to (Avalonia's
    /// <c>AutomationProperties.LandmarkType</c>): <c>VStack(...).LandmarkType(AutomationLandmarkType.Main)</c>.
    /// </summary>
    public static T LandmarkType<T>(this T el, AutomationLandmarkType type) where T : Element =>
        el.WithModifiers(m => m with { LandmarkType = type });

    /// <summary>
    /// Whether assistive technology announces changes to the control's content (Avalonia's
    /// <c>AutomationProperties.LiveSetting</c>), politely by default: <c>TextBlock(status).LiveSetting()</c>.
    /// </summary>
    public static T LiveSetting<T>(this T el, AutomationLiveSetting setting = AutomationLiveSetting.Polite) where T : Element =>
        el.WithModifiers(m => m with { LiveSetting = setting });

    /// <summary>
    /// Which views of the automation tree show the control (Avalonia's <c>AutomationProperties.AccessibilityView</c>):
    /// <c>Image(uri).AccessibilityView(AccessibilityView.Raw)</c> hides a decorative image.
    /// </summary>
    public static T AccessibilityView<T>(this T el, AccessibilityView view) where T : Element =>
        el.WithModifiers(m => m with { AccessibilityView = view });

    /// <summary>
    /// Hides the control from screen readers: upstream's shortcut for
    /// <c>.AccessibilityView(AccessibilityView.Raw)</c>, for decorative icons and images.
    /// </summary>
    public static T AccessibilityHidden<T>(this T el) where T : Element =>
        el.AccessibilityView(Avalonia.Automation.AccessibilityView.Raw);
}
