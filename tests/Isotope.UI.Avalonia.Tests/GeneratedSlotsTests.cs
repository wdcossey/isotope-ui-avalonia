using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Navigation;
using Isotope.UI.Wrappers;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// A library control with a secondary content property its constructor fills (as upstream's slot tests use a
/// constructor default), and a plain CLR property no Avalonia property backs.
/// </summary>
public class TestCard : ContentControl
{
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<TestCard, object?>(nameof(Footer));

    public TestCard() => Footer = "default footer";

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public Control? Badge { get; set; }
}

/// <summary>A control whose constructor sets its footer with <c>SetCurrentValue</c>, as Avalonia controls often do.</summary>
public class TestCurrentValueCard : ContentControl
{
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<TestCurrentValueCard, object?>(nameof(Footer));

    public TestCurrentValueCard() => SetCurrentValue(FooterProperty, "current footer");

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }
}

[GenerateIsotopeDescriptor(typeof(TestCurrentValueCard))]
[WrapElementSlot("FooterContent", ControlProperty = "Footer")]
public partial record GeneratedCurrentValueCardElement : Element
{
    public Element? FooterContent { get; init; }
}

/// <summary>A headered control whose constructor puts a control in its header (a logical child).</summary>
public class TestHeaderedCard : HeaderedContentControl
{
    public TestHeaderedCard() => Header = DefaultHeader;

    public TextBlock DefaultHeader { get; } = new() { Text = "default header" };
}

[GenerateIsotopeDescriptor(typeof(TestHeaderedCard))]
[WrapElementSlot("HeaderContent", ControlProperty = "Header")]
public partial record GeneratedHeaderedCardElement : Element
{
    public Element? HeaderContent { get; init; }
}

/// <summary>An icon slot: the record declares the member as <see cref="IconData"/>, on a property that takes any control.</summary>
[GenerateIsotopeDescriptor(typeof(TestCard))]
[WrapElementSlot("FooterIcon", ControlProperty = "Footer")]
public partial record GeneratedIconCardElement : Element
{
    public IconData? FooterIcon { get; init; }
}

/// <summary>Element slots through the generator (#294): a text-or-element slot and an element-only one.</summary>
[GenerateIsotopeDescriptor(typeof(TestCard))]
[WrapElementSlot("FooterContent", ControlProperty = "Footer", TextProperty = "FooterText")]
[WrapElementSlot("BadgeContent", ControlProperty = "Badge")]
public partial record GeneratedCardElement(Element? Content = null) : Element
{
    public string? FooterText { get; init; }
    public Element? FooterContent { get; init; }
    public Element? BadgeContent { get; init; }
}

/// <summary>
/// Upstream's slot ownership and constructor-default restore (its #1799 and #1807), on Avalonia properties: a slot
/// remembers the control's own local value before its first write and puts it back on release, and leaves alone a
/// value someone else put in the property.
/// </summary>
public sealed class GeneratedSlotsTests
{
    private static string? TextOf(object? content) => content switch
    {
        TextBlock t => t.Text,
        Border { Child: TextBlock t } => t.Text, // a component's wrapper
        _ => content as string,
    };

    [AvaloniaFact]
    public void A_slot_reconciles_its_element_in_place_and_puts_back_the_controls_default()
    {
        var text = "one";
        var show = true;
        var host = new TestHost(() => new GeneratedCardElement { FooterContent = show ? TextBlock(text) : null });
        var card = host.All<TestCard>()[0];
        var mounted = card.Footer;
        Assert.Equal("one", TextOf(mounted));

        text = "two";
        host.Render();
        Assert.Same(mounted, card.Footer);
        Assert.Equal("two", TextOf(card.Footer));

        show = false;
        host.Render();
        Assert.Equal("default footer", card.Footer);
    }

    [AvaloniaFact]
    public void A_component_in_a_slot_is_cleaned_up_when_the_slot_is_released()
    {
        var log = new List<string>();
        var counter = Component(ctx =>
        {
            ctx.UseEffect(() => () => log.Add("cleanup"), Array.Empty<object>());
            return TextBlock("counter");
        });
        var show = true;
        var host = new TestHost(() => new GeneratedCardElement { FooterContent = show ? counter : null });
        var card = host.All<TestCard>()[0];
        Assert.Equal("counter", TextOf(card.Footer));

        show = false;
        host.Render();
        Assert.Equal(["cleanup"], log);
        Assert.Equal("default footer", card.Footer);
    }

    [AvaloniaFact]
    public void A_component_in_a_slot_shows_a_change_of_its_own_state()
    {
        Action bump = () => { };
        var counter = Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = () => setN(n + 1);
            return TextBlock("count " + n);
        });
        var host = new TestHost(() => new GeneratedCardElement { FooterContent = counter });
        var card = host.All<TestCard>()[0];
        Assert.Equal("count 0", TextOf(card.Footer));

        bump();
        host.Flush();
        Assert.Equal("count 1", TextOf(card.Footer));

        bump();
        host.Flush();
        Assert.Equal("count 2", TextOf(card.Footer));
    }

    [AvaloniaFact]
    public void A_component_nested_in_a_slot_or_put_there_in_place_of_another_shows_its_own_state()
    {
        var bumps = new Dictionary<string, Action>();
        Element Counter(string name) => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bumps[name] = () => setN(n + 1);
            return TextBlock(name + " " + n);
        });
        var first = VStack(TextBlock("above"), Counter("first")); // nested under a panel in the slot
        var second = Counter("second");
        Element? show = first;
        var host = new TestHost(() => new GeneratedCardElement { FooterContent = show });
        var card = host.All<TestCard>()[0];
        string? FooterText() => card.Footer switch
        {
            StackPanel p => TextOf(p.Children[1]),
            var other => TextOf(other),
        };
        Assert.Equal("first 0", FooterText());

        bumps["first"]();
        host.Flush();
        Assert.Equal("first 1", FooterText());
        var held = Assert.Single(Reconciler.SlotChildrenOf(card));

        show = second; // another element: the first is unmounted and no longer held
        host.Render();
        Assert.Equal("second 0", FooterText());
        Assert.NotSame(held, Assert.Single(Reconciler.SlotChildrenOf(card)));

        bumps["second"]();
        host.Flush();
        Assert.Equal("second 1", FooterText());

        show = null;
        host.Render();
        Assert.Empty(Reconciler.SlotChildrenOf(card));
    }

    [AvaloniaFact]
    public void A_component_in_a_slot_whose_property_makes_it_a_logical_child_shows_its_own_state()
    {
        Action bump = () => { };
        var counter = Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = () => setN(n + 1);
            return TextBlock("count " + n);
        });
        var host = new TestHost(() => new GeneratedHeaderedCardElement { HeaderContent = counter });
        var card = host.All<TestHeaderedCard>()[0];
        Assert.Same(card, ((Control)card.Header!).Parent);

        bump();
        host.Flush();
        Assert.Equal("count 1", TextOf(card.Header));
    }

    [AvaloniaFact]
    public void A_component_in_a_slot_can_refuse_to_be_navigated_away_from()
    {
        NavigationHandle<NavRoute>? nav = null;
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<NavRoute>(new NavHome());
            return NavigationHost(nav, route => route switch
            {
                NavHome => new GeneratedCardElement
                {
                    FooterContent = Component(c =>
                    {
                        c.UseNavigationLifecycle(onNavigatingFrom: e => { log.Add("footer navigatingFrom"); e.Cancel(); });
                        return TextBlock("footer");
                    }),
                },
                _ => TextBlock("away"),
            }) with { Transition = NavigationTransition.None };
        }));

        Assert.False(nav!.Navigate(new NavAway()));
        host.Flush();
        Assert.Equal(["footer navigatingFrom"], log);
        Assert.IsType<NavHome>(nav.CurrentRoute);
    }

    private abstract record NavRoute;
    private sealed record NavHome : NavRoute;
    private sealed record NavAway : NavRoute;

    [AvaloniaFact]
    public void An_unchanged_card_is_not_skipped_when_a_component_in_its_slot_read_a_context_value_that_changed()
    {
        // The same card element each render: the child diff would skip it, but the context check walks into the slot.
        var theme = new Context<string>("none");
        var value = "light";
        var same = new GeneratedCardElement { FooterContent = Component(ctx => TextBlock("theme " + ctx.UseContext(theme))) };
        var host = new TestHost(() => VStack(same).Provide(theme, value));
        var card = host.All<TestCard>()[0];
        Assert.Equal("theme light", TextOf(card.Footer));

        value = "dark";
        host.Render();
        Assert.Equal("theme dark", TextOf(card.Footer));
    }

    [AvaloniaFact]
    public void A_text_or_element_slot_writes_its_text_while_the_element_is_null()
    {
        string? text = "hello";
        Element? element = null;
        var host = new TestHost(() => new GeneratedCardElement { FooterText = text, FooterContent = element });
        var card = host.All<TestCard>()[0];
        Assert.Equal("hello", card.Footer);

        element = TextBlock("an element"); // the element wins while it's there
        host.Render();
        Assert.Equal("an element", TextOf(card.Footer));

        element = null;
        host.Render();
        Assert.Equal("hello", card.Footer);

        text = null;
        host.Render();
        Assert.Equal("default footer", card.Footer);
    }

    [AvaloniaFact]
    public void A_slot_leaves_alone_a_value_someone_else_put_in_the_property()
    {
        var show = true;
        var host = new TestHost(() => new GeneratedCardElement { FooterContent = show ? TextBlock("mine") : null });
        var card = host.All<TestCard>()[0];
        Assert.Equal("mine", TextOf(card.Footer));

        card.Footer = "theirs";
        show = false;
        host.Render();
        Assert.Equal("theirs", card.Footer);
    }

    [AvaloniaFact]
    public void A_slot_on_a_plain_property_mounts_and_releases_its_element()
    {
        var show = true;
        var host = new TestHost(() => new GeneratedCardElement { BadgeContent = show ? TextBlock("3") : null });
        var card = host.All<TestCard>()[0];
        Assert.Equal("3", TextOf(card.Badge));

        show = false;
        host.Render();
        Assert.Null(card.Badge);
    }

    [AvaloniaFact]
    public void A_slot_puts_back_a_default_the_control_set_with_SetCurrentValue()
    {
        var show = true;
        var host = new TestHost(() => new GeneratedCurrentValueCardElement { FooterContent = show ? TextBlock("mine") : null });
        var card = host.All<TestCurrentValueCard>()[0];
        Assert.Equal("mine", TextOf(card.Footer));

        show = false;
        host.Render();
        Assert.Equal("current footer", card.Footer);

        // Put back as a current value, as the control set it: a style still overrides it.
        card.SetValue(TestCurrentValueCard.FooterProperty, "styled", BindingPriority.Style);
        Assert.Equal("styled", card.Footer);
    }

    [AvaloniaFact]
    public void A_slot_puts_back_a_default_control_only_while_nothing_else_has_taken_it()
    {
        var show = true;
        var host = new TestHost(() => new GeneratedHeaderedCardElement { HeaderContent = show ? TextBlock("mine") : null });
        var card = host.All<TestHeaderedCard>()[0];
        Assert.Equal("mine", TextOf(card.Header));

        show = false;
        host.Render();
        Assert.Same(card.DefaultHeader, card.Header);

        show = true;
        host.Render();
        var elsewhere = new ContentControl { Content = card.DefaultHeader }; // a logical parent, not a visual one
        Assert.Same(elsewhere, card.DefaultHeader.Parent);

        show = false;
        host.Render(); // would be "already has a parent" if put back
        Assert.Null(card.Header);
        Assert.Same(elsewhere, card.DefaultHeader.Parent);
    }

    [AvaloniaFact]
    public void An_icon_slot_the_record_declares_mounts_each_kind_of_icon_and_puts_back_the_default()
    {
        IconData? icon = FontIcon("A");
        var host = new TestHost(() => new GeneratedIconCardElement { FooterIcon = icon });
        var card = host.All<TestCard>()[0];
        var font = Assert.IsAssignableFrom<Control>(card.Footer);

        icon = PathIcon("M0,0 L1,1");
        host.Render();
        Assert.IsType<PathIcon>(card.Footer);
        Assert.NotSame(font, card.Footer);

        icon = null;
        host.Render();
        Assert.Equal("default footer", card.Footer);
    }

    [AvaloniaFact]
    public void ReadLocalValue_gives_the_local_value_or_UnsetValue()
    {
        var card = new TestCard();
        Assert.Equal("default footer", SlotValues.ReadLocalValue(card, TestCard.FooterProperty));

        card.ClearValue(TestCard.FooterProperty);
        Assert.Same(AvaloniaProperty.UnsetValue, SlotValues.ReadLocalValue(card, TestCard.FooterProperty));

        card.SetValue(TestCard.FooterProperty, "styled", BindingPriority.Style); // a style's value isn't local
        Assert.Same(AvaloniaProperty.UnsetValue, SlotValues.ReadLocalValue(card, TestCard.FooterProperty));

        var current = new TestCard();
        current.ClearValue(TestCard.FooterProperty);
        current.SetCurrentValue(TestCard.FooterProperty, "current"); // no other value: Avalonia gives it no priority
        Assert.Equal("current", SlotValues.ReadLocalValue(current, TestCard.FooterProperty));

        // A direct property has no priorities: its value counts as local.
        Assert.Equal(0, SlotValues.ReadLocalValue(new ItemsControl(), ItemsControl.ItemCountProperty));
    }
}
