using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol;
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
