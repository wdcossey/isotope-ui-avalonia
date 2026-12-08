namespace Isotope.UI.Controls.Validation;

/// <summary>
/// How a <see cref="FormFieldElement"/> shows its field's messages, for the whole app (#321). Set it once at startup,
/// before the first render: a field reads it each time it renders.
/// </summary>
public static class ValidationDisplay
{
    /// <summary>
    /// When true, a form field gives its field's errors to the editor through Avalonia's
    /// <see cref="Avalonia.Controls.DataValidationErrors"/>, as a binding's errors would be, and the editor's theme
    /// shows them (in the Fluent theme: a text box, combo box, numeric up-down, the date and time pickers, an
    /// auto-complete box and a slider). The field then writes no border of its own and shows only its description under
    /// the editor, so a message isn't shown twice. Only errors go there: warnings and info stay as text under the field,
    /// as Avalonia's errors have no severity. An editor whose template has no <c>DataValidationErrors</c> (a check box,
    /// toggle switch, radio button, list box or button, or a panel around the editor) keeps all the messages as text
    /// under the field, as does any editor until its template is applied. While the field's errors show, they replace
    /// any the editor has; when they go, the field takes off only its own. Off by default: Reactor's look, a border in
    /// the severity's theme brush and the messages under the field.
    /// </summary>
    public static bool UseDataValidationErrors { get; set; }
}
