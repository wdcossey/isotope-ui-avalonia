// Spike K (#163): what a reverse migration, Isotope to Reactor, would rewrite and what it would leave. Untested spike
// code; README.md gives the command behind each table of docs/spikes/K-reverse-migration.md. Run from this folder:
//   dotnet run -- names     <repo>                       the rename table's reversibility, and Isotope's API names by class
//   dotnet run -- values    <repo>                       Avalonia value types in Isotope's public API, and their WinUI types
//   dotnet run -- usage     <repo> <dir>...              identifiers in Isotope-authored code, by what a reverse does with them
//   dotnet run -- roundtrip <repo> <orig> <migrated>     token diff of upstream's samples before and after the forward migration
//   dotnet run -- reverse   <repo> <orig> <migrated> [--prefer-renames] [--winui]
//                                                        a name-only reverse by syntax, compared with the originals again
// <repo> is the repository's root; it reads tools/naming/renames.json, src/Isotope.UI.Migration/Tables and the
// upstream/ cache from it. Nothing is written.
using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var mode = args[0];
var repo = args[1];
var t = new Tables(repo);
switch (mode)
{
    case "names": Names(t); break;
    case "values": Values(t); break;
    case "usage": Usage(t, args.Skip(2).ToArray()); break;
    case "roundtrip": RoundTrip(t, args[2], args[3]); break;
    case "reverse": Reverse(t, args[2], args[3], args.Skip(4).ToHashSet()); break;
}

static void Names(Tables t)
{
    var r = t.Renames;
    Console.WriteLine("== renames.json sections");
    foreach (var section in new[] { "types", "factories", "modifiers" })
    {
        var entries = r.GetProperty(section).EnumerateArray().ToList();
        var applied = entries.Where(e => e.GetProperty("status").GetString() == "applied").ToList();
        var removed = applied.Where(e => e.GetProperty("avalonia").ValueKind == JsonValueKind.Null).ToList();
        var renamed = applied.Where(e => e.GetProperty("avalonia").ValueKind != JsonValueKind.Null).ToList();
        var byTarget = renamed.GroupBy(e => e.GetProperty("avalonia").GetString()!).ToList();
        var manyToOne = byTarget.Where(g => g.Select(e => e.GetProperty("reactor").GetString()).Distinct().Count() > 1).ToList();
        var shape = renamed.Where(e => e.TryGetProperty("shape", out var s) && s.ValueKind == JsonValueKind.True).ToList();
        var extra = renamed.Where(e => e.TryGetProperty("with", out _) || e.TryGetProperty("argument", out _) || e.TryGetProperty("arguments", out _) || e.TryGetProperty("conflicts", out _)).ToList();
        var oneToOne = byTarget.Where(g => g.Select(e => e.GetProperty("reactor").GetString()).Distinct().Count() == 1)
            .SelectMany(g => g).Where(e => !shape.Contains(e) && !extra.Contains(e)).ToList();
        Console.WriteLine($"{section}: {entries.Count} entries; kept {entries.Count - applied.Count}; applied renames {renamed.Count}, removed {removed.Count}");
        Console.WriteLine($"  one-to-one, plain: {oneToOne.Count}: {string.Join(", ", oneToOne.Select(N))}");
        Console.WriteLine($"  several Reactor names -> one Isotope name: {manyToOne.Count} targets ({manyToOne.Sum(g => g.Count())} entries): {string.Join("; ", manyToOne.Select(g => g.Key + " <- " + string.Join("|", g.Select(e => e.GetProperty("reactor").GetString()))))}");
        Console.WriteLine($"  shape (another handler): {shape.Count}: {string.Join(", ", shape.Select(N))}");
        Console.WriteLine($"  with/argument(s)/conflicts: {extra.Count}: {string.Join(", ", extra.Select(N))}");
        Console.WriteLine($"  removed: {string.Join(", ", removed.Select(e => e.GetProperty("reactor").GetString()))}");
    }
    var members = r.GetProperty("members").EnumerateArray().ToList();
    Console.WriteLine($"members: {members.Count}");
    foreach (var g in members.GroupBy(m => m.GetProperty("kind").GetString()))
        Console.WriteLine($"  {g.Key}: {g.Count()}");
    // rename members: one-to-one within their (Isotope) record?
    var renames = members.Where(m => m.GetProperty("kind").GetString() == "rename").ToList();
    var recTarget = renames.GroupBy(m => IsotopeRecord(t, m.GetProperty("record").GetString()!) + "." + Avalonia(m)).ToList();
    var collide = recTarget.Where(g => g.Count() > 1).ToList();
    Console.WriteLine($"  rename entries whose Isotope member is several Reactor members' (by Isotope record): {collide.Sum(g => g.Count())}: {string.Join("; ", collide.Select(g => g.Key + " <- " + string.Join("|", g.Select(m => m.GetProperty("record").GetString() + "." + m.GetProperty("reactor").GetString()))))}");
    // shape members sharing a target
    var shapes = members.Where(m => m.GetProperty("kind").GetString() == "shape").ToList();
    var retyped = shapes.Where(m => Avalonia(m) == m.GetProperty("reactor").GetString()).ToList();
    var multi = shapes.Where(m => m.GetProperty("avalonia").ValueKind == JsonValueKind.Array).ToList();
    Console.WriteLine($"  shape: retyped in place {retyped.Count}, split into several {multi.Count}, merged/renamed {shapes.Count - retyped.Count - multi.Count}");
    Console.WriteLine("    " + string.Join(", ", shapes.Select(m => m.GetProperty("record").GetString() + "." + m.GetProperty("reactor").GetString() + "->" + Avalonia(m))));
    var parameters = r.GetProperty("parameters").EnumerateArray().ToList();
    var pRemoved = parameters.Count(p => p.GetProperty("avalonia").ValueKind == JsonValueKind.Null);
    var pByTarget = parameters.Where(p => p.GetProperty("avalonia").ValueKind != JsonValueKind.Null)
        .GroupBy(p => p.GetProperty("factory").GetString() + "." + p.GetProperty("avalonia").GetString()).ToList();
    Console.WriteLine($"parameters: {parameters.Count}; removed {pRemoved}; renamed {parameters.Count - pRemoved}; targets shared by several: {pByTarget.Where(g => g.Count() > 1).Sum(g => g.Count())} ({string.Join("; ", pByTarget.Where(g => g.Count() > 1).Select(g => g.Key + " <- " + string.Join("|", g.Select(p => p.GetProperty("reactor").GetString()))))})");

    // Isotope's API names by reverse class
    Console.WriteLine();
    Console.WriteLine("== Isotope API names, by what a reverse migration does with them");
    var iso = t.Isotope;
    Classify("factories", iso.Factories, t.ReactorFactories, r.GetProperty("factories"));
    Classify("modifiers", iso.Modifiers, t.ReactorModifiers, r.GetProperty("modifiers"));
    Classify("types", iso.Types, t.ReactorTypes, r.GetProperty("types"));
    // record members
    int same = 0, renamedM = 0, ambiguous = 0, shapeM = 0, own = 0, total = 0;
    var ownList = new List<string>();
    foreach (var (record, props) in iso.RecordMembers)
    {
        var reactorRecords = t.ReactorRecordsFor(record);
        if (reactorRecords.Count == 0) continue; // an Isotope-only record (counted with types)
        foreach (var p in props)
        {
            total++;
            var entries = members.Where(m => reactorRecords.Contains(m.GetProperty("record").GetString()!) && AvaloniaNames(m).Contains(p)).ToList();
            var reactorHas = reactorRecords.Any(rr => t.ReactorRecordMembers.TryGetValue(rr, out var set) && set.Contains(p));
            if (entries.Any(e => e.GetProperty("kind").GetString() == "isotope-only")) { own++; ownList.Add(record + "." + p); }
            else if (entries.Any(e => e.GetProperty("kind").GetString() == "shape")) shapeM++;
            else if (entries.Count(e => e.GetProperty("kind").GetString() == "rename") > 1) ambiguous++;
            else if (entries.Any(e => e.GetProperty("kind").GetString() == "rename")) renamedM++;
            else if (reactorHas || entries.Any(e => e.GetProperty("kind").GetString() == "kept")) same++;
            else { own++; ownList.Add(record + "." + p); }
        }
    }
    Console.WriteLine($"record members of records Reactor has: {total}; same name {same}; renamed one-to-one {renamedM}; several Reactor members {ambiguous}; shape {shapeM}; no Reactor member {own}");
    Console.WriteLine("  no Reactor member: " + string.Join(", ", ownList));

    void Classify(string what, IEnumerable<string> names, HashSet<string> reactor, JsonElement section)
    {
        var entries = section.EnumerateArray().ToList();
        int sameN = 0, rev = 0, amb = 0, ownN = 0;
        var ownNames = new List<string>(); var ambNames = new List<string>();
        foreach (var n in names.Distinct())
        {
            var from = entries.Where(e => e.GetProperty("status").GetString() == "applied" && e.GetProperty("avalonia").ValueKind == JsonValueKind.String && e.GetProperty("avalonia").GetString() == n)
                .Select(e => e.GetProperty("reactor").GetString()).Distinct().ToList();
            if (from.Count > 1 || (from.Count == 1 && reactor.Contains(n))) { amb++; ambNames.Add(n + "<-" + string.Join("|", from) + (reactor.Contains(n) ? "|(itself)" : "")); }
            else if (from.Count == 1) rev++;
            else if (reactor.Contains(n)) sameN++;
            else { ownN++; ownNames.Add(n); }
        }
        Console.WriteLine($"{what}: {names.Distinct().Count()} names; same name in Reactor {sameN}; renamed one-to-one {rev}; ambiguous {amb}; Isotope-only {ownN}");
        Console.WriteLine("  ambiguous: " + string.Join(", ", ambNames));
        Console.WriteLine("  Isotope-only: " + string.Join(", ", ownNames.OrderBy(x => x)));
    }
}

static string N(JsonElement e) => e.GetProperty("reactor").GetString() + "->" + (e.GetProperty("avalonia").ValueKind == JsonValueKind.Null ? "(none)" : e.GetProperty("avalonia").GetString());
static string Avalonia(JsonElement m) => m.GetProperty("avalonia").ValueKind switch
{
    JsonValueKind.String => m.GetProperty("avalonia").GetString()!,
    JsonValueKind.Array => string.Join("+", m.GetProperty("avalonia").EnumerateArray().Select(x => x.GetString())),
    _ => "(none)",
};
static List<string> AvaloniaNames(JsonElement m) => m.GetProperty("avalonia").ValueKind switch
{
    JsonValueKind.String => [m.GetProperty("avalonia").GetString()!],
    JsonValueKind.Array => m.GetProperty("avalonia").EnumerateArray().Select(x => x.GetString()!).ToList(),
    _ => [],
};
static string IsotopeRecord(Tables t, string reactor) => t.TypeRenames.TryGetValue(reactor, out var to) && to is not null ? to : reactor;

static void Values(Tables t)
{
    // Avalonia types in Isotope's public API: element record properties, factory and modifier parameters.
    var uses = new Dictionary<Type, int>();
    void Add(Type ty)
    {
        if (ty.IsGenericParameter) { foreach (var c in ty.GetGenericParameterConstraints()) Add(c); return; }
        if (ty.IsArray || ty.IsByRef) { Add(ty.GetElementType()!); return; }
        if (ty.IsGenericType) foreach (var a in ty.GetGenericArguments()) Add(a);
        var def = ty.IsGenericType ? ty.GetGenericTypeDefinition() : ty;
        if (def.Namespace?.StartsWith("Avalonia", StringComparison.Ordinal) == true) uses[def] = uses.GetValueOrDefault(def) + 1;
    }
    var iso = t.Isotope;
    foreach (var m in iso.FactoryMethods) foreach (var p in m.GetParameters()) Add(p.ParameterType);
    foreach (var m in iso.ModifierMethods) foreach (var p in m.GetParameters().Skip(1)) Add(p.ParameterType);
    foreach (var p in iso.RecordProperties) Add(p.PropertyType);
    var reverse = t.WinUIByAvalonia;
    int one = 0, many = 0, none = 0;
    Console.WriteLine($"Avalonia types in Isotope's public API: {uses.Count} distinct, {uses.Values.Sum()} uses");
    foreach (var (ty, n) in uses.OrderByDescending(kv => kv.Value))
    {
        var name = (ty.FullName ?? ty.Name).Split('`')[0];
        var from = reverse.TryGetValue(name, out var l) ? l : [];
        var cls = from.Count == 1 ? "one WinUI type" : from.Count > 1 ? "several WinUI types" : "none in the table";
        if (from.Count == 1) one++; else if (from.Count > 1) many++; else none++;
        Console.WriteLine($"  {n,4} {name}: {cls}{(from.Count > 0 ? " (" + string.Join(", ", from) + ")" : "")}");
    }
    Console.WriteLine($"one WinUI type {one}, several {many}, none in the WinUI table {none}");
    // WinUI table reverse overall
    var entries = t.WinUI.GetProperty("types").EnumerateArray().ToList();
    var withAv = entries.Where(e => e.GetProperty("avalonia").ValueKind == JsonValueKind.String).ToList();
    var groups = withAv.GroupBy(e => e.GetProperty("avalonia").GetString()).ToList();
    Console.WriteLine($"WinUI table: {entries.Count} types; with an Avalonia type {withAv.Count}; to {groups.Count} Avalonia types, {groups.Count(g => g.Count() > 1)} of them from several WinUI types: {string.Join("; ", groups.Where(g => g.Count() > 1).Select(g => g.Key + " <- " + string.Join("|", g.Select(e => e.GetProperty("winui").GetString()!.Split('.').Last()))))}");
    var memberMaps = withAv.Where(e => e.TryGetProperty("members", out _)).SelectMany(e => e.GetProperty("members").EnumerateObject().Select(p => (type: e.GetProperty("avalonia").GetString(), from: p.Name, to: p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null))).ToList();
    var memberNull = memberMaps.Count(m => m.to is null);
    var memberCollide = memberMaps.Where(m => m.to is not null).GroupBy(m => m.type + "." + m.to).Where(g => g.Count() > 1).ToList();
    Console.WriteLine($"WinUI member maps: {memberMaps.Count}; to none {memberNull}; Avalonia members several WinUI members map to: {memberCollide.Sum(g => g.Count())} ({string.Join("; ", memberCollide.Select(g => g.Key + " <- " + string.Join("|", g.Select(x => x.from))))})");
}

static void Usage(Tables t, string[] dirs)
{
    // Identifier tokens (syntax only) in Isotope-authored code, matched by name against Isotope's API names.
    var iso = t.Isotope;
    var classOf = new Dictionary<string, string>(StringComparer.Ordinal);
    var r = t.Renames;
    void Mark(IEnumerable<string> names, HashSet<string> reactor, JsonElement section, string what)
    {
        var entries = section.EnumerateArray().ToList();
        foreach (var n in names.Distinct())
        {
            var from = entries.Where(e => e.GetProperty("status").GetString() == "applied" && e.GetProperty("avalonia").ValueKind == JsonValueKind.String && e.GetProperty("avalonia").GetString() == n)
                .Select(e => e.GetProperty("reactor").GetString()).Distinct().ToList();
            var c = from.Count > 1 || (from.Count == 1 && reactor.Contains(n)) ? "ambiguous" : from.Count == 1 ? "renamed" : reactor.Contains(n) ? "same" : "isotope-only";
            classOf.TryAdd(n, what + ":" + c);
        }
    }
    Mark(iso.Factories, t.ReactorFactories, r.GetProperty("factories"), "factory");
    Mark(iso.Modifiers, t.ReactorModifiers, r.GetProperty("modifiers"), "modifier");
    Mark(iso.Types, t.ReactorTypes, r.GetProperty("types"), "type");
    foreach (var dir in dirs)
    {
        var counts = new Dictionary<string, int>();
        var ownNames = new Dictionary<string, int>();
        var files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !Built(f)).ToList();
        var avalonia = 0;
        foreach (var f in files)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(f)).GetRoot();
            avalonia += root.DescendantNodes().OfType<UsingDirectiveSyntax>().Count(u => u.Name?.ToString().StartsWith("Avalonia", StringComparison.Ordinal) == true);
            foreach (var id in root.DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (!classOf.TryGetValue(id.Identifier.ValueText, out var c)) continue;
                // A factory or modifier only where it is called; a type anywhere.
                var invoked = id.Parent is InvocationExpressionSyntax || id.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax } ma2 && ma2.Name == id;
                if ((c.StartsWith("factory") || c.StartsWith("modifier")) && !invoked) continue;
                counts[c] = counts.GetValueOrDefault(c) + 1;
                if (c.EndsWith("isotope-only") || c.EndsWith("ambiguous")) ownNames[c + " " + id.Identifier.ValueText] = ownNames.GetValueOrDefault(c + " " + id.Identifier.ValueText) + 1;
            }
        }
        Console.WriteLine($"== {Path.GetFileName(dir.TrimEnd('/'))}: {files.Count} files; using directives of Avalonia namespaces {avalonia}");
        foreach (var kv in counts.OrderBy(k => k.Key)) Console.WriteLine($"  {kv.Key}: {kv.Value}");
        Console.WriteLine("  commonest Isotope-only / ambiguous: " + string.Join(", ", ownNames.OrderByDescending(k => k.Value).Take(25).Select(k => k.Key + " " + k.Value)));
    }
}

static void RoundTrip(Tables t, string orig, string migrated)
{
    // For each .cs file in both trees: the forward migration's token substitutions, and whether a reverse by the tables'
    // names alone gets each back (one candidate across the corpus and the tables), with no new syntax.
    var subs = new Dictionary<(string from, string to), int>();
    int files = 0, changedFiles = 0, insertedTokens = 0, deletedTokens = 0, usingAdded = 0, usingRemoved = 0;
    foreach (var m in Directory.EnumerateFiles(migrated, "*.cs", SearchOption.AllDirectories).Where(f => !Built(f)))
    {
        var rel = Path.GetRelativePath(migrated, m);
        var o = Path.Combine(orig, rel);
        if (!File.Exists(o)) continue;
        files++;
        var a = CSharpSyntaxTree.ParseText(File.ReadAllText(o)).GetRoot();
        var b = CSharpSyntaxTree.ParseText(File.ReadAllText(m)).GetRoot();
        var ua = a.DescendantNodes().OfType<UsingDirectiveSyntax>().Select(u => u.ToString().Trim()).ToHashSet();
        var ub = b.DescendantNodes().OfType<UsingDirectiveSyntax>().Select(u => u.ToString().Trim()).ToHashSet();
        usingRemoved += ua.Except(ub).Count();
        usingAdded += ub.Except(ua).Count();
        var ta = a.DescendantTokens().Where(x => x.Parent?.FirstAncestorOrSelf<UsingDirectiveSyntax>() is null).Select(x => x.ValueText).ToArray();
        var tb = b.DescendantTokens().Where(x => x.Parent?.FirstAncestorOrSelf<UsingDirectiveSyntax>() is null).Select(x => x.ValueText).ToArray();
        if (ta.SequenceEqual(tb) && ua.SetEquals(ub)) continue;
        changedFiles++;
        foreach (var (kind, x, y) in Diff(ta, tb))
        {
            if (kind == '~') subs[(x!, y!)] = subs.GetValueOrDefault((x!, y!)) + 1;
            else if (kind == '+') insertedTokens++;
            else deletedTokens++;
        }
    }
    // Reverse candidates: every original token the corpus and the tables turn into the same new token.
    var toFrom = subs.Keys.GroupBy(k => k.to).ToDictionary(g => g.Key, g => g.Select(k => k.from).ToHashSet());
    foreach (var (from, to) in t.AllNamePairs()) { if (!toFrom.TryGetValue(to, out var s)) toFrom[to] = s = []; s.Add(from); }
    int reversible = 0, ambiguousN = 0, keptN = 0;
    var amb = new Dictionary<string, int>();
    foreach (var ((from, to), n) in subs)
    {
        // An identifier the new code also uses unchanged elsewhere (Text stays Text) can't be reversed by name.
        var cands = toFrom[to];
        var keptToo = t.IsotopeNameAlsoReactors(to);
        if (cands.Count == 1 && !keptToo) reversible += n;
        else { ambiguousN += n; amb[$"{to} <- {string.Join("|", cands)}{(keptToo ? "|(itself)" : "")}"] = amb.GetValueOrDefault($"{to} <- {string.Join("|", cands)}{(keptToo ? "|(itself)" : "")}") + n; }
        keptN += 0;
    }
    Console.WriteLine($"files in both {files}; changed {changedFiles}");
    Console.WriteLine($"using directives removed {usingRemoved}, added {usingAdded}");
    Console.WriteLine($"token substitutions {subs.Values.Sum()} ({subs.Count} distinct); by name alone, one candidate {reversible}, several {ambiguousN}");
    Console.WriteLine($"tokens inserted {insertedTokens}, deleted {deletedTokens} (new syntax: with-initializers, rewritten calls)");
    Console.WriteLine("commonest substitutions: " + string.Join(", ", subs.OrderByDescending(k => k.Value).Take(40).Select(k => $"{k.Key.from}->{k.Key.to} {k.Value}")));
    Console.WriteLine("ambiguous: " + string.Join(", ", amb.OrderByDescending(k => k.Value).Take(40).Select(k => $"{k.Key} {k.Value}")));
}

static void Reverse(Tables t, string orig, string migrated, HashSet<string> options)
{
    // A name-only reverse by syntax: every identifier token whose text is an Isotope name that the tables (and the
    // corpus) map back to exactly one Reactor name, and that isn't also a Reactor name of its own, is rewritten; then
    // each file is compared with upstream's original, token by token (usings aside).
    var pairs = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
    foreach (var (from, to) in t.AllNamePairs()) { if (!pairs.TryGetValue(to, out var set)) pairs[to] = set = []; set.Add(from); }
    // --prefer-renames: a name Reactor also has (HorizontalAlignment) goes back to the name it was renamed from (HAlign).
    var prefer = options.Contains("--prefer-renames");
    var map = pairs.Where(kv => kv.Value.Count == 1 && (prefer || !t.IsotopeNameAlsoReactors(kv.Key))).ToDictionary(kv => kv.Key, kv => kv.Value.Single());
    // --winui: an Avalonia type name the WinUI table maps one WinUI type to goes back to that type's short name.
    if (options.Contains("--winui"))
        foreach (var (av, winuis) in t.WinUIByAvalonia)
            if (winuis.Count == 1) map.TryAdd(av.Split('.').Last(), winuis[0].Split('.').Last());
    var inserted = new Dictionary<string, int>();
    // The namespaces: Isotope.UI is Microsoft.UI.Reactor.
    int files = 0, sameBefore = 0, sameAfter = 0, subsBefore = 0, subsAfter = 0, insBefore = 0, insAfter = 0, delBefore = 0, delAfter = 0, rewritten = 0;
    var left = new Dictionary<string, int>();
    foreach (var m in Directory.EnumerateFiles(migrated, "*.cs", SearchOption.AllDirectories).Where(f => !Built(f)))
    {
        var o = Path.Combine(orig, Path.GetRelativePath(migrated, m));
        if (!File.Exists(o)) continue;
        files++;
        string[] Tokens(SyntaxNode root) => root.DescendantTokens().Where(x => x.Parent?.FirstAncestorOrSelf<UsingDirectiveSyntax>() is null).Select(x => x.ValueText).ToArray();
        var ta = Tokens(CSharpSyntaxTree.ParseText(File.ReadAllText(o)).GetRoot());
        var tb = Tokens(CSharpSyntaxTree.ParseText(File.ReadAllText(m)).GetRoot());
        var tr = tb.Select(x => { if (map.TryGetValue(x, out var back)) { rewritten++; return back; } return x; }).ToArray();
        // Isotope.UI -> Microsoft.UI.Reactor in qualified names: Isotope . UI becomes Microsoft . UI . Reactor.
        var list = new List<string>();
        for (int i = 0; i < tr.Length; i++)
        {
            if (tr[i] == "Isotope" && i + 2 < tr.Length && tr[i + 1] == "." && tr[i + 2] == "UI") { list.AddRange(["Microsoft", ".", "UI", ".", "Reactor"]); i += 2; rewritten++; continue; }
            list.Add(tr[i]);
        }
        tr = [.. list];
        if (ta.SequenceEqual(tb)) sameBefore++;
        if (ta.SequenceEqual(tr)) sameAfter++;
        foreach (var (k, x, y) in Diff(ta, tb)) { if (k == '~') subsBefore++; else if (k == '+') insBefore++; else delBefore++; }
        foreach (var (k, x, y) in Diff(ta, tr))
        {
            if (k == '~') { subsAfter++; left[$"{y} (was {x})"] = left.GetValueOrDefault($"{y} (was {x})") + 1; }
            else if (k == '+') { insAfter++; inserted[y!] = inserted.GetValueOrDefault(y!) + 1; } else delAfter++;
        }
    }
    Console.WriteLine($"files {files}; token-identical to the original (usings aside): after the forward migration {sameBefore}, after a name-only reverse {sameAfter}");
    Console.WriteLine($"names the reverse rewrote: {rewritten} (map of {map.Count} names)");
    Console.WriteLine($"differing tokens vs the original: substitutions {subsBefore} -> {subsAfter}, inserted {insBefore} -> {insAfter}, deleted {delBefore} -> {delAfter}");
    Console.WriteLine("inserted tokens left: " + string.Join(", ", inserted.OrderByDescending(k => k.Value).Take(30).Select(k => $"'{k.Key}' {k.Value}")));
    Console.WriteLine("substitutions left: " + string.Join(", ", left.OrderByDescending(k => k.Value).Take(45).Select(k => $"{k.Key} {k.Value}")));
}

static bool Built(string f) => Paths.Built(f);

// A token diff (LCS on tokens, banded by common prefix/suffix), as (kind, old, new): '~' a 1:1 substitution in a run of
// equal length, '-' deleted, '+' inserted.
static IEnumerable<(char, string?, string?)> Diff(string[] a, string[] b)
{
    int p = 0; while (p < a.Length && p < b.Length && a[p] == b[p]) p++;
    int s = 0; while (s < a.Length - p && s < b.Length - p && a[a.Length - 1 - s] == b[b.Length - 1 - s]) s++;
    var x = a[p..(a.Length - s)]; var y = b[p..(b.Length - s)];
    if ((long)x.Length * y.Length > 40_000_000) { foreach (var q in x) yield return ('-', q, null); foreach (var q in y) yield return ('+', null, q); yield break; }
    var dp = new int[x.Length + 1, y.Length + 1];
    for (int i = x.Length - 1; i >= 0; i--) for (int j = y.Length - 1; j >= 0; j--)
        dp[i, j] = x[i] == y[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
    var ops = new List<(char, string?, string?)>();
    int ii = 0, jj = 0;
    while (ii < x.Length || jj < y.Length)
    {
        if (ii < x.Length && jj < y.Length && x[ii] == y[jj]) { ops.Add(('=', null, null)); ii++; jj++; }
        else if (jj < y.Length && (ii == x.Length || dp[ii, jj + 1] >= dp[ii + 1, jj])) { ops.Add(('+', null, y[jj])); jj++; }
        else { ops.Add(('-', x[ii], null)); ii++; }
    }
    // Pair runs of deletes and inserts of equal length into substitutions.
    for (int k = 0; k < ops.Count;)
    {
        if (ops[k].Item1 == '=') { k++; continue; }
        var dels = new List<string>(); var ins = new List<string>();
        while (k < ops.Count && ops[k].Item1 != '=') { if (ops[k].Item1 == '-') dels.Add(ops[k].Item2!); else ins.Add(ops[k].Item3!); k++; }
        if (dels.Count == ins.Count) for (int q = 0; q < dels.Count; q++) yield return ('~', dels[q], ins[q]);
        else { foreach (var d in dels) yield return ('-', d, null); foreach (var q in ins) yield return ('+', null, q); }
    }
}

sealed class Tables
{
    public JsonElement Renames, WinUI, ReactorModifierTable;
    public HashSet<string> ReactorFactories = new(StringComparer.Ordinal), ReactorModifiers = new(StringComparer.Ordinal), ReactorTypes = new(StringComparer.Ordinal);
    public Dictionary<string, HashSet<string>> ReactorRecordMembers = new(StringComparer.Ordinal);
    public Dictionary<string, string?> TypeRenames = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> WinUIByAvalonia = new(StringComparer.Ordinal);
    public IsotopeApi Isotope = new();

    public Tables(string repo)
    {
        Renames = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo, "tools/naming/renames.json"))).RootElement;
        WinUI = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo, "src/Isotope.UI.Migration/Tables/winui-types.json"))).RootElement;
        ReactorModifierTable = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo, "src/Isotope.UI.Migration/Tables/reactor-modifiers.json"))).RootElement;
        foreach (var m in ReactorModifierTable.GetProperty("modifiers").EnumerateArray()) ReactorModifiers.Add(m.GetProperty("name").GetString()!);
        foreach (var e in Renames.GetProperty("types").EnumerateArray())
            if (e.GetProperty("status").GetString() == "applied") TypeRenames[e.GetProperty("reactor").GetString()!] = e.GetProperty("avalonia").ValueKind == JsonValueKind.String ? e.GetProperty("avalonia").GetString() : null;
        foreach (var e in WinUI.GetProperty("types").EnumerateArray())
            if (e.GetProperty("avalonia").ValueKind == JsonValueKind.String)
            {
                var av = e.GetProperty("avalonia").GetString()!;
                if (!WinUIByAvalonia.TryGetValue(av, out var l)) WinUIByAvalonia[av] = l = [];
                l.Add(e.GetProperty("winui").GetString()!);
            }
        foreach (var f in Directory.EnumerateFiles(Path.Combine(repo, "upstream/src/Reactor"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(repo, "upstream/src/Reactor.Wrappers.Abstractions"), "*.cs", SearchOption.AllDirectories)))
        {
            if (Paths.Built(f)) continue;
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(f)).GetRoot();
            foreach (var type in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                if (!type.Modifiers.Any(SyntaxKind.PublicKeyword)) continue;
                ReactorTypes.Add(type.Identifier.ValueText);
                if (type is ClassDeclarationSyntax { Identifier.ValueText: "Factories" } fc)
                    foreach (var m in fc.Members.OfType<MethodDeclarationSyntax>().Where(m => m.Modifiers.Any(SyntaxKind.PublicKeyword) && m.Modifiers.Any(SyntaxKind.StaticKeyword)))
                        ReactorFactories.Add(m.Identifier.ValueText);
                if (type is RecordDeclarationSyntax rec)
                {
                    if (!ReactorRecordMembers.TryGetValue(rec.Identifier.ValueText, out var set)) ReactorRecordMembers[rec.Identifier.ValueText] = set = new(StringComparer.Ordinal);
                    if (rec.ParameterList is { } pl) foreach (var p in pl.Parameters) set.Add(p.Identifier.ValueText);
                    foreach (var p in rec.Members.OfType<PropertyDeclarationSyntax>().Where(p => p.Modifiers.Any(SyntaxKind.PublicKeyword))) set.Add(p.Identifier.ValueText);
                }
            }
            foreach (var d in root.DescendantNodes().OfType<DelegateDeclarationSyntax>()) ReactorTypes.Add(d.Identifier.ValueText);
        }
        // Record inheritance (members of a base record, Element's own): add the base's members.
        Isotope.Load();
    }

    /// <summary>The Reactor records an Isotope record stands for: its own name, and every Reactor type renamed to it.</summary>
    public List<string> ReactorRecordsFor(string isotope)
    {
        var l = TypeRenames.Where(kv => kv.Value == isotope).Select(kv => kv.Key).ToList();
        if (ReactorRecordMembers.ContainsKey(isotope) && !TypeRenames.ContainsKey(isotope)) l.Add(isotope);
        return l.Where(ReactorRecordMembers.ContainsKey).ToList();
    }

    public IEnumerable<(string from, string to)> AllNamePairs()
    {
        foreach (var s in new[] { "types", "factories", "modifiers" })
            foreach (var e in Renames.GetProperty(s).EnumerateArray())
                if (e.GetProperty("status").GetString() == "applied" && e.GetProperty("avalonia").ValueKind == JsonValueKind.String)
                    yield return (e.GetProperty("reactor").GetString()!, e.GetProperty("avalonia").GetString()!);
        foreach (var m in Renames.GetProperty("members").EnumerateArray())
            if (m.GetProperty("reactor").ValueKind == JsonValueKind.String && m.GetProperty("kind").GetString() is "rename" or "shape")
                foreach (var a in AvaloniaNamesOf(m)) if (a != m.GetProperty("reactor").GetString()) yield return (m.GetProperty("reactor").GetString()!, a);
        foreach (var p in Renames.GetProperty("parameters").EnumerateArray())
            if (p.GetProperty("avalonia").ValueKind == JsonValueKind.String) yield return (p.GetProperty("reactor").GetString()!, p.GetProperty("avalonia").GetString()!);
    }

    static IEnumerable<string> AvaloniaNamesOf(JsonElement m) => m.GetProperty("avalonia").ValueKind switch
    {
        JsonValueKind.String => [m.GetProperty("avalonia").GetString()!],
        JsonValueKind.Array => m.GetProperty("avalonia").EnumerateArray().Select(x => x.GetString()!),
        _ => [],
    };

    /// <summary>Whether a name a rename produces is also a Reactor name in use unchanged (a record member, factory,
    /// modifier or type of Reactor's), so seeing it doesn't say it was renamed.</summary>
    public bool IsotopeNameAlsoReactors(string name) =>
        ReactorFactories.Contains(name) || ReactorModifiers.Contains(name) || ReactorTypes.Contains(name)
        || ReactorRecordMembers.Values.Any(s => s.Contains(name));
}

sealed class IsotopeApi
{
    public List<string> Factories = [], Modifiers = [], Types = [];
    public List<MethodInfo> FactoryMethods = [], ModifierMethods = [];
    public List<PropertyInfo> RecordProperties = [];
    public Dictionary<string, List<string>> RecordMembers = new(StringComparer.Ordinal);

    public void Load()
    {
        var lib = typeof(Isotope.UI.Factories).Assembly;
        var exported = lib.GetExportedTypes();
        Types = [.. exported.Select(t => t.Name.Split('`')[0]).Distinct()];
        FactoryMethods = [.. typeof(Isotope.UI.Factories).GetMethods(BindingFlags.Public | BindingFlags.Static)];
        Factories = [.. FactoryMethods.Select(m => m.Name).Distinct()];
        var element = typeof(Isotope.UI.Core.Element);
        ModifierMethods = [.. exported.Where(t => t.IsAbstract && t.IsSealed)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false) && m.GetParameters() is { Length: > 0 } ps
                && (element.IsAssignableFrom(ps[0].ParameterType) || ps[0].ParameterType.IsGenericParameter && ps[0].ParameterType.GetGenericParameterConstraints().Any(c => element.IsAssignableFrom(c))))];
        Modifiers = [.. ModifierMethods.Select(m => m.Name).Distinct()];
        foreach (var t in exported.Where(t => element.IsAssignableFrom(t) && t != element || t.Name.EndsWith("Data", StringComparison.Ordinal)))
        {
            var props = t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.Name != "EqualityContract").ToList();
            RecordProperties.AddRange(props);
            RecordMembers[t.Name.Split('`')[0]] = [.. props.Select(p => p.Name)];
        }
    }
}

static class Paths
{
    /// <summary>A build output folder's file (obj/, bin/), whatever the path separator.</summary>
    public static bool Built(string f) => f.Replace('\\', '/').Contains("/obj/") || f.Replace('\\', '/').Contains("/bin/");
}
