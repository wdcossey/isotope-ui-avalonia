using System.Text;
using Isotope.UI.Mcp.Api;
using Isotope.UI.Migration;

namespace Isotope.UI.Mcp;

/// <summary>
/// Isotope's name for a Reactor name, from the migration's own embedded tables: the rename table
/// (<c>tools/naming/renames.json</c>), the WinUI types and the Reactor controls Isotope lacks.
/// </summary>
internal static class ReactorNames
{
    const string ReactorNamespace = "Microsoft.UI.Reactor";

    /// <summary>What the tables say about a name, as Markdown lines; empty when they hold nothing for it.</summary>
    public static IReadOnlyList<string> Lookup(string name, MigrationTables? tables = null)
    {
        tables ??= MigrationTables.Default;
        var n = Normalize(name);
        var hits = new List<string>();
        if (n.Length == 0) return hits;

        // The wrappers generator's diagnostic IDs (#167): upstream's REACTORGENnnn is ISOTOPEGENnnn, the same number, as
        // the transform rule generator-ids-isotope (tools/sync/transforms.json) renames them.
        if (GeneratorId.Match(n) is { Success: true } id)
        {
            hits.Add($"Diagnostic ID: the wrappers generator's `{id.Value.ToUpperInvariant()}` is `ISOTOPEGEN{id.Groups[1].Value}` in Isotope (the same number). "
                + "The migration doesn't rewrite diagnostic IDs: change them by hand in `#pragma warning`, `[SuppressMessage]`, `NoWarn` and .editorconfig.");
            return hits;
        }

        // Reactor's namespaces are Isotope.UI's.
        if (n == ReactorNamespace || n.StartsWith(ReactorNamespace + ".", StringComparison.Ordinal))
        {
            var rest = n[ReactorNamespace.Length..].TrimStart('.');
            var isotope = "Isotope.UI" + (rest.Length > 0 ? "." + rest : "");
            hits.Add($"Namespace: `{ReactorNamespace}` is `Isotope.UI` in Isotope, so `{n}` is `{isotope}` (the migration rewrites it, ISOMIG001).");
            n = rest;
            if (n.Length == 0) return hits;
        }

        // A WinUI namespace, type (by its full name or its short one) or renamed enum member.
        if (tables.WinUI.Namespaces.TryGetValue(n, out var avaloniaNamespace)) hits.Add(Namespace(n, avaloniaNamespace));
        if (tables.WinUI.ByFullName.TryGetValue(n, out var winuiType)) hits.Add(WinUI(winuiType));
        else if (!n.Contains('.') && tables.WinUI.ByName.TryGetValue(n, out var byName)) hits.AddRange(byName.Select(WinUI));
        // A bare WinUI member Avalonia has under another name or not at all (#174: OriginalSource, PointerCanceled,
        // KeyStatus): each type's that lists it with a note of its own, or an event args' or pointer's; not the keys'
        // (VirtualKey.Control, .Menu and .Shift have notes since #217, but a bare Control or Menu asks about the control,
        // not the key: VirtualKey.Control answers that).
        if (!n.Contains('.'))
            foreach (var t in tables.WinUI.Types.Where(t => t.Name is not ("VirtualKey" or "VirtualKeyModifiers")
                && t.Members.TryGetValue(n, out var mapped) && mapped != n
                && (t.MemberNotes.ContainsKey(n) || t.Name.EndsWith("EventArgs", StringComparison.Ordinal) || t.Name == "Pointer")))
                hits.Add(WinUIMember(t, n));
        if (n.LastIndexOf('.') is var last and > 0)
        {
            var typeName = n[..last];
            var memberName = n[(last + 1)..];
            List<WinUIType> types = tables.WinUI.ByFullName.TryGetValue(typeName, out var full) ? [full]
                : tables.WinUI.ByName.TryGetValue(typeName, out var shortNames) ? shortNames : [];
            foreach (var t in types)
                if (t.Members.ContainsKey(memberName)) hits.Add(WinUIMember(t, memberName));
        }

        var found = hits.Count;
        var dot = n.LastIndexOf('.');
        // Record.Member of a Reactor record: only that record's member answers it, never another record's member or
        // another factory's parameter of that name (NumberBoxElement.Header is not ExpanderElement.Header, #68).
        var ofRecord = false;
        if (dot > 0)
        {
            // Record.Member, or Factory.parameter.
            var owner = n[..dot].Split('.')[^1];
            var member = n[(dot + 1)..];
            foreach (var m in tables.Renames.Members.Where(m => m.Record == owner && Names(m, member))) hits.Add(Member(m, tables));
            // Reactor's factory name or Isotope's: the table names parameters by Isotope's factory (NumberBox.header is NumericUpDown's).
            // Every Isotope factory it maps to: ProgressRing is ProgressIndeterminate or ProgressBar by its argument count (#142).
            var isotopeFactories = tables.Renames.Factories.Where(f => f.Reactor == owner && f.Applied && f.Avalonia is not null).Select(f => f.Avalonia!).ToList();
            foreach (var p in tables.Renames.Parameters.Where(p => (p.Factory == owner || isotopeFactories.Contains(p.Factory)) && p.Reactor == member)) hits.Add(Parameter(p));
            foreach (var mod in tables.Renames.Modifiers.Where(e => e.Reactor == member && e.Target == owner)) hits.Add(Name("Modifier", mod));
            if (hits.Count > found || tables.WinUI.IsWinUINamespace(n)) return hits;
            ofRecord = IsRecord(owner, tables);
            // Factories.TabView, Core.Element: the last part on its own.
            n = member;
        }

        // Record.Member: past the record's own entries, only a modifier for any record (HAlign) can answer it.
        if (ofRecord)
        {
            foreach (var mod in tables.Renames.Modifiers.Where(e => e.Reactor == n && e.Target is null)) hits.Add(Name("Modifier", mod));
            return hits;
        }
        foreach (var t in tables.Renames.Types.Where(e => e.Reactor == n)) hits.Add(Name("Type", t));
        if (tables.Renames.Records.TryGetValue(n, out var control2) && !tables.Renames.Types.Any(t => t.Reactor == n))
            hits.Add($"Element record: `{n}` keeps its name in Isotope; its members are named after Avalonia's `{control2}`.");
        foreach (var f in tables.Renames.Factories.Where(e => e.Reactor == n)) hits.Add(Name("Factory", f));
        foreach (var mod in tables.Renames.Modifiers.Where(e => e.Reactor == n)) hits.Add(Name("Modifier", mod));
        if (tables.Controls.Factories.TryGetValue(n, out var c)) hits.Add(Control(c));
        // Distinct: ListViewElement's isotope-only entry is ListBoxElement's member, as ListBoxElement's own entry is.
        foreach (var line in tables.Renames.Members.Where(m => Names(m, n)).Select(m => Member(m, tables)).Distinct()) hits.Add(line);
        foreach (var p in tables.Renames.Parameters.Where(p => p.Reactor == n)) hits.Add(Parameter(p));
        return hits;
    }

    /// <summary>
    /// Whether a member entry answers <paramref name="name"/>: by its Reactor name, or by its own name for an Isotope-only
    /// member, which Reactor never had (MountAllItems, #120).
    /// </summary>
    static bool Names(MemberEntry m, string name) =>
        m.Kind == "isotope-only" ? m.Avalonia.Contains(name) : m.Reactor == name;

    /// <summary>A Reactor element record the tables know (by its Reactor name), renamed or not.</summary>
    static bool IsRecord(string name, MigrationTables tables) =>
        tables.Renames.Records.ContainsKey(name) || tables.Renames.Types.Any(t => t.Reactor == name && name.EndsWith("Element", StringComparison.Ordinal));

    /// <summary>What Isotope's record has under the name: a member declared on it or a base type (Element's Key), or a
    /// modifier that takes it (Padding is on every element); empty when nothing; null when the catalog lacks the record.</summary>
    static List<ApiEntry>? Found(ApiCatalog catalog, string record, string member)
    {
        var type = catalog.Find(record).Select(e => e.Member).OfType<Type>().FirstOrDefault();
        if (type is null) return null; // a record the catalog doesn't know: claim nothing
        for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
            if (catalog.Find(t.Name + "." + member) is { Count: > 0 } onType) return onType.ToList();
        // A modifier counts only if it takes this record (Padding takes any element; Expander's Header doesn't).
        return catalog.Find(member).Where(e => e.Kind == ApiKind.Modifier && e.Member is System.Reflection.MethodInfo m && Takes(m, type)).ToList();
    }

    /// <summary>One of the wrappers generator's Reactor diagnostic IDs, in any case: <c>REACTORGEN009</c>.</summary>
    static readonly System.Text.RegularExpressions.Regex GeneratorId = new(@"^REACTORGEN([0-9]{3})$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A name as asked: trimmed, without a trailing <c>()</c> or a <c>global::</c> prefix.</summary>
    static string Normalize(string name)
    {
        var n = name.Trim();
        if (n.EndsWith("()", StringComparison.Ordinal)) n = n[..^2];
        if (n.StartsWith("global::", StringComparison.Ordinal)) n = n["global::".Length..];
        return n;
    }

    /// <summary>Whether a modifier's receiver (its first parameter, or that parameter's constraints) accepts the record.</summary>
    static bool Takes(System.Reflection.MethodInfo modifier, Type record)
    {
        var receiver = modifier.GetParameters().FirstOrDefault()?.ParameterType;
        if (receiver is null) return false;
        if (!receiver.IsGenericParameter) return receiver.IsAssignableFrom(record);
        return receiver.GetGenericParameterConstraints().All(c => c.IsAssignableFrom(record) || (c.ContainsGenericParameters && c.IsInterface));
    }

    /// <summary>The record's name in Isotope: its rename, or its own.</summary>
    static string IsotopeRecord(string name, MigrationTables tables) =>
        tables.Renames.Types.FirstOrDefault(t => t.Reactor == name && t.Applied && t.Avalonia is not null)?.Avalonia ?? name;

    /// <summary>The tables' answer, or, for a name they don't hold, whether Isotope has it under the same name.</summary>
    public static string Map(string name, ApiCatalog? catalog = null, MigrationTables? tables = null)
    {
        tables ??= MigrationTables.Default;
        var hits = Lookup(name, tables).ToList();
        catalog ??= ApiCatalog.Default;
        // A Reactor name the rename table doesn't hold is Isotope's name too (Button, UseState), unless the table renames it.
        // A hit of any table section answers the name (a parameter "header" is not the Header modifier).
        string[] answered = ["Type:", "Factory:", "Modifier:", "Member:", "Factory parameter:", "Element record:"];
        var renamed = hits.Any(h => answered.Any(a => h.StartsWith(a, StringComparison.Ordinal)));
        var trimmed = Normalize(name);
        if (trimmed.StartsWith(ReactorNamespace + ".", StringComparison.Ordinal)) trimmed = trimmed[(ReactorNamespace.Length + 1)..];
        var winui = tables.WinUI.IsWinUINamespace(trimmed);
        // Record.Member the tables don't hold, on a Reactor record: answered from Isotope's record (renamed or not), its
        // bases and the modifiers that take it; or, when none has it, which record it is and that the member is not on it (#68).
        List<ApiEntry>? onRecord = null;
        if (!renamed && !winui && trimmed.LastIndexOf('.') is var at and > 0)
        {
            var owner = trimmed[..at].Split('.')[^1];
            var member = trimmed[(at + 1)..];
            var isotope = IsotopeRecord(owner, tables);
            if (IsRecord(owner, tables) && Found(catalog, isotope, member) is { } has)
            {
                var named = isotope == owner ? $"`{owner}` keeps its name in Isotope" : $"`{owner}` is `{isotope}` in Isotope";
                if (has.Count == 0)
                {
                    var control = tables.Renames.Records.TryGetValue(owner, out var c) ? $" (its members are Avalonia's `{c}`'s)" : "";
                    hits.Add($"Element record: {named}, and has no `{member}`{control}. get_api `{isotope}` lists its members.");
                    renamed = true;
                }
                else
                {
                    if (isotope != owner) hits.Add($"Element record: {named}.");
                    onRecord = has;
                }
            }
        }
        // Owner.Member as a whole (ButtonElement.OnClick), else its last part as a factory, hook, modifier or type
        // (Factories.Button is Button, Core.Element is Element), never another record's member of that name.
        var found = renamed || winui ? [] : onRecord ?? (catalog.Find(trimmed) is { Count: > 0 } whole ? whole
            : catalog.Find(trimmed.Split('.')[^1]).Where(e => e.Kind != ApiKind.Member).ToList());
        // A bare name that is only some types' member (OnClick) is not one Isotope name; Owner.Member is.
        var same = trimmed.Contains('.') || found.Any(e => e.Kind != ApiKind.Member) ? found.Where(e => e.Kind != ApiKind.Member || trimmed.Contains('.')).ToList() : [];
        // One of Reactor's modifiers that Isotope has no answer for (#174, from the migration's Reactor modifier table).
        // Only the name alone, or on an element record (Rotation, Element.Rotation): another owner's member isn't a modifier.
        var modifierOwner = trimmed.LastIndexOf('.') is var dotAt and > 0 ? trimmed[..dotAt].Split('.')[^1] : null;
        if (hits.Count == 0 && found.Count == 0 && (modifierOwner is null || modifierOwner == "Element" || IsRecord(modifierOwner, tables))
            && tables.ReactorModifiers.Targets.TryGetValue(trimmed.Split('.')[^1], out var targets))
        {
            var on = targets.SequenceEqual(["Element"]) ? "any element" : string.Join(", ", targets.Select(t => $"`{t}`"));
            hits.Add($"Modifier: `{trimmed.Split('.')[^1]}` is Reactor's modifier (on {on}), and Isotope has none by that name or another: "
                + "the migration reports each call for a hand fix (ISOMIG013). Look for the Avalonia property or event it set "
                + "(search_api), and set it with .Set(c => ...) or a record member.");
        }
        // One of Reactor's hooks or types that Isotope has nothing by that name for (#191, #194, from the migration's Reactor
        // API table): a hook alone or on RenderContext or Component; a type alone, after a namespace, or with a member of it.
        var last = trimmed.Split('.')[^1];
        // Reactor's namespace, rewritten (Microsoft.UI.Reactor.Core.StandardCommand), doesn't answer the name.
        var unanswered = hits.All(h => h.StartsWith("Namespace:", StringComparison.Ordinal));
        if (unanswered && found.Count == 0 && modifierOwner is null or "RenderContext" or "Component" && tables.ReactorApi.Hooks.Contains(last))
            hits.Add($"Hook: `{last}` is Reactor's hook, and Isotope doesn't have it{Tail(tables.ReactorApi.HookNote(last))} "
                + "The migration reports each call (ISOMIG013).");
        // Only a name that is Reactor's: alone, Type.Member, or under Reactor's namespace (not Avalonia.Controls.Page.Content).
        var reactorName = trimmed.Split('.').Length <= 2 || Normalize(name).StartsWith(ReactorNamespace + ".", StringComparison.Ordinal);
        var reactorType = !reactorName ? null
            : modifierOwner is not null && tables.ReactorApi.Types.Contains(modifierOwner) ? modifierOwner
            : tables.ReactorApi.Types.Contains(last) ? last : null;
        // As the analyzer leaves them: a type another table answers (ReactorApp is IsotopeApp), the hosting rules' types, and
        // a name Avalonia has a type of (WindowState), which only misses a using.
        if (reactorType is not null && (reactorType is "WindowIcon" or "WindowSpec" || tables.Renames.Types.Any(t => t.Reactor == reactorType)
            || tables.WinUI.ByName.ContainsKey(reactorType) || AvaloniaTypeNames.Contains(reactorType)))
            reactorType = null;
        if (unanswered && reactorType is not null && catalog.Find(reactorType).All(e => e.Kind == ApiKind.Member))
            hits.Add($"Type: `{reactorType}` is Reactor's type, and Isotope has none by that name{Tail(tables.ReactorApi.TypeNote(reactorType))} "
                + "The migration reports each use (ISOMIG018).");
        var sb = new StringBuilder();
        if (hits.Count == 0 && same.Count == 0)
            return $"`{name.Trim()}` is not in the rename table or the migration's tables, and Isotope's API has nothing by that name. "
                + "Try search_api with part of the name, or migrate_code on the code that uses it.";
        sb.AppendLine($"# `{name.Trim()}` in Isotope").AppendLine();
        foreach (var h in hits) sb.AppendLine("- " + h);
        if (same.Count > 0)
        {
            sb.AppendLine($"- Same name: the rename table has no entry for `{trimmed}`, so Isotope keeps Reactor's name. Isotope has:");
            foreach (var e in same.Take(10)) sb.AppendLine($"  - {e.Kind.ToString().ToLowerInvariant()} `{e.Signature}`");
            if (same.Count > 10) sb.AppendLine($"  - … {same.Count - 10} more (get_api lists them all)");
        }
        return sb.ToString().TrimEnd();
    }

    static HashSet<string>? s_avaloniaTypeNames;

    /// <summary>The names of the public types of the Avalonia assemblies Isotope's library references.</summary>
    static HashSet<string> AvaloniaTypeNames => s_avaloniaTypeNames ??= typeof(Isotope.UI.Factories).Assembly.GetReferencedAssemblies()
        .Where(a => a.Name?.StartsWith("Avalonia", StringComparison.Ordinal) == true)
        .SelectMany(a =>
        {
            try { return System.Reflection.Assembly.Load(a).GetExportedTypes(); }
            catch (Exception e) when (e is System.IO.IOException or BadImageFormatException) { return []; }
        })
        .Select(t => t.Name.Split('`')[0]).ToHashSet(StringComparer.Ordinal);

    /// <summary>A table note's tail (": …") as a sentence's end; a period with none.</summary>
    static string Tail(string note) => note.Length == 0 ? "." : note.EndsWith('.') ? note : note + ".";

    static string Name(string what, NameEntry e)
    {
        var note = e.Note is null ? "" : " " + e.Note;
        if (e.Avalonia is null) return $"{what}: `{e.Reactor}` has no counterpart in Isotope.{note}";
        if (e.Status == "kept") return $"{what}: `{e.Reactor}` keeps Reactor's name in Isotope.{note}";
        var target = e.Target is null ? "" : $" (on `{e.Target}`)";
        // A factory entry for one argument count (#142): ProgressRing() and ProgressRing(value) map to different factories.
        if (e.Arguments is { } n) target += n switch { 0 => " with no argument", 1 => " with 1 argument", _ => $" with {n} arguments" };
        var status = e.Applied ? "" : $" ({e.Status}: Isotope's code still has Reactor's name)";
        var with = e.With is null ? "" : $" The migration writes `({e.Avalonia}(...) with {{ {e.With} }})` to keep Reactor's behaviour.";
        // #172: a modifier whose Isotope counterpart takes another handler: the migration reports the call instead of renaming it.
        var shape = e.Shape ? " The migration leaves each call for a hand fix (ISOMIG007) instead of renaming it." : "";
        return $"{what}: `{e.Reactor}`{target} is `{e.Avalonia}` in Isotope{status}.{note}{with}{shape}";
    }

    static string Member(MemberEntry m, MigrationTables tables)
    {
        // The record's own name in Isotope, if its type was renamed.
        var record = tables.Renames.Types.FirstOrDefault(t => t.Reactor == m.Record && t.Applied && t.Avalonia is not null)?.Avalonia ?? m.Record;
        var note = m.Note is null ? "" : " " + m.Note;
        var avalonia = string.Join(" and ", m.Avalonia.Select(a => $"`{record}.{a}`"));
        return m.Kind switch
        {
            "rename" => $"Member: `{m.Record}.{m.Reactor}` is {avalonia} in Isotope.{note}",
            "shape" => $"Member: `{m.Record}.{m.Reactor}` changed shape: it is {avalonia} in Isotope.{note}",
            "removed" => $"Member: `{m.Record}.{m.Reactor}` has no counterpart in Isotope.{note}",
            "isotope-only" => $"Member: {avalonia} is Isotope's own: neither Reactor nor Avalonia has it.{note}",
            _ => $"Member: `{m.Record}.{m.Reactor}` keeps Reactor's name ({avalonia}).{note}",
        };
    }

    static string Parameter(ParameterEntry p) => p.Avalonia is null
        ? $"Factory parameter: `{p.Factory}({p.Reactor}: …)` has no counterpart in Isotope.{(p.Note is null ? "" : " " + p.Note)}"
        : $"Factory parameter: `{p.Factory}({p.Reactor}: …)` is `{p.Factory}({p.Avalonia}: …)` in Isotope.";

    static string Control(ControlEntry c) => c.WinUIOnly
        ? $"Factory: `{c.Factory}` is a WinUI control with no Isotope counterpart. {c.Alternative}".TrimEnd()
        : $"Factory: `{c.Factory}` has no Isotope factory yet. {c.Alternative}".TrimEnd();

    static string WinUI(WinUIType t)
    {
        var members = t.Members.Count == 0 ? "" : " Members renamed: " + string.Join(", ", t.Members.Select(kv => $"`{kv.Key}` is `{kv.Value ?? "(none)"}`")) + "."
            + string.Concat(t.MemberNotes.Select(kv => $" `{kv.Key}`: {kv.Value}"));
        var note = t.Note is null ? "" : " " + t.Note;
        return t.Avalonia is null
            ? $"WinUI type: `{t.FullName}` has no Avalonia counterpart.{note}"
            : $"WinUI type: `{t.FullName}` is `{t.Avalonia}` in Avalonia.{note}{members}";
    }

    /// <summary>A WinUI type's member, by itself (#174: <c>KeyStatus</c>, <c>PointerCanceled</c>).</summary>
    static string WinUIMember(WinUIType t, string member)
    {
        var mapped = t.Members[member];
        var note = t.MemberNotes.TryGetValue(member, out var own) ? " " + own : mapped is null && t.Note is not null ? " " + t.Note : "";
        return mapped is null
            ? $"WinUI member: `{t.FullName}.{member}` has no Avalonia counterpart.{note}"
            : $"WinUI member: `{t.FullName}.{member}` is `{t.Avalonia}.{mapped}` in Avalonia.{note}";
    }

    static string Namespace(string winui, string? avalonia) => avalonia is null
        ? $"WinUI namespace: `{winui}` has no Avalonia counterpart (the migration removes its using)."
        : $"WinUI namespace: `{winui}`'s types are mostly in Avalonia's `{avalonia}`.";
}
