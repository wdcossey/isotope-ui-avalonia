using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>What docs/guide/how-isotope-renders.md says of its example (#312).</summary>
public class RenderingGuideTests
{
    [AvaloniaFact]
    public void The_guide_s_card_takes_its_values_from_each_source_and_updates_in_place()
    {
        var host = new TestHost(() => Component(RenderingExamples.SaveCard));
        host.Flush();
        // The card's border (a function component sits in a wrapper border of its own).
        var border = host.All<Border>().Single(b => b.Child is StackPanel);
        Assert.Equal(new Thickness(16), border.Padding);      // the modifier, over the member's 8
        Assert.Equal(new CornerRadius(4), border.CornerRadius); // a member no modifier shares
        Assert.True(border.ClipToBounds);                       // the setter
        Assert.Equal("Not saved yet", host.All<TextBlock>()[0].Text);

        TestHost.Click(host.All<Button>()[0]);
        host.Flush();
        Assert.Same(border, host.All<Border>().Single(b => b.Child is StackPanel)); // updated in place
        Assert.Equal("Saved", host.All<TextBlock>()[0].Text);
        Assert.Equal(new Thickness(16), border.Padding);
    }
}
