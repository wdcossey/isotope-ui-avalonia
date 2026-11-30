using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using ModelContextProtocol.Protocol;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Isotope.UI.Devtools.Tests.TestApplication))]
// One test at a time, as the library's tests (#105): Avalonia's statics expect one thread.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Isotope.UI.Devtools.Tests;

public sealed class TestApplication : Application
{
    // The Fluent theme gives the controls their templates, as in an app; Skia draws real frames for screenshot.
    public override void Initialize() => Styles.Add(new FluentTheme());

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApplication>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// A headless window hosting a root component, with a devtools session over it and its windows: the tools run here as
/// they run in an app, on the UI thread, through the same session, input and settling.
/// </summary>
internal sealed class Harness : IDisposable
{
    private readonly List<Window> _windows = [];

    private Harness() => Tools = new DevtoolsTools(Session);

    public DevtoolsSession Session => field ??= new DevtoolsSession(
        () => [.. _windows.Where(w => w.PlatformImpl is not null)], () => _windows.FirstOrDefault()) { WindowWait = TimeSpan.FromSeconds(1) };

    public DevtoolsTools Tools { get; }
    public Window Window => _windows[0];
    public ReactorHostControl Host => (ReactorHostControl)Window.Content!;

    public static Harness Open(Func<RenderContext, Element> root, double width = 600, double height = 600)
    {
        var harness = new Harness();
        harness.OpenWindow(root, "Devtools test", width, height);
        return harness;
    }

    public Window OpenWindow(Func<RenderContext, Element> root, string title, double width = 600, double height = 600)
    {
        var host = new ReactorHostControl();
        var window = new Window
        {
            Title = title, Width = width, Height = height, SizeToContent = SizeToContent.Manual, Background = Brushes.White, Content = host,
        };
        host.Mount(root);
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A successful result's JSON (its last text block).</summary>
    public static JsonObject Ok(CallToolResult result)
    {
        var json = Parse(result);
        Assert.False(result.IsError == true, "the tool failed: " + json.ToJsonString());
        return json;
    }

    /// <summary>A failed result's error object; checks its code.</summary>
    public static JsonObject Error(CallToolResult result, string code)
    {
        var json = Parse(result);
        Assert.True(result.IsError == true, "the tool succeeded: " + json.ToJsonString());
        var error = json["error"]!.AsObject();
        Assert.Equal(code, (string?)error["code"]);
        return error;
    }

    private static JsonObject Parse(CallToolResult result) =>
        JsonNode.Parse(Assert.IsType<TextContentBlock>(result.Content.Last()).Text)!.AsObject();

    /// <summary>The tree's nodes.</summary>
    public async Task<List<JsonObject>> Nodes(string? selector = null, string? view = null, string? window = null) =>
        [.. Ok(await Tools.Tree(selector, window, view))["nodes"]!.AsArray().Select(n => n!.AsObject())];

    /// <summary>The node with this id.</summary>
    public static JsonObject Node(List<JsonObject> nodes, string id) =>
        nodes.SingleOrDefault(n => (string?)n["id"] == id) ?? throw new Xunit.Sdk.XunitException($"no node {id} in:\n" + string.Join("\n", nodes.Select(n => n["id"])));

    public static string? Text(List<JsonObject> nodes, string id) => (string?)Node(nodes, id)["text"];
}
