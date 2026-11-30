using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvKey = Avalonia.Input.Key;

namespace Isotope.UI.Devtools;

/// <summary>The <c>by</c> argument of <c>scroll</c>: pixels to scroll, right and down positive.</summary>
internal sealed record ScrollBy(
    [property: JsonPropertyName("horizontal"), Description("Pixels to scroll right (negative: left).")] double? Horizontal = null,
    [property: JsonPropertyName("vertical"), Description("Pixels to scroll down (negative: up).")] double? Vertical = null);

/// <summary>The <c>predicate</c> argument of <c>waitFor</c>, as upstream's.</summary>
internal sealed record WaitPredicate(
    [property: JsonPropertyName("selector"), Description("The controls to watch (a node id, #automationId, [name='…'], a type path or a source line).")] string? Selector = null,
    [property: JsonPropertyName("textEquals"), Description("A match's text equals this.")] string? TextEquals = null,
    [property: JsonPropertyName("textMatches"), Description("A match's text matches this .NET regular expression (200 ms limit).")] string? TextMatches = null,
    [property: JsonPropertyName("visible"), Description("A match is visible (true) or hidden (false).")] bool? Visible = null,
    [property: JsonPropertyName("count"), Description("Exactly this many controls match; 0 waits for the selector to match nothing.")] int? Count = null);

/// <summary>
/// The devtools' MCP tools: upstream's inventory without <c>fire</c> and <c>reload</c>, over the running app. Each
/// returns JSON in a text block (the screenshot an image too); a failure is an error result with a <c>code</c>.
/// </summary>
internal sealed class DevtoolsTools(DevtoolsSession session)
{
    private const int MaxTreeNodes = 5000;
    private const int MaxWaitMs = 10 * 60 * 1000;

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private const string SelectorHelp = "A node id from tree (r:main/Counter/#increment), #automationId, [name='Save'] (automation name or text), " +
        "a type path (Button, Button[1], StackPanel > TextBox), or the source line that built it ({file:'Counter.cs',line:12} or " +
        "{component:'Counter',line:12}; the file is tree's source.file or its last segments).";
    private const string WindowHelp = "A window id from windows; may be left out when one window is open.";

    // ── Look ──

    [McpServerTool(Name = "windows", Title = "List the app's windows", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Lists the app's open windows: { windows: [{ id, title, bounds, isMain, isActive, rootComponent }] }. The id ('main', " +
        "'win2'…) is stable for the session and is the window part of every node id; pass it as 'window' when several are open.")]
    public Task<CallToolResult> Windows(CancellationToken cancellationToken = default) => Run(async ct => await session.OnUi(() =>
    {
        var list = new JsonArray();
        foreach (var w in session.Windows())
        {
            var walk = session.Walk(w);
            var size = w.Window.ClientSize;
            var position = (w.Window as Window)?.Position ?? default;
            list.Add(new JsonObject
            {
                ["id"] = w.Id,
                ["title"] = (w.Window as Window)?.Title,
                ["bounds"] = NodeJson.Rect(new Rect(position.X, position.Y, size.Width, size.Height)),
                ["isMain"] = session.IsMain(w.Window),
                ["isActive"] = (w.Window as WindowBase)?.IsActive ?? false,
                ["rootComponent"] = walk.Components.FirstOrDefault(c => c.Kind == ComponentKind.Root)?.Path,
            });
        }
        return (JsonNode)new JsonObject { ["windows"] = list };
    }, ct), cancellationToken);

    [McpServerTool(Name = "components", Title = "List the mounted components", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Lists the components mounted in a window, in tree order: { window, components: [{ id, name, kind, parentId, hookCount }], current }. " +
        "kind is root (a host's root render), function, memo or class; current is the root's name. Pass an id to state for its hooks.")]
    public Task<CallToolResult> Components([Description(WindowHelp)] string? window = null, CancellationToken cancellationToken = default) =>
        Run(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            return await session.OnUi(() =>
            {
                var walk = session.Walk(session.ResolveWindow(window));
                var list = new JsonArray();
                foreach (var c in walk.Components)
                {
                    list.Add(new JsonObject
                    {
                        ["id"] = c.Node!.Id,
                        ["name"] = c.Name,
                        ["kind"] = c.Kind.ToString().ToLowerInvariant(),
                        ["parentId"] = c.Parent?.Node?.Id,
                        ["hookCount"] = c.Context?.DiagnosticHookCount ?? 0,
                    });
                }
                return (JsonNode)new JsonObject
                {
                    ["window"] = walk.WindowId,
                    ["components"] = list,
                    ["current"] = walk.Components.FirstOrDefault(c => c.Kind == ComponentKind.Root)?.Name,
                };
            }, ct);
        }, cancellationToken);

    [McpServerTool(Name = "tree", Title = "Read the element tree", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The window's visual tree after layout, as a flat node list in document order (from the window itself, so popups, menus and " +
        "the in-window dialog are in it): { $schema, windowId, nodes, truncated? }. Each node: id (stable across calls while the control lives), " +
        "type (Avalonia's control type), name, automationId, automationName, bounds (x, y, width, height in the window's coordinates), text, " +
        "isVisible, component (the component that rendered it), source ({ file, line } of the factory call that built its element, in a build " +
        "with source mapping, a Debug build by default; not on template parts), parentId, childIds. view=full adds enabled and focus state, sizes, margin, " +
        "padding and alignment, the parent's layout context, opacity and transforms, classes, and the control's own state (checked, selected, value…).")]
    public Task<CallToolResult> Tree(
        [Description("Only this control's subtree. " + SelectorHelp)] string? selector = null,
        [Description(WindowHelp)] string? window = null,
        [Description("summary (the default) or full.")] string? view = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            var full = (view?.Trim().ToLowerInvariant() ?? "summary") switch
            {
                "" or "summary" => false,
                "full" => true,
                _ => throw DevtoolsException.InvalidArgument($"view is summary or full, not '{view}'."),
            };
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            return await session.OnUi(() =>
            {
                var (walk, root) = string.IsNullOrWhiteSpace(selector)
                    ? Root(session.Walk(session.ResolveWindow(window)))
                    : session.Resolve(selector, window);
                var nodes = new JsonArray();
                bool truncated = walk.Truncated;
                foreach (var n in Subtree(root))
                {
                    if (nodes.Count == MaxTreeNodes) { truncated = true; break; }
                    nodes.Add(full ? NodeJson.Full(n, walk.Window) : NodeJson.Summary(n, walk.Window));
                }
                var result = new JsonObject { ["$schema"] = NodeJson.Schema, ["windowId"] = walk.WindowId, ["nodes"] = nodes };
                if (truncated) result["truncated"] = true;
                return (JsonNode)result;
            }, ct);
        }, cancellationToken);

    [McpServerTool(Name = "screenshot", Title = "Take a screenshot", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("A PNG of the window as Avalonia renders it (or of one control's bounds), after layout settles: an image, and " +
        "{ windowId, width, height, bounds } with the captured rectangle in the window's coordinates.")]
    public Task<CallToolResult> Screenshot(
        [Description("Crop to this control's bounds. " + SelectorHelp)] string? selector = null,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => RunRaw(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var (png, info) = await session.OnUi(() =>
            {
                TopLevel top;
                string windowId;
                Rect area;
                if (string.IsNullOrWhiteSpace(selector))
                {
                    (top, windowId) = session.ResolveWindow(window);
                    area = new Rect(top.ClientSize);
                }
                else
                {
                    var (walk, node) = session.Resolve(selector, window);
                    (top, windowId) = (walk.Window, walk.WindowId);
                    area = NodeJson.WindowRect(node.Visual, top).Intersect(new Rect(top.ClientSize));
                    if (area.Width <= 0 || area.Height <= 0) throw Input.NotInteractable(node, "it has no visible area in the window");
                }
                using var frame = top.CaptureRenderedFrame() ?? throw DevtoolsException.NotReady("The window has not rendered a frame yet.");
                return (Png(frame, area, top.ClientSize), new JsonObject
                {
                    ["windowId"] = windowId,
                    ["bounds"] = NodeJson.Rect(area),
                });
            }, ct);
            info["width"] = png.Width;
            info["height"] = png.Height;
            return new CallToolResult
            {
                Content = [ImageContentBlock.FromBytes(png.Bytes, "image/png"), Text(info)],
            };
        }, cancellationToken);

    [McpServerTool(Name = "state", Title = "Read component state", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The hook tables of the mounted components (read-only): { hooks: [{ component, instanceId, hook, index, valueType, value }] }. " +
        "hook is useState, useRef, useMemo, useEffect, useContext…; value is JSON for primitives, strings and enums, { $type, $shape: { kind, count } } " +
        "for a collection, and { $type, $shape } (property names and types, not values) for other objects. With no selector, every component in the window.")]
    public Task<CallToolResult> State(
        [Description("One component: its id (from components or tree), its name (Counter), or any control inside it. " + SelectorHelp)] string? selector = null,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            return await session.OnUi(() =>
            {
                List<ComponentScope> scopes;
                if (string.IsNullOrWhiteSpace(selector))
                    scopes = session.Walk(session.ResolveWindow(window)).Components;
                else
                    scopes = [ComponentFor(selector, window)];
                var hooks = new JsonArray();
                foreach (var scope in scopes)
                {
                    if (scope.Context is null) continue;
                    foreach (var h in scope.Context.SnapshotHooks())
                    {
                        hooks.Add(new JsonObject
                        {
                            ["component"] = scope.Name,
                            ["instanceId"] = scope.Node!.Id,
                            ["hook"] = h.Hook,
                            ["index"] = h.Index,
                            ["valueType"] = h.ValueType is null ? null : HookValues.TypeName(h.ValueType),
                            ["value"] = HookValues.Shape(h.Value),
                        });
                    }
                }
                return (JsonNode)new JsonObject { ["hooks"] = hooks };
            }, ct);
        }, cancellationToken);

    // ── Act ──

    [McpServerTool(Name = "click", Title = "Click a control", Destructive = false, OpenWorld = false)]
    [Description("Clicks a control with the pointer, as a user would: a press and release at its centre, through Avalonia's input (hit testing, " +
        "routing, the control's own handlers). Fails with 'obscured' if something else is on top there, 'not-interactable' if it is hidden or " +
        "disabled. Waits for the app to settle, so the next tree shows the result: { ok, via: 'pointer', id, at }.")]
    public Task<CallToolResult> Click(
        [Description(SelectorHelp)] string selector,
        [Description(WindowHelp)] string? window = null,
        [Description("left (the default), right or middle.")] string? button = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            var mouse = Input.ParseButton(button);
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var (id, at) = await session.OnUi(() =>
            {
                var (walk, node) = session.Resolve(selector, window);
                var point = Input.ClickPoint(walk, node);
                Input.Click(walk.Window, point, mouse);
                return (node.Id, point);
            }, ct);
            await session.SettleAsync(ct);
            return new JsonObject { ["ok"] = true, ["via"] = "pointer", ["id"] = id, ["at"] = Input.At(at) };
        }, cancellationToken);

    [McpServerTool(Name = "type", Title = "Type text", Destructive = false, OpenWorld = false)]
    [Description("Types text into a text box (the control, or the first text box inside it: a NumericUpDown's, an AutoCompleteBox's) through " +
        "the keyboard: focus, then text input at the end of its text, or in place of it with clear=true. { ok, via: 'keyboard', id, text } with the box's text after.")]
    public Task<CallToolResult> Type(
        [Description(SelectorHelp)] string selector,
        [Description("The text to type.")] string text,
        [Description("Replace the box's text instead of adding to it.")] bool clear = false,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var (id, box) = await session.OnUi(() =>
            {
                var (walk, node) = session.Resolve(selector, window);
                var textBox = node.Visual as TextBox ?? node.Visual.GetVisualDescendants().OfType<TextBox>().FirstOrDefault()
                    ?? throw DevtoolsException.NoPattern("Text", $"'{node.Id}' is no text box and has none inside it.");
                var boxNode = walk.Of(textBox);
                if (!textBox.IsEffectivelyVisible) throw Input.NotInteractable(boxNode, "it is hidden");
                if (!textBox.IsEffectivelyEnabled) throw Input.NotInteractable(boxNode, "it is disabled");
                if (textBox.IsReadOnly) throw Input.NotInteractable(boxNode, "it is read-only");
                if (!textBox.Focus(NavigationMethod.Unspecified)) throw Input.NotInteractable(boxNode, "it can't take focus");
                if (clear)
                {
                    Input.Gesture(walk.Window, c => c.SelectAll, new KeyGesture(AvKey.A, KeyModifiers.Control));
                    if (text.Length == 0) Input.Key(walk.Window, AvKey.Back, RawInputModifiers.None);
                }
                else
                    Input.Gesture(walk.Window, c => c.MoveCursorToTheEndOfDocument, new KeyGesture(AvKey.End, KeyModifiers.Control));
                if (text.Length > 0) walk.Window.KeyTextInput(text);
                return (boxNode.Id, textBox);
            }, ct);
            await session.SettleAsync(ct);
            var after = await session.OnUi(() => (Live(id) as TextBox ?? box).Text, ct);
            return new JsonObject { ["ok"] = true, ["via"] = "keyboard", ["id"] = id, ["text"] = after };
        }, cancellationToken);

    [McpServerTool(Name = "key", Title = "Press a key", Destructive = false, OpenWorld = false)]
    [Description("Presses and releases a key, with modifiers, through the keyboard: to the focused control, or to 'selector' after focusing it. " +
        "Keys are Avalonia's Key names (Enter, Tab, Escape, Down, PageDown, F2, A, D1) or one letter or digit; a letter, digit or space with " +
        "no modifier also types its character. { ok, key, modifiers, focused } " +
        "with the id of the control focused after.")]
    public Task<CallToolResult> Key(
        [Description("The key: Enter, Tab, Escape, Space, Back, Delete, Up, Down, Left, Right, Home, End, PageUp, PageDown, F1…F12, a letter or a digit.")] string key,
        [Description("Modifiers held: Control, Shift, Alt, Meta.")] string[]? modifiers = null,
        [Description("Focus this control first. " + SelectorHelp)] string? selector = null,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            var (k, symbol) = Input.ParseKey(key);
            var mods = Input.ParseModifiers(modifiers);
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var windowId = await session.OnUi(() =>
            {
                TopLevel top;
                string id;
                if (string.IsNullOrWhiteSpace(selector))
                    (top, id) = session.ResolveWindow(window);
                else
                {
                    var (walk, node) = session.Resolve(selector, window);
                    if (node.Visual is not InputElement input || !input.Focus(NavigationMethod.Unspecified))
                        throw Input.NotInteractable(node, "it can't take focus");
                    (top, id) = (walk.Window, walk.WindowId);
                }
                Input.Key(top, k, mods, mods == RawInputModifiers.None ? symbol : null);
                // A letter, digit or space with no modifier also types its character, as a keyboard does (a text box
                // takes text from text input, not from the key press).
                if (mods == RawInputModifiers.None && symbol is { Length: 1 } typed && (char.IsAsciiLetterOrDigit(typed[0]) || typed == " "))
                    top.KeyTextInput(typed);
                return id;
            }, ct);
            await session.SettleAsync(ct);
            var focused = await session.OnUi(() => FocusedId(windowId), ct);
            return new JsonObject
            {
                ["ok"] = true,
                ["key"] = k.ToString(),
                ["modifiers"] = new JsonArray([.. ModifierNames(mods).Select(m => (JsonNode?)JsonValue.Create(m))]),
                ["focused"] = focused,
            };
        }, cancellationToken);

    [McpServerTool(Name = "focus", Title = "Focus a control", Destructive = false, OpenWorld = false)]
    [Description("Moves keyboard focus to a control (programmatically, as upstream's). { ok, id }; 'not-interactable' if it can't take focus.")]
    public Task<CallToolResult> Focus(
        [Description(SelectorHelp)] string selector,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var id = await session.OnUi(() =>
            {
                var (_, node) = session.Resolve(selector, window);
                if (node.Visual is not InputElement input || !input.IsEffectivelyEnabled || !input.Focus(NavigationMethod.Unspecified))
                    throw Input.NotInteractable(node, "it can't take focus");
                return node.Id;
            }, ct);
            await session.SettleAsync(ct);
            return new JsonObject { ["ok"] = true, ["id"] = id };
        }, cancellationToken);

    [McpServerTool(Name = "scroll", Title = "Scroll a container", Destructive = false, OpenWorld = false)]
    [Description("Scrolls a scroll viewer (the control, one inside it, or the one around it): 'by' scrolls by pixels with the mouse wheel over it; " +
        "'to' brings a control into view (and wins over 'by'). { ok, via, id, scrollPercent, scrollOffsetPx, scrollableSizePx }, " +
        "an axis that can't scroll reporting null. 'not-scrollable' when 'by' asks for an axis that can't scroll.")]
    public Task<CallToolResult> Scroll(
        [Description("The scroll viewer, or a control inside or around one. " + SelectorHelp)] string selector,
        [Description("Pixels to scroll: { horizontal, vertical }, right and down positive.")] ScrollBy? by = null,
        [Description("Bring this control into view instead. " + SelectorHelp)] string? to = null,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            if (string.IsNullOrWhiteSpace(to) && by is not { Horizontal: not null } and not { Vertical: not null })
                throw DevtoolsException.InvalidArgument("scroll needs 'by' ({ horizontal, vertical } in pixels) or 'to' (a selector).");
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var (viewer, id, via) = await session.OnUi(() =>
            {
                var (walk, node) = session.Resolve(selector, window);
                var viewer = node.Visual as ScrollViewer
                    ?? node.Visual.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()
                    ?? node.Visual.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()
                    ?? throw DevtoolsException.NoPattern("Scroll", $"'{node.Id}' is no scroll viewer, and has none inside or around it.");
                var viewerNode = walk.Of(viewer);
                if (!string.IsNullOrWhiteSpace(to))
                {
                    var (_, item) = session.Resolve(to, walk.WindowId);
                    if (item.Visual is not Control target) throw Input.NotInteractable(item, "it is no control");
                    target.BringIntoView();
                    // The offsets of the viewer that scrolled: the target's own, which may be one inside 'selector'.
                    var own = target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() ?? viewer;
                    return (own, walk.Of(own).Id, "bringIntoView");
                }
                var max = viewer.ScrollBarMaximum;
                if (by!.Horizontal is { } h && h != 0 && max.X <= 0) throw NotScrollable(viewerNode, "horizontal");
                if (by.Vertical is { } v && v != 0 && max.Y <= 0) throw NotScrollable(viewerNode, "vertical");
                var point = Input.ClickPoint(walk, viewerNode);
                var (unitX, unitY) = WheelUnit(viewer);
                walk.Window.MouseMove(point);
                walk.Window.MouseWheel(point, new Vector(-(by.Horizontal ?? 0) / unitX, -(by.Vertical ?? 0) / unitY));
                return (viewer, viewerNode.Id, "wheel");
            }, ct);
            await session.SettleAsync(ct);
            return await session.OnUi(() =>
            {
                var max = viewer.ScrollBarMaximum;
                double? Percent(double offset, double maximum) => maximum > 0 ? NodeJson.Round(offset / maximum * 100) : null;
                double? Offset(double offset, double maximum) => maximum > 0 ? NodeJson.Round(offset) : null;
                double? Size(double maximum) => maximum > 0 ? NodeJson.Round(maximum) : null;
                return (JsonNode)new JsonObject
                {
                    ["ok"] = true,
                    ["via"] = via,
                    ["id"] = id,
                    ["scrollPercent"] = new JsonObject { ["horizontal"] = Percent(viewer.Offset.X, max.X), ["vertical"] = Percent(viewer.Offset.Y, max.Y) },
                    ["scrollOffsetPx"] = new JsonObject { ["horizontal"] = Offset(viewer.Offset.X, max.X), ["vertical"] = Offset(viewer.Offset.Y, max.Y) },
                    ["scrollableSizePx"] = new JsonObject { ["width"] = Size(max.X), ["height"] = Size(max.Y) },
                };
            }, ct);
        }, cancellationToken);

    [McpServerTool(Name = "toggle", Title = "Toggle a control", Destructive = false, OpenWorld = false)]
    [Description("Clicks a toggle button with the pointer (a check box, radio button, toggle switch, toggle button, or the one inside the control: " +
        "an expander's header) and returns its new state: { ok, via: 'pointer', id, state: 'on' | 'off' | 'indeterminate' }.")]
    public Task<CallToolResult> Toggle(
        [Description(SelectorHelp)] string selector,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var (toggle, id) = await session.OnUi(() =>
            {
                var (walk, node) = session.Resolve(selector, window);
                var toggle = node.Visual as ToggleButton ?? node.Visual.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault()
                    ?? throw DevtoolsException.NoPattern("Toggle", $"'{node.Id}' is no toggle button and has none inside it.");
                var toggleNode = walk.Of(toggle);
                Input.Click(walk.Window, Input.ClickPoint(walk, toggleNode));
                return (toggle, toggleNode.Id);
            }, ct);
            await session.SettleAsync(ct);
            // The control on screen now: a render may have replaced the one clicked.
            var state = await session.OnUi(() => (Live(id) as ToggleButton ?? toggle).IsChecked switch { true => "on", false => "off", null => "indeterminate" }, ct);
            return new JsonObject { ["ok"] = true, ["via"] = "pointer", ["id"] = id, ["state"] = state };
        }, cancellationToken);

    [McpServerTool(Name = "select", Title = "Select an item", Destructive = false, OpenWorld = false)]
    [Description("Selects an item of a list box, combo box, tab control or tree view by clicking it with the pointer; a closed combo box is opened " +
        "first, so its items are in the tree. itemSelector names the item (its text with [name='…'], its id, …) among the container's items. " +
        "{ ok, via: 'pointer', id, selected } with the item container's id and whether it is selected after.")]
    public Task<CallToolResult> Select(
        [Description("The list box, combo box, tab control or tree view (or a control around one). " + SelectorHelp)] string selector,
        [Description("The item: [name='Apples'], an id, a type path. " + SelectorHelp)] string itemSelector,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            await session.WaitForWindowAsync(ct);
            await session.SettleAsync(ct);
            var (items, windowId, opened) = await session.OnUi(() =>
            {
                var (walk, node) = session.Resolve(selector, window);
                var items = node.Visual as ItemsControl ?? node.Visual.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault()
                    ?? throw DevtoolsException.NoPattern("Selection", $"'{node.Id}' is no items control and has none inside it.");
                bool opened = false;
                if (items is ComboBox { IsDropDownOpen: false } combo)
                {
                    Input.Click(walk.Window, Input.ClickPoint(walk, walk.Of(combo)));
                    opened = true;
                }
                return (items, walk.WindowId, opened);
            }, ct);
            if (opened) await session.SettleAsync(ct);
            var (container, id) = await session.OnUi(() =>
            {
                try
                {
                    return ClickItem(items, windowId, itemSelector);
                }
                catch when (opened && items is ComboBox combo)
                {
                    // Leave the window as it was: the drop-down this call opened closes again.
                    combo.IsDropDownOpen = false;
                    throw;
                }
            }, ct);
            await session.SettleAsync(ct);
            var selected = await session.OnUi(() => (Live(id) ?? container) is ISelectable s ? s.IsSelected : (bool?)null, ct);
            return new JsonObject { ["ok"] = true, ["via"] = "pointer", ["id"] = id, ["selected"] = selected };
        }, cancellationToken);

    // Clicks the one item of items that itemSelector names, and returns its container.
    private (Control Container, string Id) ClickItem(ItemsControl items, string windowId, string itemSelector)
    {
        var walk = session.Walk(session.ResolveWindow(windowId));
        var found = Selector.Parse(itemSelector).Matches(walk)
            .Select(m => (Match: m, Container: ItemContainer(m.Visual, items)))
            .Where(x => x.Container is not null)
            .GroupBy(x => x.Container, ReferenceEqualityComparer.Instance)
            .Select(g => g.First())
            .ToList();
        if (found.Count == 0)
            throw new DevtoolsException("unknown-selector", $"'{itemSelector}' matched no item of '{walk.NodeOf(items)?.Id}'.",
                new JsonObject { ["selector"] = itemSelector });
        if (found.Count > 1) throw Selector.Ambiguous(itemSelector, [.. found.Select(f => f.Match)]);
        var (match, container) = found[0];
        var containerNode = walk.Of(container!);
        Input.Click(walk.Window, Input.ClickPoint(walk, match, within: containerNode));
        return (container!, containerNode.Id);
    }

    [McpServerTool(Name = "waitFor", Title = "Wait for the tree to match", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Polls the window's tree until a predicate holds or timeoutMs passes (default 5000, at most 600000). The predicate: selector, " +
        "and optionally textEquals, textMatches (a .NET regex), visible, count (0 waits for nothing to match). Without count, at least one match " +
        "must satisfy the rest. { ok: true, elapsedMs }, or on a timeout { ok: false, elapsedMs, reason: 'timeout', observed: { count, text, visible } }.")]
    public Task<CallToolResult> WaitFor(
        [Description("{ selector, textEquals?, textMatches?, visible?, count? }")] WaitPredicate predicate,
        [Description("How long to wait, in milliseconds (default 5000).")] int? timeoutMs = null,
        [Description(WindowHelp)] string? window = null,
        CancellationToken cancellationToken = default) => Run(async ct =>
        {
            if (predicate?.Selector is not { } text || string.IsNullOrWhiteSpace(text))
                throw DevtoolsException.InvalidArgument("waitFor needs predicate.selector.");
            var selector = Selector.Parse(text);
            Regex? regex = null;
            if (predicate.TextMatches is { } pattern)
            {
                try { regex = new Regex(pattern, RegexOptions.None, TimeSpan.FromMilliseconds(200)); }
                catch (ArgumentException e) { throw DevtoolsException.InvalidArgument("textMatches is not a regular expression: " + e.Message); }
            }
            var timeout = Math.Clamp(timeoutMs ?? 5000, 0, MaxWaitMs);
            var clock = Stopwatch.StartNew();
            await session.WaitForWindowAsync(ct);
            // The window, once: one the app opens while this waits doesn't make the call ambiguous.
            if (selector.Kind != SelectorKind.NodeId) window = await session.OnUi(() => session.ResolveWindow(window).Id, ct);
            while (true)
            {
                var (ok, observed) = await session.OnUi(() => Evaluate(selector, predicate, regex, window), ct);
                if (ok) return new JsonObject { ["ok"] = true, ["elapsedMs"] = clock.ElapsedMilliseconds };
                if (clock.ElapsedMilliseconds >= timeout)
                    return new JsonObject { ["ok"] = false, ["elapsedMs"] = clock.ElapsedMilliseconds, ["reason"] = "timeout", ["observed"] = observed };
                await Task.Delay(50, ct);
            }
        }, cancellationToken);

    [McpServerTool(Name = "version", Title = "The app's build and versions", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The running app: { build, pid, transport, platform, isotope, devtools, avalonia }. build is the app assembly's module id, which " +
        "changes with every build: after restarting the server, compare it to see the new build is the one running.")]
    public Task<CallToolResult> Version(CancellationToken cancellationToken = default) => Run(_ =>
    {
        var app = Assembly.GetEntryAssembly();
        return Task.FromResult<JsonNode>(new JsonObject
        {
            ["build"] = app is null ? null : app.GetName().Name + " " + app.ManifestModule.ModuleVersionId.ToString("N")[..12],
            ["pid"] = Environment.ProcessId,
            ["transport"] = "stdio",
            ["platform"] = "headless",
            ["isotope"] = Versions.Of(typeof(IsotopeApp).Assembly),
            ["devtools"] = Versions.Of(typeof(DevtoolsTools).Assembly),
            ["avalonia"] = Versions.Of(typeof(AvaloniaObject).Assembly),
        });
    }, cancellationToken);

    // ── Helpers ──

    /// <summary>Every tool, as the server lists them.</summary>
    public IEnumerable<McpServerTool> Create()
    {
        foreach (var method in typeof(DevtoolsTools).GetMethods(BindingFlags.Public | BindingFlags.Instance))
            if (method.GetCustomAttribute<McpServerToolAttribute>() is not null)
                yield return McpServerTool.Create(method, this);
    }

    // The control that holds a node id now, after an action and a render, or null when it is gone.
    private Visual? Live(string id)
    {
        try { return session.Resolve(id, null).Node.Visual; }
        catch (DevtoolsException) { return null; }
    }

    private static (TreeWalk, WalkedNode) Root(TreeWalk walk) =>
        walk.Nodes.Count > 0 ? (walk, walk.Nodes[0]) : throw DevtoolsException.NotReady("The window has no content.");

    private static IEnumerable<WalkedNode> Subtree(WalkedNode node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var n in Subtree(child)) yield return n;
    }

    // The component a selector names for state: a component's node, any control inside one, or a component's name.
    private ComponentScope ComponentFor(string selectorText, string? window)
    {
        var selector = Selector.Parse(selectorText);
        if (selector.Kind == SelectorKind.TypePath && selector.TypePath is [{ Index: null } step])
        {
            var walk = session.Walk(session.ResolveWindow(window));
            if (selector.Matches(walk).Count == 0)
            {
                var named = walk.Components.Where(c => c.Name == step.TypeName).ToList();
                if (named.Count == 1) return named[0];
                if (named.Count > 1) throw Selector.Ambiguous(selectorText, [.. named.Select(c => c.Node!)]);
            }
        }
        var (_, node) = session.Resolve(selectorText, window);
        return node.Scope.IsComponent ? node.Scope
            : throw new DevtoolsException("not-a-component", $"'{node.Id}' is outside every component.", new JsonObject { ["id"] = node.Id });
    }

    private (bool Ok, JsonObject Observed) Evaluate(Selector selector, WaitPredicate p, Regex? regex, string? window)
    {
        List<WalkedNode> matches;
        if (selector.Kind == SelectorKind.NodeId)
        {
            // An id names one control, or none once it is gone.
            try { matches = [session.Resolve(selector.Text, window).Node]; }
            catch (DevtoolsException e) when (e.Code is "gone" or "unknown-selector") { matches = []; }
        }
        else
            matches = selector.Matches(session.Walk(session.ResolveWindow(window)));
        bool Satisfies(WalkedNode n)
        {
            var text = NodeText.Of(n.Visual);
            if (p.TextEquals is not null && text != p.TextEquals) return false;
            if (regex is not null)
            {
                try { if (!regex.IsMatch(text ?? "")) return false; }
                catch (RegexMatchTimeoutException) { return false; }
            }
            return p.Visible is not { } visible || NodeJson.IsVisible(n.Visual) == visible;
        }
        var ok = p.Count is { } count ? matches.Count == count && (count == 0 || matches.Any(Satisfies)) : matches.Any(Satisfies);
        var first = matches.FirstOrDefault();
        var observed = new JsonObject
        {
            ["count"] = matches.Count,
            ["text"] = first is null ? null : NodeText.Of(first.Visual),
            ["visible"] = first is null ? null : NodeJson.IsVisible(first.Visual),
        };
        return (ok, observed);
    }

    private string? FocusedId(string windowId)
    {
        var open = session.Windows().FirstOrDefault(x => x.Id == windowId);
        if (open.Window is null) return null; // the key closed its window
        var w = open;
        var focused = w.Window.FocusManager?.GetFocusedElement() as Visual;
        return focused is null ? null : session.Walk(w).NodeOf(focused)?.Id;
    }

    private static IEnumerable<string> ModifierNames(RawInputModifiers m)
    {
        if (m.HasFlag(RawInputModifiers.Control)) yield return "Control";
        if (m.HasFlag(RawInputModifiers.Shift)) yield return "Shift";
        if (m.HasFlag(RawInputModifiers.Alt)) yield return "Alt";
        if (m.HasFlag(RawInputModifiers.Meta)) yield return "Meta";
    }

    // The item container an item belongs to: the matched control or an ancestor that the items control (or, in a tree
    // view, one of its items) holds as an item.
    private static Control? ItemContainer(Visual match, ItemsControl items)
    {
        for (var v = match; v is not null && !ReferenceEquals(v, items); v = v.GetVisualParent())
        {
            if (v is not Control c) continue;
            var owner = ItemsControl.ItemsControlFromItemContainer(c);
            if (owner is null) continue;
            if (ReferenceEquals(owner, items) || (owner is TreeViewItem && items.IsVisualAncestorOf(owner))) return c;
        }
        return null;
    }

    // Pixels one wheel step scrolls: Avalonia's 50, or the content's own step when it scrolls logically (by items).
    private static (double X, double Y) WheelUnit(ScrollViewer viewer)
    {
        var presenter = viewer.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault();
        if (presenter?.Child is ILogicalScrollable { IsLogicalScrollEnabled: true } logical)
            return (logical.ScrollSize.Width > 0 ? logical.ScrollSize.Width : 50, logical.ScrollSize.Height > 0 ? logical.ScrollSize.Height : 50);
        return (50, 50);
    }

    private static DevtoolsException NotScrollable(WalkedNode node, string axis) =>
        new("not-scrollable", $"'{node.Id}' can't scroll {axis}ly: its content fits.", new JsonObject { ["id"] = node.Id, ["axis"] = axis });

    // The PNG of the window's frame, cropped to area (in the window's coordinates, scaled to the frame's pixels).
    private static (byte[] Bytes, int Width, int Height) Png(WriteableBitmap frame, Rect area, Size client)
    {
        var scaleX = client.Width > 0 ? frame.PixelSize.Width / client.Width : 1;
        var scaleY = client.Height > 0 ? frame.PixelSize.Height / client.Height : 1;
        var x = (int)Math.Floor(area.X * scaleX);
        var y = (int)Math.Floor(area.Y * scaleY);
        var w = Math.Min(frame.PixelSize.Width - x, (int)Math.Ceiling(area.Right * scaleX) - x);
        var h = Math.Min(frame.PixelSize.Height - y, (int)Math.Ceiling(area.Bottom * scaleY) - y);
        using var stream = new MemoryStream();
        if (x == 0 && y == 0 && w == frame.PixelSize.Width && h == frame.PixelSize.Height)
        {
            frame.Save(stream, new PngBitmapEncoderOptions());
            return (stream.ToArray(), w, h);
        }
        using (var source = frame.Lock())
        {
            var bytesPerPixel = source.Format.BitsPerPixel / 8;
            using var cropped = new WriteableBitmap(new PixelSize(w, h), frame.Dpi, source.Format, frame.AlphaFormat ?? AlphaFormat.Premul);
            using (var target = cropped.Lock())
            {
                var row = new byte[w * bytesPerPixel];
                for (int r = 0; r < h; r++)
                {
                    Marshal.Copy(source.Address + (y + r) * source.RowBytes + x * bytesPerPixel, row, 0, row.Length);
                    Marshal.Copy(row, 0, target.Address + r * target.RowBytes, row.Length);
                }
            }
            cropped.Save(stream, new PngBitmapEncoderOptions());
        }
        return (stream.ToArray(), w, h);
    }

    private static TextContentBlock Text(JsonNode json) => new() { Text = json.ToJsonString(Json) };

    // A tool's body, with its failures as error results: a DevtoolsException's code and details, or any other exception's
    // type and message (and its stack on stderr). The server goes on either way.
    private static Task<CallToolResult> Run(Func<CancellationToken, Task<JsonNode>> body, CancellationToken ct) =>
        RunRaw(async c => new CallToolResult { Content = [Text(await body(c))] }, ct);

    private static async Task<CallToolResult> RunRaw(Func<CancellationToken, Task<CallToolResult>> body, CancellationToken ct)
    {
        try
        {
            return await body(ct);
        }
        catch (DevtoolsException e)
        {
            return new CallToolResult { IsError = true, Content = [Text(e.ToJson())] };
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Console.Error.WriteLine("isotope-devtools: " + e);
            return new CallToolResult { IsError = true, Content = [Text(new DevtoolsException("internal", e.GetType().Name + ": " + e.Message).ToJson())] };
        }
    }
}

/// <summary>An assembly's informational version, without its build metadata.</summary>
internal static class Versions
{
    public static string Of(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? assembly.GetName().Version?.ToString() ?? "0.0.0";
}
