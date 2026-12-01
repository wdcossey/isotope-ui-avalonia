using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Isotope.UI.Migration;

/// <summary>A member of an element record whose Reactor name or shape differs (renames.json, <c>members</c>).</summary>
internal sealed class MemberEntry
{
    public string Record = "", Reactor = "", Kind = "";
    public string[] Avalonia = [];
    public string? Note;

    /// <summary>One Avalonia member, as most entries have (Grid's Definition has two; a removed member has none).</summary>
    public string? SingleAvalonia => Avalonia.Length == 1 ? Avalonia[0] : null;
}

/// <summary>A factory parameter renamed, or with no counterpart (renames.json, <c>parameters</c>): then
/// <see cref="Avalonia"/> is null, <see cref="Note"/> says what to do instead, and <see cref="Position"/> is its index, so
/// a positional argument is found too (NumberBox's header, #68).</summary>
internal sealed class ParameterEntry
{
    public string Factory = "", Reactor = "";
    public string? Avalonia, Note;
    public int? Position;
}

/// <summary>A type, factory or modifier name (renames.json, <c>types</c>, <c>factories</c>, <c>modifiers</c>).</summary>
internal sealed class NameEntry
{
    public string Reactor = "", Status = "";
    public string? Avalonia, Target, Note;

    /// <summary>
    /// A factory's object initializer, written onto each call it renames as <c>(Name(...) with { With })</c>, so the call
    /// keeps the Reactor factory's layout (ScrollView, #43). Its names are written in full: a using added for them could
    /// give an unported factory's name a meaning (Avalonia.Controls.Primitives has a Popup and a UniformGrid).
    /// </summary>
    public string? With;

    /// <summary>
    /// A factory entry for calls with this many arguments only (#142: Reactor's ProgressRing() is ProgressIndeterminate(),
    /// ProgressRing(value) is ProgressBar(value)); null: every call.
    /// </summary>
    public int? Arguments;

    /// <summary>
    /// A modifier's argument, written when a call has none (Reactor's default: <c>IsActive()</c> is <c>IsVisible(true)</c>,
    /// #142); a call that names its one argument loses the name, as the Isotope modifier's parameter has another.
    /// </summary>
    public string? Argument;

    /// <summary>
    /// Modifiers that make this one's rename unsafe in the same chain (a ring's <c>IsActive</c> beside <c>IsVisible</c>:
    /// both would be IsVisible, and the last would win, where WinUI needs both, #142): reported for a hand fix instead.
    /// </summary>
    public string[] Conflicts = [];

    /// <summary>
    /// A modifier whose Isotope counterpart takes another handler (Reactor's <c>OnLongPress</c> gives a gesture,
    /// <c>OnHolding</c> Avalonia's event args, #172): a call is reported for a hand fix with the note, never renamed.
    /// </summary>
    public bool Shape;

    /// <summary>Only applied entries migrate: a proposed one is still Reactor's name in Isotope's code.</summary>
    public bool Applied => Status == "applied";
}

/// <summary>Isotope's rename table, <c>tools/naming/renames.json</c> (format: <c>tools/naming/README.md</c>).</summary>
internal sealed class RenameTable
{
    public Dictionary<string, string> Records = new(StringComparer.Ordinal);
    public List<MemberEntry> Members = [];
    public List<ParameterEntry> Parameters = [];
    public List<NameEntry> Modifiers = [], Types = [], Factories = [];

    public static RenameTable Parse(string json)
    {
        var root = Obj(Json.Parse(json), "renames.json");
        if (Num(root, "version") != 1) throw new FormatException("renames.json: version 1 expected.");
        var t = new RenameTable();
        foreach (var kv in Obj(root.TryGetValue("records", out var r) ? r : null, "records"))
            t.Records[kv.Key] = (string)kv.Value!;
        foreach (var m in Arr(root, "members").Select(o => Obj(o, "members")))
        {
            var avalonia = m["avalonia"] switch
            {
                string s => new[] { s },
                List<object?> list => list.Select(x => (string)x!).ToArray(),
                null => [], // a removed member (kind "removed", #65)
                _ => throw new FormatException("renames.json: members[].avalonia is a string, an array or null."),
            };
            var kind = Str(m, "kind")!;
            // An Isotope-only member, and only one, has no Reactor name (#120): Reactor never had it, so there is nothing to
            // migrate. Its "" matches no identifier, so the analyzer never finds it.
            var reactor = Str(m, "reactor");
            if ((reactor is null) != (kind == "isotope-only"))
                throw new FormatException("renames.json: members[].reactor is null for an isotope-only member, and only for one.");
            t.Members.Add(new MemberEntry
            {
                Record = Str(m, "record")!, Reactor = reactor ?? "", Avalonia = avalonia, Kind = kind, Note = Str(m, "note"),
            });
        }
        foreach (var p in Arr(root, "parameters").Select(o => Obj(o, "parameters")))
            t.Parameters.Add(new ParameterEntry
            {
                Factory = Str(p, "factory")!, Reactor = Str(p, "reactor")!, Avalonia = Str(p, "avalonia"), Note = Str(p, "note"),
                Position = p.TryGetValue("position", out var position) && position is double at ? (int)at : null,
            });
        t.Modifiers = Names(root, "modifiers");
        t.Types = Names(root, "types");
        t.Factories = Names(root, "factories");
        return t;
    }

    static List<NameEntry> Names(Dictionary<string, object?> root, string section) =>
        Arr(root, section).Select(o => Obj(o, section)).Select(e => new NameEntry
        {
            Reactor = Str(e, "reactor")!, Avalonia = Str(e, "avalonia"), Status = Str(e, "status")!,
            Target = Str(e, "target"), Note = Str(e, "note"), With = Str(e, "with"),
            Arguments = e.TryGetValue("arguments", out var arguments) && arguments is double n ? (int)n : null,
            Argument = Str(e, "argument"),
            Conflicts = e.TryGetValue("conflicts", out var conflicts) && conflicts is List<object?> list ? [.. list.Select(x => (string)x!)] : [],
            Shape = e.TryGetValue("shape", out var shape) && shape is true,
        }).ToList();

    internal static Dictionary<string, object?> Obj(object? o, string what) =>
        o as Dictionary<string, object?> ?? throw new FormatException(what + ": an object expected.");

    internal static List<object?> Arr(Dictionary<string, object?> o, string key) =>
        o.TryGetValue(key, out var v) && v is List<object?> list ? list : [];

    internal static string? Str(Dictionary<string, object?> o, string key) =>
        o.TryGetValue(key, out var v) ? v as string : null;

    static double Num(Dictionary<string, object?> o, string key) =>
        o.TryGetValue(key, out var v) && v is double d ? d : double.NaN;
}

/// <summary>A WinUI type and its Avalonia counterpart (winui-types.json).</summary>
internal sealed class WinUIType
{
    public string FullName = "", Namespace = "", Name = "";
    /// <summary>The Avalonia type's full name, or null when there is none (<see cref="Note"/> says what to use).</summary>
    public string? Avalonia;
    public string? Note;
    /// <summary>Members whose Avalonia name differs (<c>VirtualKey.Number0</c> is <c>Key.D0</c>); null: none.</summary>
    public Dictionary<string, string?> Members = new(StringComparer.Ordinal);
    /// <summary>What to use for a member, where the table says (#174: <c>KeyRoutedEventArgs.KeyStatus</c>); else the type's note applies.</summary>
    public Dictionary<string, string> MemberNotes = new(StringComparer.Ordinal);

    /// <summary>A member's note, else the type's.</summary>
    public string? NoteFor(string member) => MemberNotes.TryGetValue(member, out var note) ? note : Note;

    public string? AvaloniaNamespace => Avalonia is null ? null : Avalonia.Substring(0, Math.Max(0, Avalonia.LastIndexOf('.')));
    public string? AvaloniaName => Avalonia is null ? null : Avalonia.Substring(Avalonia.LastIndexOf('.') + 1);
}

/// <summary>The WinUI to Avalonia type table (<c>Tables/winui-types.json</c>).</summary>
internal sealed class WinUITable
{
    /// <summary>The first segments of WinUI and WinRT namespaces (<c>Microsoft.UI</c>, <c>Windows</c>…).</summary>
    public List<string> Roots = [];
    /// <summary>Namespaces under a root that aren't WinUI (<c>Microsoft.UI.Reactor</c>).</summary>
    public List<string> Excluded = [];
    /// <summary>A WinUI namespace and the Avalonia namespace that holds most of its counterparts (for aliases).</summary>
    public Dictionary<string, string?> Namespaces = new(StringComparer.Ordinal);
    public List<WinUIType> Types = [];
    public Dictionary<string, WinUIType> ByFullName = new(StringComparer.Ordinal);
    public Dictionary<string, List<WinUIType>> ByName = new(StringComparer.Ordinal);
    /// <summary>The WinUI types with members in the table, by their Avalonia type's full name (UIElement and
    /// FrameworkElement are both Control's), for a WinUI member used on the Avalonia type (#174).</summary>
    public Dictionary<string, List<WinUIType>> ByAvalonia = new(StringComparer.Ordinal);

    public static WinUITable Parse(string json)
    {
        var root = RenameTable.Obj(Json.Parse(json), "winui-types.json");
        var t = new WinUITable
        {
            Roots = RenameTable.Arr(root, "roots").Select(x => (string)x!).ToList(),
            Excluded = RenameTable.Arr(root, "excluded").Select(x => (string)x!).ToList(),
        };
        foreach (var kv in RenameTable.Obj(root.TryGetValue("namespaces", out var n) ? n : null, "namespaces"))
            t.Namespaces[kv.Key] = kv.Value as string;
        foreach (var e in RenameTable.Arr(root, "types").Select(o => RenameTable.Obj(o, "types")))
        {
            var full = RenameTable.Str(e, "winui")!;
            var type = new WinUIType
            {
                FullName = full,
                Namespace = full.Substring(0, full.LastIndexOf('.')),
                Name = full.Substring(full.LastIndexOf('.') + 1),
                Avalonia = RenameTable.Str(e, "avalonia"),
                Note = RenameTable.Str(e, "note"),
            };
            if (e.TryGetValue("members", out var members) && members is Dictionary<string, object?> map)
                foreach (var kv in map)
                {
                    // A member is its Avalonia name, null (none), or { "avalonia": name or null, "note": what to use }.
                    if (kv.Value is Dictionary<string, object?> entry)
                    {
                        type.Members[kv.Key] = RenameTable.Str(entry, "avalonia");
                        type.MemberNotes[kv.Key] = RenameTable.Str(entry, "note")
                            ?? throw new FormatException("winui-types.json: " + full + "." + kv.Key + " is an object without its note.");
                    }
                    else type.Members[kv.Key] = kv.Value as string;
                }
            t.Types.Add(type);
            t.ByFullName[full] = type;
            if (!t.ByName.TryGetValue(type.Name, out var list)) t.ByName[type.Name] = list = [];
            list.Add(type);
            if (type.Avalonia is not null && type.Members.Count > 0)
            {
                if (!t.ByAvalonia.TryGetValue(type.Avalonia, out var same)) t.ByAvalonia[type.Avalonia] = same = [];
                same.Add(type);
            }
        }
        return t;
    }

    /// <summary>Whether a dotted namespace (or a prefix of a qualified name) is WinUI's or WinRT's.</summary>
    public bool IsWinUINamespace(string dotted)
    {
        foreach (var ex in Excluded)
            if (dotted == ex || dotted.StartsWith(ex + ".", StringComparison.Ordinal)) return false;
        foreach (var root in Roots)
            if (dotted == root || dotted.StartsWith(root + ".", StringComparison.Ordinal)) return true;
        return false;
    }
}

/// <summary>A Reactor factory with no Isotope counterpart (<c>Tables/reactor-controls.json</c>).</summary>
internal sealed class ControlEntry
{
    public string Factory = "", Status = "";
    public string? Alternative;

    public bool WinUIOnly => Status == "winui-only";
}

/// <summary>Reactor's factories that Isotope doesn't have: WinUI-only controls and ones not ported yet.</summary>
internal sealed class ControlTable
{
    public Dictionary<string, ControlEntry> Factories = new(StringComparer.Ordinal);

    public static ControlTable Parse(string json)
    {
        var root = RenameTable.Obj(Json.Parse(json), "reactor-controls.json");
        var t = new ControlTable();
        foreach (var e in RenameTable.Arr(root, "factories").Select(o => RenameTable.Obj(o, "factories")))
        {
            var entry = new ControlEntry
            {
                Factory = RenameTable.Str(e, "factory")!, Status = RenameTable.Str(e, "status")!,
                Alternative = RenameTable.Str(e, "alternative"),
            };
            t.Factories[entry.Factory] = entry;
        }
        return t;
    }
}

/// <summary>
/// WinUI's Symbol enum (<c>Tables/winui-symbols.json</c>, #150), for the migration only: Isotope ships no symbol table. A
/// symbol's name, its enum value, and the glyph WinUI's SymbolIcon draws, which on Windows App SDK 1.5 and later is a
/// Segoe Fluent Icons code point other than the value for most symbols.
/// </summary>
internal sealed class SymbolTable
{
    /// <summary>The Reactor record members that take a symbol name (<c>AppBarButtonData.Icon</c>).</summary>
    public HashSet<string> Members = new(StringComparer.Ordinal);
    /// <summary>By name, without regard to case, as upstream's <c>Enum.TryParse(..., ignoreCase: true)</c> reads it (the
    /// analyzer trims the white space it also ignores).</summary>
    public Dictionary<string, Symbol> ByName = new(StringComparer.OrdinalIgnoreCase);

    internal sealed class Symbol
    {
        public string Name = "";
        public int Value;
        /// <summary>The glyph's code point, four hex digits (<c>E710</c>).</summary>
        public string Glyph = "";
    }

    public static SymbolTable Parse(string json)
    {
        var root = RenameTable.Obj(Json.Parse(json), "winui-symbols.json");
        var t = new SymbolTable();
        foreach (var m in RenameTable.Arr(root, "members"))
            t.Members.Add(m is string member && member.Split('.').Length == 2 && !member.Split('.').Any(string.IsNullOrEmpty)
                ? member
                : throw new FormatException("winui-symbols.json: a member is \"Record.Member\"."));
        foreach (var e in RenameTable.Arr(root, "symbols").Select(o => RenameTable.Obj(o, "symbols")))
        {
            var glyph = RenameTable.Str(e, "glyph") ?? "";
            if (glyph.Length != 4 || !glyph.All(Uri.IsHexDigit)) throw new FormatException("winui-symbols.json: a glyph is four hex digits.");
            var name = RenameTable.Str(e, "name") ?? "";
            if (name.Length == 0 || !name.All(char.IsLetterOrDigit)) throw new FormatException("winui-symbols.json: a name is a symbol's name.");
            if (t.ByName.ContainsKey(name)) throw new FormatException("winui-symbols.json: " + name + " is listed twice (names are matched without regard to case).");
            var symbol = new Symbol
            {
                Name = name,
                Value = e.TryGetValue("value", out var v) && v is double d ? (int)d : throw new FormatException("winui-symbols.json: a value is a number."),
                Glyph = glyph.ToUpperInvariant(),
            };
            t.ByName.Add(symbol.Name, symbol);
        }
        return t;
    }
}

/// <summary>
/// Reactor's modifiers (<c>Tables/reactor-modifiers.json</c>, #173): each extension method on an element in upstream's
/// source, by name, with the records it extends (<c>Element</c>: any element). The analyzer reads it past an unresolved
/// link of a fluent chain, where nothing binds, to tell Reactor's modifiers from the app's own methods.
/// </summary>
internal sealed class ReactorModifierTable
{
    public Dictionary<string, string[]> Targets = new(StringComparer.Ordinal);
    /// <summary>The names of Reactor's methods on an element that return something else than the record they are called
    /// on (<c>Semantics</c> gives a SemanticElement, <c>GetFocus</c> a focus handle): a chain's later links aren't on that
    /// record.</summary>
    public HashSet<string> NotChained = new(StringComparer.Ordinal);

    public static ReactorModifierTable Parse(string json)
    {
        var root = RenameTable.Obj(Json.Parse(json), "reactor-modifiers.json");
        var t = new ReactorModifierTable();
        foreach (var e in RenameTable.Arr(root, "modifiers").Select(o => RenameTable.Obj(o, "modifiers")))
        {
            var name = RenameTable.Str(e, "name");
            var targets = RenameTable.Arr(e, "targets").Select(x => x as string).ToArray();
            if (string.IsNullOrEmpty(name) || targets.Length == 0 || targets.Any(string.IsNullOrEmpty))
                throw new FormatException("reactor-modifiers.json: a modifier has a name and its targets.");
            if (t.Targets.ContainsKey(name!)) throw new FormatException("reactor-modifiers.json: " + name + " is listed twice.");
            t.Targets[name!] = targets!;
            if (e.TryGetValue("chains", out var chains) && chains is false) t.NotChained.Add(name!);
        }
        return t;
    }
}

/// <summary>
/// Reactor's hooks and public types (<c>Tables/reactor-api.json</c>, #191, #194), from upstream's source, with a note for
/// some of those Isotope lacks. The file also lists Reactor's factories, which only the library's RenameTableTests reads
/// (#215), so they aren't parsed here. The analyzer reports an unbound call of one of these hooks (ISOMIG013) and an unbound name of
/// one of these types that Isotope has no type of (ISOMIG018); the MCP's lookup answers them.
/// </summary>
internal sealed class ReactorApiTable
{
    public HashSet<string> Hooks = new(StringComparer.Ordinal);
    public HashSet<string> Types = new(StringComparer.Ordinal);
    /// <summary>What to use instead of a hook Isotope lacks, by its name.</summary>
    public Dictionary<string, string> HookNotes = new(StringComparer.Ordinal);
    /// <summary>What to use instead of a type Isotope lacks, by its name.</summary>
    public Dictionary<string, string> TypeNotes = new(StringComparer.Ordinal);

    public static ReactorApiTable Parse(string json)
    {
        var root = RenameTable.Obj(Json.Parse(json), "reactor-api.json");
        var t = new ReactorApiTable();
        foreach (var (key, set) in new[] { ("hooks", t.Hooks), ("types", t.Types) })
            foreach (var n in RenameTable.Arr(root, key))
                if (n is not string name || name.Length == 0 || !set.Add(name))
                    throw new FormatException("reactor-api.json: " + key + " lists each name once, as a string.");
        var notes = RenameTable.Obj(root.TryGetValue("notes", out var o) ? o : null, "reactor-api.json notes");
        foreach (var (key, into, names) in new[] { ("hooks", t.HookNotes, t.Hooks), ("types", t.TypeNotes, t.Types) })
            foreach (var kv in RenameTable.Obj(notes.TryGetValue(key, out var n) ? n : null, "reactor-api.json notes." + key))
            {
                if (!names.Contains(kv.Key)) throw new FormatException("reactor-api.json: notes." + key + " has " + kv.Key + ", which " + key + " doesn't list.");
                into[kv.Key] = kv.Value as string is { Length: > 0 } note ? note : throw new FormatException("reactor-api.json: notes." + key + "." + kv.Key + " is a note.");
            }
        return t;
    }

    /// <summary>The note for a hook, as a message's tail (": …"), or "" with none.</summary>
    public string HookNote(string name) => HookNotes.TryGetValue(name, out var note) ? ": " + note : "";

    /// <summary>The note for a type, as a message's tail (": …"), or "" with none.</summary>
    public string TypeNote(string name) => TypeNotes.TryGetValue(name, out var note) ? ": " + note : "";
}

/// <summary>The tables the analyzer reads.</summary>
internal sealed class MigrationTables
{
    public RenameTable Renames;
    public WinUITable WinUI;
    public ControlTable Controls;
    public SymbolTable Symbols;
    public ReactorModifierTable ReactorModifiers;
    public ReactorApiTable ReactorApi;

    public MigrationTables(RenameTable renames, WinUITable winui, ControlTable controls, SymbolTable? symbols = null,
        ReactorModifierTable? reactorModifiers = null, ReactorApiTable? reactorApi = null)
    {
        ReactorApi = reactorApi ?? DefaultReactorApi;
        Renames = renames;
        WinUI = winui;
        Controls = controls;
        Symbols = symbols ?? DefaultSymbols;
        ReactorModifiers = reactorModifiers ?? DefaultReactorModifiers;
    }

    static MigrationTables? _default;
    static SymbolTable? _symbols;
    static ReactorModifierTable? _reactorModifiers;
    static ReactorApiTable? _reactorApi;

    static SymbolTable DefaultSymbols => _symbols ??= SymbolTable.Parse(Resource("winui-symbols.json"));
    static ReactorModifierTable DefaultReactorModifiers => _reactorModifiers ??= ReactorModifierTable.Parse(Resource("reactor-modifiers.json"));
    static ReactorApiTable DefaultReactorApi => _reactorApi ??= ReactorApiTable.Parse(Resource("reactor-api.json"));

    /// <summary>The tables embedded in this assembly.</summary>
    public static MigrationTables Default => _default ??= new MigrationTables(
        RenameTable.Parse(Resource("renames.json")),
        WinUITable.Parse(Resource("winui-types.json")),
        ControlTable.Parse(Resource("reactor-controls.json")));

    internal static string Resource(string name)
    {
        using var stream = typeof(MigrationTables).Assembly.GetManifestResourceStream("Isotope.UI.Migration." + name)
            ?? throw new InvalidOperationException("Missing embedded table " + name + ".");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
