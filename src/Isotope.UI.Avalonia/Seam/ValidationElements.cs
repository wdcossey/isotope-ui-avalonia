using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Controls.Validation;
using Isotope.UI.Core.V1Protocol;

namespace Isotope.UI.Core;

// The controls of Reactor's validation elements (#320), our own version (tier 3) of upstream's CompositeLifecycle and
// CompositeHandlers (FormField, ValidationVisualizer, ValidationRule), which build WinUI controls: the same layout and
// look, from Isotope's theme tokens, in Avalonia's controls. The records, the context and the rules are upstream's
// (Controls/Validation, vendored by #319). Two differences from upstream, both in docs/guide/forms-and-validation.md:
// a form field's error border is written above the control's own (BindingPriority.Animation) and taken off again, so the
// control's own border comes back, where upstream writes it as the local value and clears it; and a visualizer keeps its
// content's control across renders, where upstream's mounts the whole visualizer again on every update.

/// <summary>Registers the handlers of upstream's validation records, which have no static constructor of ours.</summary>
internal static class ValidationHandlers
{
    static ValidationHandlers()
    {
        ControlRegistry.Register<FormFieldElement, FormFieldPanel>(static () => new FormFieldHandler());
        ControlRegistry.Register<ValidationVisualizerElement, ValidationVisualizerPanel>(static () => new ValidationVisualizerHandler());
        ControlRegistry.Register<ValidationRuleElement, ValidationRulePlaceholder>(static () => new ValidationRuleHandler());
    }

    /// <summary>Runs the registrations once (the static constructor).</summary>
    internal static void EnsureRegistered() { }
}

// ════════════════════════════════════════════════════════════════════
//  The controls
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// A form field's control, as upstream's: a vertical stack of three, the label (hidden when there is none), the editor,
/// and the description or the error under it (hidden when there is neither).
/// </summary>
internal sealed class FormFieldPanel : StackPanel
{
    internal readonly TextBlock Label = new() { FontSize = 13, FontWeight = FontWeight.SemiBold };
    internal readonly TextBlock Description = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };

    /// <summary>The editor's control, or null when the content renders nothing.</summary>
    internal Control? Editor;

    /// <summary>The verdict the editor's attached validators gave, when this field ran them.</summary>
    internal readonly ValidationBindings.AttachedBinding Attached = new();

    /// <summary>The touch binding of the editor this field watches.</summary>
    internal ValidationBindings.TouchBinding? Touch;

    /// <summary>The automation name this field gave its editor, which it may replace.</summary>
    internal string? NameWritten;

    // What the description shows, kept from the last render, so a check of the editor's template after it (#331) can
    // show it again: the editor's own control, the context, the field, the description and when messages show.
    internal Control? EditorNative;
    internal ValidationContext? DescriptionContext;
    internal string? DescriptionField;
    internal string? DescriptionText;
    internal ShowWhen DescriptionShowWhen;

    public FormFieldPanel()
    {
        Orientation = Orientation.Vertical;
        Spacing = 4;
        Children.Add(Label);
        Children.Add(new Panel { IsVisible = false });
        Children.Add(Description);
    }

    /// <summary>Puts <paramref name="editor"/> in the middle slot (a hidden placeholder for none).</summary>
    internal void SetEditor(Control? editor)
    {
        if (ReferenceEquals(Editor, editor) && editor is not null) return;
        Editor = editor;
        Children[1] = editor ?? new Panel { IsVisible = false };
    }
}

/// <summary>
/// A validation visualizer's control: what it shows above its content (its style's messages, or a custom visualizer's
/// control in a slot of its own), the content, and what it shows below. The content and the custom control keep their
/// controls across renders (they aren't taken out of the tree when the messages change, so they keep the focus).
/// </summary>
internal sealed class ValidationVisualizerPanel : StackPanel
{
    internal readonly StackPanel Above = new() { Orientation = Orientation.Vertical, Spacing = 4, IsVisible = false };
    internal readonly Decorator CustomSlot = new() { IsVisible = false };
    internal readonly StackPanel Below = new() { Orientation = Orientation.Vertical, Spacing = 4, IsVisible = false };

    /// <summary>The content's control, or null when the content renders nothing.</summary>
    internal Control? Content;

    /// <summary>A custom visualizer's element and control while it shows.</summary>
    internal Element? CustomElement;
    internal Control? Custom;

    public ValidationVisualizerPanel()
    {
        Orientation = Orientation.Vertical;
        Spacing = 4;
        Children.Add(Above);
        Children.Add(CustomSlot);
        Children.Add(new Panel { IsVisible = false });
        Children.Add(Below);
    }

    internal void SetContent(Control? content)
    {
        if (ReferenceEquals(Content, content) && content is not null) return;
        Content = content;
        Children[2] = content ?? new Panel { IsVisible = false };
    }

    // The custom visualizer's control stays in its slot while it is the same control, so it keeps the focus.
    internal void SetCustom(Control? custom)
    {
        if (!ReferenceEquals(CustomSlot.Child, custom)) CustomSlot.Child = custom;
        CustomSlot.IsVisible = custom is not null;
    }
}

/// <summary>
/// A validation rule's control: nothing on screen, as upstream's collapsed placeholder. It is the rule's identity across
/// renders, so it names the rule as the producer of its message.
/// </summary>
internal sealed class ValidationRulePlaceholder : Control
{
    internal readonly ValidationBindings.RuleBinding Binding = ValidationBindings.RuleBinding.Create();

    public ValidationRulePlaceholder() => IsVisible = false;
}

// ════════════════════════════════════════════════════════════════════
//  The handlers
// ════════════════════════════════════════════════════════════════════

internal sealed class FormFieldHandler : IElementHandler<FormFieldElement, FormFieldPanel>
{
    public FormFieldPanel Mount(MountContext ctx, FormFieldElement element)
    {
        var panel = new FormFieldPanel();
        var valCtx = ApplyAttachedValidation(ctx.Reconciler, panel, element);
        Apply(ctx.Reconciler, panel, element, valCtx, ctx.Reconciler.Mount(element.Content, ctx.RequestRerender), outgoingNative: null);
        return panel;
    }

    public void Update(UpdateContext ctx, FormFieldElement oldEl, FormFieldElement newEl, FormFieldPanel panel)
    {
        var r = ctx.Reconciler;
        var valCtx = ApplyAttachedValidation(r, panel, newEl);
        var outgoing = panel.Editor;
        // Resolved before the editor can be unmounted: a component's wrapper stops being one once it is.
        var outgoingNative = outgoing is null ? null : r.NativeControlOf(outgoing);
        Control? editor;
        if (outgoing is not null && r.CanUpdate(oldEl.Content, newEl.Content))
        {
            // Patched in place, as upstream's: the editor keeps its caret and the focus.
            var replacement = r.UpdateChildTracked(oldEl.Content, newEl.Content, outgoing, ctx.RequestRerender, out var unmountedByUpdate);
            if (replacement is not null && !unmountedByUpdate) r.UnmountChild(outgoing);
            editor = replacement ?? outgoing;
        }
        else
        {
            if (outgoing is not null) r.UnmountChild(outgoing);
            editor = r.Mount(newEl.Content, ctx.RequestRerender);
        }
        Apply(r, panel, newEl, valCtx, editor, outgoingNative);
    }

    public void Unmount(UnmountContext ctx, FormFieldPanel panel)
    {
        // As upstream's: the editor stops marking the field touched, and the verdict this field gave is withdrawn.
        ValidationBindings.ReleaseTouch(panel);
        panel.Attached.Reset();
        if (panel.Editor is { } editor)
        {
            var native = ctx.Reconciler.NativeControlOf(editor);
            ValidationBindings.ClearEditorErrors(native);
            ValidationBindings.UnwatchTemplate(native, panel);
            panel.EditorNative = null;
            ctx.Reconciler.UnmountChild(editor);
        }
    }

    // As upstream's, before the content is mounted or updated: the render's claim is still there, so the validators run
    // once (the editor takes the claim when it is reconciled), and only an editor built outside a render is run here.
    private static ValidationContext? ApplyAttachedValidation(Reconciler r, FormFieldPanel panel, FormFieldElement ff)
    {
        var valCtx = r.ReadContext(ValidationContexts.Current);
        ValidationBindings.ApplyAttachedValidation(panel.Attached, valCtx, ff.Content.GetAttached<ValidationAttached>());
        return valCtx;
    }

    // Upstream's MountFormField and UpdateFormField after the content: the label, the editor's name, error border and
    // touch binding, and the description or error.
    private static void Apply(Reconciler r, FormFieldPanel panel, FormFieldElement ff, ValidationContext? valCtx, Control? editor,
        Control? outgoingNative)
    {
        var fieldName = FormFieldHelpers.ResolveFieldName(ff.FieldName, ff.Content);

        var label = FormFieldHelpers.GetDisplayLabel(ff.Label, ff.Required);
        panel.Label.Text = label;
        panel.Label.IsVisible = label.Length > 0;

        Control? native = editor is null ? null : r.NativeControlOf(editor);
        // A displaced editor stops marking the field and loses the error border and the name this field gave it (it may
        // be kept by a cache or a page).
        if (outgoingNative is not null && !ReferenceEquals(outgoingNative, native))
        {
            ValidationBindings.ClearTouch(outgoingNative);
            ValidationBindings.ClearEditorErrors(outgoingNative);
            ValidationBindings.UnwatchTemplate(outgoingNative, panel);
            ClearAutomationName(panel, outgoingNative);
        }
        panel.SetEditor(editor);

        if (native is not null)
        {
            ApplyAutomationName(panel, native, ff.Label);
            ValidationBindings.ApplyEditorErrors(native, valCtx, fieldName, ff.ShowWhen);
            ValidationBindings.WireTouchedOnBlur(panel, native, valCtx, fieldName);
        }
        else
        {
            ValidationBindings.ReleaseTouch(panel);
        }

        panel.EditorNative = native;
        panel.DescriptionContext = valCtx;
        panel.DescriptionField = fieldName;
        panel.DescriptionText = ff.Description;
        panel.DescriptionShowWhen = ff.ShowWhen;
        ShowDescription(panel);
    }

    /// <summary>
    /// The description or the field's messages under the editor. Through DataValidationErrors (#321), an editor whose
    /// template shows them gets the errors, so only the description and the warnings and info stay here (#331); an
    /// editor whose template doesn't, or isn't known yet, leaves them all here.
    /// </summary>
    internal static void ShowDescription(FormFieldPanel panel)
    {
        var inEditor = panel.EditorNative is { } native && ValidationDisplay.UseDataValidationErrors
            && ValidationBindings.EditorShowsDataErrors(native, panel);
        ApplyDescription(panel.Description, panel.DescriptionContext, panel.DescriptionField, panel.DescriptionText,
            panel.DescriptionShowWhen, exceptErrors: inEditor);
    }

    // As upstream's, the label names the editor for a screen reader; a name the editor has of its own stays, and the name
    // goes when the label does.
    private static void ApplyAutomationName(FormFieldPanel panel, Control native, string? label)
    {
        var name = FormFieldHelpers.GetAutomationName(label);
        if (name is null)
        {
            ClearAutomationName(panel, native);
            return;
        }
        var current = AutomationProperties.GetName(native);
        if (!string.IsNullOrEmpty(current) && !string.Equals(current, panel.NameWritten, StringComparison.Ordinal)) return;
        AutomationProperties.SetName(native, name);
        panel.NameWritten = name;
    }

    private static void ClearAutomationName(FormFieldPanel panel, Control native)
    {
        if (panel.NameWritten is { } written && string.Equals(AutomationProperties.GetName(native), written, StringComparison.Ordinal))
            native.ClearValue(AutomationProperties.NameProperty);
        panel.NameWritten = null;
    }

    private static void ApplyDescription(TextBlock description, ValidationContext? valCtx, string? fieldName, string? text, ShowWhen showWhen,
        bool exceptErrors)
    {
        Severity? severity = null;
        var (shown, isError) = exceptErrors
            ? DescriptionOrOtherMessages(valCtx, fieldName, text, showWhen, out severity)
            : FormFieldHelpers.GetDescriptionOrError(valCtx, fieldName, text, showWhen, valCtx?.SubmitAttempted ?? false);
        if (shown is null)
        {
            description.Text = "";
            description.IsVisible = false;
            return;
        }
        description.Text = shown;
        description.IsVisible = true;
        // The error's brush is a theme token, so it follows the theme the field is shown in (#320); warnings and info left
        // under the field while the editor shows the errors take their severity's, with no border to tell them (#331).
        var brush = !isError ? null
            : severity is { } other ? ValidationBindings.Tokens(("Foreground", ErrorStyling.GetBrushKey(other)))
            : ValidationBindings.ErrorForeground;
        Reconciler.ApplyThemeBindings(description, brush, BindingPriority.LocalValue);
        description.Opacity = isError ? 1.0 : 0.6;
    }

    // As FormFieldHelpers.GetDescriptionOrError, with the errors left out (the editor shows those, #331), and the highest
    // severity of the rest.
    private static (string? Text, bool IsError) DescriptionOrOtherMessages(ValidationContext? valCtx, string? fieldName, string? text,
        ShowWhen showWhen, out Severity? severity)
    {
        severity = null;
        if (valCtx is null || fieldName is null || !ErrorStyling.ShouldShowErrors(valCtx, fieldName, showWhen, valCtx.SubmitAttempted))
            return (text, false);
        var others = valCtx.GetMessages(fieldName).Where(m => m.Severity != Severity.Error).ToList();
        if (others.Count > 0) severity = others.Any(m => m.Severity == Severity.Warning) ? Severity.Warning : Severity.Info;
        return others.Count switch
        {
            0 => (text, false),
            1 => (others[0].Text, true),
            _ => (string.Join(" • ", others.Select(m => m.Text)), true),
        };
    }
}

internal sealed class ValidationVisualizerHandler : IElementHandler<ValidationVisualizerElement, ValidationVisualizerPanel>
{
    public ValidationVisualizerPanel Mount(MountContext ctx, ValidationVisualizerElement element)
    {
        var panel = new ValidationVisualizerPanel();
        panel.SetContent(ctx.Reconciler.Mount(element.Content, ctx.RequestRerender));
        Show(ctx.Reconciler, panel, element, ctx.RequestRerender);
        return panel;
    }

    public void Update(UpdateContext ctx, ValidationVisualizerElement oldEl, ValidationVisualizerElement newEl, ValidationVisualizerPanel panel)
    {
        var r = ctx.Reconciler;
        if (panel.Content is { } existing && r.CanUpdate(oldEl.Content, newEl.Content))
        {
            var replacement = r.UpdateChildTracked(oldEl.Content, newEl.Content, existing, ctx.RequestRerender, out var unmountedByUpdate);
            if (replacement is not null && !unmountedByUpdate) r.UnmountChild(existing);
            panel.SetContent(replacement ?? existing);
        }
        else
        {
            if (panel.Content is { } old) r.UnmountChild(old);
            panel.SetContent(r.Mount(newEl.Content, ctx.RequestRerender));
        }
        Show(r, panel, newEl, ctx.RequestRerender);
    }

    public void Unmount(UnmountContext ctx, ValidationVisualizerPanel panel)
    {
        if (panel.Custom is { } custom) ctx.Reconciler.UnmountChild(custom);
        if (panel.Content is { } content) ctx.Reconciler.UnmountChild(content);
    }

    // Upstream's MountValidationVisualizer: the messages the visualizer catches, shown in its style when they should be.
    private static void Show(Reconciler r, ValidationVisualizerPanel panel, ValidationVisualizerElement vv, Action requestRerender)
    {
        var valCtx = r.ReadContext(ValidationContexts.Current);
        var all = valCtx?.GetAllMessages() ?? (IReadOnlyList<ValidationMessage>)[];
        var (caught, _) = ErrorBubbling.FilterMessages(all, vv.SeverityFilter);
        bool display = ErrorBubbling.ShouldDisplay(caught, vv.ShowWhen, valCtx, valCtx?.SubmitAttempted ?? false);

        // A custom visualizer's element is reconciled in place while it shows.
        Element? customElement = vv.Style == VisualizerStyle.Custom && display && vv.CustomRender is not null ? vv.CustomRender(caught) : null;
        Control? custom = null;
        if (customElement is not null && panel.Custom is { } held && panel.CustomElement is { } heldElement && r.CanUpdate(heldElement, customElement))
        {
            var replacement = r.UpdateChildTracked(heldElement, customElement, held, requestRerender, out var unmountedByUpdate);
            if (replacement is not null && !unmountedByUpdate) r.UnmountChild(held);
            custom = replacement ?? held;
        }
        else
        {
            if (panel.Custom is { } old) r.UnmountChild(old);
            if (customElement is not null) custom = r.Mount(customElement, requestRerender);
        }
        panel.Above.Children.Clear();
        panel.Below.Children.Clear();
        panel.Custom = custom;
        panel.CustomElement = custom is null ? null : customElement;
        panel.SetCustom(custom);

        if (display && caught.Count > 0)
        {
            switch (vv.Style)
            {
                case VisualizerStyle.InfoBar:
                    panel.Above.Children.Add(InfoBar(caught, vv.Title));
                    break;
                case VisualizerStyle.Summary:
                    if (vv.Title is not null)
                        panel.Above.Children.Add(new TextBlock { Text = vv.Title, FontSize = 13, FontWeight = FontWeight.SemiBold });
                    foreach (var message in caught)
                    {
                        var bullet = new TextBlock { Text = $"• {message.Text}", FontSize = 12, TextWrapping = TextWrapping.Wrap };
                        Reconciler.ApplyThemeBindings(bullet, ValidationBindings.Tokens(("Foreground", ErrorStyling.GetBrushKey(message.Severity))), BindingPriority.LocalValue);
                        panel.Above.Children.Add(bullet);
                    }
                    break;
                case VisualizerStyle.Inline:
                    var inline = new TextBlock
                    {
                        Text = string.Join(" • ", caught.Select(m => m.Text)),
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                    };
                    Reconciler.ApplyThemeBindings(inline, ValidationBindings.ErrorForeground, BindingPriority.LocalValue);
                    panel.Below.Children.Add(inline);
                    break;
            }
        }
        panel.Above.IsVisible = panel.Above.Children.Count > 0;
        panel.Below.IsVisible = panel.Below.Children.Count > 0;
    }

    // Upstream shows a WinUI InfoBar, open and not closable. Avalonia has none: a card in the severity's background, with
    // the title and the messages, one a line, as the InfoBar's.
    private static Border InfoBar(IReadOnlyList<ValidationMessage> caught, string? title)
    {
        var severity = ErrorBubbling.HighestSeverity(caught);
        var (background, foreground) = severity switch
        {
            Severity.Error => ("SystemFillColorCriticalBackgroundBrush", "SystemFillColorCriticalBrush"),
            Severity.Warning => ("SystemFillColorCautionBackgroundBrush", "SystemFillColorCautionBrush"),
            _ => ("SystemFillColorAttentionBackgroundBrush", "SystemFillColorAttentionBrush"),
        };
        var heading = new TextBlock
        {
            Text = title ?? (severity == Severity.Error ? "Errors" : "Warnings"),
            FontWeight = FontWeight.SemiBold,
        };
        Reconciler.ApplyThemeBindings(heading, ValidationBindings.Tokens(("Foreground", foreground)), BindingPriority.LocalValue);
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 8),
            Child = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Spacing = 2,
                Children =
                {
                    heading,
                    new TextBlock { Text = string.Join("\n", caught.Select(m => m.Text)), TextWrapping = TextWrapping.Wrap },
                },
            },
        };
        Reconciler.ApplyThemeBindings(card, ValidationBindings.Tokens(("Background", background), ("BorderBrush", "CardStrokeColorDefaultBrush")), BindingPriority.LocalValue);
        return card;
    }
}

internal sealed class ValidationRuleHandler : IElementHandler<ValidationRuleElement, ValidationRulePlaceholder>
{
    public ValidationRulePlaceholder Mount(MountContext ctx, ValidationRuleElement element)
    {
        var placeholder = new ValidationRulePlaceholder();
        ValidationBindings.ApplyRule(placeholder.Binding, element, ctx.Reconciler.ReadContext(ValidationContexts.Current));
        return placeholder;
    }

    public void Update(UpdateContext ctx, ValidationRuleElement oldEl, ValidationRuleElement newEl, ValidationRulePlaceholder control)
        => ValidationBindings.ApplyRule(control.Binding, newEl, ctx.Reconciler.ReadContext(ValidationContexts.Current));

    // As upstream's: a rule that leaves the tree withdraws its message, or the form stays invalid with nothing to show why.
    public void Unmount(UnmountContext ctx, ValidationRulePlaceholder control) => control.Binding.Reset();
}

// ════════════════════════════════════════════════════════════════════
//  The bindings (upstream's CompositeLifecycle)
// ════════════════════════════════════════════════════════════════════

internal static class ValidationBindings
{
    /// <summary>The error's text brush, as a theme token, so it follows the theme the text is shown in.</summary>
    internal static readonly IReadOnlyDictionary<string, ThemeRef> ErrorForeground = Tokens(("Foreground", ErrorStyling.ErrorBrushKey));

    /// <summary>Theme tokens by property name, for <c>Reconciler.ApplyThemeBindings</c>.</summary>
    internal static IReadOnlyDictionary<string, ThemeRef> Tokens(params (string Property, string Key)[] tokens)
    {
        var bindings = new Dictionary<string, ThemeRef>(StringComparer.Ordinal);
        foreach (var (property, key) in tokens) bindings[property] = new ThemeRef(key);
        return bindings;
    }

    // ── A .Validate(...) verdict and its control ─────────────────────

    /// <summary>
    /// The (context, field) whose synchronous verdict a control's attached validators produced, so it can be withdrawn
    /// when it moves (upstream's AttachedValidationBinding).
    /// </summary>
    internal sealed class AttachedBinding
    {
        private ValidationContext? _context;
        private string? _field;
        private long _stamp;

        /// <summary>Whether a verdict is recorded (tests).</summary>
        internal bool Holds => _context is not null;

        internal void Reset()
        {
            if (_context is { } ctx && _field is { } field)
                ctx.RetireProducer(field, ValidationContext.SyncProducer, _stamp);
            _context = null;
            _field = null;
            _stamp = 0;
        }

        /// <summary>Withdraws the recorded verdict unless <paramref name="nextField"/> under <paramref name="nextCtx"/> re-installs it.</summary>
        internal void WithdrawIfMoved(ValidationContext? nextCtx, string? nextField)
        {
            if (_context is null || _field is null) return;
            if (ReferenceEquals(_context, nextCtx) && string.Equals(_field, nextField, StringComparison.Ordinal)) return;
            Reset();
        }

        internal void Record(ValidationContext ctx, string field)
        {
            _context = ctx;
            _field = field;
            _stamp = ctx.GetProducerStamp(field, ValidationContext.SyncProducer);
        }

        /// <summary>Takes over the render-time write's claim, whose context and stamp describe what it installed.</summary>
        internal void Adopt(ValidationContext ctx, string field, long stamp)
        {
            _context = ctx;
            _field = field;
            _stamp = stamp;
        }
    }

    /// <summary>
    /// Ties a <c>.Validate(field, value, …)</c> verdict to the control it produced (upstream's
    /// TrackElementValidation): the render installed it, the control takes the claim, and the verdict is withdrawn when the
    /// field moves, the attachment stops producing, or the control unmounts. Called on every mount and update of an
    /// element whose validation attachment, old or new, isn't null. The same attachment as the last render's with no claim
    /// is an element reused without rendering it again (a memo's, or a skipped one): its verdict stands, unlike
    /// upstream's update arm, which withdraws it.
    /// </summary>
    /// <remarks>
    /// Two cases have no claim to take where a render did judge the attachment, and are judged here against the context
    /// above: an attachment a control held before, mounted again without a render (a memo's element moved or remounted),
    /// and a list row mounted when its container is realised, after the render's pass retired its claim. A realised row
    /// is judged whether or not a render built it (a row built outside one, in a handler or a cache, is judged too, as
    /// nothing tells the two apart there). Any other attachment no render judged (an element built outside one) stays
    /// declarative, as upstream's.
    /// </remarks>
    internal static void TrackElementValidation(UIElement control, ValidationAttached? attached, ValidationAttached? previous,
        int slot, Reconciler reconciler, bool realizing)
    {
        ValidationRenderScope.Ownership owned = default;
        bool claimed = attached is not null && ValidationRenderScope.TryTakeOwnership(attached, out owned);
        if (!claimed && attached is not null && ReferenceEquals(attached, previous)) return;
        var held = BindingOf(control, slot);
        if (!claimed && attached is not null && held is null && Produces(attached)
            && (realizing || s_adopted.TryGetValue(attached, out _))
            && reconciler.ReadContext(ValidationContexts.Current) is { } context)
        {
            ValidationReconciler.ValidateAttached(context, attached, attached.Value);
            var fresh = CreateBinding(control, slot);
            fresh.Record(context, attached.FieldName);
            s_adopted.AddOrUpdate(attached, s_marker);
            return;
        }
        var binding = claimed ? held ?? CreateBinding(control, slot) : held;
        if (binding is null) return;
        binding.WithdrawIfMoved(claimed ? owned.Context : null, claimed ? attached!.FieldName : null);
        if (claimed)
        {
            binding.Adopt(owned.Context, attached!.FieldName, owned.Stamp);
            ValidationRenderScope.MarkAdopted(owned.Context, attached.FieldName);
            s_adopted.AddOrUpdate(attached!, s_marker);
        }
    }

    /// <summary>
    /// Which of a control's verdicts: 0 for its element's own <c>.Validate(...)</c> (<see cref="OwnSlot"/>), then one
    /// for each flyout wrapper's beyond it (<see cref="WrapperSlot"/>).
    /// </summary>
    internal const int OwnSlot = 0;

    /// <summary>The slot of the <paramref name="index"/>th wrapper verdict beyond the element's own, outermost first.</summary>
    internal static int WrapperSlot(int index) => index + 1;

    // The attachments a control has taken a render's verdict for: judged again if mounted again without a render.
    private static readonly ConditionalWeakTable<ValidationAttached, object> s_adopted = new();
    private static readonly object s_marker = new();

    private static AttachedBinding? BindingOf(UIElement control, int slot)
    {
        if (control.GetValue(Reconciler.ReactorAttached.StateProperty) is not { } state) return null;
        if (slot == OwnSlot) return state.ValidationAttached;
        return state.ValidationWrapperAttached is { } wrappers && slot - 1 < wrappers.Length ? wrappers[slot - 1] : null;
    }

    private static AttachedBinding CreateBinding(UIElement control, int slot)
    {
        var state = Reconciler.GetOrCreateReactorState(control);
        if (slot == OwnSlot) return state.ValidationAttached ??= new AttachedBinding();
        var wrappers = state.ValidationWrapperAttached;
        if (wrappers is null || wrappers.Length < slot) Array.Resize(ref wrappers, slot);
        state.ValidationWrapperAttached = wrappers;
        return wrappers[slot - 1] ??= new AttachedBinding();
    }

    /// <summary>Whether <paramref name="control"/> holds the verdict its element's <c>.Validate(...)</c> gave (tests).</summary>
    internal static bool HoldsVerdict(UIElement control, int slot = OwnSlot) => BindingOf(control, slot) is { Holds: true };

    /// <summary>Withdraws the verdicts a control's <c>.Validate(...)</c> gave, when the control unmounts.</summary>
    internal static void Withdraw(UIElement control)
    {
        if (control.GetValue(Reconciler.ReactorAttached.StateProperty) is not { } state) return;
        state.ValidationAttached?.Reset();
        if (state.ValidationWrapperAttached is { } wrappers)
            foreach (var binding in wrappers) binding?.Reset();
    }

    private static bool Produces(ValidationAttached? attached)
        => attached is not null && !string.IsNullOrEmpty(attached.FieldName) && attached.HasValue && attached.Validators.Length > 0;

    /// <summary>
    /// A form field runs its editor's attached synchronous validators against the context it resolved, unless the render
    /// already did, and registers the field either way (upstream's ApplyAttachedValidation, with its reasons).
    /// </summary>
    internal static void ApplyAttachedValidation(AttachedBinding binding, ValidationContext? valCtx, ValidationAttached? attached)
    {
        bool produces = valCtx is not null && Produces(attached);
        binding.WithdrawIfMoved(valCtx, produces ? attached!.FieldName : null);
        if (valCtx is null || attached is null || string.IsNullOrEmpty(attached.FieldName)) return;
        if (produces)
        {
            // Judged by the render already: the editor takes that claim when it is reconciled.
            if (ValidationRenderScope.HasOwnership(attached, valCtx)) return;
            ValidationReconciler.ValidateAttached(valCtx, attached, attached.Value);
            binding.Record(valCtx, attached.FieldName);
            return;
        }
        if (attached.Validators.Length > 0 || attached.AsyncValidators.Length > 0)
            valCtx.RegisterField(attached.FieldName);
    }

    // ── A form field's error border ──────────────────────────────────

    // What a form field shows on its editor: the thickness it wrote above the editor's own (BindingPriority.Animation)
    // and the brush's token, bound at that priority (Reconciler.ApplyThemeBindings), so it follows the theme the editor is
    // shown in; or, with ValidationDisplay.UseDataValidationErrors (#321), the messages it gave DataValidationErrors.
    // Taken off to clear them.
    private sealed class EditorErrors
    {
        public string? BrushKey;
        public IDisposable? ThicknessValue;
        // The texts this field gave DataValidationErrors, and the collection the editor holds for them, so the field
        // knows whether the editor still shows them.
        public string[]? DataErrors;
        public IEnumerable<object?>? DataErrorsHeld;

        public bool HoldsDataErrors(Control editor)
        {
            if (DataErrors is null) return false;
            var holds = DataValidationErrors.GetErrors(editor);
            if (ReferenceEquals(holds, DataErrorsHeld)) return true;
            // An error converter set on the editor since stores them again, converted: still the field's if they are the
            // field's texts through it.
            if (holds is null) return false;
            var converter = DataValidationErrors.GetErrorConverter(editor);
            if (!holds.SequenceEqual(DataErrors.Select(t => converter is null ? t : converter(t)))) return false;
            DataErrorsHeld = holds;
            return true;
        }

        public void ClearBorder(Control editor)
        {
            if (BrushKey is not null) Reconciler.ApplyThemeBindings(editor, null, BindingPriority.Animation);
            ThicknessValue?.Dispose();
            ThicknessValue = null;
            BrushKey = null;
        }

        // Only while the editor still holds the errors this field gave: any it holds since are someone else's.
        public void ClearDataErrors(Control editor)
        {
            if (HoldsDataErrors(editor)) DataValidationErrors.ClearErrors(editor);
            DataErrors = null;
            DataErrorsHeld = null;
        }
    }

    private static readonly ConditionalWeakTable<Control, EditorErrors> s_editorErrors = new();

    /// <summary>
    /// Shows the field's messages on its editor while they should show. As upstream's, the highest severity as the
    /// editor's border (2 px, the severity's brush): written above the editor's own border, so it wins over its member,
    /// modifier and setter, and taken off when the messages go, so the editor's own border comes back; the brush is the
    /// severity's theme token, so it follows the theme the editor is shown in; only a templated control has a border.
    /// With <see cref="ValidationDisplay.UseDataValidationErrors"/> (#321), the messages' text through Avalonia's
    /// <see cref="DataValidationErrors"/> instead, and no border: they replace any errors the editor has on each
    /// render, are given again when their text changes or the editor no longer holds them, and are cleared only while
    /// the editor still holds them.
    /// </summary>
    internal static void ApplyEditorErrors(Control native, ValidationContext? valCtx, string? fieldName, ShowWhen showWhen)
    {
        Severity? shown = null;
        if (valCtx is not null && fieldName is not null
            && valCtx.HighestSeverity(fieldName) is { } severity
            && ErrorStyling.ShouldShowErrors(valCtx, fieldName, showWhen, valCtx.SubmitAttempted))
            shown = severity;

        if (ValidationDisplay.UseDataValidationErrors)
        {
            // Errors only (#331): Avalonia's errors have no severity, so warnings and info stay under the field.
            var texts = shown is null ? [] : valCtx!.GetMessages(fieldName!).Where(m => m.Severity == Severity.Error).Select(m => m.Text).ToArray();
            if (texts.Length == 0)
            {
                ClearEditorErrors(native);
                return;
            }
            var held = s_editorErrors.GetValue(native, static _ => new EditorErrors());
            held.ClearBorder(native);
            // Kept while the editor still holds them; given again if something else cleared or replaced them.
            if (held.HoldsDataErrors(native) && held.DataErrors.AsSpan().SequenceEqual(texts)) return;
            DataValidationErrors.SetErrors(native, texts);
            held.DataErrors = texts;
            held.DataErrorsHeld = DataValidationErrors.GetErrors(native);
            return;
        }

        if (native is not TemplatedControl editor || shown is not { } highest)
        {
            ClearEditorErrors(native);
            return;
        }
        var errors = s_editorErrors.GetValue(editor, static _ => new EditorErrors());
        errors.ClearDataErrors(editor);
        var key = ErrorStyling.GetBrushKey(highest);
        // On each render, so a resource refresh (Theme.NotifyResourcesChanged) resolves it again; an equal one is kept.
        Reconciler.ApplyThemeBindings(editor, Tokens(("BorderBrush", key)), BindingPriority.Animation);
        errors.BrushKey = key;
        errors.ThicknessValue ??= editor.SetValue(TemplatedControl.BorderThicknessProperty, ErrorStyling.ErrorBorderThickness, BindingPriority.Animation);
    }

    /// <summary>Takes off what a form field showed on <paramref name="native"/>: its border, or its errors.</summary>
    internal static void ClearEditorErrors(Control native)
    {
        if (!s_editorErrors.TryGetValue(native, out var held)) return;
        held.ClearBorder(native);
        held.ClearDataErrors(native);
    }

    /// <summary>Whether a form field's error border is on <paramref name="native"/> (tests).</summary>
    internal static bool HasErrorBorder(Control native) => s_editorErrors.TryGetValue(native, out var held) && held.BrushKey is not null;

    // ── Whether an editor's template shows DataValidationErrors (#331) ─

    // Known once the editor's template is applied: checked then (its own part is there) and again after layout (a part's
    // own template is applied while it is measured), each time it is; the field to tell when it changes.
    private sealed class TemplateWatch
    {
        public bool? Shows;
        public FormFieldPanel? Field;
    }

    private static readonly ConditionalWeakTable<Control, TemplateWatch> s_templateWatches = new();

    /// <summary>
    /// Whether <paramref name="editor"/>'s template has a <see cref="DataValidationErrors"/> to show its errors: false
    /// while that isn't known yet (no template applied) and for a control with no template, so the field keeps its
    /// messages until it is. <paramref name="field"/> is shown again when the answer changes.
    /// </summary>
    internal static bool EditorShowsDataErrors(Control editor, FormFieldPanel field)
    {
        if (editor is not TemplatedControl templated) return false;
        if (!s_templateWatches.TryGetValue(templated, out var watch))
        {
            watch = new TemplateWatch();
            s_templateWatches.Add(templated, watch);
            var weak = new WeakReference<TemplatedControl>(templated);
            templated.TemplateApplied += (_, _) =>
            {
                if (watch.Field is not null && weak.TryGetTarget(out var applied)) Check(applied, watch);
            };
        }
        if (!ReferenceEquals(watch.Field, field))
        {
            // A field that takes the editor (again) checks it now: its template may have been applied while no field
            // watched it, or before.
            watch.Field = field;
            watch.Shows = templated.GetVisualChildren().Any() ? HasDataErrorsPart(templated) : null;
            CheckAfterLayout(templated, watch);
        }
        return watch.Shows == true;
    }

    // Now (the template's own part is there) and again after layout (a part's own template is applied while it is
    // measured).
    private static void Check(TemplatedControl editor, TemplateWatch watch)
    {
        Recheck(editor, watch);
        CheckAfterLayout(editor, watch);
    }

    private static void CheckAfterLayout(TemplatedControl editor, TemplateWatch watch)
    {
        var weak = new WeakReference<TemplatedControl>(editor);
        Dispatcher.UIThread.Post(() =>
        {
            if (watch.Field is not null && weak.TryGetTarget(out var control)) Recheck(control, watch);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Stops telling <paramref name="field"/> about <paramref name="editor"/>'s template, once it is no longer the field's
    /// (another field that has taken the editor since keeps hearing).
    /// </summary>
    internal static void UnwatchTemplate(Control editor, FormFieldPanel field)
    {
        if (s_templateWatches.TryGetValue(editor, out var watch) && ReferenceEquals(watch.Field, field)) watch.Field = null;
    }

    private static void Recheck(TemplatedControl editor, TemplateWatch watch)
    {
        var shows = HasDataErrorsPart(editor);
        if (watch.Shows == shows) return;
        watch.Shows = shows;
        if (watch.Field is { } field && ReferenceEquals(field.EditorNative, editor)) FormFieldHandler.ShowDescription(field);
    }

    // A DataValidationErrors of the editor's template, or of a part of it that the template gives the editor's errors
    // (an auto-complete box's text box: measured, its errors are set, by the template); not one of a part the template
    // gives none (it shows the part's own), nor one inside content the editor presents (a text box in an expander).
    private static bool HasDataErrorsPart(TemplatedControl editor) => editor.GetVisualDescendants().OfType<DataValidationErrors>()
        .Any(d => d.TemplatedParent is StyledElement owner
            && (ReferenceEquals(owner, editor)
                || (ReferenceEquals(owner.TemplatedParent, editor) && owner.IsSet(DataValidationErrors.ErrorsProperty))));

    // ── Touched on blur ──────────────────────────────────────────────

    /// <summary>
    /// The field an editor marks touched when the focus leaves it; read when the focus leaves, so an editor that moves
    /// to another field (or out of every field) reports for the one it hosts now (upstream's TouchBinding).
    /// </summary>
    internal sealed class TouchBinding
    {
        internal ValidationContext? Context;
        internal string? FieldName;

        internal void Clear()
        {
            Context = null;
            FieldName = null;
        }
    }

    /// <summary>
    /// Marks the field touched when the focus leaves its editor, as upstream's: <c>FormField</c> shows its errors once the
    /// field is touched by default, and nothing else marks it. The focus moving between parts of one editor (a numeric
    /// up-down's text and its spinner) isn't leaving it. Only the focus leaving the editor marks it: switching to another
    /// window or app marks it only if that takes the editor's focus.
    /// </summary>
    internal static void WireTouchedOnBlur(FormFieldPanel panel, Control native, ValidationContext? valCtx, string? fieldName)
    {
        if (valCtx is null || string.IsNullOrEmpty(fieldName))
        {
            ReleaseTouch(panel);
            ClearTouch(native);
            return;
        }
        var state = Reconciler.GetOrCreateReactorState(native);
        if (state.ValidationTouch is { } existing)
        {
            existing.Context = valCtx;
            existing.FieldName = fieldName;
            ReplaceTouch(panel, existing);
            return;
        }
        var binding = new TouchBinding { Context = valCtx, FieldName = fieldName };
        state.ValidationTouch = binding;
        ReplaceTouch(panel, binding);
        native.LosingFocus += (_, e) =>
        {
            // Still the editor's: the editor itself (a combo box takes the focus back from its closing drop-down), its
            // own parts, and the popups of its template (a picker's drop-down), which are outside its visual tree but
            // under it in the logical tree.
            if (e.NewFocusedElement is Visual next
                && (ReferenceEquals(next, native) || native.IsVisualAncestorOf(next) || native.IsLogicalAncestorOf(next))) return;
            if (binding.Context is { } ctx && binding.FieldName is { Length: > 0 } field)
                ctx.MarkTouched(field);
        };
    }

    // The field points at its current editor's binding; one it pointed at before stops marking.
    private static void ReplaceTouch(FormFieldPanel panel, TouchBinding binding)
    {
        if (panel.Touch is { } previous && !ReferenceEquals(previous, binding)) previous.Clear();
        panel.Touch = binding;
    }

    /// <summary>The field's editor stops marking it (the field unmounts, or has no context or field now).</summary>
    internal static void ReleaseTouch(FormFieldPanel panel)
    {
        panel.Touch?.Clear();
        panel.Touch = null;
    }

    internal static void ClearTouch(Control native)
        => native.GetValue(Reconciler.ReactorAttached.StateProperty)?.ValidationTouch?.Clear();

    /// <summary>Whether the focus leaving <paramref name="native"/> would still mark a field (tests; upstream's HasLiveTouchBindingForTests).</summary>
    internal static bool HasLiveTouchBinding(Control native)
        => native.GetValue(Reconciler.ReactorAttached.StateProperty)?.ValidationTouch is { Context: not null, FieldName: { Length: > 0 } };

    // ── A validation rule ────────────────────────────────────────────

    private static long s_ruleProducerSeed;

    /// <summary>A mounted rule's producer name, where its message went, and its async pass still running (upstream's RuleBinding).</summary>
    internal sealed class RuleBinding
    {
        internal required string Producer;
        internal ValidationContext? Context;
        internal string? Field;
        internal CancellationTokenSource? Pending;

        internal static RuleBinding Create() => new()
        {
            Producer = "rule#" + Interlocked.Increment(ref s_ruleProducerSeed).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        /// <summary>Cancels a pass still running and withdraws the rule's message (the rule leaves the tree).</summary>
        internal void Reset()
        {
            CancelPending(this);
            if (Context is { } ctx && Field is { } field) ctx.RetireProducer(field, Producer);
            Context = null;
            Field = null;
        }
    }

    /// <summary>
    /// Evaluates a mounted rule against the context above it (upstream's MountValidationRule and UpdateValidationRule): a
    /// rule that moved to another field or context withdraws its message from where it was first.
    /// </summary>
    internal static void ApplyRule(RuleBinding binding, ValidationRuleElement rule, ValidationContext? valCtx)
    {
        if (binding.Context is { } previousCtx && binding.Field is { } previousField
            && (!ReferenceEquals(previousCtx, valCtx) || !string.Equals(previousField, rule.Field, StringComparison.Ordinal)))
            binding.Reset();
        if (valCtx is null) return;
        valCtx.RegisterField(rule.Field);
        Evaluate(rule, valCtx, binding);
        binding.Context = valCtx;
        binding.Field = rule.Field;
    }

    // An async rule runs its async predicate (its synchronous one is a constant true); each pass supersedes the last.
    private static void Evaluate(ValidationRuleElement rule, ValidationContext valCtx, RuleBinding binding)
    {
        CancelPending(binding);
        if (rule.AsyncPredicate is null)
        {
            rule.Evaluate(valCtx, binding.Producer);
            return;
        }
        var cts = new CancellationTokenSource();
        binding.Pending = cts;
        _ = RunAsync(rule, valCtx, binding, cts);
    }

    private static async Task RunAsync(ValidationRuleElement rule, ValidationContext valCtx, RuleBinding binding, CancellationTokenSource cts)
    {
        using var owned = cts;
        try
        {
            await rule.EvaluateAsync(valCtx, binding.Producer, cts.Token);
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken == cts.Token || cts.IsCancellationRequested)
        {
            // Superseded, or the rule left the tree: whoever cancelled decides what happens next.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // As upstream's: an app predicate that threw is reported, and the previous verdict stays.
            Diagnostics.DiagnosticLog.SwallowedError(Diagnostics.LogCategory.Reactor, "ValidationRuleAsync.Evaluate", ex);
        }
        Interlocked.CompareExchange(ref binding.Pending, null, cts);
    }

    private static void CancelPending(RuleBinding binding)
    {
        var pending = Interlocked.Exchange(ref binding.Pending, null);
        if (pending is null) return;
        try { pending.Cancel(); }
        catch (ObjectDisposedException ex)
        {
            Diagnostics.DiagnosticLog.SwallowedError(Diagnostics.LogCategory.Reactor, "ValidationRuleAsync.Cancel", ex);
        }
    }
}
