using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Isotope.UI.Hosting;

// The plumbing of the window hooks (RenderContext.WindowHooks.cs): the drag-move callback, the aspect-ratio locks and
// what UseIsCovered reads. Tier 3, written for Avalonia, with nothing OS-specific: Avalonia's API only.

/// <summary>
/// <c>UseWindowDragMove</c>'s state: one callback for the component's life, which starts Avalonia's
/// <see cref="Window.BeginMoveDrag"/> with the left-button press the window is routing, if there is one. The window's
/// presses are watched (tunnel and bubble, handled ones too) so the callback knows the press its caller is handling.
/// </summary>
internal sealed class DragMoveCell
{
    private Window? _window;
    private IsotopeHostControl? _host;
    private PointerPressedEventArgs? _press;

    public DragMoveCell() => Start = StartDrag;

    /// <summary>The callback the hook returns: the same one on every render.</summary>
    public Action Start { get; }

    public IDisposable? Attach(PlatformView v)
    {
        if (v.Window is not { } window) return null;
        return Subscriptions.Event(
            () =>
            {
                _window = window;
                _host = v.Host;
                // The tunnel handler on the window runs before any element's; its bubble handler after them all.
                window.AddHandler(InputElement.PointerPressedEvent, OnPressStarts, RoutingStrategies.Tunnel, handledEventsToo: true);
                window.AddHandler(InputElement.PointerPressedEvent, OnPressEnds, RoutingStrategies.Bubble, handledEventsToo: true);
                // A press whose route was cut short (a handler threw) is over at the latest when the button comes up.
                window.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
            },
            () =>
            {
                window.RemoveHandler(InputElement.PointerPressedEvent, OnPressStarts);
                window.RemoveHandler(InputElement.PointerPressedEvent, OnPressEnds);
                window.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
                _window = null;
                _host = null;
                _press = null;
            });
    }

    private void OnPressStarts(object? sender, PointerPressedEventArgs e) => _press = e;

    private void OnPressEnds(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(_press, e)) _press = null;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e) => _press = null;

    private void StartDrag()
    {
        if (_window is not { } window || _press is not { } press) return;
        // As upstream's: the move follows the left button, as a title bar's does.
        if (!press.GetCurrentPoint(window).Properties.IsLeftButtonPressed) return;
        _press = null; // one move per press
        if (_host?.DragMoveOverride is { } fake) fake(window, press);
        else window.BeginMoveDrag(press);
    }
}

/// <summary>
/// A window's aspect-ratio locks (<c>UseWindowAspectRatio</c>): a stack, whose last entry is the one that applies, as
/// upstream's <c>RegisterAspectRatioOverride</c>; removing an entry restores the one before it. Avalonia has no hook into
/// an interactive resize, so the lock keeps the window's client area at the ratio by resizing the window: when the
/// ratio that applies changes, when the window opens or returns to a normal state, and after each resize the user makes
/// (keeping the dimension the user changed more).
/// </summary>
internal sealed class AspectRatioLock
{
    private static readonly ConditionalWeakTable<Window, AspectRatioLock> s_locks = new();

    private readonly Window _window;
    private readonly List<Entry> _entries = new();
    private Size _last;
    private bool _conformPending;
    private bool _keepWidth = true;

    private AspectRatioLock(Window window) => _window = window;

    /// <summary>The locks of <paramref name="window"/>.</summary>
    public static AspectRatioLock For(Window window) => s_locks.GetValue(window, static w => new AspectRatioLock(w));

    /// <summary>The ratio that applies (width over height), or <c>null</c> for none.</summary>
    public double? Ratio => _entries.Count > 0 ? _entries[^1].Ratio : null;

    /// <summary>The number of entries, for tests.</summary>
    internal int Count => _entries.Count;

    /// <summary>Pushes <paramref name="ratio"/> (<c>null</c>: no lock while it is the last); disposing removes it.</summary>
    public IDisposable Register(double? ratio)
    {
        var entry = new Entry(ratio);
        return Subscriptions.Event(() => Add(entry), () => Remove(entry));
    }

    private void Add(Entry entry)
    {
        var before = Ratio;
        if (_entries.Count == 0)
        {
            _window.Resized += OnResized;
            _window.Opened += OnOpened;
            _window.PropertyChanged += OnPropertyChanged;
            _last = _window.ClientSize;
        }
        _entries.Add(entry);
        if (Ratio != before) Conform(keepWidth: true);
    }

    private void Remove(Entry entry)
    {
        var before = Ratio;
        if (!_entries.Remove(entry)) return;
        if (_entries.Count == 0)
        {
            _window.Resized -= OnResized;
            _window.Opened -= OnOpened;
            _window.PropertyChanged -= OnPropertyChanged;
        }
        else if (Ratio != before) Conform(keepWidth: true);
    }

    // A window that wasn't shown when the lock applied (a host moved into it before it opened) takes the ratio as it opens.
    private void OnOpened(object? sender, EventArgs e) => Conform(keepWidth: true);

    // A window the lock left alone (hidden, maximized, minimized, full screen, sized to its content) takes the ratio when
    // it is back to a normal state sized by hand, and shown.
    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if ((e.Property == Window.WindowStateProperty || e.Property == Window.SizeToContentProperty
                || e.Property == Visual.IsVisibleProperty) && Ratio is not null)
            ScheduleConform(keepWidth: true);
    }

    private void OnResized(object? sender, WindowResizedEventArgs e)
    {
        var last = _last;
        _last = e.ClientSize;
        if (e.Reason != WindowResizeReason.User || Ratio is null) return;
        // Keep the dimension the user changed more (in proportion): a side drags one, a corner both.
        ScheduleConform(keepWidth: last.Width <= 0 || last.Height <= 0
            || Math.Abs(e.ClientSize.Width - last.Width) / last.Width >= Math.Abs(e.ClientSize.Height - last.Height) / last.Height);
    }

    // Conforms once the change has been handled (Avalonia raises Resized before it lays the window out, and a restored
    // window takes its size after its state); several changes before then conform once, as the last asked.
    private void ScheduleConform(bool keepWidth)
    {
        _keepWidth = keepWidth;
        if (_conformPending) return;
        _conformPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _conformPending = false;
            if (_entries.Count > 0) Conform(_keepWidth);
        });
    }

    private void Conform(bool keepWidth)
    {
        if (Ratio is not { } ratio) return;
        // A maximized, minimized or full-screen window isn't the user's to size, and a window sized to its content is
        // sized by it (the user's first resize turns that off, and the lock applies from then on).
        if (!_window.IsVisible || _window.WindowState != WindowState.Normal || _window.SizeToContent != SizeToContent.Manual) return;
        var size = _window.ClientSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        if (Math.Abs(size.Width / size.Height - ratio) < 0.001) return;
        if (keepWidth) _window.Height = size.Width / ratio;
        else _window.Width = size.Height * ratio;
    }

    private sealed class Entry(double? ratio)
    {
        public double? Ratio { get; } = ratio;
    }
}

/// <summary>What <c>UseIsCovered</c> reads, and what it subscribes to.</summary>
internal static class CoveredReads
{
    /// <summary>
    /// Whether the window certainly shows nothing: minimized, or not shown. Avalonia reports no z-order or occlusion, so a
    /// window behind another reads as not covered.
    /// </summary>
    public static bool IsCovered(PlatformView v) =>
        v.Window is { } w && (w.WindowState == WindowState.Minimized || !w.IsVisible);

    public static IDisposable? Subscribe(PlatformView v, Action changed) =>
        v.Window is { } w
            ? Subscriptions.All(
                Subscriptions.Property(w, Window.WindowStateProperty, changed),
                Subscriptions.Property(w, Visual.IsVisibleProperty, changed))
            : null;
}
