using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Isotope.UI.Core.Diagnostics;
using Isotope.UI.Hosting;

namespace Isotope.UI.Devtools;

/// <summary>What made a component: the host's root render, a class, a function or a memo.</summary>
internal enum ComponentKind { Root, Class, Function, Memo }

/// <summary>
/// A mounted component, as a walk meets it: the root an <see cref="IsotopeHostControl"/> renders, or a component the
/// reconciler wrapped (its wrapper control is the component's node). Controls below it, up to the next component, are
/// its own: their ids are local to it. <see cref="Outside"/> is the scope of everything outside every component (window
/// chrome, the popup layer around the content).
/// </summary>
internal sealed class ComponentScope
{
    /// <summary>The ids' component path: <c>Counter</c>, <c>Root/TodoList</c>, <c>Root/Row[1]</c>; <c>~</c> outside.</summary>
    public required string Path { get; init; }

    /// <summary>The component's name (its class, or its render function's), or <c>null</c> outside every component.</summary>
    public string? Name { get; init; }

    public ComponentKind Kind { get; init; }

    /// <summary>The component's render context (its hook table).</summary>
    public RenderContext? Context { get; init; }

    public ComponentScope? Parent { get; init; }

    /// <summary>The component's own node: its host or wrapper control.</summary>
    public WalkedNode? Node { get; set; }

    public bool IsComponent => Name is not null;

    // How many controls of each type (and each automation id) the scope has given a local id, and how many child
    // components of each name it holds: the indexes of the next ones.
    internal readonly Dictionary<string, int> LocalCounts = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, int> ChildCounts = new(StringComparer.Ordinal);

    public static ComponentScope Outside() => new() { Path = "~" };
}

/// <summary>A visual a walk met, with its id, its parent and children, and the component it belongs to.</summary>
internal sealed class WalkedNode
{
    public required Visual Visual { get; init; }
    public required string Id { get; init; }
    public WalkedNode? Parent { get; init; }
    public required ComponentScope Scope { get; init; }
    public int Depth { get; init; }
    public List<WalkedNode> Children { get; } = [];

    /// <summary>True for a component's own node (its host or wrapper).</summary>
    public bool IsComponent => ReferenceEquals(Scope.Node, this);

    /// <summary>Whether <paramref name="other"/> is this node or below it.</summary>
    public bool Contains(WalkedNode other)
    {
        for (var n = other; n is not null; n = n.Parent)
            if (ReferenceEquals(n, this)) return true;
        return false;
    }
}

/// <summary>
/// One walk of a window's visual tree, from the window itself (so the popup layer and the in-window dialog are in it), in
/// document order, giving every visual its stable id (<see cref="NodeRegistry"/>). UI thread only. Ids are
/// <c>r:&lt;window&gt;/&lt;component path&gt;/&lt;local&gt;</c>: the local part is <c>#&lt;automationId&gt;</c> when the
/// control has one, or else <c>&lt;Type&gt;[n]</c>, its index among the controls of that type in the same component.
/// A component's own node is <c>r:&lt;window&gt;/&lt;component path&gt;</c>, and the window's <c>r:&lt;window&gt;/~</c>.
/// </summary>
internal sealed class TreeWalk
{
    /// <summary>A walk stops here (a runaway tree can't hold the UI thread for long); <see cref="Truncated"/> says so.</summary>
    public const int MaxNodes = 20_000;
    public const int MaxDepth = 256;

    private readonly NodeRegistry _registry;

    private TreeWalk(NodeRegistry registry, TopLevel window, string windowId)
    {
        _registry = registry;
        Window = window;
        WindowId = windowId;
    }

    public TopLevel Window { get; }
    public string WindowId { get; }
    public List<WalkedNode> Nodes { get; } = [];
    public Dictionary<Visual, WalkedNode> ByVisual { get; } = new(ReferenceEqualityComparer.Instance);
    public List<ComponentScope> Components { get; } = [];
    public bool Truncated { get; private set; }

    public static TreeWalk Run(NodeRegistry registry, TopLevel window, string windowId)
    {
        var walk = new TreeWalk(registry, window, windowId);
        walk.Visit(window, null, ComponentScope.Outside(), null, 0);
        return walk;
    }

    /// <summary>The node of <paramref name="visual"/>, which a tool found below or above a walked node.</summary>
    /// <exception cref="DevtoolsException"><c>truncated</c>: the walk stopped before reaching it.</exception>
    public WalkedNode Of(Visual visual) => ByVisual.TryGetValue(visual, out var node) ? node
        : throw new DevtoolsException("truncated", $"The tree of window '{WindowId}' is larger than one walk covers ({MaxNodes} nodes, " +
            $"{MaxDepth} levels deep), and the {visual.GetType().Name} the tool needs is past that. Select a control closer to it.");

    /// <summary>The node of <paramref name="visual"/>, or of its nearest walked ancestor.</summary>
    public WalkedNode? NodeOf(Visual? visual)
    {
        for (var v = visual; v is not null; v = v.GetVisualParent())
            if (ByVisual.TryGetValue(v, out var node)) return node;
        return null;
    }

    private void Visit(Visual visual, WalkedNode? parent, ComponentScope scope, IsotopeHostControl? host, int depth)
    {
        if (Nodes.Count >= MaxNodes || depth >= MaxDepth)
        {
            Truncated = true;
            return;
        }
        var nodeScope = scope;
        string computed;
        if (visual is IsotopeHostControl h)
        {
            nodeScope = Enter(scope, ShortName(h.RootRender, "root"), ComponentKind.Root, h.RootContext);
            host = h;
            computed = "r:" + WindowId + "/" + nodeScope.Path;
        }
        else if (host is not null && visual is Control control && host.Reconciler.TryFindComponentNode(control, out var componentNode))
        {
            var (name, kind) = Describe(componentNode);
            nodeScope = Enter(scope, name, kind, componentNode.Component?.Context ?? componentNode.Context);
            computed = "r:" + WindowId + "/" + nodeScope.Path;
        }
        else if (parent is null)
            computed = "r:" + WindowId + "/~";
        else
            computed = "r:" + WindowId + "/" + scope.Path + "/" + Local(scope, visual);

        var node = new WalkedNode { Visual = visual, Id = _registry.Assign(visual, computed), Parent = parent, Scope = nodeScope, Depth = depth };
        if (!ReferenceEquals(nodeScope, scope))
        {
            nodeScope.Node = node;
            Components.Add(nodeScope);
        }
        Nodes.Add(node);
        ByVisual[visual] = node;
        parent?.Children.Add(node);
        foreach (var child in visual.GetVisualChildren())
            Visit(child, node, nodeScope, host, depth + 1);
    }

    // A component's scope, inside its parent's: the parent's path, then its name, with [n] from its second namesake on.
    private static ComponentScope Enter(ComponentScope parent, string name, ComponentKind kind, RenderContext? context)
    {
        var segment = name + Index(parent.ChildCounts, name);
        return new ComponentScope
        {
            Path = parent.IsComponent ? parent.Path + "/" + segment : segment,
            Name = name,
            Kind = kind,
            Context = context,
            Parent = parent.IsComponent ? parent : null,
        };
    }

    private static string Local(ComponentScope scope, Visual visual)
    {
        var automationId = AutomationProperties.GetAutomationId(visual);
        if (!string.IsNullOrEmpty(automationId))
            return "#" + automationId + Index(scope.LocalCounts, "#" + automationId);
        var type = visual.GetType().Name;
        scope.LocalCounts.TryGetValue(type, out var n);
        scope.LocalCounts[type] = n + 1;
        return type + "[" + n + "]";
    }

    // "" for the first of a name, then "[1]", "[2]"…
    private static string Index(Dictionary<string, int> counts, string key)
    {
        counts.TryGetValue(key, out var n);
        counts[key] = n + 1;
        return n == 0 ? "" : "[" + n + "]";
    }

    private static (string Name, ComponentKind Kind) Describe(Reconciler.ComponentNode node) => node.Element switch
    {
        _ when node.Component is { } c => (ComponentNames.For(c.GetType()), ComponentKind.Class),
        ComponentElement ce => (ComponentNames.For(ce.ComponentType), ComponentKind.Class),
        MemoElement m => (ShortName(m.RenderFunc, ComponentNames.MemoFallback), ComponentKind.Memo),
        FuncElement f => (ShortName(f.RenderFunc, ComponentNames.FuncFallback), ComponentKind.Function),
        var other => (other is null ? "unknown" : ComponentNames.For(other.GetType()), ComponentKind.Function),
    };

    private static readonly Regex LocalFunction = new(@"g__([A-Za-z_][A-Za-z0-9_]*)\|", RegexOptions.CultureInvariant);

    /// <summary>
    /// A render function's name: the method's (<c>Counter</c> for <c>Examples.Counter</c>), a local function's own name
    /// (the compiler's <c>&lt;Main&gt;g__Counter|0_0</c> gives <c>Counter</c>), or <paramref name="fallback"/> for a lambda.
    /// </summary>
    internal static string ShortName(Delegate? render, string fallback)
    {
        string name;
        try { name = render?.Method.Name ?? ""; }
        catch (NotSupportedException) { return fallback; }
        var local = LocalFunction.Match(name);
        if (local.Success) return local.Groups[1].Value;
        return name.Length == 0 || name.StartsWith('<') ? fallback : name;
    }
}
