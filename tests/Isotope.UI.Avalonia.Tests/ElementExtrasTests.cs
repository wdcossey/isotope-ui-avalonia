using Isotope.UI.Core;
using Isotope.UI.Elements;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The rarely set members of an element live in a bucket of their own (#160): the element still reads, copies and
/// compares them as it did when they were inline.
/// </summary>
public sealed class ElementExtrasTests
{
    private static readonly IReadOnlyDictionary<Type, object> Row = new Dictionary<Type, object> { [typeof(string)] = "row 1" };

    [Fact]
    public void An_element_with_none_of_them_has_no_bucket()
    {
        Assert.False(TextBlock("a").HasExtras);
        Assert.False((TextBlock("a") with { Attached = null, CallSite = null }).HasExtras);
        Assert.True((TextBlock("a") with { Attached = Row }).HasExtras);
    }

    [Fact]
    public void Clearing_the_last_one_drops_the_bucket_so_the_element_equals_one_that_never_had_it()
    {
        var plain = TextBlock("a");
        var cleared = plain with { Attached = Row } with { Attached = null };
        Assert.False(cleared.HasExtras);
        Assert.Equal(plain, cleared);
        Assert.Equal(plain.GetHashCode(), cleared.GetHashCode());
    }

    [Fact]
    public void Each_member_reads_back_and_a_copy_leaves_the_original_as_it_was()
    {
        var site = new SourceLocation("/_/a.cs", 3, 5);
        var themes = new Dictionary<string, ThemeRef>();
        var contexts = new Dictionary<ContextBase, object?>();
        var first = TextBlock("a") with { Attached = Row, CallSite = site };
        var second = first with { ThemeBindings = themes, ContextValues = contexts, CallSite = null };

        Assert.Same(Row, first.Attached);
        Assert.Equal(site, first.CallSite);
        Assert.Null(first.ThemeBindings);
        Assert.Null(first.ContextValues);

        Assert.Same(Row, second.Attached);
        Assert.Null(second.CallSite);
        Assert.Same(themes, second.ThemeBindings);
        Assert.Same(contexts, second.ContextValues);
    }

    // A placeholder nothing can create yet (tier 3): made through its private constructor.
    private static Isotope.UI.Animation.ElementTransition Transition()
        => (Isotope.UI.Animation.ElementTransition)Activator.CreateInstance(typeof(Isotope.UI.Animation.ElementTransition), nonPublic: true)!;

    private static ResourceOverrides Overrides(string value)
        => new(new Dictionary<string, object> { ["Gap"] = value }, new Dictionary<string, ThemeRef>());

    [Fact]
    public void The_transition_and_the_resource_overrides_read_back_and_copy_too()
    {
        var transition = Transition();
        var overrides = Overrides("8");
        var first = TextBlock("a") with { ElementTransition = transition };
        var second = first with { ResourceOverrides = overrides };
        var third = second with { ElementTransition = null };

        Assert.Same(transition, first.ElementTransition);
        Assert.Null(first.ResourceOverrides);
        Assert.Same(transition, second.ElementTransition);
        Assert.Same(overrides, second.ResourceOverrides);
        Assert.Null(third.ElementTransition);
        Assert.Same(overrides, third.ResourceOverrides);
    }

    [Fact]
    public void Each_member_that_takes_part_declines_the_skip_alone()
    {
        var a = TextBlock("a");
        Assert.False(Element.ShallowEquals(a, a with { ElementTransition = Transition() }));
        Assert.False(Element.ShallowEquals(a with { ResourceOverrides = Overrides("8") }, a with { ResourceOverrides = Overrides("9") }));
        Assert.True(Element.ShallowEquals(a with { ResourceOverrides = Overrides("8") }, a with { ResourceOverrides = Overrides("8") }));
        var context = new Context<int>(0);
        Assert.False(Element.ShallowEquals(a with { ContextValues = new Dictionary<ContextBase, object?> { [context] = 1 } },
            a with { ContextValues = new Dictionary<ContextBase, object?> { [context] = 2 } }));
    }

    [Fact]
    public void The_measurement_s_in_place_stamp_still_finds_the_bucket()
    {
        var site = new SourceLocation("/_/a.cs", 3, 5);
        var element = TextBlock("a") with { Attached = Row };
        CallSiteMeasurements.SetCallSite(element, site);
        Assert.Equal(site, element.CallSite);
        Assert.Same(Row, element.Attached);
    }

    [Fact]
    public void Record_equality_compares_them_as_it_did_inline()
    {
        var site = new SourceLocation("/_/a.cs", 3, 5);
        Assert.Equal(TextBlock("a") with { Attached = Row, CallSite = site }, TextBlock("a") with { CallSite = site, Attached = Row });
        Assert.NotEqual(TextBlock("a") with { CallSite = site }, TextBlock("a") with { CallSite = new SourceLocation("/_/a.cs", 4, 5) });
        Assert.NotEqual(TextBlock("a") with { Attached = Row }, TextBlock("a") with { Attached = new Dictionary<Type, object>(Row) });
    }

    [Fact]
    public void An_update_is_skipped_or_not_by_them_as_before()
    {
        var site = new SourceLocation("/_/a.cs", 3, 5);
        // A call site takes no part; the others do, by their contents.
        Assert.True(Element.ShallowEquals(TextBlock("a") with { CallSite = site }, TextBlock("a")));
        // Two buckets that differ only in the call site: the members are compared one by one, not the buckets.
        Assert.True(Element.ShallowEquals(TextBlock("a") with { Attached = Row, CallSite = site }, TextBlock("a") with { Attached = Row }));
        Assert.True(Element.ShallowEquals(TextBlock("a") with { Attached = Row }, TextBlock("a") with { Attached = new Dictionary<Type, object>(Row) }));
        Assert.False(Element.ShallowEquals(TextBlock("a") with { Attached = Row }, TextBlock("a")));
        Assert.False(Element.ShallowEquals(TextBlock("a"), TextBlock("a") with { ThemeBindings = new Dictionary<string, ThemeRef> { ["Background"] = Theme.CardBackground } }));
    }
}
