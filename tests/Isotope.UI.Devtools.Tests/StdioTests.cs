using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Isotope.UI.Devtools.Tests;

/// <summary>
/// End to end, as an agent's MCP client runs it: the built test app (its DLL, runtimeconfig and deps file, copied next to
/// these tests) started with the devtools flag as a child process, spoken to over its stdin and stdout by the SDK's client.
/// </summary>
public sealed class StdioTests
{
    // A server that breaks the protocol (a stray line on stdout) leaves the client waiting: fail instead of hanging.
    private const int Timeout = 120_000;

    private static string App => Path.Combine(AppContext.BaseDirectory, "Isotope.UI.Devtools.TestApp.dll");

    private static readonly string[] AllTools =
        ["click", "components", "focus", "key", "screenshot", "scroll", "select", "state", "toggle", "tree", "type", "version", "waitFor", "windows"];

    private static async Task<McpClient> StartAsync(Action<string> stderr, CancellationToken ct)
    {
        Assert.True(File.Exists(App), App + " is missing");
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "devtools-test-app",
            Command = "dotnet",
            Arguments = [App, "--isotope-devtools"],
            StandardErrorLines = stderr,
        });
        return await McpClient.CreateAsync(transport, cancellationToken: ct);
    }

    private static async Task<JsonObject> Call(McpClient client, string tool, Dictionary<string, object?>? args, CancellationToken ct)
    {
        var result = await client.CallToolAsync(tool, args, cancellationToken: ct);
        var json = JsonNode.Parse(Assert.IsType<TextContentBlock>(result.Content.Last()).Text)!.AsObject();
        Assert.False(result.IsError == true, tool + " failed: " + json.ToJsonString());
        return json;
    }

    private static string? TextOf(JsonObject tree, string id) =>
        (string?)tree["nodes"]!.AsArray().Single(n => (string?)n!["id"] == id)!["text"];

    [Fact(Timeout = Timeout)]
    public async Task An_agent_reads_the_tree_clicks_and_sees_the_state_change_in_the_next_tree_state_and_screenshot()
    {
        var ct = TestContext.Current.CancellationToken;
        var stderr = new ConcurrentQueue<string>();
        await using var client = await StartAsync(stderr.Enqueue, ct);
        Assert.Equal("isotope-devtools", client.ServerInfo?.Name);
        Assert.Contains("Isotope.UI.Avalonia", client.ServerInstructions ?? "");
        var tools = await client.ListToolsAsync(cancellationToken: ct);
        Assert.Equal(AllTools, tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.True(tools.Single(t => t.Name == "tree").ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.NotEqual(true, tools.Single(t => t.Name == "click").ProtocolTool.Annotations?.ReadOnlyHint);

        var windows = await Call(client, "windows", null, ct);
        Assert.Equal("main", (string?)windows["windows"]![0]!["id"]);
        Assert.Equal("Devtools test app", (string?)windows["windows"]![0]!["title"]);

        var before = await Call(client, "tree", null, ct);
        Assert.Equal("Clicked 0 times", TextOf(before, "r:main/App/Counter/#count"));
        // The flag turned source mapping on (#155), and the test app is a Debug build: each node a factory built says where.
        var source = before["nodes"]!.AsArray().Single(n => (string?)n!["id"] == "r:main/App/Counter/#count")!["source"]!;
        Assert.Equal("Program.cs", Path.GetFileName(((string)source["file"]!).Replace('\\', '/')));
        var bySource = await Call(client, "tree", new() { ["selector"] = $"{{file:'Program.cs',line:{(int)source["line"]!}}}" }, ct);
        Assert.Equal("r:main/App/Counter/#count", (string?)bySource["nodes"]![0]!["id"]);

        var clicked = await Call(client, "click", new() { ["selector"] = "#increment" }, ct);
        Assert.Equal("r:main/App/Counter/#increment", (string?)clicked["id"]);
        var after = await Call(client, "tree", new() { ["selector"] = "r:main/App/Counter" }, ct);
        Assert.Equal("Clicked 1 times", TextOf(after, "r:main/App/Counter/#count"));

        var state = await Call(client, "state", new() { ["selector"] = "Counter" }, ct);
        Assert.Equal(1, (int)state["hooks"]![0]!["value"]!);

        var typed = await Call(client, "type", new() { ["selector"] = "#name", ["text"] = "Ada" }, ct);
        Assert.Equal("Ada", (string?)typed["text"]);
        var waited = await Call(client, "waitFor", new() { ["predicate"] = new Dictionary<string, object?> { ["selector"] = "#greeting", ["textEquals"] = "Hello, Ada" }, ["timeoutMs"] = 5000 }, ct);
        Assert.True((bool)waited["ok"]!);
        var scrolled = await Call(client, "scroll", new() { ["selector"] = "#rows", ["by"] = new Dictionary<string, object?> { ["vertical"] = 60 } }, ct);
        Assert.Equal(60, (double)scrolled["scrollOffsetPx"]!["vertical"]!);

        var shot = await client.CallToolAsync("screenshot", new Dictionary<string, object?> { ["selector"] = "#count" }, cancellationToken: ct);
        Assert.NotEqual(true, shot.IsError);
        var png = Assert.IsType<ImageContentBlock>(shot.Content[0]).DecodedData.ToArray();
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);

        var version = await Call(client, "version", null, ct);
        Assert.NotEqual(Environment.ProcessId, (int)version["pid"]!);
        Assert.StartsWith("Isotope.UI.Devtools.TestApp ", (string?)version["build"]);

        // A failing call is an error result with its code, and the server keeps running.
        var failed = await client.CallToolAsync("click", new Dictionary<string, object?> { ["selector"] = "#no-such-control" }, cancellationToken: ct);
        Assert.True(failed.IsError);
        Assert.Contains("\"unknown-selector\"", Assert.IsType<TextContentBlock>(failed.Content.Last()).Text);
        Assert.Equal("Clicked 1 times", TextOf(await Call(client, "tree", null, ct), "r:main/App/Counter/#count"));

        // The app's own Console.WriteLine went to stderr, not into the protocol.
        Assert.Contains("Devtools test app rendered", stderr);
    }

    private static async Task Send(Process app, string line)
    {
        await app.StandardInput.WriteLineAsync(line);
        await app.StandardInput.FlushAsync();
    }

    // The next line on stdout, which must be a JSON-RPC message.
    private static async Task<JsonNode> Reply(Process app, CancellationToken ct)
    {
        var line = await app.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60), ct)
            ?? throw new Xunit.Sdk.XunitException("the app closed stdout");
        return JsonNode.Parse(line) ?? throw new Xunit.Sdk.XunitException("not JSON: " + line);
    }

    [Fact(Timeout = Timeout)]
    public async Task Closing_stdin_ends_the_app_and_nothing_but_the_protocol_reaches_stdout()
    {
        var ct = TestContext.Current.CancellationToken;
        using var app = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { App, "--isotope-devtools" },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        try
        {
            await Session(app, ct);
        }
        finally
        {
            if (!app.HasExited) app.Kill(entireProcessTree: true);
        }
    }

    private static async Task Session(Process app, CancellationToken ct)
    {
        var stderr = app.StandardError.ReadToEndAsync(ct);
        // A session, as a client starts one, and a call that waits for the app's window: the app is up and has rendered.
        await Send(app, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        var initialized = await Reply(app, ct);
        Assert.Equal("isotope-devtools", (string?)initialized["result"]!["serverInfo"]!["name"]);
        await Send(app, """{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        await Send(app, """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"tree","arguments":{"selector":"#count"}}}""");
        Assert.Equal(2, (int)(await Reply(app, ct))["id"]!);

        // The client goes: the app shuts down, and wrote nothing else to stdout.
        app.StandardInput.Close();
        var rest = app.StandardOutput.ReadToEndAsync(ct);
        var exited = app.WaitForExitAsync(ct);
        Assert.Same(exited, await Task.WhenAny(exited, Task.Delay(60_000, ct)));
        Assert.Equal(0, app.ExitCode);
        Assert.Equal("", (await rest).Trim());
        Assert.Contains("Devtools test app rendered", await stderr);
    }
}
