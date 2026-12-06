using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Controls.Validation;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Validation's wiring (#320): the render scope's frames around component renders, reconcile passes and a host's root
/// render; a <c>.Validate(...)</c> verdict tied to its control; and the controls of <c>FormField</c>,
/// <c>ValidationVisualizer</c> and <c>ValidationRule</c>.
/// </summary>
public sealed class ValidationWiringTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(Control content)
    {
        var window = new Window { Width = 600, Height = 400, Content = content };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static string? TextOf(TestHost host, string prefix) => host.Texts().FirstOrDefault(t => t?.StartsWith(prefix, StringComparison.Ordinal) == true);

    // ── The render scope ─────────────────────────────────────────────

    [AvaloniaFact]
    public void A_Validate_in_a_render_runs_its_validators_and_the_same_render_reads_the_verdict()
    {
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var v = ctx.UseValidationContext();
            var (text, setText) = ctx.UseState("");
            set = setText;
            var box = TextBox(text, setText).Validate("name", text, Validate.Required("A name"));
            return VStack(TextBlock(v.IsValid() ? "state: valid" : "state: invalid"), box);
        }));
        host.Flush();
        Assert.Equal("state: invalid", TextOf(host, "state:"));

        set!("Ada");
        host.Flush();
        Assert.Equal("state: valid", TextOf(host, "state:"));
    }

    [AvaloniaFact]
    public void A_child_component_reads_the_context_its_parent_s_hook_made()
    {
        ValidationContext? made = null, read = null;
        _ = new TestHost(() => Component(ctx =>
        {
            made = ctx.UseValidationContext();
            return Component(child =>
            {
                read = child.UseContext(ValidationContexts.Current);
                return TextBlock("child");
            });
        }));
        Assert.NotNull(made);
        Assert.Same(made, read);
    }

    [AvaloniaFact]
    public void A_component_s_context_is_its_subtree_s_only_and_a_sibling_doesn_t_validate_into_it()
    {
        ValidationContext? form = null;
        _ = new TestHost(() => VStack(
            Component(a =>
            {
                form = a.UseValidationContext();
                return TextBlock("a form");
            }),
            Component(_ => TextBox("").Validate("elsewhere", "", Validate.Required()))));
        Assert.True(form!.IsValid());
        Assert.DoesNotContain("elsewhere", form.RegisteredFields);
    }

    [AvaloniaFact]
    public void A_change_to_the_context_during_a_render_is_announced_when_the_render_ends()
    {
        int changes = 0, changesWhenAdded = -1;
        bool add = false;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var v = ctx.UseValidationContext();
            if (context is null)
            {
                context = v;
                v.Changed += () => changes++;
            }
            if (add)
            {
                v.Add("total", "Over the limit");
                changesWhenAdded = changes;
            }
            return TextBlock("form");
        }));
        add = true;
        host.Render();
        Assert.Equal(0, changesWhenAdded);
        Assert.Equal(1, changes);
    }

    [AvaloniaFact]
    public void A_change_a_rule_makes_while_it_mounts_is_announced_when_the_pass_ends()
    {
        // The rule mounts between component renders: the reconcile pass's own frame holds its Changed until the pass has
        // mounted everything, as upstream's.
        bool laterSiblingMounted = false;
        var seen = new List<bool>();
        ValidationContext? context = null;
        _ = new TestHost(() => Component(ctx =>
        {
            var v = ctx.UseValidationContext();
            if (context is null)
            {
                context = v;
                v.Changed += () => seen.Add(laterSiblingMounted);
            }
            return VStack(
                ValidationRuleDsl.ValidationRule(() => false, "Never", "total"),
                TextBlock("after").OnMount(_ => laterSiblingMounted = true));
        }));
        Assert.NotEmpty(seen);
        Assert.All(seen, Assert.True);
    }

    [AvaloniaFact]
    public void A_mounted_control_takes_the_verdict_its_render_gave()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return TextBox("").Validate("nickname", "", Validate.Required());
        }));
        // Checked straight after the mount: an update would take the claim too, and hide a mount that didn't.
        Assert.True(ValidationBindings.HoldsVerdict(host.All<AvTextBox>().Single()));
    }

    [AvaloniaFact]
    public void A_validated_control_that_leaves_the_tree_withdraws_its_verdict()
    {
        Action<bool>? setShown = null;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (shown, set) = ctx.UseState(true);
            setShown = set;
            return VStack(shown ? TextBox("").Validate("nickname", "", Validate.Required()) : Empty());
        }));
        host.Flush();
        Assert.False(context!.IsValid());

        setShown!(false);
        host.Flush();
        Assert.True(context.IsValid());
    }

    [AvaloniaFact]
    public void A_validated_element_inside_a_flyout_wrapper_keeps_its_verdict()
    {
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return Flyout(TextBox(""), TextBlock("Your first name")).Validate("first", "", Validate.Required());
        }));
        host.Flush();
        Assert.True(ValidationBindings.HoldsVerdict(host.All<AvTextBox>().Single()));
        Assert.False(context!.IsValid());
    }

    [AvaloniaFact]
    public void A_memoized_validated_element_keeps_its_verdict_when_its_component_renders_again()
    {
        // The component returns the memo's element itself, so the reconciler reaches it and skips it as unchanged (a
        // panel doesn't even reach a child that is the same element).
        Action? rerender = null;
        int renders = 0;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (n, bump) = ctx.UseState(0);
            rerender = () => bump(n + 1);
            renders++;
            return ctx.UseMemo(() => TextBox("").Validate("code", "", Validate.Required()), "once");
        }));
        host.Flush();
        Assert.False(context!.IsValid());
        int before = renders;

        rerender!();
        host.Flush();
        Assert.True(renders > before);
        Assert.True(ValidationBindings.HoldsVerdict(host.All<AvTextBox>().Single()));
        Assert.False(context.IsValid());
    }

    private static readonly IValidator[] s_required = [Validate.Required()];

    [AvaloniaFact]
    public void A_panel_s_validated_child_equal_to_the_last_render_s_keeps_its_verdict()
    {
        // The review of the merge (2026-12-06): the child diff skips an element equal to the last render's (the same
        // validators and value), refreshing only its mounted element, so the render's claim must be taken there too.
        Action<string>? setName = null;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (name, setN) = ctx.UseState("");
            var (email, setEmail) = ctx.UseState("");
            setName = setN;
            return VStack(TextBox(name, setN), TextBox(email, setEmail).Validate("email", email, s_required));
        }));
        host.Flush();
        Assert.NotEmpty(context!.GetMessages("email"));

        var box = host.All<AvTextBox>().Last();
        setName!("Ada");
        host.Flush();
        Assert.Same(box, host.All<AvTextBox>().Last());
        Assert.True(ValidationBindings.HoldsVerdict(box));
        Assert.NotEmpty(context.GetMessages("email"));
        Assert.False(context.IsValid());
    }

    [AvaloniaFact]
    public void A_panel_s_validated_child_with_no_callbacks_equal_to_the_last_render_s_keeps_its_verdict()
    {
        // With no callbacks, the child diff skips the element without even refreshing it.
        Action? rerender = null;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (n, bump) = ctx.UseState(0);
            rerender = () => bump(n + 1);
            return VStack(TextBlock($"renders: {n}"), TextBox("").Validate("code", "", s_required));
        }));
        host.Flush();
        Assert.NotEmpty(context!.GetMessages("code"));

        rerender!();
        host.Flush();
        Assert.Equal("renders: 1", TextOf(host, "renders:"));
        Assert.True(ValidationBindings.HoldsVerdict(host.All<AvTextBox>().Single()));
        Assert.NotEmpty(context.GetMessages("code"));
    }

    [AvaloniaFact]
    public void A_flyout_wrapper_and_its_target_each_keep_their_own_verdict()
    {
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return Flyout(TextBox("").Validate("first", "", Validate.Required()), TextBlock("Names"))
                .Validate("last", "", Validate.Required());
        }));
        host.Flush();
        var box = host.All<AvTextBox>().Single();
        Assert.True(ValidationBindings.HoldsVerdict(box, ValidationBindings.OwnSlot));
        Assert.True(ValidationBindings.HoldsVerdict(box, ValidationBindings.WrapperSlot(0)));
        Assert.NotEmpty(context!.GetMessages("first"));
        Assert.NotEmpty(context.GetMessages("last"));
    }

    [AvaloniaFact]
    public void Nested_flyout_wrappers_each_keep_their_own_verdict()
    {
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var inner = Flyout(TextBox("").Validate("first", "", Validate.Required()), TextBlock("First"))
                .Validate("middle", "", Validate.Required());
            return Flyout(inner, TextBlock("Names")).Validate("last", "", Validate.Required());
        }));
        host.Flush();
        Assert.NotEmpty(context!.GetMessages("first"));
        Assert.NotEmpty(context.GetMessages("middle"));
        Assert.NotEmpty(context.GetMessages("last"));
    }

    [AvaloniaFact]
    public void A_wrapper_s_verdict_stays_while_its_target_s_own_comes_and_goes()
    {
        // The verdicts' slots shift (the wrapper's takes the target's slot while the target has none of its own).
        Action? toggle = null;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (own, setOwn) = ctx.UseState(true);
            toggle = () => setOwn(!own);
            Element box = own ? TextBox("").Validate("first", "", Validate.Required()) : TextBox("");
            return Flyout(box, TextBlock("Names")).Validate("last", "", Validate.Required());
        }));
        host.Flush();
        Assert.NotEmpty(context!.GetMessages("first"));
        Assert.NotEmpty(context.GetMessages("last"));

        toggle!();
        host.Flush();
        Assert.Empty(context.GetMessages("first"));
        Assert.NotEmpty(context.GetMessages("last"));

        toggle!();
        host.Flush();
        Assert.NotEmpty(context.GetMessages("first"));
        Assert.NotEmpty(context.GetMessages("last"));
    }

    [AvaloniaFact]
    public void A_memoized_validated_element_mounted_again_without_a_render_is_judged_again()
    {
        Action? remount = null;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (k, setK) = ctx.UseState(0);
            remount = () => setK(k + 1);
            var box = ctx.UseMemo(() => TextBox("").Validate("zip", "", Validate.Required()), "once");
            return Border(box) with { Key = $"slot {k}" }; // a new key: the border and the box are mounted afresh
        }));
        host.Flush();
        var first = host.All<AvTextBox>().Single();

        remount!();
        host.Flush();
        Assert.NotSame(first, host.All<AvTextBox>().Single());
        Assert.True(ValidationBindings.HoldsVerdict(host.All<AvTextBox>().Single()));
        Assert.False(context!.IsValid());
    }

    [AvaloniaFact]
    public void A_list_row_s_verdict_counts_once_its_container_is_realised()
    {
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return ListBox(
                TextBox("Ada").Validate("row 0", "Ada", Validate.Required()),
                TextBox("").Validate("row 1", "", Validate.Required()));
        }));
        Show(host.Root);
        // Checked before any render that follows: a render's .Validate would judge the rows again and hide the miss.
        Assert.Equal(2, host.Root.GetVisualDescendants().OfType<AvTextBox>().Count());
        Assert.Empty(context!.GetMessages("row 0"));
        Assert.NotEmpty(context.GetMessages("row 1"));
        Assert.True(ValidationBindings.HoldsVerdict(host.Root.GetVisualDescendants().OfType<AvTextBox>().Last()));
    }

    // ── FormField ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_form_field_shows_its_label_its_editor_and_its_description_and_names_the_editor()
    {
        var host = new TestHost(() => FormFieldDsl.FormField(TextBox("a@b.example"), "Email", required: true, description: "Your work address"));
        var panel = host.All<FormFieldPanel>().Single();
        Assert.Equal("Email *", panel.Label.Text);
        Assert.True(panel.Label.IsVisible);
        var editor = Assert.IsType<AvTextBox>(panel.Children[1]);
        Assert.Equal("Email", AutomationProperties.GetName(editor));
        Assert.Equal("Your work address", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
        Assert.Equal(0.6, panel.Description.Opacity);
    }

    [AvaloniaFact]
    public void A_form_field_shows_its_error_once_the_focus_has_left_its_editor_and_takes_it_off_when_fixed()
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
        Assert.False(panel.Description.IsVisible); // untouched: no error yet
        Assert.False(ValidationBindings.HasErrorBorder(editor));

        Assert.True(editor.Focus());
        Assert.True(host.All<AvTextBox>().Single(b => b.Text == "elsewhere").Focus());
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.Equal("Enter an email", panel.Description.Text);
        Assert.True(panel.Description.IsVisible);
        Assert.Equal(1.0, panel.Description.Opacity);
        Assert.True(ValidationBindings.HasErrorBorder(editor));
        Assert.Equal(ErrorStyling.ErrorBorderThickness, editor.BorderThickness);

        set!("ada@work.example");
        host.Flush();
        Assert.Same(editor, panel.Children[1]); // patched in place: the editor keeps its caret and focus
        Assert.False(panel.Description.IsVisible);
        Assert.False(ValidationBindings.HasErrorBorder(editor));
        Assert.NotEqual(ErrorStyling.ErrorBorderThickness, editor.BorderThickness);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_error_border_wins_over_the_editor_s_own_border_which_comes_back_when_the_error_goes(bool bySetter)
    {
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (text, setText) = ctx.UseState("");
            set = setText;
            var box = bySetter ? TextBox(text, setText).Set(b => b.BorderBrush = Brushes.Green) : TextBox(text, setText).BorderBrush(Brushes.Green);
            return FormFieldDsl.FormField(box.Validate("code", text, Validate.Required()), "Code", showWhen: ShowWhen.Always);
        }));
        Show(host.Root);
        host.Flush();
        var editor = host.All<AvTextBox>().Single();
        Assert.NotEqual(Brushes.Green, editor.BorderBrush);
        Assert.True(ValidationBindings.HasErrorBorder(editor));

        set!("A1");
        host.Flush();
        Assert.Equal(Brushes.Green, editor.BorderBrush);
    }

    [AvaloniaFact]
    public void The_error_border_and_message_take_the_window_s_theme_and_follow_it()
    {
        // The field is mounted before its window shows it (the theme isn't known yet), then the window's theme changes.
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required("Required")), "Code", showWhen: ShowWhen.Always);
        }));
        var window = Show(host.Root);
        // An app's text style doesn't restyle the error: the parts a form field makes hold their brushes as local values.
        window.Styles.Add(new global::Avalonia.Styling.Style(x => global::Avalonia.Styling.Selectors.OfType<global::Avalonia.Controls.TextBlock>(x))
        {
            Setters = { new global::Avalonia.Styling.Setter(global::Avalonia.Controls.TextBlock.ForegroundProperty, Brushes.Green) },
        });
        window.RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Dark;
        Dispatcher.UIThread.RunJobs();
        var editor = host.All<AvTextBox>().Single();
        var message = host.All<TextBlock>().Single(t => t.Text == "Required");
        var dark = ThemeRef.Resolve(ErrorStyling.ErrorBrushKey, editor);
        Assert.Equal(dark, editor.BorderBrush);
        Assert.Equal(dark, message.Foreground);

        window.RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();
        var light = ThemeRef.Resolve(ErrorStyling.ErrorBrushKey, editor);
        Assert.NotEqual(dark, light);
        Assert.Equal(light, editor.BorderBrush);
        Assert.Equal(light, message.Foreground);
    }

    [AvaloniaFact]
    public void The_error_border_resolves_again_on_a_resource_refresh()
    {
        // A change no control hears of (the platform's contrast, read through a stand-in), then Theme.NotifyResourcesChanged().
        var previousDispatcher = IsotopeApp.UIDispatcher; // a host captures it; later tests expect it back
        try
        {
            var fake = new FakeColorValues();
            var host = new IsotopeHostControl(ctx =>
            {
                ctx.UseValidationContext();
                return FormFieldDsl.FormField(TextBox("").Validate("code", "", Validate.Required()), "Code", showWhen: ShowWhen.Always);
            }) { ColorValuesOverride = fake };
            var window = Show(host);
            var editor = host.GetVisualDescendants().OfType<AvTextBox>().Single();
            var before = editor.BorderBrush;
            Assert.Equal(ThemeRef.Resolve(ErrorStyling.ErrorBrushKey, editor), before);

            fake.Values = fake.Values with { ContrastPreference = global::Avalonia.Platform.ColorContrastPreference.High };
            Theme.NotifyResourcesChanged();
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(before, editor.BorderBrush);
            Assert.Equal(ThemeRef.Resolve(ErrorStyling.ErrorBrushKey, editor), editor.BorderBrush);
            host.Dispose();
        }
        finally { IsotopeApp.UIDispatcher = previousDispatcher; }
    }

    private sealed class FakeColorValues : IColorValuesSource
    {
        public global::Avalonia.Platform.PlatformColorValues Values = new() { ThemeVariant = global::Avalonia.Platform.PlatformThemeVariant.Light };

        public global::Avalonia.Platform.PlatformColorValues GetColorValues() => Values;

        public event EventHandler<global::Avalonia.Platform.PlatformColorValues>? ColorValuesChanged { add { } remove { } }
    }

    [AvaloniaFact]
    public void WithErrorStyling_s_brush_is_a_theme_token_so_the_element_s_own_brush_wins()
    {
        var form = new ValidationContext();
        form.Add("pin", "Four digits");
        var host = new TestHost(() => VStack(
            TextBox("a").WithErrorStyling(form, "pin", ShowWhen.Always),
            TextBox("b").BorderBrush(Brushes.Green).WithErrorStyling(form, "pin", ShowWhen.Always)));
        Show(host.Root);
        var boxes = host.All<AvTextBox>();
        var error = (ISolidColorBrush)ThemeRef.Resolve(ErrorStyling.ErrorBrushKey, boxes[0])!;
        Assert.Equal(error.Color, ((ISolidColorBrush)boxes[0].BorderBrush!).Color);
        Assert.Equal(Brushes.Green, boxes[1].BorderBrush);
        Assert.Equal(ErrorStyling.ErrorBorderThickness, boxes[1].BorderThickness);
    }

    [AvaloniaFact]
    public void Focus_moving_into_the_editor_s_own_drop_down_doesn_t_mark_the_field_touched()
    {
        // A picker's drop-down is a popup, outside the editor's visual tree, but still the editor's.
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return VStack(
                FormFieldDsl.FormField(CalendarDatePicker(null).Validate("date", null, Validate.Required()), "Date"),
                TextBox("elsewhere"));
        }));
        Show(host.Root);
        host.Flush();
        var picker = host.All<global::Avalonia.Controls.CalendarDatePicker>().Single();
        Assert.True(picker.GetVisualDescendants().OfType<AvTextBox>().First().Focus());
        picker.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        var popup = picker.GetVisualDescendants().OfType<global::Avalonia.Controls.Primitives.Popup>().Single();
        Assert.True(popup.IsOpen);
        var calendar = (Control)popup.Child!;
        Assert.False(picker.IsVisualAncestorOf(calendar));
        Assert.True(calendar.Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.False(context!.IsTouched("date"));

        picker.IsDropDownOpen = false;
        Assert.True(host.All<AvTextBox>().Single(b => b.Text == "elsewhere").Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.True(context.IsTouched("date"));
    }

    [AvaloniaFact]
    public void Focus_coming_back_to_the_editor_from_its_drop_down_doesn_t_mark_the_field_touched()
    {
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return VStack(
                FormFieldDsl.FormField(ComboBox(["Red", "Green"]).Validate("colour", null, Validate.Required()), "Colour"),
                TextBox("elsewhere"));
        }));
        Show(host.Root);
        host.Flush();
        var combo = host.All<global::Avalonia.Controls.ComboBox>().Single();
        Assert.True(combo.Focus());
        combo.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        var item = combo.ContainerFromIndex(0)!;
        Assert.True(item.Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.True(combo.Focus());
        combo.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(context!.IsTouched("colour"));

        Assert.True(host.All<AvTextBox>().Single(b => b.Text == "elsewhere").Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.True(context.IsTouched("colour"));
    }

    [AvaloniaFact]
    public void A_form_field_runs_its_editor_s_validators_once_a_render()
    {
        int runs = 0;
        Action? rerender = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (n, bump) = ctx.UseState(0);
            rerender = () => bump(n + 1);
            var counted = Validate.Must<string>(v => { runs++; return v.Length > 0; }, "Enter something");
            return FormFieldDsl.FormField(TextBox("").Validate("note", "", counted), $"Note {n}");
        }));
        Assert.Equal(1, runs);

        rerender!();
        host.Flush();
        Assert.Equal("Note 1", host.All<FormFieldPanel>().Single().Label.Text);
        Assert.Equal(2, runs);
    }

    [AvaloniaFact]
    public void A_form_field_takes_its_name_off_the_editor_when_its_label_goes()
    {
        bool labelled = true;
        var host = new TestHost(() => FormFieldDsl.FormField(TextBox("x"), labelled ? "Email" : null).Margin(labelled ? 0 : 1));
        var editor = host.All<AvTextBox>().Single();
        Assert.Equal("Email", AutomationProperties.GetName(editor));

        labelled = false;
        host.RenderUpdate();
        Assert.Same(editor, host.All<AvTextBox>().Single());
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(editor)));
    }

    [AvaloniaFact]
    public void A_form_field_takes_the_error_border_off_a_component_editor_it_replaces()
    {
        Action? swap = null;
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            var (first, setFirst) = ctx.UseState(true);
            swap = () => setFirst(false);
            Element editor = first
                ? Component(_ => TextBox("").Validate("code", "", Validate.Required()))
                : Component(_ => ComboBox(["a", "b"]));
            return FormFieldDsl.FormField(editor, "Code", fieldName: "code", showWhen: ShowWhen.Always);
        }));
        host.Flush();
        var replaced = host.All<AvTextBox>().Single();
        Assert.True(ValidationBindings.HasErrorBorder(replaced));

        swap!();
        host.Flush();
        Assert.Empty(host.All<AvTextBox>());
        Assert.False(ValidationBindings.HasErrorBorder(replaced));
    }

    [AvaloniaFact]
    public void A_form_field_validates_an_editor_built_outside_a_render()
    {
        var cached = TextBox("").Validate("city", "", Validate.Required());
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return FormFieldDsl.FormField(cached, "City");
        }));
        host.Flush();
        Assert.False(context!.IsValid());
        Assert.Contains("city", context.RegisteredFields);
    }

    [AvaloniaFact]
    public void An_unmounted_form_field_s_editor_no_longer_marks_its_field()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            ctx.UseValidationContext();
            return FormFieldDsl.FormField(TextBox("").Validate("street", "", Validate.Required()), "Street");
        }));
        var editor = host.All<AvTextBox>().Single();
        Assert.True(ValidationBindings.HasLiveTouchBinding(editor));

        host.Unmount();
        Assert.False(ValidationBindings.HasLiveTouchBinding(editor));
    }

    // ── ValidationVisualizer ─────────────────────────────────────────

    // A component with a context holding `messages` for "amount", and a visualizer built by `visualize` around a box.
    private static TestHost Visualized(Func<Element, ValidationVisualizerElement> visualize, Func<string[]> messages, Action<Action>? rerender = null)
        => new(() => Component(ctx =>
        {
            var v = ctx.UseValidationContext();
            var (n, bump) = ctx.UseState(0);
            rerender?.Invoke(() => bump(n + 1));
            v.Clear("amount");
            foreach (var m in messages()) v.Add("amount", m);
            return visualize(TextBox("12"));
        }));

    [AvaloniaFact]
    public void An_inline_visualizer_shows_the_messages_under_its_content_and_keeps_the_content_s_control()
    {
        string[] messages = ["Too big"];
        Action? rerender = null;
        var host = Visualized(box => box.ShowErrors(), () => messages, r => rerender = r);
        host.Flush();
        var panel = host.All<ValidationVisualizerPanel>().Single();
        var editor = panel.Content;
        Assert.Equal(["Too big"], panel.Below.Children.OfType<TextBlock>().Select(t => t.Text ?? ""));

        messages = ["Too big", "Not a whole number"];
        rerender!();
        host.Flush();
        Assert.Equal(["Too big • Not a whole number"], panel.Below.Children.OfType<TextBlock>().Select(t => t.Text ?? ""));
        Assert.Same(editor, panel.Content);

        messages = [];
        rerender!();
        host.Flush();
        Assert.False(panel.Below.IsVisible);
    }

    [AvaloniaFact]
    public void A_summary_visualizer_lists_the_messages_above_its_content_under_its_title()
    {
        var host = Visualized(box => ValidationVisualizerDsl.ValidationVisualizer(VisualizerStyle.Summary, box, title: "Fix these"),
            () => ["Too big", "Not a whole number"]);
        host.Flush();
        var panel = host.All<ValidationVisualizerPanel>().Single();
        Assert.Equal(["Fix these", "• Too big", "• Not a whole number"], panel.Above.Children.OfType<TextBlock>().Select(t => t.Text ?? ""));
    }

    [AvaloniaFact]
    public void An_info_bar_visualizer_shows_a_card_titled_by_the_highest_severity()
    {
        var host = Visualized(box => ValidationVisualizerDsl.ValidationVisualizer(VisualizerStyle.InfoBar, box), () => ["Too big"]);
        host.Flush();
        var panel = host.All<ValidationVisualizerPanel>().Single();
        var card = Assert.IsType<Border>(Assert.Single(panel.Above.Children));
        var texts = ((StackPanel)card.Child!).Children.OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
        Assert.Equal(["Errors", "Too big"], texts);
    }

    [AvaloniaFact]
    public void A_custom_visualizer_s_element_is_reconciled_in_place()
    {
        string[] messages = ["Too big"];
        Action? rerender = null;
        var host = Visualized(box => ValidationVisualizerDsl.ValidationVisualizer(caught => TextBlock($"{caught.Count} problem(s)"), box),
            () => messages, r => rerender = r);
        Show(host.Root); // the logical tree's events need a root
        host.Flush();
        var panel = host.All<ValidationVisualizerPanel>().Single();
        var shown = Assert.IsType<TextBlock>(panel.Custom);
        Assert.Equal("1 problem(s)", shown.Text);

        int detached = 0;
        shown.DetachedFromLogicalTree += (_, _) => detached++;
        messages = ["Too big", "Odd"];
        rerender!();
        host.Flush();
        Assert.Same(shown, panel.Custom);
        Assert.Equal("2 problem(s)", shown.Text);
        Assert.Equal(0, detached); // kept in its place, so it keeps the focus
    }

    // ── ValidationRule ───────────────────────────────────────────────

    [AvaloniaFact]
    public void A_rule_adds_its_message_while_its_predicate_fails_and_withdraws_it_when_it_leaves_the_tree()
    {
        int total = 120;
        bool ruleShown = true;
        Action? rerender = null;
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            var (n, bump) = ctx.UseState(0);
            rerender = () => bump(n + 1);
            return VStack(
                TextBlock("form"),
                ruleShown ? ValidationRuleDsl.ValidationRule(() => total <= 100, "The total is over 100", "total") : Empty());
        }));
        host.Flush();
        Assert.Equal(["The total is over 100"], context!.GetMessages("total").Select(m => m.Text));

        total = 80;
        rerender!();
        host.Flush();
        Assert.Empty(context.GetMessages("total"));

        total = 150;
        rerender!();
        host.Flush();
        Assert.Single(context.GetMessages("total"));

        ruleShown = false;
        rerender!();
        host.Flush();
        Assert.Empty(context.GetMessages("total"));
    }

    [AvaloniaFact]
    public void An_async_rule_runs_its_async_predicate()
    {
        var answer = new TaskCompletionSource<bool>();
        ValidationContext? context = null;
        var host = new TestHost(() => Component(ctx =>
        {
            context = ctx.UseValidationContext();
            return ValidationRuleDsl.ValidationRuleAsync(() => answer.Task, "That name is taken", "user");
        }));
        host.Flush();
        Assert.Empty(context!.GetMessages("user"));

        answer.SetResult(false);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["That name is taken"], context.GetMessages("user").Select(m => m.Text));
    }

    // ── Immediate ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Immediate_changes_nothing_as_a_numeric_up_down_reports_each_keystroke_that_parses()
    {
        // Upstream's .Immediate() makes WinUI's NumberBox report while typing, not only when the focus leaves it.
        // Avalonia's NumericUpDown already does, with or without it.
        foreach (bool immediate in new[] { false, true })
        {
            var reported = new List<double>();
            var host = new TestHost(() =>
            {
                var box = NumericUpDown(1, reported.Add);
                return immediate ? box.Immediate() : box;
            });
            var window = Show(host.Root);
            var text = host.Root.GetVisualDescendants().OfType<AvTextBox>().Single();
            Assert.True(text.Focus());
            text.SelectAll();
            window.KeyTextInput("7");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([7.0], reported);
            Assert.True(text.IsFocused);
        }
    }
}

/// <summary>
/// A host's root render in a frame of the validation render scope (#320). A host sets the process's UI dispatcher, so
/// this runs in the globals collection and puts it back.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class ValidationHostTests
{
    [AvaloniaFact]
    public void A_host_s_root_render_shares_its_context_with_the_components_below()
    {
        var previousDispatcher = IsotopeApp.UIDispatcher;
        ValidationContext? made = null, read = null;
        var host = new IsotopeHostControl(ctx =>
        {
            made = ctx.UseValidationContext();
            return Component(child =>
            {
                read = child.UseContext(ValidationContexts.Current);
                return TextBlock("child");
            });
        });
        var window = new Window { Content = host };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(made);
            Assert.Same(made, read);
        }
        finally
        {
            host.Dispose();
            window.Close();
            Dispatcher.UIThread.RunJobs();
            IsotopeApp.UIDispatcher = previousDispatcher;
        }
    }

    [AvaloniaFact]
    public void A_root_render_that_fails_withdraws_what_it_validated()
    {
        // The failed render reaches no control to take its verdict, and the host shows its fallback without rendering
        // again: as upstream's, the host withdraws the claim at once.
        var previousDispatcher = IsotopeApp.UIDispatcher;
        ValidationContext? form = null;
        var host = new IsotopeHostControl(ctx =>
        {
            form = ctx.UseValidationContext();
            _ = TextBox("").Validate("name", "", Validate.Required());
            throw new InvalidOperationException("the root failed");
        });
        var window = new Window { Content = host };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(form);
            Assert.True(form!.IsValid());
        }
        finally
        {
            host.Dispose();
            window.Close();
            Dispatcher.UIThread.RunJobs();
            IsotopeApp.UIDispatcher = previousDispatcher;
        }
    }
}
