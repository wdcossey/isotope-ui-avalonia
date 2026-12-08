namespace Isotope.UI.Controls.Validation;

/// <summary>
/// How a <see cref="FormFieldElement"/> shows its field's messages, for the whole app (#321). Set it once at startup,
/// before the first render: a field reads it each time it renders.
/// </summary>
public static class ValidationDisplay
{
    /// <summary>
    /// When true, a form field gives its field's messages to the editor through Avalonia's <see
    /// cref="Avalonia.Controls.DataValidationErrors"/>, as a binding's errors would be, and the editor's theme shows
    /// them (in the Fluent theme: a text box, combo box, numeric up-down, the date and time pickers, an auto-complete
    /// box and a slider). The field then writes no border of its own and shows only its description under the editor,
    /// so a message isn't shown twice; an editor whose theme has no <c>DataValidationErrors</c> (a check box, toggle
    /// switch, radio button, list box or button, or a panel around the editor) shows only its <c>:error</c>
    /// pseudo-class, so use a <see cref="ValidationVisualizerElement"/> with it. The field's errors replace any the
    /// editor has while they show, and are cleared only while the editor still holds them. Off by default: Reactor's
    /// look, a border in the severity's theme brush and the messages under the field.
    /// </summary>
    public static bool UseDataValidationErrors { get; set; }
}
