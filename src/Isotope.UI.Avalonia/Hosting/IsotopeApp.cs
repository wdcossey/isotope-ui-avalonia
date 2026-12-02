using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Hosting;

namespace Isotope.UI;

/// <summary>
/// The app entry point and the application-wide engine state. Tier 3: written for Avalonia after upstream's
/// <c>ReactorApp</c>, with one window and no Windows chrome (title bar, backdrop).
/// </summary>
/// <remarks>
/// These overloads take the app's own <see cref="AppBuilder"/>. The package <c>Isotope.UI.Avalonia.Desktop</c> adds
/// upstream's one-line forms, <c>IsotopeApp.Run&lt;TRoot&gt;(title, width, height)</c> and
/// <c>IsotopeApp.Run(title, rootRender, width, height)</c>, over a default builder.
/// </remarks>
public static class IsotopeApp
{
    private static RenderErrorHandler? s_defaultRenderErrorHandler;

    /// <summary>
    /// The UI thread's queue, captured at startup (<see cref="Run"/>) or by the first <see cref="IsotopeHostControl"/>;
    /// <c>null</c> until then (headless and unit-test contexts), when an off-thread state setter throws rather than
    /// racing the render.
    /// </summary>
    internal static DispatcherQueue? UIDispatcher { get; set; }

    /// <summary>
    /// The look <c>.AccentButton()</c> gives a button when none is named (#119): the Fluent theme's <c>accent</c> class
    /// (<see cref="Isotope.UI.AccentButtonLook.ThemeClass"/>, the default), or the accent brushes set on the button itself,
    /// for an app under another theme (<see cref="Isotope.UI.AccentButtonLook.Brushes"/>). Read when the element is built;
    /// a change re-renders every host's whole tree once (as <c>Theme.NotifyResourcesChanged()</c>), so all follow it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value isn't one of the looks.</exception>
    public static AccentButtonLook AccentButtonLook
    {
        get => s_accentButtonLook;
        set
        {
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, "Not an AccentButtonLook.");
            if (s_accentButtonLook == value) return;
            s_accentButtonLook = value;
            // A change after the first render: every host renders its whole tree once, past memoized components, so each
            // .AccentButton() is built again with the new look.
            Theme.NotifyResourcesChanged();
        }
    }

    private static AccentButtonLook s_accentButtonLook = AccentButtonLook.ThemeClass;

    /// <summary>The render-error handler of every host that has none of its own (<see cref="IsotopeHostControl.RenderErrorHandler"/>).</summary>
    public static RenderErrorHandler? DefaultRenderErrorHandler
    {
        get => Volatile.Read(ref s_defaultRenderErrorHandler);
        set => Volatile.Write(ref s_defaultRenderErrorHandler, value);
    }

    // Each list is read-only, so a caller can't change what later reads see; a change replaces it.
    private static ReadOnlyCollection<Window> s_windows = ReadOnlyCollection<Window>.Empty;

    /// <summary>
    /// The windows this class opened (<see cref="OpenWindow"/>, and so every <c>Run</c>) that haven't closed, in the order
    /// they opened, as upstream's <c>ReactorApp.Windows</c>. They are Avalonia's <see cref="Window"/>s, whose content is
    /// their <see cref="IsotopeHostControl"/>. A snapshot, safe to enumerate from any thread: a window that opens or
    /// closes afterwards changes the next read, not this one.
    /// </summary>
    /// <remarks>
    /// As upstream's, a window joins the list once <see cref="OpenWindow"/>'s <c>configure</c> has run, before its root
    /// mounts, and leaves it when it closes, before its host is disposed; a failed open leaves it unlisted. A window the
    /// app builds itself, even with an
    /// <see cref="IsotopeHostControl"/> in it, isn't listed: Avalonia's lifetime lists every window
    /// (<see cref="IClassicDesktopStyleApplicationLifetime.Windows"/>).
    /// </remarks>
    public static IReadOnlyList<Window> Windows => Volatile.Read(ref s_windows);

    /// <summary>
    /// The first of <see cref="Windows"/>: the first window this class opened, and once it closes the next one still
    /// open, as upstream's <c>ReactorApp.PrimaryWindow</c>; <c>null</c> when none is open. In an app started with
    /// <c>Run</c>, the window <c>Run</c> opens (the lifetime's main window, whose closing ends the app), unless that
    /// window's <c>configure</c> opens another first: a window is listed once its <c>configure</c> has run. It is Avalonia's
    /// <see cref="Window"/>: upstream's <c>PrimaryWindow.NativeWindow</c> and <c>PrimaryWindow.Host.Window</c> are the
    /// window itself, and its <see cref="ContentControl.Content"/> is its host.
    /// </summary>
    public static Window? PrimaryWindow => Volatile.Read(ref s_windows) is [var first, ..] ? first : null;

    // The key each keyed window opened with (OpenWindow's key, and so UseOpenWindow's); read with Windows, from any thread.
    private static readonly ConditionalWeakTable<Window, object> s_keys = new();

    /// <summary>
    /// The first of <see cref="Windows"/> opened with <paramref name="key"/> (<see cref="OpenWindow"/>'s <c>key</c>, or
    /// <see cref="RenderContext.UseOpenWindow(WindowKey, string, Func{RenderContext, Element}, double?, double?)"/>), or
    /// <c>null</c> when none is open, as upstream's <c>ReactorApp.FindWindow</c>. Safe to call from any thread.
    /// </summary>
    public static Window? FindWindow(WindowKey key)
    {
        foreach (var window in Volatile.Read(ref s_windows))
            if (s_keys.TryGetValue(window, out var k) && key.Equals((WindowKey)k)) return window;
        return null;
    }

    // Copy-on-write add and remove, on the UI thread; reads can come from any thread.
    private static void RegisterWindow(Window window)
        => Volatile.Write(ref s_windows, Array.AsReadOnly<Window>([.. Volatile.Read(ref s_windows), window]));

    private static void UnregisterWindow(Window window)
    {
        var current = Volatile.Read(ref s_windows);
        if (!current.Contains(window)) return;
        Volatile.Write(ref s_windows, Array.AsReadOnly(current.Where(w => !ReferenceEquals(w, window)).ToArray()));
    }

    /// <summary>
    /// Opens a window titled <paramref name="title"/> whose content is an <see cref="IsotopeHostControl"/> rendering
    /// <paramref name="rootRender"/>, and lists it in <see cref="Windows"/> until it closes. Closing the window disposes
    /// the host (its effects are cleaned up). Call it on the UI thread once the app runs.
    /// </summary>
    /// <param name="title">The window's title.</param>
    /// <param name="rootRender">The root component.</param>
    /// <param name="width">The window's initial width; <c>null</c> leaves Avalonia's default.</param>
    /// <param name="height">The window's initial height; <c>null</c> leaves Avalonia's default.</param>
    /// <param name="fullScreen">Opens the window full screen (<see cref="WindowState.FullScreen"/>).</param>
    /// <param name="icon">The window's icon; <c>null</c> leaves Avalonia's default.</param>
    /// <param name="configure">Called with the host, already the window's content, before the root mounts (for example
    /// to set its <see cref="IsotopeHostControl.RenderErrorHandler"/>), as upstream's <c>configure</c>. If it throws,
    /// the host is disposed and the window closed, and the exception propagates; if it closes the window, the host is
    /// disposed and an <see cref="InvalidOperationException"/> is thrown.</param>
    /// <param name="key">The window's key, which <see cref="FindWindow"/> finds it by while it is open, as upstream's
    /// <c>WindowSpec.Key</c>; <c>null</c> for none. Two open windows may share a key: <see cref="FindWindow"/> finds the
    /// first.</param>
    public static Window OpenWindow(string title, Func<RenderContext, Element> rootRender, double? width = null, double? height = null,
        bool fullScreen = false, WindowIcon? icon = null, Action<IsotopeHostControl>? configure = null, WindowKey? key = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(rootRender);
        var host = new IsotopeHostControl();
        var window = new Window { Title = title, Content = host };
        if (width is { } w) window.Width = w;
        if (height is { } h) window.Height = h;
        if (fullScreen) window.WindowState = WindowState.FullScreen;
        if (icon is not null) window.Icon = icon;
        if (key is { } k) s_keys.AddOrUpdate(window, k);
        bool closed = false;
        window.Closed += (_, _) =>
        {
            closed = true;
            // As upstream's ReactorWindow: a closed window leaves Windows before its host is disposed.
            UnregisterWindow(window);
            host.Dispose();
        };
        try
        {
            // As upstream's OpenWindowCore: configure gets the host of a created window, before the root mounts, and the
            // window is listed once it has run.
            configure?.Invoke(host);
            if (closed) throw new InvalidOperationException("configure closed the window before its root mounted.");
            RegisterWindow(window);
            host.Mount(rootRender);
            window.Show();
        }
        catch
        {
            // As upstream's failed open: unlisted, closed and its host disposed, and the open's own exception is the one
            // that propagates (a failure of the teardown is dropped, as upstream's). Closing disposes the host (the Closed
            // handler); a window configure closed is closed already, and one whose close a Closing handler cancelled or
            // failed has its host disposed here (the window stays, unshown and unlisted).
            UnregisterWindow(window);
            try { if (!closed) window.Close(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            try { if (!closed) host.Dispose(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            throw;
        }
        return window;
    }

    /// <summary>
    /// Runs an app with one window: sets up <paramref name="builder"/> (the app's <see cref="Application"/>, platform
    /// and theme) with a classic desktop lifetime, opens the window (<see cref="OpenWindow"/>) and runs until it
    /// closes. Returns the exit code.
    /// </summary>
    /// <remarks>
    /// <paramref name="icon"/> is a factory because Avalonia's <see cref="WindowIcon"/> can only be built once the
    /// platform is set up; it is called on the UI thread when the window opens. As upstream's <c>Run</c>, a caller on an
    /// MTA thread (top-level statements, an async <c>Main</c>) is moved: on Windows the app runs on a new STA thread,
    /// which the clipboard and drag-and-drop need, and the call returns when it ends.
    /// </remarks>
    /// <example><c>IsotopeApp.Run(AppBuilder.Configure&lt;App&gt;().UsePlatformDetect(), "Counter", Counter, args)</c></example>
    public static int Run(AppBuilder builder, string title, Func<RenderContext, Element> rootRender, string[]? args = null,
        double? width = null, double? height = null, bool fullScreen = false, Func<WindowIcon>? icon = null,
        Action<IsotopeHostControl>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(rootRender);
        return Start(builder, args ?? [], () => OpenWindow(title, rootRender, width, height, fullScreen, icon?.Invoke(), configure));
    }

    /// <summary>
    /// Runs an app with one window around a <see cref="Component"/> class, as
    /// <see cref="Run(AppBuilder, string, Func{RenderContext, Element}, string[], double?, double?, bool, Func{WindowIcon}, Action{IsotopeHostControl})"/>.
    /// Returns the exit code.
    /// </summary>
    /// <example><c>IsotopeApp.Run&lt;CounterApp&gt;(AppBuilder.Configure&lt;App&gt;().UsePlatformDetect(), "Counter", args)</c></example>
    public static int Run<TRoot>(AppBuilder builder, string title, string[]? args = null, double? width = null,
        double? height = null, bool fullScreen = false, Func<WindowIcon>? icon = null, Action<IsotopeHostControl>? configure = null)
        where TRoot : Component, new()
        => Run(builder, title, static _ => Factories.Component<TRoot>(), args, width, height, fullScreen, icon, configure);

    /// <summary>
    /// The command-line flag that starts an app's devtools (#63): the MCP server of the package <c>Isotope.UI.Devtools</c>,
    /// over the app's stdin and stdout, on the headless platform. The package's <c>UseDevtools()</c> reads it.
    /// </summary>
    internal const string DevtoolsFlag = "--isotope-devtools";

    /// <summary>
    /// Set by the devtools package's <c>UseDevtools()</c> when it has turned devtools on for this run (the call and the
    /// flag, #63). Read by <see cref="Start"/>: the flag without the call is refused rather than opening a real window.
    /// </summary>
    internal static bool DevtoolsEnabled { get; set; }

    /// <summary>
    /// Where <see cref="Start"/> writes why it refused to run (tests only; the process's standard error otherwise).
    /// </summary>
    internal static TextWriter? ErrorOutputForTest { get; set; }

    /// <summary>The exit code of a run that had the devtools flag but no <c>UseDevtools()</c> call (upstream's is 2 too).</summary>
    internal const int DevtoolsMissingExitCode = 2;

    /// <summary>
    /// Tests only, as upstream's <c>StartApplicationForTest</c>: when set, <see cref="Start"/> hands it the builder, the
    /// arguments and the main window's factory instead of setting up the platform and running the lifetime (a test
    /// process has its own platform, and a real window is out of bounds).
    /// </summary>
    internal static Func<AppBuilder, string[], Func<Window>, int>? StartForTest { get; set; }

    // The shared tail of every Run, on an STA thread: set the platform up, capture the UI thread's queue, open the main
    // window, run.
    private static int Start(AppBuilder builder, string[] args, Func<Window> openMainWindow)
    {
        // The devtools flag with no UseDevtools() call (#63): an MCP client started this app and is waiting for the
        // protocol on stdout. A real window would leave it waiting, so say what is missing and stop, as upstream does.
        if (!DevtoolsEnabled && (args.Contains(DevtoolsFlag) || ProcessArgs().Contains(DevtoolsFlag)))
        {
            var error = ErrorOutputForTest ?? Console.Error;
            error.WriteLine($"{DevtoolsFlag}: this app has no devtools. Reference the package Isotope.UI.Devtools and call " +
                "UseDevtools() on the app's AppBuilder before IsotopeApp.Run; it reads the flag from the process's command line " +
                "(docs/guide/devtools.md).");
            return DevtoolsMissingExitCode;
        }
        return StartOnSta(builder, args, openMainWindow);
    }

    // The process's arguments without the program's path: an app may call Run without its args.
    private static string[] ProcessArgs() => Environment.GetCommandLineArgs()[1..];

    private static int StartOnSta(AppBuilder builder, string[] args, Func<Window> openMainWindow) => RunOnSta(() =>
    {
        if (StartForTest is { } start) return start(builder, args, openMainWindow);
        var lifetime = new ClassicDesktopStyleApplicationLifetime { Args = args, ShutdownMode = ShutdownMode.OnMainWindowClose };
        builder.SetupWithLifetime(lifetime);
        // As upstream's ReactorApp: the UI thread's queue is captured at startup.
        UIDispatcher = DispatcherQueue.ForUIThread;
        lifetime.MainWindow = openMainWindow();
        return lifetime.Start(args);
    });

    // Upstream's RunOnSta: on Windows, a caller on an MTA thread gets the run on a new STA thread, joined, with its
    // result or exception. Elsewhere, on an STA thread, and on a thread Avalonia's dispatcher already belongs to (the
    // app touched Avalonia before Run: moving would put the platform on another thread than its objects), it runs inline.
    internal static int RunOnSta(Func<int> run)
    {
        if (!OperatingSystem.IsWindows() || Thread.CurrentThread.GetApartmentState() == ApartmentState.STA
            || Dispatcher.FromThread(Thread.CurrentThread) is not null)
            return run();
        int result = 0;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { result = run(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return result;
    }
}
