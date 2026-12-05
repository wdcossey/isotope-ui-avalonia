using Isotope.UI;
using Isotope.UI.Controls.Validation;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>Forms and validation (#320), for docs/guide/forms-and-validation.md (DocSnippetTests); ValidationExampleTests runs them.</summary>
internal static class ValidationExamples
{
    #region sign-up-form
    public static Element SignUp(RenderContext ctx, Action<string, string> signUp)
    {
        var form = ctx.UseValidationContext();
        var (name, setName) = ctx.UseState("");
        var (email, setEmail) = ctx.UseState("");

        var nameBox = TextBox(name, setName).Validate("name", name, Validate.Required("Enter your name"));
        var emailBox = TextBox(email, setEmail).Validate("email", email,
            Validate.Required("Enter your email"), Validate.Email("That isn't an email address"));

        return VStack(12,
            FormFieldDsl.FormField(nameBox, "Name", required: true),
            FormFieldDsl.FormField(emailBox, "Email", required: true, description: "We'll send the receipt here"),
            Button("Sign up", () =>
            {
                form.MarkAllTouched(); // shows every field's errors, and counts as a submit
                if (form.IsValid()) signUp(name, email);
            }));
    }
    #endregion

    #region validation-rule
    public static Element ChangePassword(RenderContext ctx)
    {
        ctx.UseValidationContext();
        var (password, setPassword) = ctx.UseState("");
        var (again, setAgain) = ctx.UseState("");
        return VStack(8,
            FormFieldDsl.FormField(PasswordBox(password, setPassword).Validate("password", password, Validate.MinLength(8)), "New password"),
            FormFieldDsl.FormField(PasswordBox(again, setAgain), "Again", fieldName: "again"),
            ValidationRuleDsl.ValidationRule(() => again == password, "The passwords differ", "again"));
    }
    #endregion

    #region show-errors
    public static Element Quantity(RenderContext ctx)
    {
        ctx.UseValidationContext();
        var (count, setCount) = ctx.UseState(1.0);
        return NumericUpDown(count, setCount)
            .Validate("count", count, Validate.Range(1, 10, "Order between 1 and 10"))
            .ShowErrors();
    }
    #endregion
}
