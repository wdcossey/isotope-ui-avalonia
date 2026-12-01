using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Upstream's <c>WithKey(item)</c> for an <see cref="IIsotopeKeyed"/> item (#192): the element takes the item's key, and
/// rows keyed that way keep their controls through a reorder, as rows keyed by the string do.
/// </summary>
public class WithKeyItemTests
{
    private sealed record Todo(string Key, string Title) : IIsotopeKeyed;

    [Fact]
    public void WithKey_of_an_item_is_the_items_key_and_keeps_the_element_type()
    {
        TextBlockElement keyed = TextBlock("Milk").WithKey(new Todo("t1", "Milk"));
        Assert.Equal("t1", keyed.Key);
        Assert.Equal("Milk", keyed.Text);
    }

    [Fact]
    public void WithKey_of_a_null_item_throws()
    {
        Todo? none = null;
        Assert.Throws<ArgumentNullException>(() => TextBlock("x").WithKey(none!));
    }

    [AvaloniaFact]
    public void Rows_keyed_by_their_items_keep_their_controls_through_a_reorder()
    {
        Todo[] todos = [new("a", "Apples"), new("b", "Bread"), new("c", "Cheese")];
        var host = new TestHost(() => VStack([.. todos.Select(t => (Element)TextBlock(t.Title).WithKey(t))]));
        var before = Assert.IsType<StackPanel>(host.Root.Child).Children.Cast<TextBlock>().ToDictionary(b => b.Text!);

        todos = [todos[2], todos[0], todos[1]];
        host.Render();

        var after = Assert.IsType<StackPanel>(host.Root.Child).Children.Cast<TextBlock>().ToList();
        Assert.Equal(["Cheese", "Apples", "Bread"], after.Select(b => b.Text));
        Assert.All(after, b => Assert.Same(before[b.Text!], b));
    }
}
