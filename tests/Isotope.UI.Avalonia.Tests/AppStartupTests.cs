using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Startup (#32), headless: upstream's one-line <c>IsotopeApp.Run&lt;TRoot&gt;(title, width, height)</c> and its function
/// form over the default app builder, and the builder-taking overloads they share. A test seam
/// (<see cref="IsotopeApp.StartForTest"/>) takes the builder and the main window's factory instead of starting the
/// platform, and the tests open that window headless: no real window.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class AppStartupTests : IDisposable
{
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;
    // The default builder registers the platform's services (#231): Windows' accessibility preferences there.
    private readonly IAccessibilityPreferences _previousPreferences = IsotopePlatformServices.AccessibilityPreferences;

    public void Dispose()
    {
        IsotopeApp.StartForTest = null;
        IsotopeApp.UIDispatcher = _previousDispatcher;
        IsotopePlatformServices.AccessibilityPreferences = _previousPreferences;
    }

    private sealed record Started(AppBuilder Builder, string[] Args, Func<Window> OpenMainWindow, ApartmentState Apartment);

    private const int ExitCode = 7;

    // Runs 'run' with the seam set, on a fresh MTA thread (as Main is under top-level statements; the test's own thread
    // already has Avalonia's dispatcher, so Run would stay on it), and returns what Run handed to the platform's start.
    private static Started Capture(Action run)
    {
        Started? started = null;
        IsotopeApp.StartForTest = (builder, args, open) =>
        {
            Assert.Null(started); // started once
            started = new Started(builder, args, open, Thread.CurrentThread.GetApartmentState());
            return ExitCode;
        };
        OnMtaThread(() => { run(); return 0; });
        return started ?? throw new InvalidOperationException("Run did not start the app");
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static List<string?> Texts(Control? root)
    {
        var found = new List<string?>();
        void Walk(Control? c)
        {
            switch (c)
            {
                case null: return;
                case TextBlock t: found.Add(t.Text); break;
                case Panel p: foreach (var child in p.Children) Walk(child); break;
                case Decorator d: Walk(d.Child); break;
                case ContentControl { Content: Control content }: Walk(content); break;
            }
        }
        Walk(root);
        return found;
    }

    private static Button OnlyButton(Control root)
    {
        Button? found = null;
        void Walk(Control? c)
        {
            switch (c)
            {
                case null: return;
                case Button b: found = b; break;
                case Panel p: foreach (var child in p.Children) Walk(child); break;
                case Decorator d: Walk(d.Child); break;
            }
        }
        Walk(root);
        return found ?? throw new InvalidOperationException("no button");
    }

    private static void AssertDefaultBuilder(AppBuilder builder)
    {
        Assert.Equal(typeof(DefaultApplication), builder.ApplicationType);
        // UsePlatformDetect: this OS's windowing backend (only Win32 names itself; X11 and macOS's leave the name
        // empty), drawn with Skia and shaped with HarfBuzz.
        Assert.NotNull(builder.WindowingSubsystemInitializer);
        if (OperatingSystem.IsWindows()) Assert.Equal("Win32", builder.WindowingSubsystemName);
        Assert.Equal("Skia", builder.RenderingSubsystemName);
        Assert.Equal("HarfBuzz", builder.TextShapingSubsystemName);
    }

    // The window a run opens hosts the counter: it renders, a click re-renders, closing it disposes the host.
    private static void AssertHostsTheCounter(Window window)
    {
        var host = Assert.IsType<IsotopeHostControl>(window.Content);
        Pump();
        Assert.Equal(["Clicked 0 times"], Texts(host));
        TestHost.Click(OnlyButton(host));
        Pump();
        Assert.Equal(["Clicked 1 times"], Texts(host));
        window.Close();
        Assert.Null(host.Child);
        Assert.True(host.IsIdle);
    }

    [AvaloniaFact]
    public void Run_TRoot_starts_the_default_builder_with_a_window_that_hosts_TRoot()
    {
        var started = Capture(() =>
        {
            #region run-app
            IsotopeApp.Run<CounterApp>("Counter", width: 400, height: 300);
            #endregion
        });
        AssertDefaultBuilder(started.Builder);
        Assert.Equal(Environment.GetCommandLineArgs().Skip(1), started.Args);
        // As upstream's: started on an STA thread on Windows, whatever the caller's apartment.
        if (OperatingSystem.IsWindows()) Assert.Equal(ApartmentState.STA, started.Apartment);

        var window = started.OpenMainWindow();
        Assert.Equal("Counter", window.Title);
        Assert.Equal(400, window.Width);
        Assert.Equal(300, window.Height);
        Assert.Equal(WindowState.Normal, window.WindowState);
        AssertHostsTheCounter(window);
    }

    [AvaloniaFact]
    public void Run_with_a_render_function_starts_the_default_builder_with_a_window_that_hosts_it()
    {
        int code = 0;
        var started = Capture(() => code = IsotopeApp.Run("Counter", Examples.Counter, width: 400, height: 300));
        Assert.Equal(ExitCode, code);
        AssertDefaultBuilder(started.Builder);
        Assert.Equal(Environment.GetCommandLineArgs().Skip(1), started.Args);
        if (OperatingSystem.IsWindows()) Assert.Equal(ApartmentState.STA, started.Apartment);

        var window = started.OpenMainWindow();
        Assert.Equal("Counter", window.Title);
        Assert.Equal(400, window.Width);
        Assert.Equal(300, window.Height);
        AssertHostsTheCounter(window);
    }

    [AvaloniaFact]
    public void Run_TRoot_with_no_arguments_takes_the_defaults_and_returns_the_exit_code()
    {
        int code = 0;
        var started = Capture(() => code = IsotopeApp.Run<CounterApp>());
        Assert.Equal(ExitCode, code);
        var window = started.OpenMainWindow();
        Assert.Equal(IsotopeAppDesktop.DefaultTitle, window.Title);
        Assert.True(double.IsNaN(window.Width));  // Avalonia's default size
        Assert.True(double.IsNaN(window.Height));
        Assert.Equal(WindowState.Normal, window.WindowState);
        Assert.Null(window.Icon);
        AssertHostsTheCounter(window);
    }

    [AvaloniaFact]
    public void FullScreen_icon_and_configure_reach_the_window_and_its_host_before_the_root_mounts()
    {
        // Avalonia's WindowIcon needs the platform, so Run takes a factory and calls it only when the window opens.
        var icon = new WindowIcon(new WriteableBitmap(new PixelSize(16, 16), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul));
        var iconsBuilt = 0;
        var renders = 0;
        var configured = new List<(IsotopeHostControl Host, int Renders, Control? Child, object? Parent)>();
        RenderErrorHandler handler = e => TextBlock("handled");
        var started = Capture(() => IsotopeApp.Run("Probe", _ => { renders++; return TextBlock("root"); },
            fullScreen: true, icon: () => { iconsBuilt++; return icon; }, configure: host =>
            {
                configured.Add((host, renders, host.Child, host.Parent));
                host.RenderErrorHandler = handler;
            }));
        Assert.Empty(configured); // on the UI thread once the app runs, not inside Run's setup
        Assert.Equal(0, iconsBuilt);

        var window = started.OpenMainWindow();
        Assert.Equal(1, iconsBuilt);
        var host = Assert.IsType<IsotopeHostControl>(window.Content);
        var (configuredHost, rendersThen, childThen, parentThen) = Assert.Single(configured);
        Assert.Same(host, configuredHost);
        Assert.Same(window, parentThen); // as upstream's: the host of a created window
        Assert.Equal(0, rendersThen);
        Assert.Null(childThen);
        Assert.Same(handler, host.RenderErrorHandler);
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        Assert.Same(icon, window.Icon);
        Pump();
        Assert.Equal(1, renders);
        Assert.Equal(["root"], Texts(host));
        window.Close();
    }

    [AvaloniaFact]
    public void A_throwing_configure_disposes_the_host_closes_the_window_and_propagates()
    {
        IsotopeHostControl? configuredHost = null;
        var closed = 0;
        var renders = 0;
        var started = Capture(() => IsotopeApp.Run<CounterApp>(AppBuilder.Configure<TestApp>(), "Throws", configure: host =>
        {
            configuredHost = host;
            ((Window)host.Parent!).Closed += (_, _) => closed++;
            throw new InvalidOperationException("configure failed");
        }));

        var ex = Assert.Throws<InvalidOperationException>(() => started.OpenMainWindow());
        Assert.Equal("configure failed", ex.Message);
        Assert.NotNull(configuredHost);
        Assert.Throws<ObjectDisposedException>(() => configuredHost.Mount(_ => { renders++; return TextBlock("x"); }));
        Assert.Equal(1, closed);
        Pump();
        Assert.Equal(0, renders);
        Assert.Null(configuredHost.Child);
    }

    [AvaloniaFact]
    public void A_configure_that_closes_the_window_disposes_the_host_and_throws()
    {
        IsotopeHostControl? configuredHost = null;
        var started = Capture(() => IsotopeApp.Run<CounterApp>(AppBuilder.Configure<TestApp>(), "Closes", configure: host =>
        {
            configuredHost = host;
            ((Window)host.Parent!).Close();
        }));

        Assert.Throws<InvalidOperationException>(() => started.OpenMainWindow());
        Assert.NotNull(configuredHost);
        Assert.Throws<ObjectDisposedException>(() => configuredHost.Mount(_ => TextBlock("x")));
        Pump();
        Assert.Null(configuredHost.Child);
    }

    [AvaloniaFact]
    public void The_builder_overloads_start_the_app_builder_with_its_arguments()
    {
        var builder = AppBuilder.Configure<TestApp>();
        int code = 0;
        var started = Capture(() => code = IsotopeApp.Run<CounterApp>(builder, "Own builder", ["--flag"], width: 200));
        Assert.Equal(ExitCode, code);
        Assert.Same(builder, started.Builder);
        Assert.Equal(["--flag"], started.Args);
        if (OperatingSystem.IsWindows()) Assert.Equal(ApartmentState.STA, started.Apartment);
        var window = started.OpenMainWindow();
        Assert.Equal("Own builder", window.Title);
        Assert.Equal(200, window.Width);
        Assert.True(double.IsNaN(window.Height));
        AssertHostsTheCounter(window);

        started = Capture(() => IsotopeApp.Run(builder, "Function", Examples.Counter));
        Assert.Same(builder, started.Builder);
        Assert.Empty(started.Args);
        window = started.OpenMainWindow();
        Assert.Equal("Function", window.Title);
        AssertHostsTheCounter(window);
    }

    [AvaloniaFact]
    public void The_default_builder_runs_its_application_on_the_detected_platform_with_the_Fluent_theme()
    {
        AssertDefaultBuilder(IsotopeApp.CreateDefaultAppBuilder());
        var app = new DefaultApplication();
        app.Initialize();
        Assert.Single(app.Styles.OfType<FluentTheme>());
    }

    // An MTA caller, as Main is under top-level statements.
    private static T OnMtaThread<T>(Func<T> body)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = body(); }
            catch (Exception e) { error = e; }
        });
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    [Fact]
    public void RunOnSta_moves_an_MTA_caller_to_an_STA_thread_on_Windows_and_returns_its_result_or_exception()
    {
        var (callerThread, ranOn, apartment, result) = OnMtaThread(() =>
        {
            int thread = 0;
            var state = ApartmentState.Unknown;
            var value = IsotopeApp.RunOnSta(() =>
            {
                thread = Environment.CurrentManagedThreadId;
                state = Thread.CurrentThread.GetApartmentState();
                return 42;
            });
            return (Environment.CurrentManagedThreadId, thread, state, value);
        });
        Assert.Equal(42, result);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(ApartmentState.STA, apartment);
            Assert.NotEqual(callerThread, ranOn);
        }
        else
        {
            Assert.Equal(callerThread, ranOn); // inline: apartments are a Windows notion
        }

        var ex = OnMtaThread(() => Record.Exception(() => IsotopeApp.RunOnSta(() => throw new InvalidOperationException("startup failed"))));
        Assert.Equal("startup failed", Assert.IsType<InvalidOperationException>(ex).Message);
    }

    [Fact]
    public void RunOnSta_runs_an_STA_caller_inline()
    {
        if (!OperatingSystem.IsWindows()) return; // STA threads exist on Windows only
        int caller = 0, ranOn = -1;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            caller = Environment.CurrentManagedThreadId;
            try { IsotopeApp.RunOnSta(() => { ranOn = Environment.CurrentManagedThreadId; return 0; }); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
        Assert.Equal(caller, ranOn);
    }

    // #63: an MCP client starts an app with the devtools flag and waits for the protocol on stdout. An app with no
    // UseDevtools() call must not open a real window there: it says what is missing and exits with 2, as upstream's.
    [Fact]
    public void The_devtools_flag_without_UseDevtools_is_refused_with_exit_code_2_and_a_message()
    {
        var error = new StringWriter();
        bool started = false;
        IsotopeApp.StartForTest = (_, _, _) => { started = true; return ExitCode; };
        IsotopeApp.ErrorOutputForTest = error;
        try
        {
            var code = IsotopeApp.Run(AppBuilder.Configure<Application>(), "Counter", Examples.Counter, ["--isotope-devtools"]);
            Assert.Equal(2, code);
            Assert.False(started);
            Assert.Contains("Isotope.UI.Devtools", error.ToString());
            Assert.Contains("UseDevtools()", error.ToString());
        }
        finally
        {
            IsotopeApp.ErrorOutputForTest = null;
        }
    }

    [Fact]
    public void The_devtools_flag_with_UseDevtools_starts_the_app()
    {
        bool started = false;
        IsotopeApp.StartForTest = (_, _, _) => { started = true; return ExitCode; };
        IsotopeApp.DevtoolsEnabled = true; // what the devtools package's UseDevtools() sets
        try
        {
            Assert.Equal(ExitCode, IsotopeApp.Run(AppBuilder.Configure<Application>(), "Counter", Examples.Counter, ["--isotope-devtools"]));
            Assert.True(started);
        }
        finally
        {
            IsotopeApp.DevtoolsEnabled = false;
        }
    }

    [Fact]
    public void RunOnSta_stays_inline_on_an_MTA_thread_that_already_has_Avalonias_dispatcher()
    {
        var (caller, ranOn) = OnMtaThread(() =>
        {
            _ = Dispatcher.CurrentDispatcher; // the app touched Avalonia on this thread before Run
            int thread = 0;
            IsotopeApp.RunOnSta(() => { thread = Environment.CurrentManagedThreadId; return 0; });
            return (Environment.CurrentManagedThreadId, thread);
        });
        Assert.Equal(caller, ranOn);
    }

    // #224: IsotopeApp.Windows and PrimaryWindow list the windows IsotopeApp opened. Each test starts with none listed (a
    // window another test left open is closed first: the assembly runs one test at a time).
    private static void CloseListedWindows()
    {
        foreach (var w in IsotopeApp.Windows) w.Close();
        Assert.Empty(IsotopeApp.Windows);
        Assert.Null(IsotopeApp.PrimaryWindow);
    }

    [AvaloniaFact]
    public void Windows_lists_the_open_windows_in_the_order_they_opened_and_PrimaryWindow_is_the_first()
    {
        CloseListedWindows();
        var a = IsotopeApp.OpenWindow("A", Examples.Counter);
        var b = IsotopeApp.OpenWindow("B", Examples.Counter);
        var before = IsotopeApp.Windows;
        var c = IsotopeApp.OpenWindow("C", Examples.Counter);
        Assert.Equal([a, b], before); // a snapshot: a later open doesn't change it
        Assert.False(before is Window[]); // nor can a caller change it
        Assert.Equal([a, b, c], IsotopeApp.Windows);
        Assert.Same(a, IsotopeApp.PrimaryWindow);

        // A window the app builds itself isn't IsotopeApp's, even with a host in it.
        var own = new Window { Content = new IsotopeHostControl(Examples.Counter) };
        own.Show();
        Assert.DoesNotContain(own, IsotopeApp.Windows);
        own.Close();

        b.Close();
        Assert.Equal([a, c], IsotopeApp.Windows);
        Assert.Same(a, IsotopeApp.PrimaryWindow);
        // As upstream's: when the primary closes, the next window still open is the primary.
        a.Close();
        Assert.Equal([c], IsotopeApp.Windows);
        Assert.Same(c, IsotopeApp.PrimaryWindow);
        c.Close();
        Assert.Empty(IsotopeApp.Windows);
        Assert.Null(IsotopeApp.PrimaryWindow);
    }

    [AvaloniaFact]
    public void Windows_and_PrimaryWindow_can_be_read_off_the_UI_thread()
    {
        CloseListedWindows();
        var window = IsotopeApp.OpenWindow("A", Examples.Counter);
        var (windows, primary) = OnMtaThread(() => (IsotopeApp.Windows, IsotopeApp.PrimaryWindow));
        Assert.Equal([window], windows);
        Assert.Same(window, primary);
        window.Close();
    }

    [AvaloniaFact]
    public void The_window_Run_opens_is_the_PrimaryWindow()
    {
        CloseListedWindows();
        var started = Capture(() => IsotopeApp.Run<CounterApp>("Counter"));
        Assert.Null(IsotopeApp.PrimaryWindow); // nothing opens before the app runs
        var window = started.OpenMainWindow();
        Assert.Same(window, IsotopeApp.PrimaryWindow);
        Assert.Equal([window], IsotopeApp.Windows);
        window.Close();
        Assert.Null(IsotopeApp.PrimaryWindow);
    }

    [AvaloniaFact]
    public void A_window_is_listed_once_configure_has_run_and_unlisted_before_its_host_is_disposed()
    {
        CloseListedWindows();
        var other = IsotopeApp.OpenWindow("Other", Examples.Counter);
        Window? window = null;
        bool? listedInConfigure = null, listedInRender = null, listedInCleanup = null;
        window = IsotopeApp.OpenWindow("A", ctx =>
        {
            listedInRender = IsotopeApp.Windows.Contains(window!);
            ctx.UseEffect(() => () => listedInCleanup = IsotopeApp.Windows.Contains(window!), Array.Empty<object>());
            return TextBlock("root");
        }, configure: host => listedInConfigure = IsotopeApp.Windows.Contains((Window)host.Parent!));
        // As upstream's OpenWindowCore: configure runs before the window is registered.
        Assert.False(listedInConfigure);
        Assert.Equal([other, window], IsotopeApp.Windows);
        Pump(); // the root renders and its effect runs
        Assert.True(listedInRender);
        window.Close();
        Assert.False(listedInCleanup);
        Assert.Equal([other], IsotopeApp.Windows);
        other.Close();
    }

    [AvaloniaFact]
    public void A_failed_open_leaves_no_window_listed()
    {
        CloseListedWindows();
        Assert.Throws<InvalidOperationException>(() =>
            IsotopeApp.OpenWindow("Throws", Examples.Counter, configure: _ => throw new InvalidOperationException("configure failed")));
        Assert.Empty(IsotopeApp.Windows);
        Assert.Throws<InvalidOperationException>(() =>
            IsotopeApp.OpenWindow("Closes", Examples.Counter, configure: host => ((Window)host.Parent!).Close()));
        Assert.Empty(IsotopeApp.Windows);
        Assert.Null(IsotopeApp.PrimaryWindow);
    }

    [AvaloniaFact]
    public void A_failed_open_whose_close_is_cancelled_or_fails_still_disposes_its_host()
    {
        CloseListedWindows();
        Window? window = null;
        IsotopeHostControl? configured = null;
        EventHandler<WindowClosingEventArgs> cancel = (_, e) => e.Cancel = true;
        Assert.Throws<InvalidOperationException>(() => IsotopeApp.OpenWindow("Cancels", Examples.Counter, configure: host =>
        {
            configured = host;
            window = (Window)host.Parent!;
            window.Closing += cancel; // as a guard against closing would
            throw new InvalidOperationException("configure failed");
        }));
        Assert.NotNull(configured);
        Assert.Throws<ObjectDisposedException>(() => configured.Mount(_ => TextBlock("x")));
        Assert.Empty(IsotopeApp.Windows);
        window!.Closing -= cancel;
        window.Close();

        // A Closing handler that throws: the open's own exception propagates, and the host is still disposed.
        EventHandler<WindowClosingEventArgs> fail = (_, _) => throw new InvalidOperationException("closing failed");
        var ex = Assert.Throws<InvalidOperationException>(() => IsotopeApp.OpenWindow("Fails", Examples.Counter, configure: host =>
        {
            configured = host;
            window = (Window)host.Parent!;
            window.Closing += fail;
            throw new InvalidOperationException("configure failed");
        }));
        Assert.Equal("configure failed", ex.Message);
        Assert.Throws<ObjectDisposedException>(() => configured.Mount(_ => TextBlock("x")));
        Assert.Empty(IsotopeApp.Windows);
        window.Closing -= fail;
        window.Close();
    }

    // #224: upstream's samples hand the host's reconciler to a library from Run's configure (host.Reconciler).
    [AvaloniaFact]
    public void The_hosts_Reconciler_is_public_and_renders_its_tree()
    {
        Assert.True(typeof(IsotopeHostControl).GetProperty(nameof(IsotopeHostControl.Reconciler))!.GetMethod!.IsPublic);
        CloseListedWindows();
        Reconciler? configured = null;
        var window = IsotopeApp.OpenWindow("A", _ => TextBlock("root"), configure: host => configured = host.Reconciler);
        var host = Assert.IsType<IsotopeHostControl>(window.Content);
        Pump();
        Assert.NotNull(configured);
        Assert.Same(configured, host.Reconciler); // one for the host's lifetime
        Assert.Same(host, configured.Owner); // the reconciler of this host's tree
        Assert.IsType<TextBlockElement>(Reconciler.GetElementTag(host.Child!));
        window.Close();
    }
}

#region counter-app
public sealed class CounterApp : Component
{
    public override Element Render()
    {
        var (count, setCount) = UseState(0);
        return VStack(
            TextBlock($"Clicked {count} times"),
            Button("Click", () => setCount(count + 1)));
    }
}
#endregion
