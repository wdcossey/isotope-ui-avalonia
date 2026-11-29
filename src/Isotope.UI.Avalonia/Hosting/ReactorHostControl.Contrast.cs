using Avalonia;
using Avalonia.Platform;
using Avalonia.Threading;
using Isotope.UI.Core;

namespace Isotope.UI.Hosting;

// The contrast preference (#125, upstream's #1755): when only it switches, the theme variant doesn't change, so neither
// the hooks nor a re-render notice, and a brush a component resolved in its render (ThemeRef.Resolve) keeps its old
// value. While the host is in a visual tree it watches its colour values (the platform's, or a test's stand-in), and on
// a change of contrast renders its whole tree once, past memoized components, as Theme.NotifyResourcesChanged() does.
// Tokens bound to controls (.Background(Theme.CardBackground)) follow the colour values on their own.
public sealed partial class ReactorHostControl
{
    private IColorValuesSource? _contrastSource;
    private bool _highContrast;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        WatchContrast();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        UnwatchContrast();
    }

    private void WatchContrast()
    {
        UnwatchContrast();
        if (_disposed || ThemeRef.ColorValuesSource(this) is not { } source) return;
        _contrastSource = source;
        _highContrast = ThemeTokens.IsHighContrast(source.GetColorValues());
        source.ColorValuesChanged += OnColorValuesChanged;
    }

    private void UnwatchContrast()
    {
        if (_contrastSource is null) return;
        _contrastSource.ColorValuesChanged -= OnColorValuesChanged;
        _contrastSource = null;
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues values)
    {
        if (!CheckAccess())
        {
            Dispatcher.UIThread.Post(() => OnColorValuesChanged(sender, values));
            return;
        }
        if (_disposed || _contrastSource is null) return; // posted before it stopped watching
        var high = ThemeTokens.IsHighContrast(values);
        if (high == _highContrast) return; // another colour value (the accent, the variant): the hooks and bindings see it
        _highContrast = high;
        ThemeRef.InvalidateResolutionCache();
        ((IThemeResourceListener)this).OnThemeResourcesChanged();
    }
}
