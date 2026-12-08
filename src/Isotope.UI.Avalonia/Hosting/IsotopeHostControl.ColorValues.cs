using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Isotope.UI.Core;

namespace Isotope.UI.Hosting;

// The contrast preference and the accent (#125, upstream's #1755): when only they change, the theme variant doesn't, so
// neither the theme hooks nor a re-render notice, and a brush a component resolved in its render (ThemeRef.Resolve)
// keeps its old value. While the host is in a visual tree it watches its colour values (the platform's, or a test's
// stand-in), and on a change of contrast or of an accent colour renders its whole tree once, past memoized components,
// as Theme.NotifyResourcesChanged() does. A change while it was out of the tree is caught when it comes back. Tokens
// bound to controls (.Background(Theme.CardBackground)) follow the colour values on their own, and a change of the
// platform's variant alone renders nothing: UseIsDarkTheme re-renders what reads it.
public sealed partial class IsotopeHostControl
{
    // What a render depends on in the colour values: the contrast preference and the accent colours.
    private readonly record struct RenderedColors(bool HighContrast, Color Accent1, Color Accent2, Color Accent3)
    {
        public static RenderedColors Of(PlatformColorValues values) => new(
            ThemeTokens.IsHighContrast(values), values.AccentColor1, values.AccentColor2, values.AccentColor3);
    }

    private IColorValuesSource? _colorSource;
    // The colour values every component last rendered under: recorded by a pass that renders the whole tree (the first,
    // or a refresh), not by an ordinary pass, which skips memoized components and would hide a change from Compare; and
    // by each look at the values. Kept while the host is out of the tree; null before either.
    private RenderedColors? _renderedColors;
    private bool _watchesColorValues = true;

    /// <summary>Tests only: whether the host watches its colour values (on by default), to test a hook's own following.</summary>
    internal bool WatchesColorValues
    {
        get => _watchesColorValues;
        set
        {
            _watchesColorValues = value;
            WatchColorValues();
        }
    }

    /// <summary>Called by a pass that renders the whole tree: the colour values it renders under, which a later look compares against.</summary>
    private void RecordRenderedColors()
    {
        if (ThemeRef.ColorValuesSource(this) is { } source) _renderedColors = RenderedColors.Of(source.GetColorValues());
    }

    // The host's attach and detach: they start and stop the colour-value watch here, and the window activation watch
    // (IsotopeHostControl.Activation.cs, #286).
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        WatchColorValues();
        WatchActivation();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        UnwatchColorValues();
        UnwatchActivation();
    }

    /// <summary>Watches the colour values the host sees now (also when a test's stand-in is set while it is shown).</summary>
    internal void WatchColorValues()
    {
        UnwatchColorValues();
        if (_disposed || !_watchesColorValues || VisualRoot is null || ThemeRef.ColorValuesSource(this) is not { } source) return;
        _colorSource = source;
        source.ColorValuesChanged += OnColorValuesChanged;
        Compare();
    }

    private void UnwatchColorValues()
    {
        if (_colorSource is null) return;
        _colorSource.ColorValuesChanged -= OnColorValuesChanged;
        _colorSource = null;
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues values)
    {
        if (CheckAccess()) Compare();
        else Dispatcher.UIThread.Post(Compare);
    }

    // The values now (not an event's, which a posted call may have outlived), against those last rendered under.
    private void Compare()
    {
        if (_disposed || _colorSource is not { } source) return;
        var now = RenderedColors.Of(source.GetColorValues());
        if (_renderedColors is not { } was)
        {
            _renderedColors = now; // nothing rendered yet: what the first pass will render under
            return;
        }
        // Nothing a render depends on changed (a change of the platform's variant alone: UseIsDarkTheme sees it). On a
        // change, the refresh pass records the new values itself, so until one renders a later look still sees it.
        if (was == now) return;
        ThemeRef.InvalidateResolutionCache();
        ((IThemeResourceListener)this).OnThemeResourcesChanged();
    }
}
