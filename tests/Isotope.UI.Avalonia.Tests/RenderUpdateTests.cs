using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// <see cref="TestHost.RenderUpdate"/> (#311): a render that a test means to be an update fails when the reconciler would
/// skip the root element as unchanged, instead of passing for the wrong reason.
/// </summary>
public class RenderUpdateTests
{
    [AvaloniaFact]
    public void RenderUpdate_fails_on_a_render_the_reconciler_skips_and_writes_nothing()
    {
        var host = new TestHost(() => Button("Save").HelpText("Saves"));
        int skipped = host.Reconciler.DebugElementsSkipped;

        var error = Assert.Throws<InvalidOperationException>(host.RenderUpdate);
        Assert.Contains("unchanged", error.Message);

        // What it guards against: the same render through Render() is skipped.
        host.Render();
        Assert.Equal(skipped + 1, host.Reconciler.DebugElementsSkipped);
    }

    [AvaloniaFact]
    public void RenderUpdate_renders_a_changed_root_element_through_the_update_path()
    {
        double margin = 0;
        var host = new TestHost(() => Button("Save").Margin(margin));
        var button = host.All<Button>()[0];
        int skipped = host.Reconciler.DebugElementsSkipped;

        margin = 4;
        host.RenderUpdate();
        Assert.Same(button, host.All<Button>()[0]);
        Assert.Equal(new global::Avalonia.Thickness(4), button.Margin);
        Assert.Equal(skipped, host.Reconciler.DebugElementsSkipped);
    }

    [AvaloniaFact]
    public void RenderUpdate_takes_a_flyout_wrapper_s_changed_modifiers_as_an_update()
    {
        // The skip test unwraps a flyout wrapper as the reconciler does: its modifiers are the target's.
        double width = 10;
        var host = new TestHost(() => Flyout(TextBlock("a"), TextBlock("more")).Width(width));
        width = 20;
        host.RenderUpdate();
        Assert.Equal(20, host.All<TextBlock>()[0].Width);
        Assert.Throws<InvalidOperationException>(host.RenderUpdate);
    }
}
