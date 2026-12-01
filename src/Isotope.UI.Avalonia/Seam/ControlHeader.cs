using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Threading;

namespace Isotope.UI.Core;

// A header above a control whose Avalonia control has none (#223): upstream's Header on Slider and ComboBox, WinUI's
// Header, which WinUI draws inside the control's own template, above the rest of it. Avalonia's Slider and ComboBox have
// no header, so the control's template is wrapped: the template the theme gives it is built as before, in the second row
// of a grid whose first row is a TextBlock with the header text. The control stays the element's control, so .Set, refs
// and the layout modifiers reach it, and its size, margin and alignment include the header, as WinUI's do.
//
// The wrapping template is set at animation priority, above the theme's template and a local one, so the template under
// it stays readable (GetBaseValue). A template the theme switches with a style (a vertical slider's) changes only that
// base value, which raises no change event while the wrapping covers it, so a change of the control's properties or
// classes, and each update of its element, checks it and builds the wrapping again around the new one; a style that
// switches it on an ancestor's class alone isn't seen until then. The header has WinUI's colours (theme tokens) and names the control for assistive
// technology (AutomationProperties.LabeledBy), as WinUI's does.
internal static class ControlHeader
{
    private sealed class Owner;

    private static readonly AttachedProperty<Wrapping?> WrappingProperty =
        AvaloniaProperty.RegisterAttached<Owner, TemplatedControl, Wrapping?>("IsotopeHeader");

    /// <summary>
    /// Shows <paramref name="header"/> above <paramref name="control"/>, <paramref name="margin"/> from it, or takes the
    /// header away (null).
    /// </summary>
    internal static void Set(TemplatedControl control, string? header, Thickness margin)
    {
        var wrapping = control.GetValue(WrappingProperty);
        if (header is null)
        {
            if (wrapping is null) return;
            wrapping.Remove(control);
            control.ClearValue(WrappingProperty);
            return;
        }
        if (wrapping is null)
        {
            wrapping = new Wrapping(header, margin);
            control.SetValue(WrappingProperty, wrapping);
            wrapping.Apply(control);
        }
        else wrapping.SetText(header);
    }

    /// <summary>Tests only: the header's text block, once the control's template shows it; else null.</summary>
    internal static TextBlock? HeaderOf(TemplatedControl control) => control.GetValue(WrappingProperty)?.Header;

    /// <summary>
    /// Every update of the control: a resource-refresh pass (<c>Theme.NotifyResourcesChanged()</c>) resolves the header's
    /// colour again, as it does an element's own theme bindings, and a template the element's setters gave the control
    /// (<c>.Set(c => c.Template = ...)</c>, written after this) is wrapped once the update is over.
    /// </summary>
    internal static void Refresh(TemplatedControl control)
    {
        if (control.GetValue(WrappingProperty) is not { } wrapping) return;
        wrapping.ApplyForeground(control);
        wrapping.PostCheck();
    }

    // WinUI's header colours (SliderHeaderForeground, ComboBoxHeaderForeground and their disabled ones), as theme tokens.
    private static readonly Dictionary<string, ThemeRef> s_enabled = new(StringComparer.Ordinal) { ["Foreground"] = new("TextFillColorPrimaryBrush") };
    private static readonly Dictionary<string, ThemeRef> s_disabled = new(StringComparer.Ordinal) { ["Foreground"] = new("TextFillColorDisabledBrush") };

    private sealed class Wrapping(string text, Thickness margin)
    {
        private IDisposable? _value;    // the wrapping template, set at animation priority
        private IControlTemplate? _base; // the template it wraps
        private bool _labels;           // whether the control's AutomationProperties.LabeledBy is this header
        private TemplatedControl? _control;
        private bool _checkPosted;

        /// <summary>The header's text block in the template built last.</summary>
        public TextBlock? Header { get; private set; }

        public void Apply(TemplatedControl control)
        {
            if (_value is null)
            {
                _control = control;
                control.PropertyChanged += OnPropertyChanged;
                control.Classes.CollectionChanged += OnClassesChanged;
            }
            _value?.Dispose();
            _base = BaseTemplate(control);
            _value = control.SetValue(TemplatedControl.TemplateProperty, new Template(this, _base), BindingPriority.Animation);
        }

        public void SetText(string value)
        {
            text = value;
            if (Header is { } header && header.Text != value) header.Text = value;
        }

        public void Remove(TemplatedControl control)
        {
            control.PropertyChanged -= OnPropertyChanged;
            control.Classes.CollectionChanged -= OnClassesChanged;
            _value?.Dispose();
            _value = null;
            _control = null;
            Release(control);
        }

        /// <summary>The header's colour, WinUI's: the primary text colour, or the disabled one while the control is.</summary>
        public void ApplyForeground(TemplatedControl control)
        {
            if (Header is { } header)
                Reconciler.ApplyThemeBindings(header, control, control.IsEffectivelyEnabled ? s_enabled : s_disabled);
        }

        // Ends the last header's colour and its label for the control (a header built again, or taken away).
        private void Release(TemplatedControl control)
        {
            if (Header is not { } header) return;
            Reconciler.ReleaseThemeBindings(header);
            if (_labels && ReferenceEquals(AutomationProperties.GetLabeledBy(control), header))
                control.ClearValue(AutomationProperties.LabeledByProperty);
            _labels = false;
            Header = null;
        }

        private static IControlTemplate? BaseTemplate(TemplatedControl control) =>
            control.GetBaseValue(TemplatedControl.TemplateProperty) is { HasValue: true } v ? v.Value : null;

        private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            // The changes that come many times a second (a drag, the pointer, layout) can't switch the template.
            if (e.Property == TemplatedControl.TemplateProperty || e.Property == RangeBase.ValueProperty
                || e.Property == Visual.BoundsProperty || e.Property == global::Avalonia.Input.InputElement.IsPointerOverProperty
                || _value is null) return;
            var control = (TemplatedControl)sender!;
            if (e.Property == global::Avalonia.Input.InputElement.IsEffectivelyEnabledProperty) ApplyForeground(control);
            CheckBase(control);
        }

        // A class the control gains or loses can switch the template a style gives it, with no property change after.
        // Avalonia raises the collection's change before its styles see the class, so the check is posted, once.
        private void OnClassesChanged(object? sender, NotifyCollectionChangedEventArgs e) => PostCheck();

        public void PostCheck()
        {
            if (_checkPosted || _value is null) return;
            _checkPosted = true;
            Dispatcher.UIThread.Post(() =>
            {
                _checkPosted = false;
                if (_value is not null && _control is { } control) CheckBase(control);
            });
        }

        private void CheckBase(TemplatedControl control)
        {
            if (!ReferenceEquals(BaseTemplate(control), _base)) Apply(control);
        }

        private Control Build(TemplatedControl control, IControlTemplate? wrapped, out INameScope scope)
        {
            Release(control);
            var built = wrapped?.Build(control);
            scope = built?.NameScope ?? new NameScope();
            // Not hit-testable, as WinUI's header: a press or the pointer over it isn't on the control (a combo box would
            // open, and show its pointer-over fill).
            var header = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = margin, IsHitTestVisible = false };
            Header = header;
            ApplyForeground(control);
            // As WinUI's, the header names the control for assistive technology, unless the app gave it a label.
            if (!control.IsSet(AutomationProperties.LabeledByProperty))
            {
                AutomationProperties.SetLabeledBy(control, header);
                _labels = true;
            }
            var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
            grid.Children.Add(header);
            if (built?.Result is { } rest)
            {
                Grid.SetRow(rest, 1);
                grid.Children.Add(rest);
            }
            return grid;
        }

        // A new instance for each base template, so the control applies its template again when the base one changes.
        private sealed class Template(Wrapping owner, IControlTemplate? wrapped) : IControlTemplate
        {
            public TemplateResult<Control>? Build(TemplatedControl param)
            {
                var root = owner.Build(param, wrapped, out var scope);
                return new TemplateResult<Control>(root, scope);
            }
        }
    }
}
