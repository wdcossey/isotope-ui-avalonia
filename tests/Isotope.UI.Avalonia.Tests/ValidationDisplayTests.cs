using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Controls.Validation;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvCheckBox = Avalonia.Controls.CheckBox;
using AvAutoCompleteBox = Avalonia.Controls.AutoCompleteBox;
using AvComboBox = Avalonia.Controls.ComboBox;
using AvSlider = Avalonia.Controls.Slider;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// <see cref="ValidationDisplay.UseDataValidationErrors"/> (#321): a form field's messages through Avalonia's
/// <see cref="DataValidationErrors"/> instead of Reactor's border and text. The setting is the process's, so these run in
/// the globals collection and put it back.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class ValidationDisplayTests : IDisposable
{
    private readonly bool _settingWas = ValidationDisplay.UseDataValidationErrors;
    private readonly List<Window> _windows = [];

    public ValidationDisplayTests() => ValidationDisplay.UseDataValidationErrors = true;

    public void Dispose()
    {
        foreach (var window in _windows) window.Close();
        ValidationDisplay.UseDataValidationErrors = _settingWas;
    }

    private void Show(Control content)
    {
        var window = new Window { Width = 600, Height = 400, Content = content };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    private static string[] ErrorsOf(Control editor) => DataValidationErrors.GetErrors(editor)?.Select(e => e?.ToString() ?? "").ToArray() ?? [];

    // What the editor's theme shows: the DataValidationErrors in its template, and the text in it.
    private static bool ShowsInTemplate(Control editor, string text)
    {
        Dispatcher.UIThread.RunJobs();
        return editor.GetVisualDescendants().OfType<DataValidationErrors>().Any(d =>
            d.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));
    }

    [AvaloniaFact]
    public void A_form_field_gives_its_error_to_the_editor_s_DataValidationErrors_and_no_border_or_text_of_its_own()
    {
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (text, setText) = ctx.UseState("");
            set = setText;
            return VStack(
                FormFieldDsl.FormField(TextBox(text, setText).Validate("email", text, Validate.Required("Enter an email")), "Email"),
                TextBox("elsewhere"));
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        var editor = (AvTextBox)panel.Children[1];
        Assert.Empty(ErrorsOf(editor)); // untouched: no error yet

        Assert.True(editor.Focus());
        Assert.True(host.All<AvTextBox>().Single(b => b.Text == "elsewhere").Focus());
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.Equal(["Enter an email"], ErrorsOf(editor));
        Assert.True(DataValidationErrors.GetHasErrors(editor));
        Assert.True(ShowsInTemplate(editor, "Enter an email"));
        Assert.False(ValidationBindings.HasErrorBorder(editor));
        Assert.NotEqual(ErrorStyling.ErrorBorderThickness, editor.BorderThickness);
        Assert.False(panel.Description.IsVisible); // no description, and the message isn't shown twice

        set!("ada@work.example");
        host.Flush();
        Assert.Same(editor, panel.Children[1]);
        Assert.Empty(ErrorsOf(editor));
        Assert.False(DataValidationErrors.GetHasErrors(editor));
    }

    [AvaloniaFact]
    public void The_description_stays_under_the_field_while_the_editor_shows_the_error()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("name", "", Validate.Required("A name")), "Name",
                description: "As on your card", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        Assert.Equal(["A name"], ErrorsOf((Control)panel.Children[1]));
        Assert.Equal("As on your card", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
        Assert.Equal(0.6, panel.Description.Opacity);
    }

    [AvaloniaFact]
    public void Every_message_of_the_field_is_given_in_order_and_a_picker_shows_it()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(
                ComboBox(["Red", "Green"]).Validate("colour", "x", Validate.MinLength(3, "Too short"), Validate.Email("Not an email")),
                "Colour", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvComboBox>().Single();
        Assert.Equal(["Too short", "Not an email"], ErrorsOf(editor));
        Assert.True(ShowsInTemplate(editor, "Too short"));
    }

    [AvaloniaFact]
    public void An_equal_render_leaves_the_errors_it_gave()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required()), "Code", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvTextBox>().Single();
        var given = DataValidationErrors.GetErrors(editor);
        Assert.NotNull(given);

        host.RenderUpdate();
        Assert.Same(given, DataValidationErrors.GetErrors(editor));
    }

    [AvaloniaFact]
    public void Errors_the_field_didn_t_give_are_left_alone()
    {
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (text, setText) = ctx.UseState("");
            set = setText;
            return FormFieldDsl.FormField(TextBox(text, setText).Validate("code", text, Validate.Required("Required")), "Code",
                showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvTextBox>().Single();
        Assert.Equal(["Required"], ErrorsOf(editor));
        set!("A1"); // the field's own errors given and taken off first
        host.Flush();
        Assert.Empty(ErrorsOf(editor));

        DataValidationErrors.SetErrors(editor, ["the app's own"]);
        host.RenderUpdate();
        Assert.Equal(["the app's own"], ErrorsOf(editor));
    }

    [AvaloniaFact]
    public void Errors_the_app_gave_while_the_field_s_showed_stay_when_the_field_s_go()
    {
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (text, setText) = ctx.UseState("");
            set = setText;
            return FormFieldDsl.FormField(TextBox(text, setText).Validate("name", text, Validate.Required("Required")), "Name",
                showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvTextBox>().Single();
        Assert.Equal(["Required"], ErrorsOf(editor));

        DataValidationErrors.SetErrors(editor, ["Name already taken"]); // say, from a server check
        set!("ada");
        host.Flush();
        Assert.Equal(["Name already taken"], ErrorsOf(editor));
    }

    [AvaloniaFact]
    public void The_field_s_errors_come_back_on_the_next_render_when_something_else_cleared_them()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required("Required")), "Code", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvTextBox>().Single();
        Assert.Equal(["Required"], ErrorsOf(editor));

        DataValidationErrors.ClearErrors(editor);
        host.RenderUpdate();
        Assert.Equal(["Required"], ErrorsOf(editor));
    }

    [AvaloniaFact]
    public void An_error_converter_set_on_the_editor_later_still_lets_the_field_take_its_errors_off()
    {
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (text, setText) = ctx.UseState("");
            set = setText;
            return FormFieldDsl.FormField(TextBox(text, setText).Validate("code", text, Validate.Required("Required")), "Code",
                showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvTextBox>().Single();
        // Avalonia stores the errors again, converted, when the converter changes: still the field's, so not given again.
        DataValidationErrors.SetErrorConverter(editor, e => "! " + e);
        var held = DataValidationErrors.GetErrors(editor);
        Assert.Equal(["! Required"], ErrorsOf(editor));
        host.RenderUpdate();
        Assert.Same(held, DataValidationErrors.GetErrors(editor));

        // And taken off by the very next render once they go.
        DataValidationErrors.SetErrorConverter(editor, e => "? " + e);
        set!("A1");
        host.Flush();
        Assert.Empty(ErrorsOf(editor));
    }

    // A message of a given severity, which the built-in validators don't give.
    private sealed class Gives(Severity severity, string text) : IValidator
    {
        public ValidationMessage? Validate(object? value, string field) => new(field, text, severity);
    }

    [AvaloniaFact]
    public void An_editor_whose_template_can_t_show_the_errors_keeps_them_under_the_field()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(CheckBox(false).Validate("terms", false, Validate.MustBeTrue("Accept the terms")), "Terms",
                showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        var box = host.All<AvCheckBox>().Single();
        Assert.Empty(box.GetVisualDescendants().OfType<DataValidationErrors>()); // the Fluent check box has none
        Assert.Equal("Accept the terms", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
        Assert.Equal(["Accept the terms"], ErrorsOf(box)); // still given, for the :error pseudo-class
    }

    [AvaloniaFact]
    public void The_template_decides_not_the_type_a_slider_with_a_template_of_its_own_keeps_them_under_the_field()
    {
        // The Fluent slider shows DataValidationErrors; this one's own template has none.
        var template = new FuncControlTemplate<AvSlider>((_, _) => new Border { Name = "OwnRoot" });
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(Slider(30, 0, 100).Set(s => s.Template = template).Validate("volume", 30, new Gives(Severity.Error, "Too low")),
                "Volume", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        Assert.Equal("Too low", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void Until_the_editor_s_template_is_applied_the_message_stays_under_the_field_then_moves_into_it()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required("Required")), "Code", showWhen: ShowWhen.Always);
        }));
        host.Flush(); // mounted, not shown: no template yet
        var panel = host.All<FormFieldPanel>().Single();
        var editor = host.All<AvTextBox>().Single();
        Assert.Equal("Required", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);

        Show(host.Root); // the template is applied, and checked after layout
        Assert.False(panel.Description.IsVisible);
        Assert.True(ShowsInTemplate(editor, "Required"));
    }

    [AvaloniaFact]
    public void A_text_box_in_an_expander_s_content_shows_its_own_errors_so_the_expander_s_stay_under_the_field()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(Expander("Details", TextBox("more"), isExpanded: true).Validate("details", "", Validate.Required("Required")),
                "Details", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        Assert.NotEmpty(host.All<AvTextBox>().Single().GetVisualDescendants().OfType<DataValidationErrors>()); // the content's own
        Assert.Equal("Required", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void An_auto_complete_box_shows_the_errors_through_its_text_box_s_DataValidationErrors()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(AutoCompleteBox("").Validate("city", "", Validate.Required("Required")), "City",
                showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        Assert.True(ShowsInTemplate(host.All<AvAutoCompleteBox>().Single(), "Required"));
        Assert.False(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void The_message_leaves_the_field_in_the_layout_pass_that_applies_the_editor_s_template()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required("Required")), "Code", showWhen: ShowWhen.Always);
        }));
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        Assert.True(panel.Description.IsVisible);

        var window = new Window { Width = 600, Height = 400, Content = host.Root };
        _windows.Add(window);
        window.Show();
        window.UpdateLayout(); // no jobs run: the template's own DataValidationErrors is found as it is applied
        Assert.False(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void Only_errors_go_to_the_editor_warnings_and_info_stay_under_the_field()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return VStack(
                FormFieldDsl.FormField(TextBox("").Validate("both", "", Validate.Required("Required"), new Gives(Severity.Warning, "Looks short")),
                    "Both", showWhen: ShowWhen.Always),
                FormFieldDsl.FormField(TextBox("").Validate("warned", "", new Gives(Severity.Warning, "Weak"), new Gives(Severity.Info, "Try a phrase")),
                    "Warned", showWhen: ShowWhen.Always));
        }));
        Show(host.Root);
        host.Flush();
        var (both, warned) = (host.All<FormFieldPanel>().First(), host.All<FormFieldPanel>().Last());
        var (bothEditor, warnedEditor) = ((Control)both.Children[1], (Control)warned.Children[1]);

        Assert.Equal(["Required"], ErrorsOf(bothEditor));
        Assert.Equal("Looks short", both.Description.Text);
        Assert.True(both.Description.IsVisible);

        Assert.Empty(ErrorsOf(warnedEditor));
        Assert.False(DataValidationErrors.GetHasErrors(warnedEditor));
        Assert.Equal("Weak • Try a phrase", warned.Description.Text);
        Assert.True(warned.Description.IsVisible);

        // With no border to tell them, warnings under the field take the warning brush, not the error's.
        var warning = ThemeRef.Resolve(ErrorStyling.GetBrushKey(Severity.Warning), warned.Description);
        Assert.NotEqual(ThemeRef.Resolve(ErrorStyling.ErrorBrushKey, warned.Description), warning);
        Assert.Equal(warning, warned.Description.Foreground);
        Assert.Equal(warning, both.Description.Foreground);
    }

    [AvaloniaFact]
    public void A_part_s_DataValidationErrors_counts_only_when_the_template_gives_it_the_editor_s_errors()
    {
        // This slider's template is a text box the template gives no errors: it would show the text box's own.
        var template = new FuncControlTemplate<AvSlider>((_, _) => new AvTextBox { Name = "Part" });
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(Slider(30, 0, 100).Set(s => s.Template = template).Validate("volume", 30, new Gives(Severity.Error, "Too low")),
                "Volume", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        Assert.NotEmpty(host.All<AvSlider>().Single().GetVisualDescendants().OfType<DataValidationErrors>());
        Assert.Equal("Too low", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void An_editor_whose_template_was_applied_before_the_field_looked_is_checked_again_after_layout()
    {
        ValidationDisplay.UseDataValidationErrors = false;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(AutoCompleteBox("").Validate("city", "", Validate.Required("Required")), "City",
                showWhen: ShowWhen.Always);
        }));
        host.Flush();
        var holder = new Border { Child = host.Root, IsVisible = false }; // styled, but not measured
        Show(holder);
        var panel = host.All<FormFieldPanel>().Single();
        var box = host.All<AvAutoCompleteBox>().Single();
        box.ApplyTemplate(); // its own template, not its text box's: no DataValidationErrors yet
        Assert.Empty(box.GetVisualDescendants().OfType<DataValidationErrors>());

        ValidationDisplay.UseDataValidationErrors = true;
        host.RenderUpdate(); // the field looks now, and finds none
        Assert.True(panel.Description.IsVisible);

        holder.IsVisible = true; // the text box's template is applied while it is measured; the box's isn't again
        Assert.True(ShowsInTemplate(box, "Required"));
        Assert.False(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void Turning_the_setting_off_swaps_the_errors_for_the_border_and_text_and_back()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required("Required")), "Code", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var panel = host.All<FormFieldPanel>().Single();
        var editor = host.All<AvTextBox>().Single();
        Assert.Equal(["Required"], ErrorsOf(editor));

        ValidationDisplay.UseDataValidationErrors = false;
        host.RenderUpdate();
        Assert.Empty(ErrorsOf(editor));
        Assert.True(ValidationBindings.HasErrorBorder(editor));
        Assert.Equal("Required", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);

        ValidationDisplay.UseDataValidationErrors = true;
        host.RenderUpdate();
        Assert.Equal(["Required"], ErrorsOf(editor));
        Assert.False(ValidationBindings.HasErrorBorder(editor));
        Assert.NotEqual(ErrorStyling.ErrorBorderThickness, editor.BorderThickness);
        Assert.False(panel.Description.IsVisible);
    }

    [AvaloniaFact]
    public void A_form_field_takes_its_errors_off_an_editor_it_replaces_and_off_its_editor_when_it_goes()
    {
        Action? swap = null;
        Action? remove = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (first, setFirst) = ctx.UseState(true);
            var (shown, setShown) = ctx.UseState(true);
            swap = () => setFirst(false);
            remove = () => setShown(false);
            Element editor = first
                ? Component(_ => TextBox("").Validate("code", "", Validate.Required()))
                : Component(_ => ComboBox(["a", "b"]).Validate("code", "", Validate.Required()));
            return VStack(shown ? FormFieldDsl.FormField(editor, "Code", fieldName: "code", showWhen: ShowWhen.Always) : Empty());
        }));
        host.Flush();
        var replaced = host.All<AvTextBox>().Single();
        Assert.NotEmpty(ErrorsOf(replaced));

        swap!();
        host.Flush();
        Assert.Empty(ErrorsOf(replaced));
        var combo = host.All<AvComboBox>().Single();
        Assert.NotEmpty(ErrorsOf(combo));

        remove!();
        host.Flush();
        Assert.Empty(host.All<AvComboBox>());
        Assert.Empty(ErrorsOf(combo));
    }
}
