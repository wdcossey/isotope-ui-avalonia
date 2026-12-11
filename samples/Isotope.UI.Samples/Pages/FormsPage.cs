using Isotope.UI;
using Isotope.UI.Controls.Validation;
using Isotope.UI.Core;
using static Isotope.UI.Factories;
using Avalonia.Media;
using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;

namespace Isotope.UI.Samples;

/// <summary>
/// Forms and validation (#201, #320, #321, #331; the page #333): a sign-up form of form fields whose editors validate
/// themselves, a cross-field rule and a warning on the passwords, a summary of every message once the form is sent, and
/// a switch between Reactor's look (a border and the message under the field) and Avalonia's
/// (<see cref="ValidationDisplay.UseDataValidationErrors"/>).
/// </summary>
public static class FormsPage
{
    public const double StartAge = 16;

    public static Element Render(RenderContext ctx)
    {
        var form = ctx.UseValidationContext();
        var (name, setName) = ctx.UseState("");
        var (email, setEmail) = ctx.UseState("");
        var (age, setAge) = ctx.UseState<double?>(StartAge); // null while the box is empty
        var (password, setPassword) = ctx.UseState("");
        var (again, setAgain) = ctx.UseState("");
        var (terms, setTerms) = ctx.UseState(false);
        var (result, setResult) = ctx.UseState("Not sent yet");
        // An edit after sending makes the result line stale: it goes back to "Not sent yet".
        Action<T> Edit<T>(Action<T> set) => v =>
        {
            set(v);
            setResult("Not sent yet");
        };
        // The setting is the app's, read as each field renders (an app sets it at startup; this page switches it to show
        // both); the state re-renders the page when it's switched here.
        var (avaloniaLook, setAvaloniaLook) = ctx.UseState(ValidationDisplay.UseDataValidationErrors);

        void StartAgain()
        {
            setName("");
            setEmail("");
            setPassword("");
            setAgain("");
            setAge(StartAge);
            setTerms(false);
            setResult("Not sent yet");
            form.ResetAll(); // nothing touched, nothing sent: the messages hide until a field is left again
        }

        var fields = VStack(12,
            FormFieldDsl.FormField(TextBox(name, Edit(setName)).Validate("name", name, Validate.Required("Enter your name")),
                "Name", required: true),
            FormFieldDsl.FormField(TextBox(email, Edit(setEmail)).Validate("email", email,
                    Validate.Required("Enter your email"), Validate.Email("That isn't an email address")),
                "Email", required: true, description: "We'll send the receipt here"),
            // An emptied box reports NaN: the age is then missing, not the last number. Halves round as "F0" shows them.
            FormFieldDsl.FormField((NumericUpDown(age ?? double.NaN, Edit<double>(v => setAge(double.IsNaN(v) ? null : Math.Round(v, MidpointRounding.AwayFromZero))))
                    with { Minimum = 0, Maximum = 130, FormatString = "F0" })
                    .Validate("age", age, Validate.Required("Enter your age"), Validate.Range(18, 130, "You must be 18 or over")),
                "Age", required: true),
            FormFieldDsl.FormField(PasswordBox(password, Edit(setPassword)).Validate("password", password,
                    Validate.MinLength(8, "At least 8 characters")),
                "Password", required: true, description: "A phrase you'll remember"),
            // A warning from 8 to 11 characters: it doesn't stop the form, and it shows in the caution brush.
            ValidationRuleDsl.ValidationRule(() => password.Length is < 8 or >= 12, "12 characters or more is safer",
                "password", Severity.Warning),
            FormFieldDsl.FormField(PasswordBox(again, Edit(setAgain)), "Password again", required: true, fieldName: "again"),
            ValidationRuleDsl.ValidationRule(() => again.Length > 0, "Type the password again", "again"),
            ValidationRuleDsl.ValidationRule(() => again.Length == 0 || again == password, "The passwords differ", "again"),
            FormFieldDsl.FormField(CheckBox(terms, Edit<bool>(setTerms), "I accept the terms")
                    .Validate("terms", terms, Validate.MustBeTrue("Accept the terms to sign up")),
                "Terms"),
            HStack(8,
                Button("Sign up", () =>
                {
                    form.MarkAllTouched(); // shows every field's message, and counts as sending the form
                    setResult(form.IsValid() ? $"Signed up as {name}" : "Fix the fields marked first");
                }),
                Button("Start again", StartAgain)),
            TextBlock(result));

        var side = VStack(12,
            ToggleSwitch(avaloniaLook, on =>
            {
                ValidationDisplay.UseDataValidationErrors = on;
                setAvaloniaLook(on);
            }, content: "Avalonia's look (DataValidationErrors)"),
            TextBlock(avaloniaLook
                ? "Each text box and the number box shows its error in its own theme. The check box can't, so its message stays under it, and a warning stays under its field."
                : "A field shows its messages under it in red, and its editor's border in the highest one's brush: red for an error, the caution colour for a warning.")
                with { TextWrapping = TextWrapping.Wrap },
            TextBlock("A field's message shows once you leave it, or once the form is sent.")
                with { TextWrapping = TextWrapping.Wrap },
            TextBlock("The switch is for the whole app, as an app would set it once at startup: it stays as you leave it.")
                with { TextWrapping = TextWrapping.Wrap });

        // Once the form is sent, every error is listed above it (a warning doesn't need fixing).
        var summary = ValidationVisualizerDsl.ValidationVisualizer(VisualizerStyle.Summary, fields.Width(320),
            title: "To fix", severityFilter: Severity.Error, showWhen: ShowWhen.AfterFirstSubmit);

        return ScrollViewer(
            (FlexRow(summary.HorizontalAlignment(HorizontalAlignment.Left), side.Width(300)) with { ColumnGap = 24 }).Margin(12));
    }
}
