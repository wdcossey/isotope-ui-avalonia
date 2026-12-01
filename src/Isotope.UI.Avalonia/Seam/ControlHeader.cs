using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media;

namespace Isotope.UI.Core;

// A header above a control whose Avalonia control has none (#223): upstream's Header on Slider and ComboBox, WinUI's
// Header, which WinUI draws inside the control's own template, above the rest of it. Avalonia's Slider and ComboBox have
// no header, so the control's template is wrapped: the template the theme gives it is built as before, in the second row
// of a grid whose first row is a TextBlock with the header text. The control stays the element's control, so .Set, refs
// and the layout modifiers reach it, and its size, margin and alignment include the header, as WinUI's do.
//
// The wrapping template is set at animation priority, above the theme's template and a local one, so the template under
// it stays readable (GetBaseValue). A template the theme switches with a style (a vertical slider's) changes only that
// base value, which raises no change event while the wrapping covers it, so every change of the control's properties
// checks it and builds the wrapping again around the new one.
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

    private sealed class Wrapping(string text, Thickness margin)
    {
        private IDisposable? _value;    // the wrapping template, set at animation priority
        private IControlTemplate? _base; // the template it wraps

        /// <summary>The header's text block in the template built last.</summary>
        public TextBlock? Header { get; private set; }

        public void Apply(TemplatedControl control)
        {
            if (_value is null) control.PropertyChanged += OnPropertyChanged;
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
            _value?.Dispose();
            _value = null;
            Header = null;
        }

        private static IControlTemplate? BaseTemplate(TemplatedControl control) =>
            control.GetBaseValue(TemplatedControl.TemplateProperty) is { HasValue: true } v ? v.Value : null;

        private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == TemplatedControl.TemplateProperty || _value is null) return;
            var control = (TemplatedControl)sender!;
            if (!ReferenceEquals(BaseTemplate(control), _base)) Apply(control);
        }

        private Control Build(TemplatedControl control, IControlTemplate? wrapped, out INameScope scope)
        {
            var built = wrapped?.Build(control);
            scope = built?.NameScope ?? new NameScope();
            var header = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = margin };
            Header = header;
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
