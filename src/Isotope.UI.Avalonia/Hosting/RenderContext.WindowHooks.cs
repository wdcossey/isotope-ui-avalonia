using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Isotope.UI.Core.Diagnostics;
using Isotope.UI.Hosting;

namespace Isotope.UI.Core;

/// <summary>
/// The window hooks: upstream's <c>UseOpenWindow</c>, <c>UseWindowDragMove</c>, <c>UseWindowAspectRatio</c> and
/// <c>UseIsCovered</c>, which tools/sync drops from the vendored <c>RenderContext</c> (they are WinUI-typed), written for
/// Avalonia with upstream's names and Avalonia's types, on Avalonia's API only. Tier 3. See docs/guide/platform-hooks.md.
/// </summary>
public sealed partial class RenderContext
{
    /// <summary>
    /// Opens a window keyed by <paramref name="key"/>, or reuses the open one with that key, and returns it (the same
    /// window on every render while the key is the same), as upstream's. The window is
    /// <see cref="IsotopeApp.OpenWindow"/>'s: titled <paramref name="title"/>, its content an
    /// <see cref="IsotopeHostControl"/> rendering <paramref name="rootRender"/>, listed in <see cref="IsotopeApp.Windows"/>
    /// and found by <see cref="IsotopeApp.FindWindow"/>.
    /// </summary>
    /// <remarks>
    /// <para>As upstream's: the window stays open when the component unmounts (close it in an effect's cleanup for the
    /// other behaviour); a window that was closed opens again at the component's next render; a new key opens (or finds)
    /// another window and leaves the old one open; a title or size that changes between renders is applied to the
    /// window; <paramref name="rootRender"/> is read only when the window opens. Closing the window doesn't re-render
    /// the component, so the window returned can have closed since: <see cref="IsotopeApp.Windows"/> says.</para>
    /// <para>Returns <c>null</c> when it can't open one: before the UI thread's queue is known (no host and no
    /// <c>IsotopeApp.Run</c> yet), under an application lifetime that isn't a desktop one (mobile, the browser), or when
    /// the platform can't open a window (then it isn't asked again until the key changes).</para>
    /// </remarks>
    /// <param name="key">The window's identity: renders with the same key share the window.</param>
    /// <param name="title">The window's title.</param>
    /// <param name="rootRender">The window's root component.</param>
    /// <param name="width">The window's width; <c>null</c> leaves Avalonia's default.</param>
    /// <param name="height">The window's height; <c>null</c> leaves Avalonia's default.</param>
    public Window? UseOpenWindow(WindowKey key, string title, Func<RenderContext, Element> rootRender,
        double? width = null, double? height = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(rootRender);
        return UseOpenWindowCore(key, title, width, height, () => rootRender);
    }

    /// <summary>
    /// Opens a window keyed by <paramref name="key"/> whose root is the <see cref="Component"/> that
    /// <paramref name="factory"/> makes, or reuses the open one with that key, as
    /// <see cref="UseOpenWindow(WindowKey, string, Func{RenderContext, Element}, double?, double?)"/>; upstream's form.
    /// </summary>
    public Window? UseOpenWindow(WindowKey key, string title, Func<Component> factory,
        double? width = null, double? height = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(factory);
        return UseOpenWindowCore(key, title, width, height, () => RootOf(factory));
    }

    // The root of a window whose root is a component: the factory's first instance, and a new one from it if the root
    // is ever mounted again (of the same type: the element is the first one's).
    private static Func<RenderContext, Element> RootOf(Func<Component> factory)
    {
        Component? first = factory() ?? throw new InvalidOperationException("UseOpenWindow's factory returned null.");
        var type = first.GetType();
        var element = new ComponentElement(type)
        {
            _factory = () =>
            {
                var next = Interlocked.Exchange(ref first, null) ?? factory();
                return next?.GetType() == type ? next
                    : throw new InvalidOperationException($"UseOpenWindow's factory made a {next?.GetType().Name ?? "null"} after a {type.Name}: a window's root keeps its type.");
            },
        };
        return _ => element;
    }

    // Upstream's UseOpenWindow, with one ref (the window, its key, and whether opening it failed) and two effects (the
    // title, the size), in that order on every render.
    private Window? UseOpenWindowCore(WindowKey key, string title, double? width, double? height,
        Func<Func<RenderContext, Element>> root)
    {
        var cell = UseRef<OpenWindowCell?>(null);
        var state = cell.Current ??= new OpenWindowCell();
        if (state.Key is not { } priorKey || !priorKey.Equals(key))
        {
            // A new key (or the first render): the previous window stays open, and a failed open may be tried again.
            state.Window = null;
            state.OpenFailed = false;
        }
        else if (state.Window is { } prior && !IsotopeApp.Windows.Contains(prior))
        {
            // A window closed since the last render is dropped, so it opens again below.
            state.Window = null;
        }
        state.Key = key;
        if (state.Window is null)
        {
            state.Window = IsotopeApp.FindWindow(key);
            // A platform that couldn't open one isn't asked again for this key (each render would build and drop a window).
            if (state.Window is null && !state.OpenFailed)
                state.Window = OpenKeyedWindow(key, title, width, height, root, out state.OpenFailed);
        }

        var window = state.Window;
        // A title or a size that changed since the last render goes to the window (and those of this render to a window
        // found by its key), each on its own: a new title doesn't undo the user's resize.
        UseEffect(() =>
        {
            if (window is not null && IsotopeApp.Windows.Contains(window)) window.Title = title;
        }, window, title);
        UseEffect(() =>
        {
            if (window is null || !IsotopeApp.Windows.Contains(window)) return;
            if (width is { } w) window.Width = w;
            if (height is { } h) window.Height = h;
        }, window, width, height);
        return window;
    }

    private sealed class OpenWindowCell
    {
        public Window? Window;
        public WindowKey? Key;
        public bool OpenFailed;
    }

    private static Window? OpenKeyedWindow(WindowKey key, string title, double? width, double? height,
        Func<Func<RenderContext, Element>> root, out bool failed)
    {
        failed = false;
        // As upstream's: no window before the UI thread's queue is known (unit tests).
        if (IsotopeApp.UIDispatcher is null) return null;
        // Desktop lifetimes only: on mobile and in the browser there is one view and no other window.
        if (PlatformView.App?.ApplicationLifetime is { } lifetime and not IClassicDesktopStyleApplicationLifetime) return null;
        // The app's own code (a component factory) runs outside the catch: its exceptions are the render's.
        var render = root();
        try
        {
            return IsotopeApp.OpenWindow(title, render, width, height, key: key);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // As upstream's: a platform that can't open a window doesn't crash the render. Only the platform's code runs
            // here (Avalonia throws a plain Exception when it has no windowing platform); the new window's root renders
            // later, from the queue, so its render errors go to its own host.
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "UseOpenWindow", ex);
            failed = true;
            return null;
        }
    }

    /// <summary>
    /// Returns a callback (the same one on every render) that starts moving the window with the mouse, as its title bar
    /// does: call it from a pointer-pressed handler (<c>.OnPointerPressed(...)</c>) while the left button is down. It
    /// starts Avalonia's <see cref="Window.BeginMoveDrag"/> with that press, so the platform's own move loop runs (with
    /// its snapping). Called at any other time (no press being handled, another button, a press in a popup such as a
    /// flyout, or outside a window) it does nothing.
    /// </summary>
    public Action UseWindowDragMove()
    {
        var host = PlatformHost;
        var cell = UseRef<DragMoveCell?>(null);
        var drag = cell.Current ??= new DragMoveCell();
        UseEffect(() =>
        {
            var link = new HostLink(host, (v, _) => drag.Attach(v), changed: null);
            return link.Dispose;
        }, drag);
        return drag.Start;
    }

    /// <summary>
    /// Locks the window's client area to <paramref name="widthOverHeight"/> (width over height) while the component is
    /// mounted; <c>null</c> lifts the lock while this hook is the last. As upstream's, the last hook mounted (or whose
    /// ratio changed last) wins, and unmounting restores the one before it. The window is resized to the ratio when the
    /// lock applies (keeping its width) and after each resize the user makes (keeping the dimension the user changed),
    /// while it is neither maximized, minimized nor full screen and isn't sized to its content (it takes the ratio when it
    /// is back to a normal state sized by hand). Its <c>MinWidth</c>,
    /// <c>MaxHeight</c>… win over the ratio. No-op outside a window.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="widthOverHeight"/> isn't finite and greater than 0.</exception>
    public void UseWindowAspectRatio(double? widthOverHeight)
    {
        if (widthOverHeight is { } ratio && !(ratio > 0 && double.IsFinite(ratio)))
            throw new ArgumentOutOfRangeException(nameof(widthOverHeight), ratio, "An aspect ratio must be finite and greater than 0.");
        var host = PlatformHost;
        UseEffect(() =>
        {
            var link = new HostLink(host, (v, _) => v.Window is { } w ? AspectRatioLock.For(w).Register(widthOverHeight) : null, changed: null);
            return link.Dispose;
        }, widthOverHeight ?? double.NaN);
    }

    /// <summary>
    /// <c>true</c> while the window certainly shows nothing (minimized, or hidden), re-rendering when that changes;
    /// <c>false</c> otherwise and outside a window. Avalonia reports no z-order or occlusion, so a window behind other
    /// windows reads as not covered: like upstream's, a hint, not pixel-accurate occlusion.
    /// </summary>
    public bool UseIsCovered() =>
        UsePlatformValue(CoveredReads.IsCovered, CoveredReads.Subscribe);
}
