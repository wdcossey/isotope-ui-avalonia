using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Avalonia.TestRecords;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// A child replaced by one of another type, whose unmount took its own control out of the panel (upstream's #1742, a
/// Win2D canvas): the new child goes into the gap, and its siblings stay. (A component's root isn't a panel's child here:
/// a component mounts in its own wrapper, so upstream's component-root case has no sibling to lose.)
/// </summary>
public sealed class ReplaceAfterDetachTests
{
    private static List<string?> Texts(TestHost host) =>
        ((StackPanel)host.Root.Child!).Children.Select(c => c is TextBlock t ? t.Text : c.GetType().Name).ToList();

    [AvaloniaFact]
    public void A_child_that_detached_itself_is_replaced_in_its_place_first()
    {
        bool replaced = false;
        var host = new TestHost(() => VStack(replaced ? TextBlock("a") : new DetachingElement(), TextBlock("b")));
        Assert.Equal(["Border", "b"], Texts(host));

        replaced = true;
        host.Render();
        Assert.Equal(["a", "b"], Texts(host));
    }

    [AvaloniaFact]
    public void A_child_that_detached_itself_is_replaced_in_its_place_last()
    {
        bool replaced = false;
        var host = new TestHost(() => VStack(TextBlock("x"), replaced ? TextBlock("a") : new DetachingElement()));
        Assert.Equal(["x", "Border"], Texts(host));

        replaced = true;
        host.Render();
        Assert.Equal(["x", "a"], Texts(host));
    }

    [AvaloniaFact]
    public void A_keyed_child_that_detached_itself_is_replaced_in_its_place()
    {
        // The same key at the same place, another type: the keyed prefix replaces it (upstream's ChildReconciler).
        bool replaced = false;
        var host = new TestHost(() => VStack(
            TextBlock("x").WithKey("x"),
            (replaced ? TextBlock("a") : (Element)new DetachingElement()).WithKey("a"),
            TextBlock("b").WithKey("b")));
        Assert.Equal(["x", "Border", "b"], Texts(host));

        replaced = true;
        host.Render();
        Assert.Equal(["x", "a", "b"], Texts(host));
    }
}
