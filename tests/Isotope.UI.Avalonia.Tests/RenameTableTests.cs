using System.Reflection;
using System.Text.Json;
using Isotope.UI.Core;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The public API has Avalonia's member names (#31), checked against the rename table, tools/naming/renames.json, which
/// the migration analyzer (#33) reads too. A record member is Avalonia-named when it is a property or event of the
/// record's Avalonia control, <c>On{Event}</c> for one of its events, or <c>On{Property}Changed</c> for one of its
/// properties; any other member needs a <c>kept</c> entry in the table, with the reason, or an <c>isotope-only</c> one
/// when Reactor never had it. Every entry must name what is
/// really there, so the table can't drift from the code.
/// </summary>
public class RenameTableTests
{
    private static readonly Assembly Library = typeof(Element).Assembly;

    [Fact]
    public void Every_record_member_has_an_Avalonia_name_or_a_kept_or_isotope_only_entry()
    {
        var table = RenameTable.Load();
        var problems = new List<string>();
        foreach (var (recordName, controlName) in table.Records)
        {
            var record = Record(table.IsotopeName(recordName));
            var control = Control(controlName);
            var kept = table.Members.Where(m => m.Record == recordName && m.Kind is "kept" or "isotope-only").SelectMany(m => m.Avalonia).ToHashSet();
            // An Avalonia name is Avalonia's, not Isotope's own.
            foreach (var own in table.Members.Where(m => m.Record == recordName && m.Kind == "isotope-only" && m.Avalonia.Length == 1))
                if (IsAvaloniaName(own.Avalonia[0], control))
                    problems.Add($"{recordName}.{own.Avalonia[0]}: isotope-only in the table, but {controlName} has it, so it is an Avalonia name");
            var renamedAway = table.Members.Where(m => m.Record == recordName && m.Reactor is not null && !m.Avalonia.Contains(m.Reactor))
                .Select(m => m.Reactor!).ToHashSet();
            foreach (var member in Members(record))
            {
                if (renamedAway.Contains(member))
                    problems.Add($"{recordName}.{member}: Reactor's name, renamed in the table");
                else if (!IsAvaloniaName(member, control) && !kept.Contains(member))
                    problems.Add($"{recordName}.{member}: not a member of {controlName}, nor On{{Event}} or On{{Property}}Changed of one, nor kept or isotope-only in the table");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Every_descriptor_record_is_in_the_table_with_its_control()
    {
        var table = RenameTable.Load();
        var problems = new List<string>();
        var found = 0;
        foreach (var type in Library.GetExportedTypes())
        {
            var descriptor = type.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.Name == "GenerateIsotopeDescriptorAttribute");
            if (descriptor?.ConstructorArguments.FirstOrDefault().Value is not Type control) continue;
            found++;
            if (!table.Records.TryGetValue(table.ReactorName(type.Name), out var listed))
                problems.Add($"{type.Name} ({control.FullName}) is not in the table's records");
            else if (listed != control.FullName)
                problems.Add($"{type.Name}: the table says {listed}, the record's descriptor {control.FullName}");
        }
        Assert.True(found > 20, $"only {found} records carry [GenerateIsotopeDescriptor]: is the attribute still compiled in?");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Every_member_entry_names_a_record_and_the_member_it_became()
    {
        var table = RenameTable.Load();
        var problems = new List<string>();
        foreach (var entry in table.Members)
        {
            var label = entry.Record + "." + (entry.Reactor ?? string.Join(",", entry.Avalonia));
            if (entry.Kind is not ("rename" or "shape" or "kept" or "removed" or "isotope-only"))
                problems.Add($"{label}: kind '{entry.Kind}' is not rename, shape, kept, removed or isotope-only");
            // Only an Isotope-only member has no Reactor name: Reactor never had it, so a migration has nothing to rewrite.
            if ((entry.Reactor is null) != (entry.Kind == "isotope-only"))
                problems.Add($"{label}: an isotope-only member, and only one, has no Reactor name");
            if (entry.Kind == "isotope-only" && (entry.Avalonia.Length != 1 || entry.Note is null))
                problems.Add($"{label}: an isotope-only member names one member and says what it does (note)");
            if (!table.Records.ContainsKey(entry.Record))
            {
                problems.Add($"{label}: {entry.Record} is not in the table's records");
                continue;
            }
            if (entry.Kind == "rename" && (entry.Avalonia.Length != 1 || entry.Avalonia[0] == entry.Reactor))
                problems.Add($"{label}: a rename names one other member");
            if (entry.Kind == "kept" && (entry.Avalonia.Length != 1 || entry.Avalonia[0] != entry.Reactor || entry.Note is null))
                problems.Add($"{label}: a kept member keeps its name and says why (note)");
            if (entry.Kind == "removed" && (entry.Avalonia.Length != 0 || entry.Note is null))
                problems.Add($"{label}: a removed member names no member and says what to do instead (note)");
            if (entry.Kind != "removed" && entry.Avalonia.Length == 0)
                problems.Add($"{label}: only a removed member has no avalonia name");
            if (entry.Kind == "shape" && entry.Note is null)
                problems.Add($"{label}: a shape change says what changed (note)");
            var members = Members(Record(table.IsotopeName(entry.Record))).ToHashSet();
            if (entry.Kind == "removed" && members.Contains(entry.Reactor!))
                problems.Add($"{label}: removed in the table, but {entry.Record} has it");
            foreach (var name in entry.Avalonia.Where(n => !members.Contains(n)))
                problems.Add($"{label}: {entry.Record} has no member {name}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Factory_parameters_have_the_Avalonia_names()
    {
        var table = RenameTable.Load();
        var factories = typeof(Factories).GetMethods(BindingFlags.Public | BindingFlags.Static);
        var problems = new List<string>();
        foreach (var factory in factories)
        {
            var record = table.ReactorName(factory.ReturnType.Name);
            foreach (var parameter in factory.GetParameters())
            {
                var name = parameter.Name!;
                var pascal = char.ToUpperInvariant(name[0]) + name[1..];
                if (table.Members.Any(m => m.Record == record && m.Reactor == pascal && !m.Avalonia.Contains(pascal)))
                    problems.Add($"{factory.Name}({name}): Reactor's member name, renamed in the table");
                if (table.Parameters.Any(p => p.Factory == factory.Name && p.Reactor == name))
                    problems.Add($"{factory.Name}({name}): Reactor's parameter name, renamed in the table");
            }
        }
        foreach (var entry in table.Parameters)
        {
            var overloads = factories.Where(f => f.Name == entry.Factory).ToList();
            if (overloads.Count == 0)
                problems.Add($"parameters: no factory {entry.Factory}");
            else if (entry.Avalonia is null)
            {
                // No counterpart (#68): no overload has it under Reactor's name either.
                if (overloads.Any(f => f.GetParameters().Any(p => p.Name == entry.Reactor)))
                    problems.Add($"parameters: {entry.Factory} has {entry.Reactor}, which the table says has no counterpart");
                // The migration finds a positional argument at position only where no overload takes that many.
                if (entry.Position is { } at && (at < 0 || overloads.Any(f => f.GetParameters().Length > at)))
                    problems.Add($"parameters: {entry.Factory}({entry.Reactor}) position {at} is one an overload of {entry.Factory} takes");
            }
            else if (!overloads.Any(f => f.GetParameters().Any(p => p.Name == entry.Avalonia)))
                problems.Add($"parameters: no {entry.Factory} has a parameter {entry.Avalonia}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Type_factory_and_modifier_entries_match_their_status()
    {
        // An applied entry is in the code under its Avalonia name only; a proposed one is still under Reactor's, so
        // applying it later is a rename in the code and a status change here. A kept one is in the code under Reactor's
        // name, with the reason: no Avalonia counterpart (#44), or Avalonia's name is taken or set aside (#46).
        var table = RenameTable.Load();
        // Kept and proposed types are in the compiled code; an applied rename is checked against the vendored files'
        // declarations too, since the library doesn't compile them all (IsotopeStaticInfoBuilder, IsotopeHostInfo; #161,
        // #155).
        var types = TypeNames(vendored: false);
        var declaredTypes = TypeNames(vendored: true);
        var factories = typeof(Factories).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(m => m.Name).ToHashSet();
        var modifiers = typeof(ElementExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(m => m.Name).ToHashSet();
        var problems = new List<string>();
        Check("types", table.Types, types, declaredTypes);
        Check("factories", table.Factories, factories);
        Check("modifiers", table.Modifiers, modifiers);
        Assert.True(problems.Count == 0, string.Join("\n", problems));

        void Check(string section, IEnumerable<RenameTable.Rename> entries, HashSet<string> present, HashSet<string>? declared = null)
        {
            declared ??= present;
            foreach (var e in entries)
            {
                if (e.Avalonia is null)
                {
                    // Gone from the compiled code: a vendored file the library doesn't compile may still declare it
                    // (BackdropKind, #174).
                    if (e.Status != "applied" || present.Contains(e.Reactor) || e.Note is null)
                        problems.Add($"{section}: {e.Reactor} is removed, so it is applied, gone from the code, and says what replaces it (note)");
                }
                else if (e.Status == "applied" && (!declared.Contains(e.Avalonia) || declared.Contains(e.Reactor)))
                    problems.Add($"{section}: {e.Reactor} -> {e.Avalonia} is applied, so only {e.Avalonia} exists");
                else if (e.Status == "proposed" && !present.Contains(e.Reactor))
                    problems.Add($"{section}: {e.Reactor} -> {e.Avalonia} is proposed, so {e.Reactor} exists");
                else if (e.Status == "kept" && (e.Avalonia != e.Reactor || !present.Contains(e.Reactor) || e.Note is null))
                    problems.Add($"{section}: {e.Reactor} is kept, so it keeps its name, exists, and says why (note)");
                else if (e.Status is not ("applied" or "proposed" or "kept"))
                    problems.Add($"{section}: {e.Reactor}: status '{e.Status}' is not applied, proposed or kept");
            }
        }
    }

    /// <summary>
    /// The Isotope names that more than one Reactor name maps to, each with why: a reverse migration (Isotope to Reactor;
    /// spike K, #163) can't rename these back by name alone, and has to report them or tell the cases apart. Keyed
    /// "section: name" (a member as "members: Record.Member", by Isotope's record name: Reactor's records that became one
    /// share their members' names).
    /// </summary>
    private static readonly Dictionary<string, string> KnownManyToOne = new()
    {
        ["types: ProgressBarElement"] = "Avalonia's core has no ring: Reactor's bar and ring are both a ProgressBar (#46, #142)",
        ["types: ListBoxElement"] = "Reactor's ListBox, ListView, GridView, ItemsView and their templated peers are all Avalonia's ListBox (#46, #229)",
        ["types: CarouselElement"] = "Reactor's FlipView and its templated peer are both Avalonia's Carousel (#229)",
        ["types: TextBoxElement"] = "Avalonia has no PasswordBox: Reactor's TextBox and PasswordBox are both a TextBox (#228)",
        ["types: ScrollViewerElement"] = "Reactor's ScrollViewer and ScrollView (WinUI's two scrollers) are both Avalonia's ScrollViewer (#46)",
        ["factories: ProgressBar"] = "Reactor's Progress, and ProgressRing(value) (#142)",
        ["factories: ProgressIndeterminate"] = "Reactor's ProgressIndeterminate (kept), and ProgressRing() (#142)",
        ["factories: ListBox"] = "Reactor's ListBox, ListView and ItemsView are all Avalonia's ListBox (#46, #229)",
        ["factories: ScrollViewer"] = "Reactor's ScrollViewer and ScrollView are both Avalonia's ScrollViewer (#46; ScrollView's with { ... })",
        ["modifiers: IsVisible"] = "Reactor's IsVisible, and a ring's IsActive and Active, which show or hide it (#142)",
        ["modifiers: HorizontalAlignment"] = "Reactor's HorizontalAlignment and its shorthand HAlign",
        ["modifiers: VerticalAlignment"] = "Reactor's VerticalAlignment and its shorthand VAlign",
        ["modifiers: Header"] = "Reactor's Header, and an Expander's HeaderContent (an element header)",
        ["modifiers: HelpText"] = "Reactor's HelpText and FullDescription (two automation properties; Avalonia has one)",
        ["modifiers: OnHolding"] = "Reactor's OnHolding (WinUI's event) and OnLongPress (a gesture, a hand fix; #172)",
        ["modifiers: OnPointerCaptureLost"] = "Reactor's OnPointerCaptureLost and OnPointerCanceled (Avalonia has no cancel; #172)",
        ["modifiers: OnDoubleTapped"] = "Reactor's OnDoubleTapped and OnDoubleTap, its no-argument shorthand (#172)",
        ["members: TextBoxElement.Text"] = "Reactor's TextBox Value and PasswordBox Password: a password box is a TextBox (#228)",
        ["members: TextBoxElement.OnTextChanged"] = "Reactor's TextBox OnChanged and PasswordBox OnPasswordChanged: a password box is a TextBox (#228)",
        ["members: CommandBarButtonData.Icon"] = "Reactor's IconElement (renamed), and its Icon, a symbol name retyped to IconData (#147)",
        ["members: CommandBarToggleButtonData.Icon"] = "Reactor's IconElement (renamed), and its Icon, a symbol name retyped to IconData (#147)",
    };

    [Fact]
    public void Every_Isotope_name_comes_from_one_Reactor_name_or_is_a_known_many_to_one()
    {
        // Spike K (#163): renames.json reverses by name apart from the names above. A new entry that maps a second Reactor
        // name to an Isotope name makes it ambiguous for a reverse: add it to KnownManyToOne, with why, so it is said, not
        // silent. A Reactor type, factory or modifier with no entry keeps its name (the migration's tables list Reactor's:
        // reactor-api.json's types and factories, reactor-modifiers.json), so it is a source too: Reactor has HAlign and
        // HorizontalAlignment. Record members and parameters are checked among the table's entries only: no table here
        // lists Reactor's. Member entries that are all shape changes are left out: a shape change is a hand fix either way,
        // and the entries' notes already say how (Label and ContentElement are one Content). Proposed entries aren't in
        // the code yet, so they are left out too.
        var table = RenameTable.Load();
        var tables = System.IO.Path.Combine(RenameTable.Root(), "src", "Isotope.UI.Migration", "Tables");
        using var api = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(tables, "reactor-api.json")));
        using var modifiers = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(tables, "reactor-modifiers.json")));
        var reactorNames = new Dictionary<string, string[]>
        {
            ["types"] = api.RootElement.GetProperty("types").EnumerateArray().Select(t => t.GetString()!).ToArray(),
            ["factories"] = api.RootElement.GetProperty("factories").EnumerateArray().Select(f => f.GetString()!).ToArray(),
            ["modifiers"] = modifiers.RootElement.GetProperty("modifiers").EnumerateArray().Select(m => m.GetProperty("name").GetString()!).ToArray(),
        };
        Assert.All(reactorNames, n => Assert.True(n.Value.Length > 50, $"only {n.Value.Length} Reactor {n.Key} in the migration's tables"));

        var names = new List<(string Key, string Reactor, bool Shape)>();
        foreach (var (section, entries) in new[] { ("types", table.Types), ("factories", table.Factories), ("modifiers", table.Modifiers) })
        {
            var inCode = entries.Where(e => e.Status != "proposed").ToList();
            foreach (var e in inCode.Where(e => e.Avalonia is not null))
                names.Add((section + ": " + e.Avalonia, e.Reactor, false));
            // A proposed rename's Reactor name is still in the code under its own name, so it counts as kept.
            var listed = inCode.Select(e => e.Reactor).ToHashSet();
            foreach (var same in reactorNames[section].Where(n => !listed.Contains(n)))
                names.Add((section + ": " + same, same, false));
        }
        foreach (var m in table.Members.Where(m => m.Reactor is not null))
            foreach (var avalonia in m.Avalonia)
                names.Add(("members: " + table.IsotopeName(m.Record) + "." + avalonia, m.Reactor!, m.Kind == "shape"));
        foreach (var p in table.Parameters.Where(p => p.Avalonia is not null))
            names.Add(("parameters: " + p.Factory + "." + p.Avalonia, p.Reactor, false));

        var several = names.GroupBy(n => n.Key).Where(g => g.Select(n => n.Reactor).Distinct().Count() > 1)
            .ToDictionary(g => g.Key, g => (Reactors: string.Join(", ", g.Select(n => n.Reactor).Distinct()), AllShape: g.All(n => n.Shape)));
        var problems = new List<string>();
        foreach (var (key, (reactors, allShape)) in several.Where(m => !m.Value.AllShape && !KnownManyToOne.ContainsKey(m.Key)))
            problems.Add($"{key} comes from {reactors}: a reverse can't tell which by name, so add it to KnownManyToOne with why");
        foreach (var key in KnownManyToOne.Keys)
        {
            if (!several.TryGetValue(key, out var found))
                problems.Add($"{key} is in KnownManyToOne but now comes from one Reactor name: take it out");
            else if (found.AllShape)
                problems.Add($"{key} is in KnownManyToOne but its entries are now all shape changes, which are left out: take it out");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void A_factory_mapped_by_argument_count_has_an_overload_for_each_count()
    {
        // #142: ProgressRing() is ProgressIndeterminate() and ProgressRing(value) is ProgressBar(value). Entries for one
        // Reactor factory differ in their argument count (else the first would always win), and each names an Isotope
        // factory that can be called with that many arguments.
        var table = RenameTable.Load();
        var factories = typeof(Factories).GetMethods(BindingFlags.Public | BindingFlags.Static);
        var problems = new List<string>();
        foreach (var group in table.Factories.Where(f => f.Status == "applied").GroupBy(f => f.Reactor).Where(g => g.Count() > 1))
        {
            if (group.Any(f => f.Arguments is null) || group.Select(f => f.Arguments).Distinct().Count() != group.Count())
                problems.Add($"factories: {group.Key} has several entries, so each needs its own argument count");
        }
        foreach (var f in table.Factories.Where(f => f.Arguments is not null && f.Avalonia is not null))
        {
            var n = f.Arguments!.Value;
            if (!factories.Any(m => m.Name == f.Avalonia && m.GetParameters().Count(p => !p.IsOptional && !IsParams(p)) <= n
                && (m.GetParameters().Length >= n || m.GetParameters().Any(IsParams))))
                problems.Add($"factories: {f.Reactor} with {n} arguments -> {f.Avalonia}, which has no overload taking {n}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));

        static bool IsParams(ParameterInfo p) => p.IsDefined(typeof(ParamArrayAttribute), false);
    }

    [Fact]
    public void Every_record_is_named_after_its_Avalonia_control_or_kept()
    {
        // Types follow Avalonia too (#46): a record is {Control}Element, or {Control}Data for an item's data (TabItemData),
        // unless a kept entry says why it isn't. A proposed rename fails here, since the code still has Reactor's name.
        var table = RenameTable.Load();
        var problems = new List<string>();
        foreach (var (recordName, controlName) in table.Records)
        {
            var isotope = table.IsotopeName(recordName);
            var control = ShortName(controlName);
            if (isotope == control + "Element" || isotope == control + "Data") continue;
            if (!table.Types.Any(t => t.Reactor == recordName && t.Status == "kept" && t.Note is not null))
                problems.Add($"{isotope}: not {control}Element or {control}Data, and no kept type entry for {recordName} says why");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Every_factory_of_a_record_is_named_after_its_control_or_kept()
    {
        // A factory that builds a record is named after the record's Avalonia control (TabControl, TabItem), unless a
        // kept entry says why it isn't (VStack and HStack, the named text styles).
        var table = RenameTable.Load();
        var problems = new List<string>();
        var factories = typeof(Factories).GetMethods(BindingFlags.Public | BindingFlags.Static);
        foreach (var factory in factories.DistinctBy(f => (f.Name, f.ReturnType)))
        {
            if (!table.Records.TryGetValue(table.ReactorName(factory.ReturnType.Name), out var controlName)) continue;
            var control = ShortName(controlName);
            if (factory.Name == control) continue;
            if (!table.Factories.Any(f => f.Reactor == factory.Name && f.Status == "kept" && f.Note is not null))
                problems.Add($"{factory.Name}: builds a {factory.ReturnType.Name}, so it is {control}, or a kept factory entry says why it isn't");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Applied_modifier_renames_are_properties_or_events_of_their_controls()
    {
        // A renamed modifier takes the name of the Avalonia property it writes: on its target's control, on every
        // control (HorizontalAlignment, ContextFlyout), an attached property of AutomationProperties (HelpText, #115) or, for a
        // modifier of every control, of FlyoutBase (AttachedFlyout, #250), or an Avalonia property registered on every control without a CLR property there
        // (RequestedThemeVariant, which a ThemeVariantScope exposes, #199); or On plus the Avalonia event it handles (OnHolding
        // for Holding, #172).
        var table = RenameTable.Load();
        var problems = new List<string>();
        foreach (var m in table.Modifiers.Where(m => m.Status == "applied" && m.Avalonia is not null))
        {
            if (m.Target is { } target && !table.Records.ContainsKey(target))
            {
                problems.Add($"modifiers: {m.Reactor} targets {target}, which is not in the table's records");
                continue;
            }
            var control = m.Target is { } t ? Control(table.Records[t]) : typeof(global::Avalonia.Controls.Control);
            if (control.GetProperty(m.Avalonia!, BindingFlags.Public | BindingFlags.Instance) is null
                && typeof(global::Avalonia.Automation.AutomationProperties).GetField(m.Avalonia + "Property", BindingFlags.Public | BindingFlags.Static) is null
                && !(m.Target is null
                    && typeof(global::Avalonia.Controls.Primitives.FlyoutBase).GetField(m.Avalonia + "Property", BindingFlags.Public | BindingFlags.Static) is not null)
                && !(m.Avalonia!.StartsWith("On", StringComparison.Ordinal)
                    && control.GetEvent(m.Avalonia[2..], BindingFlags.Public | BindingFlags.Instance) is not null)
                && !IsRegisteredOn(control, m.Avalonia!))
                problems.Add($"modifiers: {m.Reactor} -> {m.Avalonia}, which is not a property of {control.FullName}, or On plus one of its events");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // A styled property of that name that Avalonia registers on the control itself, with no CLR property there: ThemeVariant's
    // class constructor registers RequestedThemeVariant on every styled element, and ThemeVariantScope, TopLevel and
    // Application only add themselves as owners (#199). Attached properties of other types don't count.
    private static bool IsRegisteredOn(Type control, string name)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(global::Avalonia.Styling.ThemeVariant).TypeHandle);
        return global::Avalonia.AvaloniaPropertyRegistry.Instance.GetRegistered(control).Any(p => p.Name == name);
    }

    private static string ShortName(string fullName) => fullName[(fullName.LastIndexOf('.') + 1)..];

    [Fact]
    public void The_naming_rule_reads_events_properties_and_callbacks()
    {
        // The rule the other tests apply, on a control whose members are known.
        var button = typeof(global::Avalonia.Controls.Button);
        Assert.True(IsAvaloniaName("Content", button));
        Assert.True(IsAvaloniaName("Click", button));
        Assert.True(IsAvaloniaName("OnClick", button));
        Assert.True(IsAvaloniaName("OnIsEnabledChanged", button));
        Assert.False(IsAvaloniaName("Label", button));
        Assert.False(IsAvaloniaName("OnChanged", button));
        Assert.False(IsAvaloniaName("OnLabelChanged", button));
        Assert.Equal(["Content", "OnClick"], Members(typeof(TestRecord)).Order(StringComparer.Ordinal));
    }

    private sealed record TestRecord(string Content, Action? OnClick = null) : Element
    {
        internal int Hidden { get; init; }
    }

    /// <summary>Whether <paramref name="name"/> is Avalonia's name for a member of <paramref name="control"/>.</summary>
    internal static bool IsAvaloniaName(string name, Type control)
    {
        var properties = control.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToHashSet();
        var events = control.GetEvents(BindingFlags.Public | BindingFlags.Instance).Select(e => e.Name).ToHashSet();
        if (properties.Contains(name) || events.Contains(name)) return true;
        if (name.Length > 2 && name.StartsWith("On", StringComparison.Ordinal))
        {
            var rest = name[2..];
            if (events.Contains(rest)) return true;
            if (rest.EndsWith("Changed", StringComparison.Ordinal) && properties.Contains(rest[..^"Changed".Length])) return true;
        }
        return false;
    }

    /// <summary>
    /// The type names the code has: the library's and the desktop package's public types (without a generic arity), and
    /// with <paramref name="vendored"/> the types declared in the vendored upstream files, which the library doesn't all
    /// compile (IsotopeStaticInfoBuilder, IsotopeHostInfo; #161, #155), as the transform rules leave them; an attribute
    /// also under its short name (IsotopeSourceTransparent).
    /// </summary>
    internal static HashSet<string> TypeNames(bool vendored)
    {
        var names = Library.GetExportedTypes().Concat(typeof(IsotopeAppDesktop).Assembly.GetExportedTypes())
            .Select(t => t.Name.Split('`')[0]).ToHashSet();
        if (vendored)
            foreach (var file in Directory.EnumerateFiles(System.IO.Path.Combine(RenameTable.Root(), "src", "Upstream", "src"), "*.cs", SearchOption.AllDirectories))
                foreach (System.Text.RegularExpressions.Match m in VendoredDeclaration.Matches(File.ReadAllText(file)))
                    names.Add(m.Groups[1].Value);
        foreach (var attribute in names.Where(n => n.Length > "Attribute".Length && n.EndsWith("Attribute", StringComparison.Ordinal)).ToList())
            names.Add(attribute[..^"Attribute".Length]);
        return names;
    }

    private static readonly System.Text.RegularExpressions.Regex VendoredDeclaration = new(
        @"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|file|unsafe|new)\s+)*" +
        @"(?:class|struct|enum|interface|record(?:\s+(?:class|struct))?|delegate\s+[\w.<>?\[\], ]+?)\s+(\w+)\s*[<({:;\r\n]",
        System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>A record's public instance members, without the ones every element has.</summary>
    internal static IEnumerable<string> Members(Type record) =>
        record.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.DeclaringType is { } d && !d.IsAssignableFrom(typeof(Element)))
            .Select(p => p.Name)
            .Distinct();

    private static Type Record(string name) =>
        Library.GetExportedTypes().SingleOrDefault(t => t.Name == name)
        ?? throw new InvalidOperationException($"no public type {name} in {Library.GetName().Name}");

    private static Type Control(string fullName) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName)).FirstOrDefault(t => t is not null)
        ?? throw new InvalidOperationException($"no type {fullName} loaded");
}

/// <summary>tools/naming/renames.json, as the tests read it (the format is in tools/naming/README.md).</summary>
internal sealed record RenameTable(
    Dictionary<string, string> Records,
    List<RenameTable.Member> Members,
    List<RenameTable.Parameter> Parameters,
    List<RenameTable.Rename> Modifiers,
    List<RenameTable.Rename> Types,
    List<RenameTable.Rename> Factories)
{
    /// <summary>A member entry; <see cref="Reactor"/> is null for an <c>isotope-only</c> one, which Reactor never had.</summary>
    internal sealed record Member(string Record, string? Reactor, string[] Avalonia, string Kind, string? Note);

    internal sealed record Parameter(string Factory, string Reactor, string? Avalonia, int? Position = null);

    /// <summary>
    /// The library's name for a Reactor record: the Avalonia name an applied type rename gives it (TreeViewNodeData is
    /// TreeViewItemData, #43), else the same. Records and member entries stay under Reactor's name, as the analyzer reads
    /// them.
    /// </summary>
    internal string IsotopeName(string reactor) =>
        Types.FirstOrDefault(t => t.Status == "applied" && t.Reactor == reactor && t.Avalonia is not null)?.Avalonia ?? reactor;

    /// <summary>
    /// Reactor's name for a library type: its own when the table lists it, else the one an applied type rename gave its
    /// Avalonia name.
    /// </summary>
    internal string ReactorName(string isotope) =>
        Records.ContainsKey(isotope) ? isotope // a Reactor record too (ScrollViewerElement), as the analyzer reads it first
            : Types.FirstOrDefault(t => t.Status == "applied" && t.Avalonia == isotope)?.Reactor ?? isotope;

    /// <summary>A rename, or a removal when <see cref="Avalonia"/> is null (then <see cref="Note"/> says what replaces it).</summary>
    internal sealed record Rename(string Reactor, string? Avalonia, string Status, string? Note, string? Target = null, int? Arguments = null);

    internal static RenameTable Load()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path()));
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        return new RenameTable(
            root.GetProperty("records").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!),
            root.GetProperty("members").EnumerateArray().Select(m => new Member(
                m.GetProperty("record").GetString()!,
                m.GetProperty("reactor").GetString(),
                m.GetProperty("avalonia").ValueKind switch
                {
                    JsonValueKind.Array => m.GetProperty("avalonia").EnumerateArray().Select(a => a.GetString()!).ToArray(),
                    JsonValueKind.Null => [], // a removed member (#65)
                    _ => [m.GetProperty("avalonia").GetString()!],
                },
                m.GetProperty("kind").GetString()!,
                m.TryGetProperty("note", out var note) ? note.GetString() : null)).ToList(),
            root.GetProperty("parameters").EnumerateArray().Select(p => new Parameter(
                p.GetProperty("factory").GetString()!, p.GetProperty("reactor").GetString()!, p.GetProperty("avalonia").GetString(),
                p.TryGetProperty("position", out var position) && position.ValueKind == JsonValueKind.Number ? position.GetInt32() : null)).ToList(),
            Renames(root, "modifiers"),
            Renames(root, "types"),
            Renames(root, "factories"));
    }

    private static List<Rename> Renames(JsonElement root, string section) =>
        root.GetProperty(section).EnumerateArray().Select(e => new Rename(
            e.GetProperty("reactor").GetString()!,
            e.GetProperty("avalonia").GetString(),
            e.TryGetProperty("status", out var status) ? status.GetString()! : "applied",
            e.TryGetProperty("note", out var note) ? note.GetString() : null,
            e.TryGetProperty("target", out var target) ? target.GetString() : null,
            e.TryGetProperty("arguments", out var arguments) && arguments.ValueKind == JsonValueKind.Number ? arguments.GetInt32() : null)).ToList();

    private static string Path() => System.IO.Path.Combine(Root(), "tools", "naming", "renames.json");

    /// <summary>The repository's root: the folder above the tests that holds UPSTREAM.lock.</summary>
    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "UPSTREAM.lock")))
                return dir.FullName;
        throw new InvalidOperationException("no UPSTREAM.lock above " + AppContext.BaseDirectory);
    }
}
