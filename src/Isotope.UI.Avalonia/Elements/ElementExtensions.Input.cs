using Avalonia.Media;
using Isotope.UI.Core;

namespace Isotope.UI;

// The input controls' placeholder modifiers (#115), and their common members (#223), from upstream's
// src/Reactor/Elements/ElementExtensions.cs: upstream's names, which are Avalonia's properties (PlaceholderText,
// AcceptsReturn, TextWrapping) or members Avalonia's controls lack (a slider's StepFrequency, a slider's and a combo
// box's Header), kept with upstream's name (tools/naming/renames.json).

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

    /// <summary>
    /// Whether Enter starts a new line, for a box of several lines: <c>TextBox(notes, setNotes).AcceptsReturn().TextWrapping()</c>.
    /// </summary>
    public static TextBoxElement AcceptsReturn(this TextBoxElement el, bool acceptsReturn = true) =>
        el with { AcceptsReturn = acceptsReturn };

    /// <summary>
    /// Makes the box a password box that shows <paramref name="passwordChar"/> for each character typed, as Avalonia's
    /// <c>PasswordChar</c> (#228): <c>TextBox(password, setPassword).PasswordChar('*')</c>.
    /// </summary>
    public static TextBoxElement PasswordChar(this TextBoxElement el, char passwordChar) =>
        el with { PasswordChar = passwordChar };

    /// <summary>Whether a password box shows its text, as Avalonia's <c>RevealPassword</c> (#228).</summary>
    public static TextBoxElement RevealPassword(this TextBoxElement el, bool reveal = true) =>
        el with { RevealPassword = reveal };

    /// <summary>Whether the text wraps at the box's edge; <see cref="TextWrapping.Wrap"/> when no value is given.</summary>
    public static TextBoxElement TextWrapping(this TextBoxElement el, TextWrapping wrapping = Avalonia.Media.TextWrapping.Wrap) =>
        el with { TextWrapping = wrapping };

    /// <summary>
    /// The step the slider's value moves in: <c>Slider(volume, 0, 100, setVolume).StepFrequency(5)</c>
    /// (<see cref="SliderElement.StepFrequency"/>).
    /// </summary>
    public static SliderElement StepFrequency(this SliderElement el, double stepFrequency) =>
        el with { StepFrequency = stepFrequency };

    /// <summary>Text shown above the slider: <c>Slider(volume, 0, 100, setVolume).Header("Volume")</c>.</summary>
    public static SliderElement Header(this SliderElement el, string header) =>
        el with { Header = header };

    /// <summary>Text shown above the box: <c>ComboBox(colors, selected, setSelected).Header("Colour")</c>.</summary>
    public static ComboBoxElement Header(this ComboBoxElement el, string header) =>
        el with { Header = header };
}
