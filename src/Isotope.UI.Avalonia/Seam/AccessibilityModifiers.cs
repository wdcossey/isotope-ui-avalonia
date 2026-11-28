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
    private static void ApplyAccessibilityModifiers(UIElement control, Element? oldEl, ElementModifiers? oldM, Element newEl,
        ElementModifiers? newM)
    {
        SetRef(control, AutomationProperties.AutomationIdProperty, oldM?.AutomationId, newM?.AutomationId);
        if (newM?.HelpText is { } help)
        {
            var descriptionChanged = CommandBindings.CommandOf(oldEl)?.Description != CommandBindings.CommandOf(newEl)?.Description;
            if ((oldM?.HelpText != help || descriptionChanged) && AutomationProperties.GetHelpText(control) != help)
                AutomationProperties.SetHelpText(control, help);
        }
        else if (oldM?.HelpText is { } oldHelp)
        {
            // The modifier went: the command's description again, or nothing, unless something else wrote it since.
            if (AutomationProperties.GetHelpText(control) == oldHelp)
            {
                if (CommandBindings.CommandOf(newEl)?.Description is { } description) AutomationProperties.SetHelpText(control, description);
                else control.ClearValue(AutomationProperties.HelpTextProperty);
            }
        }
        if (newM?.LandmarkType is { } landmark)
        {
            if (oldM?.LandmarkType != landmark) AutomationProperties.SetLandmarkType(control, landmark);
        }
        else if (oldM?.LandmarkType is not null)
            control.ClearValue(AutomationProperties.LandmarkTypeProperty);
        Set(control, AutomationProperties.LiveSettingProperty, oldM?.LiveSetting, newM?.LiveSetting);
        Set(control, AutomationProperties.AccessibilityViewProperty, oldM?.AccessibilityView, newM?.AccessibilityView);
    }
}
