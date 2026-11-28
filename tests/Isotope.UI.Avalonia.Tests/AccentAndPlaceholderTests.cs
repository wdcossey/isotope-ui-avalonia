using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;
using AvComboBox = Avalonia.Controls.ComboBox;
using AvNumericUpDown = Avalonia.Controls.NumericUpDown;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The accent button and the placeholder modifiers (#115): AccentButton gives a button the Fluent theme's accent class and
/// takes it away when it goes; PlaceholderText on a text box, a combo box and a numeric box is Avalonia's PlaceholderText.
/// </summary>
public sealed class AccentAndPlaceholderTests
{
    [AvaloniaFact]
    public void AccentButton_adds_the_accent_class_and_removes_it_when_it_goes()
    {
        var accent = true;
        var host = new TestHost(() => accent ? Button("Save").AccentButton() : Button("Save"));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        Assert.Contains("accent", button.Classes);

        accent = false;
        host.Render();
        Assert.Same(button, host.Root.Child);
        Assert.DoesNotContain("accent", button.Classes);

        accent = true;
        host.Render();
        Assert.Contains("accent", button.Classes);
    }

    [AvaloniaFact]
    public void AccentButton_leaves_the_button_s_other_classes_alone()
    {
        var accent = true;
        var host = new TestHost(() => accent ? Button("Save").AccentButton() : Button("Save"));
        var button = Assert.IsType<AvButton>(host.Root.Child);
        button.Classes.Add("mine"); // a class the app gave the control itself
        accent = false;
        host.Render();
        Assert.Equal(["mine"], button.Classes);
        accent = true;
        host.Render();
        Assert.Equal(["accent", "mine"], button.Classes.OrderBy(c => c));
    }

    [AvaloniaFact]
    public void An_accent_button_is_not_equal_to_a_plain_one()
    {
        var plain = Button("Save");
        Assert.False(Element.ShallowEquals(plain, plain.AccentButton()));
        Assert.True(Element.ShallowEquals(plain.AccentButton(), plain.AccentButton()));
        var accented = plain.AccentButton();
        Assert.Same(accented, accented.AccentButton());
    }

    [AvaloniaFact]
    public void PlaceholderText_is_Avalonia_s_on_a_text_box_a_combo_box_and_a_numeric_box()
    {
        var text = "Your name";
        var host = new TestHost(() => VStack(
            new TextBoxElement().PlaceholderText(text),
            new ComboBoxElement(["a"]).PlaceholderText(text),
            new NumericUpDownElement().PlaceholderText(text)));
        Assert.Equal(text, host.All<AvTextBox>().Single().PlaceholderText);
        Assert.Equal(text, host.All<AvComboBox>().Single().PlaceholderText);
        Assert.Equal(text, host.All<AvNumericUpDown>().Single().PlaceholderText);

        text = "Another";
        host.Render();
        Assert.Equal(text, host.All<AvTextBox>().Single().PlaceholderText);
        Assert.Equal(text, host.All<AvComboBox>().Single().PlaceholderText);
        Assert.Equal(text, host.All<AvNumericUpDown>().Single().PlaceholderText);
    }
}
