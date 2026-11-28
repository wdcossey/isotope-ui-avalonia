using Isotope.UI.Core;

namespace Isotope.UI;

// The input controls' placeholder modifiers (#115), from upstream's src/Reactor/Elements/ElementExtensions.cs:
// upstream's name, which is Avalonia's PlaceholderText on each of these controls too.

public static partial class ElementExtensions
{
    /// <summary>The faint text shown while the box is empty: <c>TextBox(name, setName).PlaceholderText("Your name")</c>.</summary>
    public static TextBoxElement PlaceholderText(this TextBoxElement el, string text) =>
        el with { PlaceholderText = text };

    /// <summary>The faint text shown while nothing is selected.</summary>
    public static ComboBoxElement PlaceholderText(this ComboBoxElement el, string text) =>
        el with { PlaceholderText = text };

    /// <summary>The faint text shown while the box has no value.</summary>
    public static NumericUpDownElement PlaceholderText(this NumericUpDownElement el, string text) =>
        el with { PlaceholderText = text };
}
