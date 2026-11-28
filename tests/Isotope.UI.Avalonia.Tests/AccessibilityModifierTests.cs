using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;
using AvTextBlock = Avalonia.Controls.TextBlock;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The accessibility modifiers (#115): AutomationId, HelpText (Reactor's FullDescription too), LandmarkType, LiveSetting,
/// AccessibilityView and the AccessibilityHidden shortcut, on Avalonia's AutomationProperties. Each is written on mount,
/// rewritten when it changes, and cleared when it goes; the help text and a button command's description are one value.
/// </summary>
public sealed class AccessibilityModifierTests
{
    // Mounts with first, re-renders with second, then with neither; reads the value from the one text block each time.
    private static void AssertSetChangedAndCleared<T>(Func<TextBlockElement, TextBlockElement> first,
        Func<TextBlockElement, TextBlockElement> second, Func<AvTextBlock, T> read, T v1, T v2)
    {
        var step = 0;
        var host = new TestHost(() => step switch { 0 => first(TextBlock("a")), 1 => second(TextBlock("a")), _ => TextBlock("a") });
        var control = Assert.IsType<AvTextBlock>(host.Root.Child);
        Assert.Equal(v1, read(control));

        step = 1;
        host.Render();
        Assert.Same(control, host.Root.Child);
        Assert.Equal(v2, read(control));

        step = 2;
        host.Render();
        Assert.Same(control, host.Root.Child);
        Assert.Equal(read(new AvTextBlock()), read(control));
    }

    [AvaloniaFact]
    public void AutomationId_is_written_changed_and_cleared() =>
        AssertSetChangedAndCleared(e => e.AutomationId("Status"), e => e.AutomationId("Status2"),
            AutomationProperties.GetAutomationId, "Status", "Status2");

    [AvaloniaFact]
    public void HelpText_is_written_changed_and_cleared() =>
        AssertSetChangedAndCleared(e => e.HelpText("Saved a minute ago"), e => e.HelpText("Saved just now"),
            AutomationProperties.GetHelpText, "Saved a minute ago", "Saved just now");

    [AvaloniaFact]
    public void LandmarkType_is_written_changed_and_cleared() =>
        AssertSetChangedAndCleared(e => e.LandmarkType(AutomationLandmarkType.Main), e => e.LandmarkType(AutomationLandmarkType.Navigation),
            AutomationProperties.GetLandmarkType, AutomationLandmarkType.Main, AutomationLandmarkType.Navigation);

    [AvaloniaFact]
    public void LiveSetting_is_polite_by_default_and_is_changed_and_cleared() =>
        AssertSetChangedAndCleared(e => e.LiveSetting(), e => e.LiveSetting(AutomationLiveSetting.Assertive),
            AutomationProperties.GetLiveSetting, AutomationLiveSetting.Polite, AutomationLiveSetting.Assertive);

    [AvaloniaFact]
    public void AccessibilityHidden_is_the_raw_view_and_AccessibilityView_sets_any_view() =>
        AssertSetChangedAndCleared(e => e.AccessibilityHidden(), e => e.AccessibilityView(AccessibilityView.Content),
            AutomationProperties.GetAccessibilityView, AccessibilityView.Raw, AccessibilityView.Content);

    [AvaloniaFact]
    public void The_guide_s_save_bar_names_hides_announces_and_marks_its_controls()
    {
        var host = new TestHost(() => Component(AccessibilityAndShapeExamples.SaveBar));
        var button = host.All<AvButton>().Single();
        Assert.Equal(("SaveButton", "Saves the document to disk"), (AutomationProperties.GetAutomationId(button), AutomationProperties.GetHelpText(button)));
        Assert.Contains("accent", button.Classes);
        Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(host.All<global::Avalonia.Controls.Image>().Single()));
        var status = host.All<AvTextBlock>().Single(t => t.Text == "Not saved");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(status));
        Assert.Equal(AutomationLandmarkType.Form, AutomationProperties.GetLandmarkType(host.All<global::Avalonia.Controls.StackPanel>().Single()));

        TestHost.Click(button);
        host.Flush();
        Assert.Equal("Saved", status.Text);
    }

    [AvaloniaFact]
    public void The_modifiers_merge_with_the_later_value_first()
    {
        var a = TextBlock("a").AutomationId("one").HelpText("first").AutomationId("two");
        Assert.Equal(("two", "first"), (a.Modifiers?.AutomationId, a.Modifiers?.HelpText));
        var merged = new ElementModifiers { HelpText = "x", LiveSetting = AutomationLiveSetting.Off }
            .Merge(new ElementModifiers { HelpText = "y", AccessibilityView = AccessibilityView.Raw, LandmarkType = AutomationLandmarkType.Search });
        Assert.Equal(("y", AutomationLiveSetting.Off, AccessibilityView.Raw, AutomationLandmarkType.Search),
            (merged.HelpText, merged.LiveSetting!.Value, merged.AccessibilityView!.Value, merged.LandmarkType!.Value));
    }

    [AvaloniaFact]
    public void A_changed_modifier_is_not_skipped()
    {
        var id = "one";
        var host = new TestHost(() => TextBlock("a").AutomationId(id));
        var control = host.Root.Child!;
        id = "two";
        host.Render();
        Assert.Equal("two", AutomationProperties.GetAutomationId(control));
    }

    [AvaloniaFact]
    public void HelpText_wins_over_a_command_description_and_gives_it_back_when_it_goes()
    {
        string? help = "Saves to the cloud";
        var description = "Save the file";
        var host = new TestHost(() =>
        {
            var b = Button(new Command { Label = "Save", Description = description });
            return help is null ? b : b.HelpText(help);
        });
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Equal("Saves to the cloud", AutomationProperties.GetHelpText(button));

        // The command's description changes under the modifier: the modifier still wins.
        description = "Save the document";
        host.Render();
        Assert.Equal("Saves to the cloud", AutomationProperties.GetHelpText(button));

        // The modifier goes: the command's description again.
        help = null;
        host.Render();
        Assert.Equal("Save the document", AutomationProperties.GetHelpText(button));
    }

    [AvaloniaFact]
    public void An_unchanged_HelpText_is_not_written_again_as_other_modifiers_are_not()
    {
        var text = "a";
        var host = new TestHost(() => TextBlock(text).HelpText("mine"));
        var control = Assert.IsType<AvTextBlock>(host.Root.Child);
        AutomationProperties.SetHelpText(control, "a setter's");
        text = "b"; // an update that isn't skipped, with the same modifier
        host.Render();
        Assert.Equal(("b", "a setter's"), (control.Text, AutomationProperties.GetHelpText(control)));
    }

    [AvaloniaFact]
    public void Removing_HelpText_from_a_command_button_leaves_a_value_something_else_wrote()
    {
        string? help = "mine";
        var host = new TestHost(() =>
        {
            var b = Button(new Command { Label = "Save", Description = "Save the file" });
            return help is null ? b : b.HelpText(help);
        });
        var button = host.Root.Child!;
        AutomationProperties.SetHelpText(button, "someone else's");
        help = null;
        host.Render();
        Assert.Equal("someone else's", AutomationProperties.GetHelpText(button));
    }

    [AvaloniaFact]
    public void Removing_HelpText_leaves_a_value_something_else_wrote()
    {
        string? help = "mine";
        var host = new TestHost(() => help is null ? TextBlock("a") : TextBlock("a").HelpText(help));
        var control = host.Root.Child!;
        AutomationProperties.SetHelpText(control, "someone else's");
        help = null;
        host.Render();
        Assert.Equal("someone else's", AutomationProperties.GetHelpText(control));
    }
}
