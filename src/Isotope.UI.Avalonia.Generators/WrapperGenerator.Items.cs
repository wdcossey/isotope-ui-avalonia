using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace Isotope.UI.Wrappers.Generator;

// Our part (#281): a library record's items and selection through the library's public items helper
// (Isotope.UI.Core.V1Protocol.Descriptor.ItemsDescriptor), as Isotope's own TabControl and Carousel have them.
public sealed partial class WrapperGenerator
{
    private const string ItemsDescriptorFqn = "global::Isotope.UI.Core.V1Protocol.Descriptor.ItemsDescriptor";
    private const string ItemsListOf = "GetCollection: static c => global::Isotope.UI.Core.V1Protocol.ItemsList.Of(c.Items)),";

    private static readonly DiagnosticDescriptor ItemContainerUnsupported = new(
        id: "ISOTOPEGEN1005",
        title: "Item containers can't be generated",
        // The advice ({2}) has no period of its own: the format ends the message's sentences with one (RS1032).
        messageFormat: "'{0}' has [WrapItemContainer], but {1}, so no containers are generated. {2}.",
        category: "Isotope.Wrappers",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor ItemsPlanNotApplied = new(
        id: "ISOTOPEGEN1007",
        title: "The items and selection couldn't be generated",
        messageFormat: "Isotope's generator couldn't wire the items and selection of '{0}' into its descriptor (the generated source wasn't the shape it expects), so they would be left out. This is Isotope's error, not your record's: report it, and meanwhile mark Items and SelectedIndex [WrapManual] and wire them in Customize with ItemsDescriptor.",
        category: "Isotope.Wrappers",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor SelectedIndexType = new(
        id: "ISOTOPEGEN1006",
        title: "Selected index isn't an int",
        messageFormat: "'{0}' declares 'SelectedIndex' as '{1}', but the selection the generator wires on '{2}' is an int index. Declare it as 'int?' (null leaves the selection to the control), 'Optional<int>' or 'int', or mark it [WrapManual(\"SelectedIndex\")] and wire it in Customize.",
        category: "Isotope.Wrappers",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// What the generated descriptor does with a library record's items and selection: the record members it writes and
    /// the callbacks it wires (so neither is reported as missing), its diagnostics, and the source changes
    /// (<see cref="Apply"/>).
    /// </summary>
    private sealed class ItemsPlan
    {
        public ImmutableHashSet<string> Mapped { get; init; } = ImmutableHashSet<string>.Empty;
        public ImmutableHashSet<string> Callbacks { get; init; } = ImmutableHashSet<string>.Empty;
        public ImmutableArray<Diagnostic> Diagnostics { get; init; } = ImmutableArray<Diagnostic>.Empty;
        /// <summary>The items host's collection is the helper's editable items (element or string items, no containers).</summary>
        public bool EditableItems { get; init; }
        /// <summary>The body of the generated <c>__Items</c> method, which takes and returns the descriptor; null for none.</summary>
        public string? Body { get; init; }
        /// <summary>Where <see cref="ItemsPlanNotApplied"/> is reported when <see cref="Apply"/> can't apply the plan.</summary>
        public Location? Location { get; init; }
        public string Name { get; init; } = "";
        /// <summary><see cref="Apply"/> didn't find what it changes: the items and selection would be left out.</summary>
        public bool NotApplied { get; private set; }

        /// <summary>The generated source with the plan applied: the editable collection, and the whole descriptor passed
        /// through <c>__Items</c>, so the helper's entries come after the generated ones.</summary>
        public string Apply(string source, INamedTypeSymbol element, string descType)
        {
            if (EditableItems)
            {
                if (!source.Contains(ItemsListOf))
                {
                    NotApplied = true;
                    return source;
                }
                source = source.Replace(ItemsListOf, $"GetCollection: static c => {ItemsDescriptorFqn}.EditableItems(c)),");
            }
            if (Body is null) return source;
            // The holder's Value is one expression from "Value =" to the first statement end at the holder's indentation.
            var start = Regex.Match(source, @"internal static readonly [^\r\n]* Value =(\r?\n)");
            var end = start.Success ? Regex.Match(source.Substring(start.Index + start.Length), @";(\r?\n)    \}") : null;
            if (end is not { Success: true })
            {
                NotApplied = true;
                return source;
            }
            var endIndex = start.Index + start.Length + end.Index;
            source = source.Substring(0, endIndex) + ")" + source.Substring(endIndex);
            source = source.Substring(0, start.Index + start.Length) + "        __Items(" + start.Groups[1].Value
                + source.Substring(start.Index + start.Length);
            var sb = new StringBuilder(source);
            sb.AppendLine();
            sb.AppendLine("// Isotope (#281): the items and the selected index, through the public items helper (ItemsDescriptor).");
            sb.AppendLine($"partial record {element.Name}");
            sb.AppendLine("{");
            sb.AppendLine($"    private static {descType} __Items({descType} d)");
            sb.AppendLine("    {");
            sb.Append(Body);
            sb.AppendLine("        return d;");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }
    }

    /// <summary>
    /// Our rule (#281), descriptor-only mode, for a record outside the library (Isotope's own records wire theirs in
    /// Customize): when the record has the items host, its items are edited through the helper's collection (echo
    /// suppressed, the selected item kept); with <c>[WrapItemContainer]</c> each item gets a container the descriptor makes
    /// (<c>ItemsDescriptor.ContainerItems</c>, positional as upstream's tab host); and on a selecting control
    /// <c>SelectedIndex</c> and <c>OnSelectedIndexChanged</c> become <c>ItemsDescriptor.ControlledSelectedIndex</c>, which
    /// also selects the kept item again when the record leaves the selection to the control. Takes <c>SelectedIndex</c>
    /// out of <paramref name="props"/>, and the items host out of the initializer (<paramref name="items"/>) when the
    /// helper builds containers. Null when there is nothing to do.
    /// </summary>
    private static ItemsPlan? PlanItems(
        INamedTypeSymbol element, INamedTypeSymbol control, ImmutableHashSet<string> exclude, ICollection<string> manual,
        Compilation compilation, ref ImmutableArray<PropInfo> props, ref bool items)
    {
        if (compilation.GetTypeByMetadataName("Isotope.UI.Core.Element") is not { } elementBase) return null;
        if (SymbolEqualityComparer.Default.Equals(element.ContainingAssembly, elementBase.ContainingAssembly)) return null;
        // The helper's members are appended as another part of the record, as SkipMembers does: not for a nested or
        // generic one. A library older than #281 has no helper.
        if (compilation.GetTypeByMetadataName("Isotope.UI.Core.V1Protocol.Descriptor.ItemsDescriptor") is not { } helper
            || helper.GetMembers("EditableItems").IsEmpty) return null;

        var containerSymbol = compilation.GetTypeByMetadataName("Isotope.UI.Wrappers.WrapItemContainerAttribute");
        var containerAttr = containerSymbol is null ? null
            : element.GetAttributes().FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, containerSymbol));
        Location? attrLocation = containerAttr?.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? element.Locations.FirstOrDefault();
        if (element.IsGenericType || element.ContainingType is not null)
        {
            if (containerAttr is null) return null;
            // The vendored host would add the data items to the control as they are: the attribute is reported instead.
            items = false;
            return new ItemsPlan
            {
                Mapped = ImmutableHashSet.Create(System.StringComparer.Ordinal, "Items"),
                Diagnostics = [Diagnostic.Create(ItemContainerUnsupported, attrLocation, element.Name,
                    "it is nested or generic, which the generated items don't support", "Declare the record at the namespace's level, not generic")],
            };
        }
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var mapped = ImmutableHashSet.CreateBuilder<string>(System.StringComparer.Ordinal);
        var callbacks = ImmutableHashSet.CreateBuilder<string>(System.StringComparer.Ordinal);
        var controlName = control.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var body = new StringBuilder();

        var elementFqn = element.ToDisplayString(Fqn);
        var controlFqn = control.ToDisplayString(Fqn);
        // The helper's items are an ItemsControl's, edited in place: a control that only has an Items list, or whose Items
        // is assigned (the vendored host's other branch), keeps the vendored host.
        var itemsControl = InheritsFromName(control, "global::Avalonia.Controls.ItemsControl") && !CanAssignItems(control);
        var hosted = items && itemsControl;
        var editable = hosted;
        if (containerAttr is not null)
        {
            mapped.Add("Items");
            if (!hosted)
                diagnostics.Add(Diagnostic.Create(ItemContainerUnsupported, attrLocation, element.Name,
                    items ? $"'{controlName}' isn't an ItemsControl whose Items the generator edits in place"
                        : exclude.Contains("Items") ? "its Items is [WrapManual] or excluded, so the generator doesn't write them"
                        : FindMember(element, "Items", compilation) is null ? "it has no Items member"
                        : $"'{controlName}' has no Items the generator maps",
                    items ? "Wrap an ItemsControl, or write the items in Customize"
                        : exclude.Contains("Items") ? "Remove the attribute and make the containers in Customize (ItemsDescriptor.ContainerItems), or let the generator write Items"
                        : FindMember(element, "Items", compilation) is null ? "Declare the items as 'Items', or remove the attribute"
                        : "Wrap an ItemsControl, or remove the attribute"));
            else
            {
                // The helper sets the items host; when the containers can't be made there is none, as the items are the
                // library's data, not the control's (only the attribute's diagnostic is reported).
                items = false;
                editable = false;
                var containerBody = ContainerItemsBody(element, control, containerAttr, elementBase, compilation, out var problem);
                if (containerBody is not null)
                    body.Append(containerBody);
                else
                    diagnostics.Add(Diagnostic.Create(ItemContainerUnsupported, attrLocation, element.Name, problem.Reason, problem.Advice));
            }
        }

        // The selection, on a selecting control whose items go through the helper: the generator's host, or Items taken
        // over in Customize (ElementItems or ContainerItems), whose entries come before the helper's. Items set another
        // way (ItemsSource) aren't echo suppressed, so the selection is left as the vendored generator has it.
        const string cbName = "OnSelectedIndexChanged";
        var index = FindMember(element, "SelectedIndex", compilation);
        var own = element.GetMembers(cbName).FirstOrDefault(m => !m.IsStatic && m is IPropertySymbol { IsIndexer: false } or IFieldSymbol);
        if (own is not null && (MemberType(own) is not { TypeKind: TypeKind.Delegate } || TakenOver(cbName, exclude))) own = null;
        if (InheritsFromName(control, "global::Avalonia.Controls.Primitives.SelectingItemsControl") && !exclude.Contains("SelectedIndex")
            && (hosted || (itemsControl && manual.Contains("Items") && FindMember(element, "Items", compilation) is not null)))
        {
            var get = "static _ => default";
            if (index is not null)
            {
                mapped.Add("SelectedIndex");
                var type = MemberType(index)!;
                var fq = type.ToDisplayString(Fqn);
                if (fq == "global::Isotope.UI.Optional<int>" || type.SpecialType == SpecialType.System_Int32)
                    get = "static e => e.SelectedIndex";
                else if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n
                    && n.TypeArguments[0].SpecialType == SpecialType.System_Int32)
                    get = "static e => e.SelectedIndex is { } __i ? __i : default(global::Isotope.UI.Optional<int>)";
                else
                    diagnostics.Add(Diagnostic.Create(SelectedIndexType, SourceLocation(index, element, compilation),
                        element.Name, type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), controlName));
            }
            var callback = "static _ => null";
            if (own is not null && MemberType(own) is { } cbType)
            {
                callbacks.Add(cbName);
                var intType = compilation.GetSpecialType(SpecialType.System_Int32);
                var actionOfInt = compilation.GetTypeByMetadataName("System.Action`1")?.Construct(intType);
                if (actionOfInt is not null && SymbolEqualityComparer.Default.Equals(cbType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), actionOfInt))
                    callback = "static e => e.OnSelectedIndexChanged";
                else if (Accepts(cbType, [intType], compilation))
                    // Another delegate that takes an int (Action<int?>, the library's own): called through an Action<int>.
                    callback = "static e => e.OnSelectedIndexChanged is { } __cb ? __i => __cb(__i) : null";
                else
                    diagnostics.Add(Diagnostic.Create(CallbackMismatch,
                        SourceLocation(own, element, compilation),
                        element.Name, cbName, cbType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), "(int)",
                        control.Name + ".SelectionChanged", "Action<int>", ""));
            }
            props = props.Where(p => p.Name != "SelectedIndex").ToImmutableArray();
            body.AppendLine($"        d = {ItemsDescriptorFqn}.ControlledSelectedIndex<{elementFqn}, {controlFqn}>(d,");
            body.AppendLine($"            {get},");
            body.AppendLine($"            {callback});");
        }

        if (diagnostics.Count == 0 && body.Length == 0 && !editable) return null;
        return new ItemsPlan
        {
            Mapped = mapped.ToImmutable(),
            Callbacks = callbacks.ToImmutable(),
            Diagnostics = diagnostics.ToImmutable(),
            EditableItems = editable,
            Body = body.Length == 0 ? null : body.ToString(),
            Location = element.Locations.FirstOrDefault(),
            Name = element.Name,
        };
    }

    // The ContainerItems call for [WrapItemContainer], or null with what's wrong and the advice.
    private static string? ContainerItemsBody(
        INamedTypeSymbol element, INamedTypeSymbol control, AttributeData attr, INamedTypeSymbol elementBase,
        Compilation compilation, out (string Reason, string Advice) problem)
    {
        problem = default;
        var container = attr.ConstructorArguments.Length == 1 ? attr.ConstructorArguments[0].Value as INamedTypeSymbol : null;
        if (container is null)
        {
            problem = ("its container type can't be read", "Name a ContentControl type, as [WrapItemContainer(typeof(PivotItem))]");
            return null;
        }
        var containerName = container.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        if (!InheritsFromName(container, "global::Avalonia.Controls.ContentControl") || container.IsAbstract || container.IsGenericType
            || !container.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public)
            || !compilation.IsSymbolAccessibleWithin(container, element))
        {
            problem = ($"'{containerName}' isn't a ContentControl with a public parameterless constructor the record can reach",
                "Name the library's item container, a ContentControl the descriptor can make");
            return null;
        }

        var itemsMember = FindMember(element, "Items", compilation);
        var itemType = itemsMember is null ? null : ItemTypeOf(MemberType(itemsMember)!);
        if (itemType is null)
        {
            problem = ("its Items isn't a list of items (an array or an IReadOnlyList<T>)",
                "Declare Items as the item records, as 'PivotPage[] Items' or 'IReadOnlyList<PivotPage> Items'");
            return null;
        }
        if (itemType.NullableAnnotation == NullableAnnotation.Annotated || itemType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
        {
            problem = ("its items can be null, and a null item has no container", "Declare the item type without '?'");
            return null;
        }
        // A null Items is no items.
        var nullableItems = MemberType(itemsMember!)!.NullableAnnotation == NullableAnnotation.Annotated;

        var elementFqn = element.ToDisplayString(Fqn);
        var controlFqn = control.ToDisplayString(Fqn);
        var containerFqn = container.ToDisplayString(Fqn);
        var itemFqn = itemType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(Fqn);
        string contentMember;
        var writes = new List<(string Name, string TypeFqn, bool Guarded, string? ClearProperty, bool NullableValue)>();
        if (DerivesFrom(itemType, elementBase))
            contentMember = ""; // the item is the content
        else
        {
            var members = new List<IPropertySymbol>();
            var seen = new HashSet<string>(System.StringComparer.Ordinal);
            for (ITypeSymbol? t = itemType; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                    if (!p.IsStatic && !p.IsIndexer && p.Name != "EqualityContract"
                        && p.DeclaredAccessibility == Accessibility.Public && p.GetMethod is { DeclaredAccessibility: Accessibility.Public }
                        && seen.Add(p.Name))
                        members.Add(p);
            var elementMembers = members.Where(p => DerivesFrom(p.Type, elementBase)).ToList();
            if (elementMembers.Count != 1)
            {
                var itemName = itemType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                problem = elementMembers.Count == 0
                    ? ($"'{itemName}' has no element member for the container's content", "Give the item an Element member, as 'Element Content'")
                    : ($"'{itemName}' has more than one element member ({string.Join(", ", elementMembers.Select(m => "'" + m.Name + "'"))}), and the container shows only its content mounted",
                        "Keep one element member, the content, and give the others as text or values the container's properties take");
                return null;
            }
            var content = elementMembers[0];
            contentMember = content.Name;
            var missing = new List<string>();
            var reserved = new List<string>();
            foreach (var p in members)
            {
                if (SymbolEqualityComparer.Default.Equals(p, content)) continue;
                // The container's Content holds the mounted element, and IsSelected is the control's selection.
                if (p.Name is "Content" or "IsSelected")
                {
                    reserved.Add("'" + p.Name + "'");
                    continue;
                }
                var target = FindSettable(container, p.Name, compilation, element);
                var guarded = p.Type.IsReferenceType || p.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
                var source = p.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                    ? nullable.TypeArguments[0]
                    : p.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
                if (target is null || !compilation.ClassifyCommonConversion(source, target.Type).IsImplicit)
                {
                    missing.Add("'" + p.Name + "'");
                    continue;
                }
                var clear = FindAvaloniaProperty(container, p.Name);
                // A nullable value to a plain property whose type takes no null keeps the last value on null.
                var nullableValue = p.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }
                    && target.Type.IsValueType && target.Type is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
                writes.Add((p.Name, p.Type.ToDisplayString(Fqn), guarded, clear, nullableValue));
            }
            if (reserved.Count > 0)
            {
                problem = ($"the item's {string.Join(", ", reserved)} would be written to the container's, which hold the mounted content and the selection",
                    "Rename them: the content is the item's element member, and the selection is SelectedIndex");
                return null;
            }
            if (missing.Count > 0)
            {
                problem = ($"'{containerName}' has no settable property for the item's {string.Join(", ", missing)} that takes its type",
                    "Give the item members of the container's names and types, or move the others out of the item");
                return null;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine($"        d = {ItemsDescriptorFqn}.ContainerItems<{elementFqn}, {controlFqn}, {itemFqn}>(d,");
        sb.AppendLine(nullableItems ? $"            static e => e.Items ?? global::System.Array.Empty<{itemFqn}>()," : "            static e => e.Items,");
        sb.AppendLine(contentMember.Length == 0 ? "            static item => item," : $"            static item => item.{contentMember}!,");
        sb.AppendLine("            static (item, mounted) =>");
        sb.AppendLine("            {");
        sb.AppendLine($"                var c = new {containerFqn}();");
        foreach (var (name, _, guarded, _, _) in writes)
            sb.AppendLine(guarded
                ? $"                if (item.@{name} is {{ }} __{name}) c.@{name} = __{name};"
                : $"                c.@{name} = item.@{name};");
        sb.AppendLine("                c.Content = mounted;");
        sb.AppendLine("                return c;");
        if (writes.Count == 0)
            sb.AppendLine("            });");
        else
        {
            sb.AppendLine("            },");
            sb.AppendLine("            static (o, n, __container) =>");
            sb.AppendLine("            {");
            sb.AppendLine($"                var c = ({containerFqn})__container;");
            foreach (var (name, typeFq, guarded, clear, nullableValue) in writes)
            {
                sb.AppendLine($"                if (!global::System.Collections.Generic.EqualityComparer<{typeFq}>.Default.Equals(o.@{name}, n.@{name}))");
                if (!guarded)
                    sb.AppendLine($"                    c.@{name} = n.@{name};");
                else if (clear is not null)
                    sb.AppendLine($"                {{ if (n.@{name} is {{ }} __{name}) c.@{name} = __{name}; else c.ClearValue({containerFqn}.{clear}); }}");
                else if (nullableValue)
                    // A plain property can't be cleared, and its type takes no null: a null leaves the last value.
                    sb.AppendLine($"                {{ if (n.@{name} is {{ }} __{name}) c.@{name} = __{name}; }}");
                else
                    sb.AppendLine($"                    c.@{name} = n.@{name}!;");
            }
            sb.AppendLine("            });");
        }
        return sb.ToString();
    }

    // The member's location in this compilation's source, else the record's (a base record's member from another assembly).
    private static Location? SourceLocation(ISymbol member, INamedTypeSymbol element, Compilation compilation)
        => member.Locations.FirstOrDefault(l => l.IsInSource && l.SourceTree is { } tree && compilation.ContainsSyntaxTree(tree))
            ?? element.Locations.FirstOrDefault();

    // The member type of a property or field.
    private static ITypeSymbol? MemberType(ISymbol member) => member switch
    {
        IPropertySymbol p => p.Type,
        IFieldSymbol f => f.Type,
        _ => null,
    };

    // The record's instance property or field of that name the record can reach, most derived first.
    private static ISymbol? FindMember(INamedTypeSymbol type, string name, Compilation compilation)
    {
        for (INamedTypeSymbol? t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
            foreach (var m in t.GetMembers(name))
                if (!m.IsStatic && m is IPropertySymbol { IsIndexer: false } or IFieldSymbol
                    && compilation.IsSymbolAccessibleWithin(m, type))
                    return m;
        return null;
    }

    // The item type of an array or an IReadOnlyList<T> (the type itself or one it implements); null otherwise.
    private static ITypeSymbol? ItemTypeOf(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol { Rank: 1 } array) return array.ElementType;
        static bool IsList(INamedTypeSymbol t) => t.OriginalDefinition.ToDisplayString(Fqn) == "global::System.Collections.Generic.IReadOnlyList<T>";
        if (type is INamedTypeSymbol named && IsList(named)) return named.TypeArguments[0];
        var lists = type.AllInterfaces.Where(IsList).ToList();
        return lists.Count == 1 ? lists[0].TypeArguments[0] : null;
    }

    // The container's public instance property of that name with a public setter the record can use.
    private static IPropertySymbol? FindSettable(INamedTypeSymbol container, string name, Compilation compilation, INamedTypeSymbol from)
    {
        for (INamedTypeSymbol? t = container; t is not null; t = t.BaseType)
            foreach (var p in t.GetMembers(name).OfType<IPropertySymbol>())
                if (!p.IsStatic && !p.IsIndexer && p.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false }
                    && compilation.IsSymbolAccessibleWithin(p.SetMethod, from))
                    return p;
        return null;
    }

    // The container's static {Name}Property Avalonia property, for ClearValue; null when it has none.
    private static string? FindAvaloniaProperty(INamedTypeSymbol container, string name)
    {
        for (INamedTypeSymbol? t = container; t is not null; t = t.BaseType)
            foreach (var m in t.GetMembers(name + "Property"))
                if (m.IsStatic && m.DeclaredAccessibility == Accessibility.Public && MemberType(m) is { } type && IsAvaloniaPropertyType(type))
                    return m.Name;
        return null;
    }

    private static bool InheritsFromName(INamedTypeSymbol type, string fqn)
    {
        for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
            if (t.ToDisplayString(Fqn) == fqn) return true;
        return false;
    }

    // The callback checks' diagnostics and the plan's, as the model reports them.
    private static ImmutableArray<Diagnostic> WithItemsDiagnostics(ImmutableArray<Diagnostic> callbacks, ItemsPlan? plan)
    {
        var all = callbacks.IsDefault ? ImmutableArray<Diagnostic>.Empty : callbacks;
        if (plan is null) return callbacks;
        all = all.AddRange(plan.Diagnostics);
        return plan.NotApplied ? all.Add(Diagnostic.Create(ItemsPlanNotApplied, plan.Location, plan.Name)) : all;
    }
}
