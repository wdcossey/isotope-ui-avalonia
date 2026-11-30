using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Hosting;

namespace Isotope.UI.Devtools;

/// <summary>
/// What the tools share: the app's windows and their ids, the node registry, and the hop onto the UI thread. The MCP
/// server calls tools off the UI thread; every read of the tree and every input runs on it (<see cref="OnUi{T}"/>), as
/// upstream's <c>OnDispatcher</c>.
/// </summary>
internal sealed class DevtoolsSession(Func<IReadOnlyList<TopLevel>> windows, Func<TopLevel?> mainWindow)
{
    private readonly ConditionalWeakTable<TopLevel, string> _windowIds = new();
    private int _nextWindow = 2;

    public NodeRegistry Nodes { get; } = new();

    /// <summary>How long a tool waits for the UI thread to run its part.</summary>
    public TimeSpan UiTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a tool that needs a window waits for the app's first one to open.</summary>
    public TimeSpan WindowWait { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a tool waits for the app to settle after an action (best effort: then it answers anyway).</summary>
    public TimeSpan SettleTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Runs <paramref name="read"/> on the UI thread (inline when already there).</summary>
    public async Task<T> OnUi<T>(Func<T> read, CancellationToken ct = default)
    {
        if (Dispatcher.UIThread.CheckAccess()) return read();
        var operation = Dispatcher.UIThread.InvokeAsync(read);
        try
        {
            return await operation.GetTask().WaitAsync(UiTimeout, ct);
        }
        catch (Exception e) when (e is TimeoutException || (e is OperationCanceledException && ct.IsCancellationRequested))
        {
            // Not run later: an agent told an action failed must not see it happen when the UI thread frees up.
            operation.Abort();
            if (e is OperationCanceledException) throw;
            throw new DevtoolsException("timeout", $"The app's UI thread did not answer within {UiTimeout.TotalSeconds:0} s; it may be blocked. The call was not run.");
        }
    }

    /// <summary>Lets the UI thread run what is queued at or above background priority (render passes, layout).</summary>
    private async Task YieldToUi(CancellationToken ct)
    {
        try
        {
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background).GetTask().WaitAsync(UiTimeout, ct);
        }
        catch (TimeoutException)
        {
            throw new DevtoolsException("timeout", $"The app's UI thread did not answer within {UiTimeout.TotalSeconds:0} s; it may be blocked.");
        }
    }

    /// <summary>
    /// Waits until the app has settled: every host's render pass has run and layout is done, so the next tree or screenshot
    /// shows what an action caused. Best effort: an app that keeps changing gets its answer after <see cref="SettleTimeout"/>.
    /// </summary>
    public async Task SettleAsync(CancellationToken ct = default)
    {
        var clock = Stopwatch.StartNew();
        for (int pass = 0; ; pass++)
        {
            // An app that keeps changing (a timer, an effect that sets state each render) gets a frame's pause between
            // checks after the first few, rather than a busy loop on its UI thread.
            if (pass >= 3) await Task.Delay(16, ct);
            await YieldToUi(ct);
            var idle = await OnUi(() =>
            {
                var open = windows();
                foreach (var w in open) w.UpdateLayout();
                // A frame, so the composition scene that hit testing reads (a click's check of what is under the point)
                // is the laid-out tree's, not the last frame the render timer happened to draw.
                if (open.Count > 0) AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                return open.All(w => w.GetVisualDescendants().OfType<ReactorHostControl>().All(h => h.IsIdle));
            }, ct);
            if (idle || clock.Elapsed > SettleTimeout) return;
        }
    }

    /// <summary>Waits for the app's first window (a tool called while the app starts).</summary>
    public async Task WaitForWindowAsync(CancellationToken ct = default)
    {
        var clock = Stopwatch.StartNew();
        while (!await OnUi(() => windows().Count > 0, ct))
        {
            if (clock.Elapsed > WindowWait)
                throw DevtoolsException.NotReady($"The app has no window yet ({WindowWait.TotalSeconds:0} s after the call).");
            await Task.Delay(50, ct);
        }
    }

    // ── Windows (UI thread) ──

    /// <summary>The open windows with their ids: the main one is <c>main</c>, the others <c>win2</c>, <c>win3</c>… in the order first seen.</summary>
    public IReadOnlyList<(TopLevel Window, string Id)> Windows() => [.. windows().Select(w => (w, IdOf(w)))];

    public bool IsMain(TopLevel window) => ReferenceEquals(window, mainWindow());

    public string IdOf(TopLevel window)
    {
        if (_windowIds.TryGetValue(window, out var id)) return id;
        id = IsMain(window) && !_windowIds.Any(p => p.Value == "main") ? "main" : "win" + _nextWindow++;
        _windowIds.Add(window, id);
        return id;
    }

    /// <summary>The window <paramref name="id"/> names, or the only one when it is <c>null</c>.</summary>
    public (TopLevel Window, string Id) ResolveWindow(string? id)
    {
        var open = Windows();
        if (!string.IsNullOrEmpty(id))
        {
            foreach (var w in open)
                if (w.Id == id) return w;
            throw new DevtoolsException("unknown-window", $"No open window is '{id}'.", ActiveIds(open));
        }
        if (open.Count == 1) return open[0];
        if (open.Count == 0) throw DevtoolsException.NotReady("The app has no open window.");
        throw new DevtoolsException("window-required", "Several windows are open: pass 'window'.", ActiveIds(open));
    }

    private static JsonObject ActiveIds(IReadOnlyList<(TopLevel Window, string Id)> open) =>
        new() { ["activeIds"] = new JsonArray([.. open.Select(w => (JsonNode?)JsonValue.Create(w.Id))]) };

    /// <summary>Walks a window's tree, giving its visuals their ids.</summary>
    public TreeWalk Walk((TopLevel Window, string Id) window) => TreeWalk.Run(Nodes, window.Window, window.Id);

    /// <summary>
    /// The one node <paramref name="selectorText"/> names. A node id carries its window: with <paramref name="window"/> too,
    /// the two must agree (as upstream's). An id that was given out but whose control has left its window is <c>gone</c>.
    /// </summary>
    public (TreeWalk Walk, WalkedNode Node) Resolve(string? selectorText, string? window)
    {
        var selector = Selector.Parse(selectorText);
        if (selector.Kind == SelectorKind.NodeId)
        {
            var id = selector.NodeId!;
            var idWindow = Selector.WindowOf(id) ?? throw new DevtoolsException("invalid-selector", $"'{id}' is not a node id (r:<window>/…).");
            if (!string.IsNullOrEmpty(window) && window != idWindow)
                throw new DevtoolsException("window-mismatch", $"Node id '{id}' belongs to window '{idWindow}', but 'window' is '{window}'.",
                    new JsonObject { ["idWindow"] = idWindow, ["requested"] = window });
            var found = Windows().FirstOrDefault(w => w.Id == idWindow);
            if (found.Window is null) throw Missing(id, $"its window '{idWindow}' is not open");
            var walk = Walk(found);
            var node = walk.Nodes.FirstOrDefault(n => n.Id == id);
            return node is null ? throw Missing(id, "no control in the window has it") : (walk, node);
        }
        var target = Walk(ResolveWindow(window));
        return (target, selector.Single(target));
    }

    // "gone" for an id this session gave out, else "unknown-selector".
    private DevtoolsException Missing(string id, string why) => Nodes.WasAssigned(id)
        ? new("gone", $"Node '{id}' is gone: {why}. Walk the tree again for current ids.", new JsonObject { ["id"] = id })
        : new("unknown-selector", $"Node '{id}' is unknown: {why}.", new JsonObject { ["id"] = id });
}
