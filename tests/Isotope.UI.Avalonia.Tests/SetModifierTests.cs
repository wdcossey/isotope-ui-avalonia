using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The escape hatch (#115): <c>.Set(c => ...)</c> on every built-in record runs on its Avalonia control after the mount
/// and after every update, after the record's own members, and a value it writes doesn't echo through the element's
/// callback.
/// </summary>
public sealed class SetModifierTests
{
    // Each record with an escape hatch, built with .Set: the action counts its runs and tags the control.
    private static readonly Dictionary<string, Func<Action<Control>, Element>> s_records = new()
    {
        ["TextBlock"] = a => TextBlock("a").Set(c => a(c)),
        ["SelectableTextBlock"] = a => new SelectableTextBlockElement("a").Set(c => a(c)),
        ["Button"] = a => Button("b").Set(c => a(c)),
        ["ToggleButton"] = a => new ToggleButtonElement("t").Set(c => a(c)),
        ["RepeatButton"] = a => new RepeatButtonElement("r").Set(c => a(c)),
        ["HyperlinkButton"] = a => new HyperlinkButtonElement("h").Set(c => a(c)),
        ["DropDownButton"] = a => DropDownButton("d").Set(c => a(c)),
        ["SplitButton"] = a => SplitButton("s").Set(c => a(c)),
        ["ToggleSplitButton"] = a => ToggleSplitButton("t").Set(c => a(c)),
        ["TextBox"] = a => new TextBoxElement().Set(c => a(c)),
        ["AutoCompleteBox"] = a => new AutoCompleteBoxElement().Set(c => a(c)),
        ["NumericUpDown"] = a => new NumericUpDownElement().Set(c => a(c)),
        ["Slider"] = a => new SliderElement().Set(c => a(c)),
        ["CheckBox"] = a => new CheckBoxElement().Set(c => a(c)),
        ["ToggleSwitch"] = a => new ToggleSwitchElement().Set(c => a(c)),
        ["RadioButton"] = a => new RadioButtonElement("r").Set(c => a(c)),
        ["ComboBox"] = a => new ComboBoxElement(["x"]).Set(c => a(c)),
        ["DatePicker"] = a => new DatePickerElement().Set(c => a(c)),
        ["TimePicker"] = a => new TimePickerElement().Set(c => a(c)),
        ["Calendar"] = a => Calendar().Set(c => a(c)),
        ["CalendarDatePicker"] = a => CalendarDatePicker().Set(c => a(c)),
        ["PipsPager"] = a => PipsPager(3).Set(c => a(c)),
        ["ProgressBar"] = a => new ProgressBarElement(5).Set(c => a(c)),
        ["Image"] = a => new ImageElement("missing.png").Set(c => a(c)),
        ["Separator"] = a => new SeparatorElement().Set(c => a(c)),
        ["StackPanel"] = a => VStack(TextBlock("a")).Set(c => a(c)),
        ["WrapPanel"] = a => new WrapPanelElement([TextBlock("a")]).Set(c => a(c)),
        ["Grid"] = a => new GridElement([], [], [TextBlock("a")]).Set(c => a(c)),
        ["Flex"] = a => new FlexElement([TextBlock("a")]).Set(c => a(c)),
        ["Border"] = a => new BorderElement(TextBlock("a")).Set(c => a(c)),
        ["ScrollViewer"] = a => new ScrollViewerElement(TextBlock("a")).Set(c => a(c)),
        ["Expander"] = a => new ExpanderElement("h", TextBlock("a")).Set(c => a(c)),
        ["Viewbox"] = a => Viewbox(TextBlock("a")).Set(c => a(c)),
        ["SplitView"] = a => SplitView(TextBlock("pane"), TextBlock("content")).Set(c => a(c)),
        ["TabControl"] = a => TabControl().Set(c => a(c)),
        ["Carousel"] = a => Carousel(TextBlock("a")).Set(c => a(c)),
        ["RefreshContainer"] = a => RefreshContainer(TextBlock("a")).Set(c => a(c)),
        ["Menu"] = a => MenuBar().Set(c => a(c)),
        ["CommandBar"] = a => CommandBar().Set(c => a(c)),
        ["TreeView"] = a => TreeView().Set(c => a(c)),
        ["ListBox"] = a => new ListBoxElement(["a"]).Set(c => a(c)),
        ["Rectangle"] = a => Rectangle().Set(c => a(c)),
        ["Ellipse"] = a => Ellipse().Set(c => a(c)),
    };

    public static TheoryData<string> Records => new(s_records.Keys);

    [AvaloniaTheory]
    [MemberData(nameof(Records))]
    public void Set_runs_on_the_control_after_the_mount_and_every_update(string record)
    {
        var runs = new List<Control>();
        var tag = "one";
        var host = new TestHost(() => s_records[record](c => { runs.Add(c); c.Tag = tag; }));
        var control = Assert.IsAssignableFrom<Control>(host.Root.Child);
        Assert.Equal([control], runs);
        Assert.Equal("one", control.Tag);

        // A new action every render, so the element is never skipped: it runs again on the same control.
        tag = "two";
        host.Render();
        Assert.Same(control, host.Root.Child);
        Assert.Equal([control, control], runs);
        Assert.Equal("two", control.Tag);
    }

    [AvaloniaFact]
    public void Set_runs_after_the_record_s_members_and_in_order()
    {
        var order = new List<string>();
        var host = new TestHost(() => TextBlock("text")
            .Set(c => order.Add("first saw " + c.Text))
            .Set(c => { order.Add("second"); c.Text = "from the setter"; }));
        var block = Assert.IsType<global::Avalonia.Controls.TextBlock>(host.Root.Child);
        Assert.Equal(["first saw text", "second"], order);
        Assert.Equal("from the setter", block.Text);
    }

    [AvaloniaFact]
    public void A_value_a_setter_writes_does_not_echo_through_the_element_s_callback()
    {
        var reported = new List<double>();
        var host = new TestHost(() => new SliderElement(10, 0, 100, reported.Add).Set(s => s.Value = 40));
        var slider = Assert.IsType<global::Avalonia.Controls.Slider>(host.Root.Child);
        host.Render();
        Assert.Equal(40, slider.Value);
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void The_same_action_lets_an_equal_element_be_skipped()
    {
        var runs = 0;
        Action<global::Avalonia.Controls.TextBlock> action = _ => runs++;
        var setters = TextBlock("a").Set(action);
        var host = new TestHost(() => setters with { });
        host.Render();
        Assert.Equal(1, runs);
    }

    [AvaloniaFact]
    public void Set_keeps_a_typed_list_box_typed()
    {
        ListBoxElement<string> list = ListBox<string>(["a", "b"], s => s, (s, _) => TextBlock(s)).Set(c => c.Tag = "typed");
        var host = new TestHost(() => list);
        Assert.Equal("typed", Assert.IsAssignableFrom<Control>(host.Root.Child).Tag);
    }

    // ── What wins (#302) ──────────────────────────────────────────────

    [AvaloniaFact]
    public void A_modifier_wins_over_a_setter_on_mount_and_a_setter_wins_over_an_unchanged_modifier_after()
    {
        // The setters run after the members on every mount and update, and the modifiers after them; on an update only a
        // modifier that changed is written again, so a setter writing the same property then keeps its value.
        var host = new TestHost(() => TextBlock("x").Set(c => c.Margin = new global::Avalonia.Thickness(9)).Margin(4));
        var block = Assert.IsType<global::Avalonia.Controls.TextBlock>(host.Root.Child);
        Assert.Equal(new global::Avalonia.Thickness(4), block.Margin);

        host.Render();
        Assert.Equal(new global::Avalonia.Thickness(9), block.Margin);
    }

    [AvaloniaFact]
    public void Declared_content_wins_over_a_setter_s_and_text_content_does_not()
    {
        // A declared element is reconciled after the setters, so it stays; text is written before them, so the setter's
        // content replaces it.
        var host = new TestHost(() => VStack(
            Button(TextBlock("declared")).Set(b => b.Content = "setter"),
            Button("text").Set(b => b.Content = "setter")));
        var buttons = host.All<global::Avalonia.Controls.Button>();
        Assert.Equal("declared", Assert.IsType<global::Avalonia.Controls.TextBlock>(buttons[0].Content).Text);
        Assert.Equal("setter", buttons[1].Content);

        host.Render(); // and on an update, through the other path
        Assert.Equal("declared", Assert.IsType<global::Avalonia.Controls.TextBlock>(buttons[0].Content).Text);
        Assert.Equal("setter", buttons[1].Content);
    }
}
