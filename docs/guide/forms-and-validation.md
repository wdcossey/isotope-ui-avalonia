# Forms and validation

Isotope's forms are Reactor's (#201): a `ValidationContext` holds each field's messages, an element's
`.Validate(...)` runs its validators while its component renders, and three elements show the result: `FormField`,
the visualizers (`.ShowErrors()`) and `ValidationRule`. The engine is upstream's, vendored (#319); its controls are
Avalonia's (#320). The code blocks on this page are regions of the test project, and `ValidationExampleTests` runs
them.

The elements are in `Isotope.UI.Controls.Validation`: `FormFieldDsl.FormField(...)`,
`ValidationVisualizerDsl.ValidationVisualizer(...)`, `ValidationRuleDsl.ValidationRule(...)` and the built-in
validators of `Validate`, or `using static` each class for the short names.

## A form

<!-- snippet: sign-up-form -->
```csharp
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
```

- **`ctx.UseValidationContext()`** gives the component a context, and shares it with every component below (they read
  it with `ctx.UseContext(ValidationContexts.Current)`, or call the hook themselves and get the same one). A component
  re-renders when its context changes.
- **`.Validate(field, value, validators…)`** runs the validators while the component renders, so the same render can
  read `form.IsValid()`. The verdict belongs to the control the element mounts: when that control leaves the tree, the
  field's messages go with it. So in a list that realises its rows as they scroll into view, a row's verdict counts
  only while the row is shown ([known issues](../known-issues.md)).
- **`FormField(editor, label, required, description)`** shows the label (with ` *` when it's required), the editor, and
  under it the description, or the field's first message in the error brush. The label names the editor for a screen
  reader.
- **When an error shows** is the field's `showWhen`: `WhenTouched` (the default) once the focus has left its editor (a
  picker's own drop-down counts as the editor), or once `form.MarkAllTouched()` has been called, which also counts as a
  submit; `Always`; `WhenDirty` once the context counts the field as changed (`SetInitialValue` and
  `NotifyValueChanged`); `AfterFirstSubmit`; or `Never`.

While an error shows, the editor's border is 2 px wide in the severity's brush (the `SystemFillColorCritical`,
`Caution` and `SolidNeutral` tokens). The border is written above the editor's own, so it wins over the editor's
member, modifier or setter, and when the error goes, the editor's own border comes back
([What wins](what-wins.md#smaller-ones)). Only a templated control (a text box, a combo box, a numeric up-down…) has a
border to show it.

### Avalonia's look instead

To show a form field's messages the way Avalonia shows a binding's errors, set
`ValidationDisplay.UseDataValidationErrors = true` once at startup (`using Isotope.UI.Controls.Validation;`). A field
then gives its errors to its editor through Avalonia's `DataValidationErrors` while they should show (the same
`showWhen`), all of them in order, and takes them off when they go. The editor's theme shows them: in the Fluent theme,
a text box, combo box, numeric up-down, the date and time pickers, an auto-complete box and a slider show the message
under the editor. The field writes no border of its own then, and under the editor it shows its description, or its
warnings and info when it has some, so an error isn't shown twice.

Only errors go to the editor: Avalonia's errors have no severity, so a field's warnings and info stay as text under it,
in place of the description and in their severity's brush, as in Reactor's look. A field with both shows the error in
the editor and the warning under it.

An editor whose template has no `DataValidationErrors` keeps all its messages as text under the field, as in Reactor's
look (without the border): in the Fluent theme a check box, toggle switch, radio button, list box or button, a control
with a template of its own that has none, a control whose content holds the input (a text box in an expander: that text
box's `DataValidationErrors` shows its own errors, not the expander's), or a panel a component wraps its editor in. The
field looks at the editor's template once it is applied, so until then (an editor mounted before its window shows it)
the message is under the field, and it moves into the editor once the template turns out to show it. Such an editor
still gets the errors, so its `:error` pseudo-class is there for an app style.

While the field's errors show, they replace any errors the editor has, on each render. When they go, the field takes off
only its own: errors the app set on the editor since stay. If something clears the field's errors while they should
show, the next render gives them again. An error converter on the editor (`DataValidationErrors.ErrorConverter`) should
return values that compare equal for equal errors, such as strings, so the field still knows its errors once converted.

## A rule across fields

<!-- snippet: validation-rule -->
```csharp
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
```

A `ValidationRule(predicate, message, field)` puts its message on the field while the predicate is false, evaluated each
time its component renders, and takes it off when it leaves the tree. `ValidationRuleAsync(asyncPredicate, …)` runs an async
predicate; each render's run replaces the one before, and a rule that leaves the tree cancels its own.

## Showing errors elsewhere

<!-- snippet: show-errors -->
```csharp
public static Element Quantity(RenderContext ctx)
{
    ctx.UseValidationContext();
    var (count, setCount) = ctx.UseState(1.0);
    return NumericUpDown(count, setCount)
        .Validate("count", count, Validate.Range(1, 10, "Order between 1 and 10"))
        .ShowErrors();
}
```

`.ShowErrors()` shows the context's messages under an element, joined with ` • `. `ValidationVisualizer(style, content)`
gives the other styles, with an optional severity filter and `showWhen`:

| Style | What it shows |
|---|---|
| `Inline` | The messages under the content, in the error brush (what `.ShowErrors()` gives). |
| `Summary` | The title, then a line for each message in its severity's brush, above the content. |
| `InfoBar` | A card above the content, in the highest severity's background, with the title (`Errors` or `Warnings` when none is given) and the messages. |
| `Custom` | The element your function builds from the messages, above the content. |

The content keeps its control while the messages change, so a text box being typed in keeps the focus.

## Validators

`Validate.Required`, `MinLength`, `MaxLength`, `Range`, `Match` (a regular expression), `Email`, `Url`, `Must` (a
predicate), `MustBeTrue` and `EqualTo`, each with an optional message; an `IValidator` of your own works the same.
Async validators attached with `.ValidateAsync(field, value, asyncValidators…)` aren't run while rendering, as in
Reactor: run them from an effect with `ValidationReconciler.ValidateFieldAsync`, which drops a result a newer value has
replaced.

## What differs from Reactor

- The error border is taken off when the error goes, so the editor's own border comes back; Reactor clears the border,
  the editor's own with it.
- A visualizer keeps its content's control across renders; Reactor's builds the whole visualizer again on every render.
- The `InfoBar` style is a card: Avalonia has no InfoBar.
- `.Immediate()` changes nothing: Avalonia's `NumericUpDown` already reports each keystroke that parses, where WinUI's
  NumberBox waits for the focus to leave it.
- `ValidationDisplay.UseDataValidationErrors` is Isotope's: it shows the messages Avalonia's way (above).
- `FormField(FieldDescriptor, …)` waits for the PropertyGrid, and there is no masked text box yet
  ([known issues](../known-issues.md)).
