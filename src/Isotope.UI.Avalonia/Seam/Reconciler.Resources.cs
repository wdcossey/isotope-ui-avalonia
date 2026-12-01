using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Elements;
using Isotope.UI.Hosting;

namespace Isotope.UI.Core;

// Per-control resource overrides (tier 3, #200): an element's ResourceOverrides (.Resources(r => r.Set(key, value))) in
// its Avalonia control's Resources, where the control's theme (and the controls inside it) find them.

public sealed partial class Reconciler
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, ResourceOverrideSet> s_resourceOverrides = new();

    /// <summary>
    /// Writes an element's resource overrides into its control's <see cref="StyledElement.Resources"/> (upstream's
    /// member): on every mount and update, so a later render's values replace the last ones, and a key the render no longer
    /// sets is removed. Only keys these overrides wrote are removed, and only while they still hold the value written, so
    /// a resource set by other code stays. A <see cref="ThemeRef"/> value is resolved for the control, from the resources
    /// outside it, then the built-in tokens, and again when its theme variant, the resources it sees or the platform's
    /// contrast preference change, with no re-render.
    /// </summary>
    internal static void ApplyResourceOverrides(Control control, ResourceOverrides? overrides)
    {
        if (overrides is null && !s_resourceOverrides.TryGetValue(control, out _)) return;
        s_resourceOverrides.GetValue(control, c => new ResourceOverrideSet(c)).Apply(overrides);
    }

    /// <summary>Tests only: the keys a control's resource overrides hold in its resources now.</summary>
    internal static IReadOnlyCollection<string> OverriddenResourceKeys(Control control) =>
        s_resourceOverrides.TryGetValue(control, out var set) ? set.Keys : [];

    /// <summary>One control's resource overrides: what they wrote, and what makes their tokens resolve again.</summary>
    private sealed class ResourceOverrideSet(Control control)
    {
        // Each key written, with the value written, so a key is removed only while it holds ours.
        private readonly Dictionary<string, object> _written = new(StringComparer.Ordinal);
        // Each literal converted to the theme's type for its key (Coerce), by the value it was converted from.
        private readonly Dictionary<string, (object Value, object Coerced)> _coerced = new(StringComparer.Ordinal);
        private ResourceOverrides? _overrides;
        private bool _hooked;
        private bool _writing;
        private IColorValuesSource? _colorValues;

        public IReadOnlyCollection<string> Keys => _written.Keys;

        public void Apply(ResourceOverrides? overrides)
        {
            _overrides = overrides;
            Write();
            if (overrides is { ThemeRefs.Count: > 0 }) Hook();
            else Unhook();
        }

        private void Write()
        {
            if (_writing) return;
            _writing = true;
            try
            {
                var overrides = _overrides;
                foreach (var key in _written.Keys.ToArray())
                    if (overrides is null || (!overrides.Literals.ContainsKey(key) && !overrides.ThemeRefs.ContainsKey(key)))
                        Remove(key);
                if (overrides is null) return;
                foreach (var (key, value) in overrides.Literals)
                    if (!overrides.ThemeRefs.ContainsKey(key)) Put(key, Coerce(key, value));
                // As upstream's: a token's brush; with none, the literal for that key, else nothing.
                foreach (var (key, themeRef) in overrides.ThemeRefs)
                {
                    if (Resolve(themeRef) is { } brush) Put(key, brush);
                    else if (overrides.Literals.TryGetValue(key, out var literal)) Put(key, Coerce(key, literal));
                    else Remove(key);
                }
            }
            finally
            {
                _writing = false;
            }
        }

        private void Put(string key, object value)
        {
            var resources = control.Resources;
            if (_written.ContainsKey(key) && resources.TryGetValue(key, out var current)
                && ResourceOverrides.LiteralEquals(current, value))
                return;
            resources[key] = value;
            _written[key] = value;
        }

        private void Remove(string key)
        {
            _coerced.Remove(key);
            if (_written.Remove(key, out var ours) && control.Resources.TryGetValue(key, out var current) && ReferenceEquals(current, ours))
                control.Resources.Remove(key);
        }

        // Where the control's theme finds a resource outside the control: its styling parent's resources and up, the
        // application's and its styles'. Not the control's own, which hold what these overrides write.
        private IResourceHost? OuterHost() =>
            ((Avalonia.Styling.IStyleHost)control).StylingParent as IResourceHost ?? Application.Current;

        private IBrush? Resolve(ThemeRef themeRef) =>
            ThemeTokens.Resolve(OuterHost(), themeRef.ResourceKey, control.ActualThemeVariant, ThemeRef.IsHighContrast(control));

        // A value of another type than the theme's for its key, which Avalonia can't convert: a number under a thickness
        // or a corner radius (upstream's samples set ButtonBorderThemeThickness to 3.0) is that value on every side or
        // corner, and a solid brush under a colour is its colour. Avalonia throws when a control takes a resource of the
        // wrong type, so a conversion found once is kept for that value, even when the lookup later fails (a control on
        // its way out of the tree sees no theme).
        private object Coerce(string key, object value)
        {
            if (value is not (double or ISolidColorBrush)) return value;
            if (_coerced.TryGetValue(key, out var done) && ResourceOverrides.LiteralEquals(done.Value, value)) return done.Coerced;
            if (OuterHost() is not { } host || !host.TryFindResource(key, control.ActualThemeVariant, out var theirs)) return value;
            object coerced = (value, theirs) switch
            {
                (double number, Thickness) => new Thickness(number),
                (double number, CornerRadius) => new CornerRadius(number),
                (ISolidColorBrush brush, Color) when brush.Opacity == 1 => brush.Color,
                _ => value,
            };
            _coerced[key] = (value, coerced);
            return coerced;
        }

        // The control's own events, which it alone holds; the platform's colour values only while the control is in a
        // visual tree, so an unmounted control isn't kept alive by them (as a theme binding does, Reconciler.Theme.cs).
        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            control.ActualThemeVariantChanged += OnChanged;
            control.ResourcesChanged += OnResourcesChanged;
            control.AttachedToVisualTree += OnAttached;
            control.DetachedFromVisualTree += OnDetached;
            if (control.IsAttachedToVisualTree()) WatchColorValues();
        }

        private void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            control.ActualThemeVariantChanged -= OnChanged;
            control.ResourcesChanged -= OnResourcesChanged;
            control.AttachedToVisualTree -= OnAttached;
            control.DetachedFromVisualTree -= OnDetached;
            UnwatchColorValues();
        }

        // Out of a visual tree, nothing is resolved: the control sees no theme there, and its attach writes again.
        private void OnChanged(object? sender, EventArgs e)
        {
            if (control.IsAttachedToVisualTree()) Write();
        }

        // Raised for the control's own resources too, which Write changes: it ignores a change it is making.
        private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e)
        {
            if (control.IsAttachedToVisualTree()) Write();
        }

        private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            WatchColorValues();
            // The resources outside it, its theme and its colour values may differ from where it was resolved.
            Write();
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => UnwatchColorValues();

        private void WatchColorValues()
        {
            UnwatchColorValues();
            _colorValues = ThemeRef.ColorValuesSource(control);
            if (_colorValues is not null) _colorValues.ColorValuesChanged += OnColorValuesChanged;
        }

        private void UnwatchColorValues()
        {
            if (_colorValues is not null) _colorValues.ColorValuesChanged -= OnColorValuesChanged;
            _colorValues = null;
        }

        private void OnColorValuesChanged(object? sender, PlatformColorValues e)
        {
            if (control.CheckAccess()) Write();
            else Dispatcher.UIThread.Post(Write);
        }
    }
}
