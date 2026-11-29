using Avalonia;
using Avalonia.Platform;
using Avalonia.Threading;
using Isotope.UI.Core;

namespace Isotope.UI.Hosting;

// The contrast preference (#125, upstream's #1755): when only it switches, the theme variant doesn't change, so neither
// the hooks nor a re-render notice, and a brush a component resolved in its render (ThemeRef.Resolve) keeps its old
// value. While the host is in a visual tree it watches its colour values (the platform's, or a test's stand-in), and on
// a change of contrast renders its whole tree once, past memoized components, as Theme.NotifyResourcesChanged() does.
// A switch while it was out of the tree is caught when it comes back. Tokens bound to controls
// (.Background(Theme.CardBackground)) follow the colour values on their own.
public sealed partial class ReactorHostControl
{
    private IColorValuesSource? _contrastSource;
    // The contrast the host last rendered under (recorded by each pass, and by each look at the values), kept while it is
    // out of the tree; null before either.
    private bool? _highContrast;
    private bool _watchesContrast = true;

    /// <summary>Tests only: whether the host watches the contrast (on by default), to test a hook's own following.</summary>
    internal bool WatchesContrast
    {
        get => _watchesContrast;
        set
        {
            _watchesContrast = value;
            WatchContrast();
        }
    }

    /// <summary>Called by each render pass: the contrast it renders under, which a later look compares against.</summary>
    private void RecordRenderedContrast()
    {
        if (ThemeRef.ColorValuesSource(this) is { } source) _highContrast = ThemeTokens.IsHighContrast(source.GetColorValues());
    }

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

    /// <summary>Watches the colour values the host sees now (also when a test's stand-in is set while it is shown).</summary>
    internal void WatchContrast()
    {
        UnwatchContrast();
        if (_disposed || !_watchesContrast || VisualRoot is null || ThemeRef.ColorValuesSource(this) is not { } source) return;
        _contrastSource = source;
        source.ColorValuesChanged += OnColorValuesChanged;
        Compare();
    }

    private void UnwatchContrast()
    {
        if (_contrastSource is null) return;
        _contrastSource.ColorValuesChanged -= OnColorValuesChanged;
        _contrastSource = null;
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues values)
    {
        if (CheckAccess()) Compare();
        else Dispatcher.UIThread.Post(Compare);
    }

    // The values now (not an event's, which a posted call may have outlived), against the contrast last rendered under.
    private void Compare()
    {
        if (_disposed || _contrastSource is not { } source) return;
        var high = ThemeTokens.IsHighContrast(source.GetColorValues());
        var was = _highContrast;
        _highContrast = high;
        if (was is null || was == high) return; // nothing rendered yet, or another colour value (the hooks and bindings see it)
        ThemeRef.InvalidateResolutionCache();
        ((IThemeResourceListener)this).OnThemeResourcesChanged();
    }
}
