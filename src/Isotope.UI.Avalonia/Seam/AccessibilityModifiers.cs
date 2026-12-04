using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;

namespace Isotope.UI.Core;

// Accessibility modifiers (#115): upstream's AutomationId, HelpText, AccessibilityView and their kin from
// src/Reactor/Core/Element.cs's AccessibilityModifiers, on Avalonia's AutomationProperties. Upstream's FullDescription,
// Landmark and LiveRegion are Avalonia's HelpText, LandmarkType and LiveSetting (tools/naming/renames.json). The
// reconciler writes them (Reconciler.ApplyAccessibilityModifiers).

public partial record ElementModifiers
{
    /// <summary>The control's identifier for UI automation and tests (Avalonia's <c>AutomationProperties.AutomationId</c>).</summary>
    public string? AutomationId { get; init; }

    /// <summary>
    /// Supplemental text assistive technology reads after the name (Avalonia's <c>AutomationProperties.HelpText</c>). On a
    /// button with a command, it takes precedence over the command's description.
    /// </summary>
    public string? HelpText { get; init; }

    /// <summary>The landmark region the control is (Avalonia's <c>AutomationProperties.LandmarkType</c>).</summary>
    public AutomationLandmarkType? LandmarkType { get; init; }

    /// <summary>Whether assistive technology announces changes to the control (Avalonia's <c>AutomationProperties.LiveSetting</c>).</summary>
    public AutomationLiveSetting? LiveSetting { get; init; }

    /// <summary>
    /// Which views of the automation tree show the control (Avalonia's <c>AutomationProperties.AccessibilityView</c>);
    /// <see cref="Avalonia.Automation.AccessibilityView.Raw"/> hides it from screen readers.
    /// </summary>
    public AccessibilityView? AccessibilityView { get; init; }
}

public sealed partial class Reconciler
{
    // Writes the accessibility modifiers: a set one when it changes, a gone one is cleared. The help text has a second
    // source, a button's command description (CommandBindings), written by the descriptor before this runs when the
    // description changes: the two are one value, the modifier's first, so the modifier is written again then too.
    // The help text is written before these, with the command's description, its second source (ApplyModifiers).
    private static void ApplyAccessibilityModifiers(ref SourceTable table, ElementModifiers? newM)
    {
        table.WriteRef(AutomationProperties.AutomationIdProperty, newM?.AutomationId);
        table.WriteNullable(AutomationProperties.LandmarkTypeProperty, newM?.LandmarkType);
        table.Write(AutomationProperties.LiveSettingProperty, newM?.LiveSetting);
        table.Write(AutomationProperties.AccessibilityViewProperty, newM?.AccessibilityView);
    }
}
