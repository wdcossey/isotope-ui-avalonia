using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Xunit;
using static Isotope.UI.Factories;
using AvaloniaBorder = Avalonia.Controls.Border;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// One table of sources per control (#305): each property the reconciler writes from an element is written as one value
/// from its sources, when it differs from the value the table wrote last, and cleared when no source has one.
/// </summary>
public class SourceTableTests
{
    // A library's record derived from Isotope's button, for a control that shows the command's description itself: its
    // descriptor binds the command without the description.
    private sealed record QuietButtonElement(object? Content) : ButtonElement(Content);

    static SourceTableTests()
    {
        ControlRegistry.Register<QuietButtonElement, Button>(static () =>
            new DescriptorHandler<QuietButtonElement, Button>(
                new ControlDescriptor<QuietButtonElement, Button>()
                    .BindCommand(static e => e.Command, applyDescription: false)));
    }

    [AvaloniaFact]
    public void A_button_record_whose_descriptor_binds_its_command_without_the_description_shows_none()
    {
        var host = new TestHost(() => new QuietButtonElement("Save")
        {
            Command = new Command { Label = "Save", Description = "Save the file" },
        });
        var button = host.All<Button>()[0];
        Assert.False(button.IsSet(AutomationProperties.HelpTextProperty));
        Assert.Null(ToolTip.GetTip(button));
    }

    [AvaloniaFact]
    public void A_property_is_written_when_its_effective_value_changes_not_when_its_sources_do()
    {
        // The Border's own padding and the modifier: one source going and the other taking over with the same value is no
        // change, so a value something else wrote since (an action's) stays; a new value is written, and the last source
        // going clears it, with nothing stale left.
        double? own = 2, modifier = 2;
        var host = new TestHost(() =>
        {
            var b = Border(TextBlock("x")) with { Padding = own is { } p ? new Thickness(p) : null };
            return modifier is { } m ? b.Padding(m) : b;
        });
        var border = host.All<AvaloniaBorder>()[0];
        Assert.Equal(new Thickness(2), border.Padding);

        border.Padding = new Thickness(9);
        own = null; // the modifier takes over, with the same value
        host.Render();
        Assert.Equal(new Thickness(9), border.Padding);

        modifier = 3;
        host.Render();
        Assert.Equal(new Thickness(3), border.Padding);

        own = 4; // the member comes back, under the modifier (#306): nothing to write
        host.Render();
        Assert.Equal(new Thickness(3), border.Padding);

        modifier = null; // the modifier goes: the member's
        host.Render();
        Assert.Equal(new Thickness(4), border.Padding);

        own = null;
        host.Render();
        Assert.False(border.IsSet(Decorator.PaddingProperty));
        Assert.Equal(default, border.Padding);
    }

    [AvaloniaFact]
    public void The_text_tooltip_is_written_again_after_an_element_tooltip_held_the_slot()
    {
        // The table wrote "Save"; the element tooltip then took the slot, and when it goes the same text is written again,
        // though the text's own sources didn't change.
        bool rich = false;
        var host = new TestHost(() =>
        {
            var b = Button("Save").ToolTip("Save");
            return rich ? b.WithToolTip(TextBlock("Save the file")) : b;
        });
        var button = host.All<Button>()[0];
        Assert.Equal("Save", ToolTip.GetTip(button));

        rich = true;
        host.Render();
        Assert.IsType<TextBlock>(ToolTip.GetTip(button));

        rich = false;
        host.Render();
        Assert.Equal("Save", ToolTip.GetTip(button));
    }

    [AvaloniaFact]
    public void A_command_s_description_and_the_help_text_modifier_are_one_row()
    {
        // The modifier first; the description when it goes; a new description written; none clears it; the modifier back.
        string? description = "Save the file", help = "Saves";
        var host = new TestHost(() =>
        {
            var b = Button(new Command { Label = "Save", Description = description });
            return help is null ? b : b.HelpText(help);
        });
        var button = host.All<Button>()[0];
        Assert.Equal("Saves", AutomationProperties.GetHelpText(button));

        help = null;
        host.Render();
        Assert.Equal("Save the file", AutomationProperties.GetHelpText(button));

        description = "Save it";
        host.Render();
        Assert.Equal("Save it", AutomationProperties.GetHelpText(button));

        description = null;
        host.Render();
        Assert.False(button.IsSet(AutomationProperties.HelpTextProperty));

        help = "Saves";
        description = "Save it";
        host.Render();
        Assert.Equal("Saves", AutomationProperties.GetHelpText(button));
    }

    [AvaloniaFact]
    public void The_help_text_row_writes_its_next_change_after_something_else_wrote_the_help_text()
    {
        // Something else's value stays until the row's value changes: a changed modifier is written over it; when the
        // modifier goes, the description doesn't come back over it; and a changed description is written again.
        string? description = "Save the file", help = "Saves";
        double margin = 0;
        var host = new TestHost(() =>
        {
            var b = Button(new Command { Label = "Save", Description = description }).Margin(margin);
            return help is null ? b : b.HelpText(help);
        });
        var button = host.All<Button>()[0];
        AutomationProperties.SetHelpText(button, "an action's");

        help = "Saves the file";
        host.Render();
        Assert.Equal("Saves the file", AutomationProperties.GetHelpText(button));

        AutomationProperties.SetHelpText(button, "an action's");
        help = null;
        host.Render();
        Assert.Equal("an action's", AutomationProperties.GetHelpText(button));
        margin = 1; // and on the next update, which changes nothing of the help text's
        host.RenderUpdate();
        Assert.Equal("an action's", AutomationProperties.GetHelpText(button));

        description = "Save it";
        host.Render();
        Assert.Equal("Save it", AutomationProperties.GetHelpText(button));
    }
}
