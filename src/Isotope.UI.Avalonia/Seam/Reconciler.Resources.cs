using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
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
        // What a key held before these overrides first wrote it, put back when they drop it.
        private readonly Dictionary<string, object?> _original = new(StringComparer.Ordinal);
        // Each value converted to the theme's type for its key (TryCoerce), by the value it was converted from.
        private readonly Dictionary<string, (object Value, object Coerced)> _coerced = new(StringComparer.Ordinal);
        private ResourceOverrides? _overrides;
        private bool _hooked;
        private bool _writing;
        // Whether a value waits for the control's attach to the logical tree (TryCoerce), whether a value may need converting
        // for the resources the control sees there, and whether that attach is watched.
        private bool _deferred;
        private bool _convertible;
        private bool _watchingAttach;
        // Whether this write is a render's, which writes every value; a write an event starts leaves a key other code
        // changed since.
        private bool _render;
        private IColorValuesSource? _colorValues;

        public IReadOnlyCollection<string> Keys => _written.Keys;

        public void Apply(ResourceOverrides? overrides)
        {
            _overrides = overrides;
            Write(render: true);
            if (overrides is { ThemeRefs.Count: > 0 }) Hook();
            else Unhook();
        }

        private void Write() => Write(render: false);

        private void Write(bool render)
        {
            if (_writing) return;
            _writing = true;
            _render = render;
            _deferred = false;
            _convertible = false;
            try
            {
                var overrides = _overrides;
                foreach (var key in _written.Keys.ToArray())
                    if (overrides is null || (!overrides.Literals.ContainsKey(key) && !overrides.ThemeRefs.ContainsKey(key)))
                        Remove(key);
                if (overrides is null) return;
                foreach (var (key, value) in overrides.Literals)
                    if (!overrides.ThemeRefs.ContainsKey(key)) PutValue(key, value);
                // As upstream's: a token's brush; with none, the literal for that key, else nothing.
                foreach (var (key, themeRef) in overrides.ThemeRefs)
                {
                    if (Resolve(themeRef) is { } brush) PutValue(key, brush);
                    else if (overrides.Literals.TryGetValue(key, out var literal)) PutValue(key, literal);
                    else Remove(key);
                }
            }
            finally
            {
                _writing = false;
                WatchAttach(_deferred || _convertible);
            }
        }

        // A value in the theme's type for its key; one that waits for the control to be in the tree is left for then.
        private void PutValue(string key, object value)
        {
            if (value is double or ISolidColorBrush) _convertible = true;
            if (TryCoerce(key, value, out var coerced)) Put(key, coerced);
            else _deferred = true;
        }

        private void Put(string key, object value)
        {
            var resources = control.Resources;
            if (_written.TryGetValue(key, out var ours) && resources.TryGetValue(key, out var current)
                && (ResourceOverrides.LiteralEquals(current, value) || (!_render && !ReferenceEquals(current, ours))))
                return;
            if (!_written.ContainsKey(key) && resources.TryGetValue(key, out var before)) _original[key] = before;
            resources[key] = value;
            _written[key] = value;
        }

        // Puts back what the key held before, or removes it; a value other code wrote since stays.
        private void Remove(string key)
        {
            _coerced.Remove(key);
            bool hadOriginal = _original.Remove(key, out var original);
            if (!_written.Remove(key, out var ours) || !control.Resources.TryGetValue(key, out var current) || !ReferenceEquals(current, ours))
                return;
            if (hadOriginal) control.Resources[key] = original;
            else control.Resources.Remove(key);
        }

        // Where the control's theme finds a resource outside the control: its styling parent's resources and up, the
        // application's and its styles'. Not the control's own, which hold what these overrides write.
        private IResourceHost? OuterHost() =>
            ((Avalonia.Styling.IStyleHost)control).StylingParent as IResourceHost ?? Application.Current;

        private IBrush? Resolve(ThemeRef themeRef) =>
            ThemeTokens.Resolve(OuterHost(), themeRef.ResourceKey, control.ActualThemeVariant, ThemeRef.IsHighContrast(control));

        // A value of another type than the theme's for its key, which Avalonia can't convert: a number under a thickness
        // or a corner radius (upstream's samples set ButtonBorderThemeThickness to 3.0) is that value on every side or
        // corner, and a solid brush (a token's included) under a colour is its colour. Avalonia throws when a control
        // takes a resource of the wrong type, so:
        // - a conversion found once is kept for that value, even when the lookup later fails (a control on its way out of
        //   the tree sees no theme);
        // - before the control is in the logical tree, where only the application's resources are found, a value whose
        //   key they don't hold isn't written: false, and the control's attach writes it, converted for the resources
        //   it then sees (a window's, an ancestor's); the attach converts every other value again for them too.
        private bool TryCoerce(string key, object value, out object coerced)
        {
            coerced = value;
            if (value is not (double or ISolidColorBrush)) return true;
            if (_coerced.TryGetValue(key, out var done) && ResourceOverrides.LiteralEquals(done.Value, value))
            {
                coerced = done.Coerced;
                return true;
            }
            if (OuterHost() is not { } host || !host.TryFindResource(key, control.ActualThemeVariant, out var theirs))
                return ((ILogical)control).IsAttachedToLogicalTree;
            coerced = (value, theirs) switch
            {
                (double number, Thickness) => new Thickness(number),
                (double number, CornerRadius) => new CornerRadius(number),
                (ISolidColorBrush brush, Color) => WithOpacity(brush.Color, brush.Opacity),
                _ => value,
            };
            _coerced[key] = (value, coerced);
            return true;
        }

        // A brush's opacity is its colour's alpha in the colour it stands for.
        private static Color WithOpacity(Color color, double opacity) => opacity >= 1 ? color
            : Color.FromArgb((byte)Math.Round(color.A * Math.Max(0, opacity)), color.R, color.G, color.B);

        private void WatchAttach(bool on)
        {
            if (on == _watchingAttach) return;
            _watchingAttach = on;
            if (on) control.AttachedToLogicalTree += OnAttachedToLogicalTree;
            else control.AttachedToLogicalTree -= OnAttachedToLogicalTree;
        }

        // In the tree, the resources outside the control are its ancestors', not only the application's it was converted for
        // at mount: each value is converted again for them.
        private void OnAttachedToLogicalTree(object? sender, LogicalTreeAttachmentEventArgs e)
        {
            _coerced.Clear();
            Write();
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
