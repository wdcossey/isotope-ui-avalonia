using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;

namespace Isotope.UI.Devtools;

/// <summary>What a selector names.</summary>
internal enum SelectorKind { NodeId, AutomationId, Name, TypePath, Source }

/// <summary>One step of a type path: a control type's name and, optionally, which of its matches.</summary>
internal sealed record TypeStep(string TypeName, int? Index);

/// <summary>Where a source selector points: a line, in a file or in a component's controls, or both.</summary>
internal sealed record SourceStep(int Line, string? File, string? Component)
{
    /// <summary>
    /// Whether a call site is this step's: its line, its file (the whole path, or its last segments: <c>Counter.cs</c>,
    /// <c>Pages/Counter.cs</c>, <c>./Pages/Counter.cs</c>; either separator, any letter case, as a lookup aid), and the
    /// component that rendered the control.
    /// </summary>
    public bool Matches(global::Isotope.UI.Core.SourceLocation site, string? component)
    {
        if (site.LineNumber != Line) return false;
        if (Component is { } c && c != component) return false;
        if (File is not { } file) return true;
        var path = site.FilePath.Replace('\\', '/');
        file = file.Replace('\\', '/');
        while (file.StartsWith("./", StringComparison.Ordinal)) file = file[2..];
        file = file.TrimStart('/');
        return path.Equals(file, StringComparison.OrdinalIgnoreCase) || path.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>A parsed selector (upstream's grammar, with Avalonia's names): only its kind's fields are set.</summary>
internal sealed record Selector(SelectorKind Kind, string Text, string? NodeId = null, string? AutomationId = null, string? Name = null,
    IReadOnlyList<TypeStep>? TypePath = null, SourceStep? Source = null)
{
    private static readonly Regex NameForm = new(@"^\[name=(?:'([^']*)'|""([^""]*)"")\]$", RegexOptions.CultureInvariant);
    private static readonly Regex Step = new(@"^([A-Za-z_][A-Za-z0-9_]*)(?:\[(\d+)\])?$", RegexOptions.CultureInvariant);
    // One key of a source selector: component or file with a quoted value, line with a number; separated by commas.
    private static readonly Regex SourceKey = new(@"\G\s*([A-Za-z]+)\s*:\s*(?:'([^']*)'|""([^""]*)""|(\d+))\s*(,|$)", RegexOptions.CultureInvariant);

    /// <summary>
    /// <c>r:main/Counter/#increment</c> (a node id), <c>#increment</c> (<c>AutomationProperties.AutomationId</c>),
    /// <c>[name='Increment']</c> (<c>AutomationProperties.Name</c>, or the control's text), a type path:
    /// <c>Button</c>, <c>Button[1]</c>, <c>StackPanel &gt; TextBox</c> (each step below the one before), or the source line
    /// that built the control (#155, spec 024's <c>{component:'CounterDemo',line:42}</c>): <c>{file:'Counter.cs',line:12}</c>,
    /// <c>{component:'Counter',line:12}</c> or both, the file matching the tree's <c>source.file</c> or its last segments.
    /// </summary>
    /// <exception cref="DevtoolsException"><c>invalid-selector</c>: none of these.</exception>
    public static Selector Parse(string? input)
    {
        var text = input?.Trim() ?? "";
        if (text.Length == 0) throw Invalid(input, "The selector is empty.");
        if (text.StartsWith("r:", StringComparison.Ordinal)) return new Selector(SelectorKind.NodeId, text, NodeId: text);
        if (text.StartsWith('#'))
        {
            if (text.Length == 1) throw Invalid(input, "An automation id selector needs an id after '#'.");
            return new Selector(SelectorKind.AutomationId, text, AutomationId: text[1..]);
        }
        var name = NameForm.Match(text);
        if (name.Success)
            return new Selector(SelectorKind.Name, text, Name: name.Groups[1].Success ? name.Groups[1].Value : name.Groups[2].Value);
        if (text.StartsWith('{')) return new Selector(SelectorKind.Source, text, Source: ParseSource(input, text));
        var steps = new List<TypeStep>();
        foreach (var part in text.Split('>', StringSplitOptions.TrimEntries))
        {
            var m = Step.Match(part);
            if (!m.Success)
                throw Invalid(input, $"'{part}' is not a control type with an optional [index]. Selectors are a node id (r:…), " +
                    "#automationId, [name='…'], a type path (Button, Button[1], StackPanel > TextBox) or a source line " +
                    "({file:'Counter.cs',line:12}).");
            int? index = null;
            if (m.Groups[2].Success)
            {
                if (!int.TryParse(m.Groups[2].Value, out var i)) throw Invalid(input, $"The index in '{part}' is out of range.");
                index = i;
            }
            steps.Add(new TypeStep(m.Groups[1].Value, index));
        }
        return new Selector(SelectorKind.TypePath, text, TypePath: steps);
    }

    // {file:'Counter.cs',line:12}, {component:'Counter',line:12}: a line and at least one of the two, each key once.
    private static SourceStep ParseSource(string? input, string text)
    {
        const string Form = "A source selector is {file:'Counter.cs',line:12} or {component:'Counter',line:12} (or both keys).";
        if (!text.EndsWith('}')) throw Invalid(input, Form);
        var body = text[1..^1].Trim();
        int? line = null;
        string? file = null, component = null;
        var at = 0;
        while (at < body.Length)
        {
            var m = SourceKey.Match(body, at);
            if (!m.Success) throw Invalid(input, Form);
            var key = m.Groups[1].Value;
            string? quoted = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : null;
            switch (key)
            {
                case "line" when m.Groups[4].Success && line is null:
                    if (!int.TryParse(m.Groups[4].Value, out var l) || l < 1) throw Invalid(input, $"The line in '{text}' is out of range.");
                    line = l;
                    break;
                case "file" when quoted is { Length: > 0 } && file is null:
                    file = quoted;
                    break;
                case "component" when quoted is { Length: > 0 } && component is null:
                    component = quoted;
                    break;
                default:
                    throw Invalid(input, $"'{key}' is not a key here, or is given twice or with the wrong kind of value. " + Form);
            }
            at = m.Index + m.Length;
            if (m.Groups[5].Value == "," && at >= body.Length) throw Invalid(input, Form);
        }
        if (line is null || (file is null && component is null)) throw Invalid(input, Form);
        return new SourceStep(line.Value, file, component);
    }

    /// <summary>The window an <c>r:&lt;window&gt;/…</c> id names, or <c>null</c> if it is malformed.</summary>
    public static string? WindowOf(string nodeId)
    {
        if (!nodeId.StartsWith("r:", StringComparison.Ordinal)) return null;
        var slash = nodeId.IndexOf('/', 2);
        var window = slash < 0 ? nodeId[2..] : nodeId[2..slash];
        return window.Length == 0 ? null : window;
    }

    /// <summary>
    /// Every node of <paramref name="walk"/> the selector matches, in document order. A name match claims its subtree
    /// (a button labelled "Save" and the text inside it are one match, the button), as upstream's. A source match is one
    /// node per placed element: a panel's chrome, not the panel inside it that carries the same element.
    /// </summary>
    public List<WalkedNode> Matches(TreeWalk walk)
    {
        switch (Kind)
        {
            case SelectorKind.NodeId:
                return walk.Nodes.Where(n => n.Id == NodeId).ToList();
            case SelectorKind.AutomationId:
                return walk.Nodes.Where(n => n.Parent is not null && AutomationProperties.GetAutomationId(n.Visual) == AutomationId).ToList();
            case SelectorKind.Name:
            {
                var found = new List<WalkedNode>();
                void Collect(WalkedNode n)
                {
                    if (n.Parent is not null && NameMatches(n.Visual, Name!)) { found.Add(n); return; }
                    foreach (var c in n.Children) Collect(c);
                }
                if (walk.Nodes.Count > 0) Collect(walk.Nodes[0]);
                return found;
            }
            case SelectorKind.Source:
            {
                var found = new List<WalkedNode>();
                foreach (var n in walk.Nodes)
                {
                    if (n.Parent is null || NodeSource.Of(n.Visual) is not { } site || !Source!.Matches(site, n.Scope.Name)) continue;
                    // A panel inside its own chrome (PanelChrome, for padding or a border) carries the chrome's element: the
                    // chrome stands for both. An element placed twice is two matches, so the selector stays ambiguous.
                    if (n.Visual is Avalonia.Controls.Control c && n.Parent.Visual is Avalonia.Controls.Control parent
                        && Isotope.UI.Core.Reconciler.GetMountedElement(c) is { } element
                        && ReferenceEquals(Isotope.UI.Core.Reconciler.GetMountedElement(parent), element))
                        continue;
                    found.Add(n);
                }
                return found;
            }
            default:
            {
                IReadOnlyList<WalkedNode> frontier = walk.Nodes.Count > 0 ? [walk.Nodes[0]] : [];
                foreach (var step in TypePath!)
                {
                    var next = new List<WalkedNode>();
                    var seen = new HashSet<WalkedNode>(ReferenceEqualityComparer.Instance);
                    foreach (var root in frontier)
                        foreach (var n in Below(root))
                            if (n.Visual.GetType().Name == step.TypeName && seen.Add(n)) next.Add(n);
                    if (step.Index is { } i)
                        next = i < next.Count ? [next[i]] : [];
                    frontier = next;
                }
                return [.. frontier];
            }
        }
    }

    // The nodes below a node (not itself), in document order.
    private static IEnumerable<WalkedNode> Below(WalkedNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var d in Below(child)) yield return d;
        }
    }

    /// <summary>The one node this selector names in <paramref name="walk"/>; several are an error that lists them.</summary>
    public WalkedNode Single(TreeWalk walk)
    {
        var matches = Matches(walk);
        if (matches.Count == 1) return matches[0];
        if (matches.Count == 0)
        {
            var detail = Kind == SelectorKind.TypePath && TypePath!.LastOrDefault()?.Index is { } index
                ? $" ({TypePath![^1].TypeName}[{index}] is past the last match)" : "";
            throw new DevtoolsException("unknown-selector", $"'{Text}' matched nothing in window '{walk.WindowId}'{detail}.",
                new JsonObject { ["selector"] = Text, ["window"] = walk.WindowId });
        }
        throw Ambiguous(Text, matches);
    }

    public static DevtoolsException Ambiguous(string text, List<WalkedNode> matches) =>
        new("ambiguous-selector", $"'{text}' matched {matches.Count} elements; use one of the candidates' ids, or narrow it.",
            new JsonObject
            {
                ["selector"] = text,
                ["count"] = matches.Count,
                ["candidates"] = new JsonArray([.. matches.Take(10).Select(m => (JsonNode?)JsonValue.Create(m.Id))]),
            });

    private static bool NameMatches(Visual visual, string name) =>
        AutomationProperties.GetName(visual) == name || NodeText.Of(visual) == name;

    private static DevtoolsException Invalid(string? input, string message) =>
        new("invalid-selector", message, new JsonObject { ["selector"] = input });
}
