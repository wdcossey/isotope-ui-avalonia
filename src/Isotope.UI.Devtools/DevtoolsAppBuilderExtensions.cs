using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;
using Isotope.UI.Devtools;
using Isotope.UI.Diagnostics;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Isotope.UI;

/// <summary>
/// Live devtools for coding agents (#63): <c>builder.UseDevtools()</c> on the app's <see cref="AppBuilder"/>. Started with
/// the <see cref="Flag"/> (<c>--isotope-devtools</c>), the app runs on Avalonia's headless platform, drawn with Skia, and
/// is an MCP server over its own stdin and stdout: an agent's MCP client launches it and drives it. Without the flag,
/// the call changes nothing.
/// </summary>
/// <remarks>
/// <para><b>Security.</b> No port and no token: only the process that started the app can talk to it, over the pipes it
/// holds. Call it under <c>#if DEBUG</c>, so a release build has no devtools.</para>
/// <para><b>Output.</b> stdout carries the protocol, so the flag moves <see cref="Console.Out"/> to stderr: the app's own
/// console output goes there.</para>
/// <para><b>Lifetime.</b> When the client closes its end of stdin (a reload is the client restarting the server), the app
/// shuts down. The app's windows are headless: <c>windows</c>, <c>tree</c> and <c>screenshot</c> show them as Avalonia
/// lays them out and renders them.</para>
/// </remarks>
public static class DevtoolsAppBuilderExtensions
{
    /// <summary>The command-line flag that turns devtools on: <c>dotnet run --project MyApp -- --isotope-devtools</c>.</summary>
    public const string Flag = IsotopeApp.DevtoolsFlag;

    private static bool s_started;

    // The name UseHeadless gives the windowing subsystem, read on the flag's path only: a run without the flag builds no
    // second builder. UseHeadless always names it; were it ever null, a builder that chose no subsystem would compare
    // equal to it, so that fails here instead.
    internal static string HeadlessName => AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).WindowingSubsystemName
        ?? throw new InvalidOperationException("UseHeadless gave the windowing subsystem no name.");

    /// <summary>
    /// Turns devtools on for this run when the process was started with <see cref="Flag"/>: the headless platform instead
    /// of the one the builder chose, and the MCP server over stdin and stdout once the app is set up. Without the flag,
    /// returns <paramref name="builder"/> unchanged. Call it after the builder's platform calls (<c>UsePlatformDetect</c>)
    /// and before <c>IsotopeApp.Run</c> (or the builder's own start).
    /// </summary>
    /// <param name="builder">The app's builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="InvalidOperationException">This package's version is not the Isotope.UI.Avalonia library's (they ship
    /// together); or, once the app is set up, a platform call after this one put a real platform back.</exception>
    public static AppBuilder UseDevtools(this AppBuilder builder) => UseDevtools(builder, Environment.GetCommandLineArgs()[1..]);

    /// <summary><see cref="UseDevtools(AppBuilder)"/> with the arguments to look for the flag in (tests).</summary>
    internal static AppBuilder UseDevtools(AppBuilder builder, string[] args, Stream? input = null, Stream? output = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!args.Contains(Flag)) return builder;
        CheckVersions();
        if (s_started) return builder;
        s_started = true;
        // The protocol's streams, taken before Console.Out moves to stderr: nothing the app prints can reach stdout.
        var stdin = input ?? Console.OpenStandardInput();
        var stdout = output ?? Console.OpenStandardOutput();
        Console.SetOut(Console.Error);
        IsotopeApp.DevtoolsEnabled = true;
        // Source mapping's runtime flag (#155): in a build with the source-map generator (Debug, by default), each element
        // a factory call builds from now on carries its call site, which tree reports. Set before the app renders anything.
        IsotopeSourceMap.Enabled = true;
        return builder
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .AfterSetup(b =>
            {
                // A platform call after this one (UsePlatformDetect) would have put a real window back: say so, before
                // anything opens, rather than run a real window under an MCP client.
                CheckPlatform(b);
                DevtoolsServer.Start(stdin, stdout);
            });
    }

    // A platform call after UseDevtools() (UsePlatformDetect) puts a real window back: say so before anything opens, rather
    // than run a real window under an MCP client.
    internal static void CheckPlatform(AppBuilder builder)
    {
        if (builder.WindowingSubsystemName != HeadlessName)
            throw new InvalidOperationException($"{Flag}: the app's builder uses the {builder.WindowingSubsystemName} platform, not the " +
                "headless one: call UseDevtools() after the builder's platform calls (UsePlatformDetect…).");
    }

    // The package reads the library's internals (the reconciler's component nodes, hook tables): one version of both.
    internal static void CheckVersions()
    {
        var library = Versions.Of(typeof(IsotopeApp).Assembly);
        var devtools = Versions.Of(typeof(DevtoolsAppBuilderExtensions).Assembly);
        if (library != devtools)
            throw new InvalidOperationException($"Isotope.UI.Devtools {devtools} needs Isotope.UI.Avalonia {devtools}, not {library}: " +
                "reference the same version of both (restore again if an old package was cached).");
    }
}

/// <summary>The MCP server over the app's stdin and stdout, and what ends the app with it.</summary>
internal static class DevtoolsServer
{
    public const string Name = "isotope-devtools";

    public const string Instructions =
        "This server is a running Isotope.UI.Avalonia app (React-style C# components on Avalonia 12), on the headless platform. " +
        "Look with windows, tree (the element tree with bounds, text, the component that rendered each node and, in a Debug build, " +
        "the source file and line of the factory call that built it), screenshot, " +
        "components and state (the hooks' values). Act with click, type, key, toggle, select, scroll and focus: real pointer and " +
        "keyboard input, after which the app settles, so the next tree shows the result; waitFor waits for the tree to match. " +
        "Select controls by node id from tree (r:main/Counter/#increment), #automationId, [name='Save'], a type path (Button[1]), " +
        "or the source line that built them ({file:'Counter.cs',line:12} or {component:'Counter',line:12}). " +
        "Ids stay the same across calls while the control lives. To see a code change, rebuild and restart this server.";

    /// <summary>The server's options: its name and version, the instructions, the tools over <paramref name="session"/>.</summary>
    public static McpServerOptions Options(DevtoolsSession session) => new()
    {
        ServerInfo = new Implementation { Name = Name, Title = "Isotope devtools", Version = Versions.Of(typeof(DevtoolsServer).Assembly) },
        ServerInstructions = Instructions,
        ToolCollection = [.. new DevtoolsTools(session).Create()],
    };

    /// <summary>A session over the app's desktop lifetime: its windows, its main window.</summary>
    public static DevtoolsSession DesktopSession() => new(
        () => Lifetime()?.Windows.Where(w => w.PlatformImpl is not null).Cast<TopLevel>().ToList() ?? [],
        () => Lifetime()?.MainWindow);

    private static IClassicDesktopStyleApplicationLifetime? Lifetime() =>
        Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    /// <summary>Runs the server on the thread pool; when the client goes (stdin closes) or it fails, the app shuts down.</summary>
    public static void Start(Stream input, Stream output)
    {
        var server = McpServer.Create(new StreamServerTransport(input, output, Name), Options(DesktopSession()));
        _ = Task.Run(async () =>
        {
            int exitCode = 0;
            try
            {
                await server.RunAsync();
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("isotope-devtools: the MCP server stopped: " + e);
                exitCode = 1;
            }
            finally
            {
                try { await server.DisposeAsync(); }
                catch (Exception e) { Console.Error.WriteLine("isotope-devtools: closing the MCP server failed: " + e); }
                Dispatcher.UIThread.Post(() =>
                {
                    if (Application.Current?.ApplicationLifetime is IControlledApplicationLifetime lifetime) lifetime.Shutdown(exitCode);
                });
            }
        });
    }
}
