using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Isotope.UI.Migration;

/// <summary>
/// Finds Reactor and WinUI code in a project that references Isotope (the project's package references switched
/// first), and reports what changes, with the edit in the diagnostic where it is mechanical. Run it with
/// <c>dotnet format analyzers</c> until nothing changes: the member and parameter renames bind to Isotope's types, so
/// they appear once the namespaces are migrated.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MigrationAnalyzer : DiagnosticAnalyzer
{
    readonly MigrationTables? _tables;

    public MigrationAnalyzer() { }

    internal MigrationAnalyzer(MigrationTables tables) => _tables = tables;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => Rules.All;

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            // Not an Isotope project: there is nothing to migrate to (and the renames could not be checked).
            if (Session.FindNamespace(start.Compilation.GlobalNamespace, "Isotope.UI") is not { } isotope) return;
            var session = new Session(_tables ?? MigrationTables.Default, start.Compilation, isotope);
            start.RegisterSyntaxNodeAction(session.UsingDirective, SyntaxKind.UsingDirective);
            start.RegisterSyntaxNodeAction(session.IdentifierName, SyntaxKind.IdentifierName);
            start.RegisterSyntaxNodeAction(session.GenericName, SyntaxKind.GenericName);
            start.RegisterSyntaxNodeAction(session.MemberAccess, SyntaxKind.SimpleMemberAccessExpression);
            start.RegisterSyntaxNodeAction(session.MemberBinding, SyntaxKind.MemberBindingExpression);
            start.RegisterSyntaxNodeAction(session.ObjectCreation, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression);
            start.RegisterSyntaxNodeAction(session.Initializer, SyntaxKind.WithInitializerExpression, SyntaxKind.ObjectInitializerExpression);
            start.RegisterSyntaxNodeAction(session.Invocation, SyntaxKind.InvocationExpression);
            start.RegisterSyntaxNodeAction(session.ClassDeclaration, SyntaxKind.ClassDeclaration);
            start.RegisterSyntaxNodeAction(session.NullCheck, SyntaxKind.ConditionalExpression, SyntaxKind.IsPatternExpression,
                SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression, SyntaxKind.ConditionalAccessExpression,
                SyntaxKind.CoalesceExpression);
        });
    }

    /// <summary>One compilation's analysis: the tables, and what is looked up once.</summary>
    sealed class Session
    {
        readonly MigrationTables _t;
        readonly Compilation _compilation;
        readonly INamespaceSymbol _isotope;
        /// <summary>Avalonia's root namespace in the compilation, if it references Avalonia.</summary>
        readonly INamespaceSymbol[] _avalonia;
        readonly HashSet<string> _roots;
        readonly Lazy<HashSet<string>> _globalUsings;
        // Applied type renames, Isotope name -> Reactor names, so a renamed record still finds its member entries. A record
        // that is also a Reactor name (ScrollViewerElement, which ScrollViewElement became) finds its own entries first.
        // Several Reactor records can share one Isotope record (ListViewElement and TemplatedListViewElement are
        // ListBoxElement; ProgressElement and ProgressRingElement are ProgressBarElement, #142).
        readonly Dictionary<string, List<string>> _recordAliases = new(StringComparer.Ordinal);

        public Session(MigrationTables tables, Compilation compilation, INamespaceSymbol isotope)
        {
            _t = tables;
            _compilation = compilation;
            _isotope = isotope;
            _avalonia = compilation.GlobalNamespace.GetNamespaceMembers().Where(n => n.Name == "Avalonia").ToArray();
            _roots = new HashSet<string>(tables.WinUI.Roots.Concat(tables.WinUI.Excluded).Select(r => r.Split('.')[0]), StringComparer.Ordinal);
            _globalUsings = new Lazy<HashSet<string>>(() => new HashSet<string>(
                compilation.SyntaxTrees.SelectMany(t => ((CompilationUnitSyntax)t.GetRoot()).Usings)
                    .Where(u => u.GlobalKeyword != default && u.Alias is null && u.StaticKeyword == default && u.Name is not null)
                    .Select(u => NameText(u.Name!)), StringComparer.Ordinal));
            foreach (var type in tables.Renames.Types)
                if (type.Applied && type.Avalonia is not null)
                {
                    if (!_recordAliases.TryGetValue(type.Avalonia, out var reactors)) _recordAliases[type.Avalonia] = reactors = [];
                    reactors.Add(type.Reactor);
                }
        }

        // ── using directives (ISOMIG003) ─────────────────────────────────────────────────────────────────

        public void UsingDirective(SyntaxNodeAnalysisContext ctx)
        {
            var u = (UsingDirectiveSyntax)ctx.Node;
            if (u.Alias is not null || u.StaticKeyword != default || u.Name is null) return;
            var ns = NameText(u.Name);
            if (!_t.WinUI.IsWinUINamespace(ns)) return;
            var isGlobal = u.GlobalKeyword != default;
            var needed = new SortedSet<string>(StringComparer.Ordinal);
            var trees = isGlobal ? _compilation.SyntaxTrees : new[] { u.SyntaxTree };
            foreach (var tree in trees)
            {
                var model = tree == ctx.SemanticModel.SyntaxTree ? ctx.SemanticModel : _compilation.GetSemanticModel(tree);
                foreach (var id in tree.GetRoot(ctx.CancellationToken).DescendantNodes().OfType<IdentifierNameSyntax>())
                {
                    if (!_t.WinUI.ByName.TryGetValue(id.Identifier.ValueText, out var types)) continue;
                    var type = types.FirstOrDefault(x => x.Namespace == ns && x.Avalonia is not null);
                    if (type is null || !IsLeftmost(id) || IsInvoked(id) || InUsing(id) || !Unbound(model, id)) continue;
                    needed.Add(type.AvaloniaNamespace!);
                }
            }
            var what = needed.Count == 0 ? "remove it" : "replace it with Avalonia's " + string.Join(", ", needed);
            Report(ctx, Rules.WinUIUsing, u.GetLocation(), removeLine: true,
                usings: needed.Select(n => isGlobal ? "global " + n : n), args: [ns, what]);
        }

        // ── identifiers: qualified names and simple WinUI or renamed type names ─────────────────────────

        public void IdentifierName(SyntaxNodeAnalysisContext ctx)
        {
            var id = (IdentifierNameSyntax)ctx.Node;
            if (QualifiedTypeRename(ctx, id)) return;
            if (!IsLeftmost(id)) return;
            var text = id.Identifier.ValueText;
            if (_roots.Contains(text)) Chain(ctx, id);
            else SimpleName(ctx, id, text);
        }

        void Chain(SyntaxNodeAnalysisContext ctx, IdentifierNameSyntax root)
        {
            var nodes = ChainFrom(root);
            if (nodes.Count < 2) return;
            var segs = nodes.Select(Segment).ToList();
            var top = nodes[nodes.Count - 1];
            if (top.Parent is BaseNamespaceDeclarationSyntax) return;
            var model = ctx.SemanticModel;
            var rootSymbol = model.GetSymbolInfo(root, ctx.CancellationToken).Symbol;
            if (rootSymbol is not null and not INamespaceSymbol) return;
            var topSymbol = model.GetSymbolInfo(top, ctx.CancellationToken).Symbol;
            if (segs.Count >= 3 && segs[0] == "Microsoft" && segs[1] == "UI" && segs[2] == "Reactor")
            {
                // A project's own namespace under Microsoft.UI.Reactor makes the name bind: Microsoft.UI.Reactor itself is
                // still Reactor's (migrated), but a deeper namespace or a type that binds is the project's own.
                if (topSymbol is not null && !(topSymbol is INamespaceSymbol && segs.Count == 3)) return;
                ReactorChain(ctx, nodes, segs);
                return;
            }
            if (topSymbol is not null) return;
            var full = string.Join(".", segs);
            if (!_t.WinUI.IsWinUINamespace(full)) return;
            // A plain using of a WinUI namespace is ISOMIG003's.
            if (top.Parent is UsingDirectiveSyntax plain && plain.Alias is null && plain.StaticKeyword == default) return;

            for (var k = segs.Count; k >= 2; k--)
            {
                var name = string.Join(".", segs.Take(k));
                if (!_t.WinUI.ByFullName.TryGetValue(name, out var type)) continue;
                var node = nodes[k - 1];
                if (type.Avalonia is null)
                {
                    Report(ctx, Rules.NoAvaloniaType, node.GetLocation(), args: [name, Note(type.Note)]);
                    return;
                }
                if (k < segs.Count)
                {
                    var member = segs[k];
                    if (type.Members.TryGetValue(member, out var mapped))
                    {
                        if (mapped is null) Report(ctx, Rules.NoAvaloniaType, nodes[k].GetLocation(), args: [name + "." + member, Note(type.NoteFor(member))]);
                        else Report(ctx, Rules.WinUIType, nodes[k].GetLocation(), replace: Flags(Prefix(nodes) + type.Avalonia + ".", mapped, nodes[k]),
                            args: [name + "." + member, Flags(type.Avalonia + ".", mapped)]);
                        return;
                    }
                    if (!MemberExists(type, member))
                    {
                        Report(ctx, Rules.NoAvaloniaType, nodes[k].GetLocation(), args: [name + "." + member, " ('" + member + "' isn't a member of " + type.Avalonia + ")"]);
                        return;
                    }
                }
                // A lambda parameter's event args take the type of the delegate the lambda is given to (#174).
                var avalonia = k == segs.Count && LambdaParameterType(ctx, top) is { } contextual ? contextual.ToDisplayString() : type.Avalonia;
                Report(ctx, Rules.WinUIType, node.GetLocation(), replace: Prefix(nodes) + avalonia, args: [name, avalonia]);
                return;
            }
            if (top.Parent is UsingDirectiveSyntax alias && alias.Alias is not null)
            {
                if (_t.WinUI.Namespaces.TryGetValue(full, out var avaloniaNs) && avaloniaNs is not null)
                    Report(ctx, Rules.WinUIType, top.GetLocation(), replace: avaloniaNs, args: [full, avaloniaNs]);
                else
                    Report(ctx, Rules.NoAvaloniaType, top.GetLocation(), args: [full, ""]);
                return;
            }
            Report(ctx, Rules.WinUINotInTable, top.GetLocation(), args: [full]);
        }

        void ReactorChain(SyntaxNodeAnalysisContext ctx, List<SyntaxNode> nodes, List<string> segs)
        {
            INamespaceOrTypeSymbol current = _isotope;
            var consumed = 3;
            for (var i = 3; i < segs.Count; i++)
            {
                var next = current.GetMembers(segs[i]).OfType<INamespaceOrTypeSymbol>().FirstOrDefault();
                if (next is null) break;
                current = next;
                consumed = i + 1;
                if (current is ITypeSymbol) break;
            }
            var found = current is ITypeSymbol || consumed == segs.Count;
            // The namespace resolves and the next name is a type Isotope renamed or removed (renames.json).
            if (!found && current is INamespaceSymbol && _t.Renames.Types.FirstOrDefault(e => e.Applied && e.Reactor == segs[consumed]) is { } type)
            {
                var name = string.Join(".", segs.Take(consumed + 1));
                if (type.Avalonia is null)
                    Report(ctx, Rules.NameRemoved, nodes[consumed].GetLocation(), args: ["Type", name, type.Note ?? ""]);
                else
                {
                    var isotope = "Isotope.UI" + string.Concat(segs.Skip(3).Take(consumed - 3).Select(s => "." + s)) + "." + type.Avalonia;
                    // A generic type keeps its type arguments (ReactorBinding<T> is IsotopeBinding<T>, #161): the edit ends at
                    // the name, so a rename inside the arguments is an edit of its own.
                    var location = LastName(nodes[consumed]) is GenericNameSyntax generic
                        ? Location.Create(generic.SyntaxTree, TextSpan.FromBounds(nodes[consumed].SpanStart, generic.Identifier.Span.End))
                        : nodes[consumed].GetLocation();
                    Report(ctx, Rules.NameRenamed, location, replace: Prefix(nodes) + isotope, args: ["Type", name, isotope]);
                }
                return;
            }
            // The message names the namespace or type: up to what resolved, or up to the segment that didn't.
            var shown = found ? consumed : Math.Min(consumed + 1, segs.Count);
            var reactorName = string.Join(".", segs.Take(shown));
            var isotopeName = "Isotope.UI" + string.Concat(segs.Skip(3).Take(shown - 3).Select(s => "." + s));
            if (found)
                Report(ctx, Rules.ReactorNamespace, nodes[2].GetLocation(), replace: Prefix(nodes) + "Isotope.UI", args: [reactorName, isotopeName]);
            else
                Report(ctx, Rules.NoIsotopeNamespace, nodes[shown - 1].GetLocation(), args: [reactorName, isotopeName]);
        }

        void SimpleName(SyntaxNodeAnalysisContext ctx, IdentifierNameSyntax id, string text)
        {
            var winui = _t.WinUI.ByName.TryGetValue(text, out var types) ? types : null;
            var renamed = _t.Renames.Types.FirstOrDefault(e => e.Applied && e.Reactor == text);
            if (winui is null && renamed is null)
            {
                ReactorType(ctx, id, text);
                return;
            }
            if (IsInvoked(id) || InUsing(id) || !Unbound(ctx.SemanticModel, id)) return;
            if (renamed is not null)
            {
                ReportTypeRename(ctx, id.Identifier, renamed);
                return;
            }
            var type = Pick(winui!, id);
            if (type is null) return;
            if (type.Avalonia is null)
            {
                Report(ctx, Rules.NoAvaloniaType, id.GetLocation(), args: [type.FullName, Note(type.Note)]);
                return;
            }
            var usings = new[] { type.AvaloniaNamespace! };
            // Type.Member: a member access, or a qualified name where the member is a constant pattern (`x is Type.Member`).
            SyntaxNode? ma = id.Parent switch
            {
                MemberAccessExpressionSyntax access when access.Expression == id => access,
                QualifiedNameSyntax qualified when qualified.Left == id => qualified,
                _ => null,
            };
            if (ma is not null)
            {
                var member = ma is MemberAccessExpressionSyntax access ? access.Name.Identifier.ValueText : ((QualifiedNameSyntax)ma).Right.Identifier.ValueText;
                if (type.Members.TryGetValue(member, out var mapped))
                {
                    if (mapped is null)
                        Report(ctx, Rules.NoAvaloniaType, ma.GetLocation(), args: [type.Name + "." + member, Note(type.NoteFor(member))]);
                    else if (mapped != member || type.AvaloniaName != type.Name)
                        Report(ctx, Rules.WinUIType, ma.GetLocation(), replace: Flags(type.AvaloniaName + ".", mapped, ma), usings: usings,
                            args: [type.FullName + "." + member, Flags(type.Avalonia + ".", mapped)]);
                    return;
                }
                if (!MemberExists(type, member))
                {
                    Report(ctx, Rules.NoAvaloniaType, ma.GetLocation(), args: [type.Name + "." + member, " ('" + member + "' isn't a member of " + type.Avalonia + ")"]);
                    return;
                }
            }
            // A lambda's parameter typed with WinUI's event args (#174): the type the delegate it is given to takes there
            // (OnPointerPressed's PointerPressedEventArgs, not the table's PointerEventArgs).
            if (LambdaParameterType(ctx, id) is { } contextual)
            {
                if (contextual.Name != type.Name || contextual.ContainingNamespace.ToDisplayString() != type.AvaloniaNamespace)
                    Report(ctx, Rules.WinUIType, id.GetLocation(), replace: contextual.Name, usings: [contextual.ContainingNamespace.ToDisplayString()],
                        args: [type.FullName, contextual.ToDisplayString()]);
                return;
            }
            // A type under the same name comes in with its namespace (ISOMIG003 on the WinUI using).
            if (type.AvaloniaName != type.Name)
                Report(ctx, Rules.WinUIType, id.GetLocation(), replace: type.AvaloniaName, usings: usings, args: [type.FullName, type.Avalonia]);
        }

        /// <summary>
        /// An unbound name that is one of Reactor's public types (Tables/reactor-api.json) and that Isotope has no public type
        /// of (#194): <c>typeof(InfoBarElement)</c>, <c>new SymbolIconData(...)</c> where ISOMIG017 doesn't rewrite it. A name
        /// Isotope has a type of is only missing its using, which the compiler says.
        /// </summary>
        bool ReactorType(SyntaxNodeAnalysisContext ctx, SimpleNameSyntax id, string text)
        {
            // WindowIcon and WindowSpec are the hosting rules' (ISOMIG014, ISOMIG015).
            // An attribute is named without its suffix: [PropertyHidden] is PropertyHiddenAttribute.
            var type = id.Parent is AttributeSyntax && !_t.ReactorApi.Types.Contains(text) ? text + "Attribute" : text;
            if (!_t.ReactorApi.Types.Contains(type) || type is "WindowIcon" or "WindowSpec" || IsInvoked(id) || InUsing(id)) return false;
            var model = ctx.SemanticModel;
            if (!Unbound(model, id) || IsotopeTypeNames.Contains(type)) return false;
            // new SymbolIconData("X") or new Isotope.UI.Core.SymbolIconData("X") that ISOMIG017 rewrites.
            var typeSyntax = id.Parent is QualifiedNameSyntax q && q.Right == id ? (SyntaxNode)q : id;
            if (typeSyntax.Parent is ObjectCreationExpressionSyntax creation && creation.Type == typeSyntax
                && SymbolIconDataGlyph(model, creation, out _) is not null) return true;
            Report(ctx, Rules.NoIsotopeType, id.GetLocation(), args: [type, _t.ReactorApi.TypeNote(type)]);
            return true;
        }

        HashSet<string>? _isotopeTypeNames;

        /// <summary>
        /// The names of Isotope's public types and of Avalonia's, which Isotope's API takes and returns (WindowState is
        /// Avalonia's, from UseWindowState), nested ones included: a name of one of them only misses its using.
        /// </summary>
        HashSet<string> IsotopeTypeNames
        {
            get
            {
                if (_isotopeTypeNames is null)
                {
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    var pending = new Stack<INamespaceOrTypeSymbol>([_isotope, .. _avalonia]);
                    while (pending.Count > 0)
                    {
                        var container = pending.Pop();
                        if (container is INamespaceSymbol ns)
                            foreach (var child in ns.GetNamespaceMembers()) pending.Push(child);
                        foreach (var type in container.GetTypeMembers())
                        {
                            if (type.DeclaredAccessibility != Accessibility.Public) continue;
                            names.Add(type.Name);
                            pending.Push(type);
                        }
                    }
                    System.Threading.Interlocked.CompareExchange(ref _isotopeTypeNames, names, null);
                }
                return _isotopeTypeNames!;
            }
        }

        /// <summary>
        /// ISOMIG013's tail for a hook of Reactor's that Isotope lacks (Tables/reactor-api.json, #191), called on Isotope's
        /// RenderContext or a Component: the table's note; "" for any other member.
        /// </summary>
        /// <remarks>Only a hook with a note: every hook Isotope lacks has one (a test checks it), and one without may be Isotope's
        /// own, out of scope for a using it misses (UseElementFocus).</remarks>
        string HookTail(ITypeSymbol owner, string name) => IsHookOwner(owner) ? _t.ReactorApi.HookNote(name) : "";

        /// <summary>The member a symbol is in: past lambdas and local functions, to the method, property or constructor.</summary>
        static ISymbol? EnclosingMember(ISymbol? symbol)
        {
            while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction }) symbol = symbol.ContainingSymbol;
            return symbol;
        }

        /// <summary>Isotope's RenderContext, or a class derived from Isotope's Component.</summary>
        static bool IsHookOwner(ITypeSymbol? type)
        {
            if (type is { Name: "RenderContext" } && IsIsotope(type)) return true;
            for (var t = type; t is not null; t = t.BaseType)
                if (t.Name == "Component" && IsIsotope(t)) return true;
            return false;
        }

        /// <summary>The last name of `Isotope.UI.Core.GridDefinition`: a type the table renamed or removed, after an Isotope namespace.</summary>
        bool QualifiedTypeRename(SyntaxNodeAnalysisContext ctx, IdentifierNameSyntax id)
        {
            ExpressionSyntax? left = id.Parent switch
            {
                QualifiedNameSyntax q when q.Right == id => q.Left,
                MemberAccessExpressionSyntax m when m.Name == id => m.Expression,
                _ => null,
            };
            if (left is null || !IsotopeNamespace(ctx, left)) return false;
            var renamed = _t.Renames.Types.FirstOrDefault(e => e.Applied && e.Reactor == id.Identifier.ValueText);
            // A Reactor type Isotope lacks, after the namespace ISOMIG001 rewrote (Isotope.UI.Core.InfoBarElement).
            if (renamed is null) return _t.WinUI.ByName.ContainsKey(id.Identifier.ValueText) ? false : ReactorType(ctx, id, id.Identifier.ValueText);
            if (!Unbound(ctx.SemanticModel, id)) return false;
            ReportTypeRename(ctx, id.Identifier, renamed);
            return true;
        }

        /// <summary>A generic type the table renamed (Reactor's <c>ReactorBinding&lt;TElement&gt;</c> is
        /// <c>IsotopeBinding&lt;TElement&gt;</c>, #161): its name alone, or after an Isotope namespace. The type arguments stay.</summary>
        public void GenericName(SyntaxNodeAnalysisContext ctx)
        {
            var g = (GenericNameSyntax)ctx.Node;
            var renamed = _t.Renames.Types.FirstOrDefault(e => e.Applied && e.Reactor == g.Identifier.ValueText);
            if (IsInvoked(g) || InUsing(g)) return;
            ExpressionSyntax? left = g.Parent switch
            {
                QualifiedNameSyntax q when q.Right == g => q.Left,
                MemberAccessExpressionSyntax m when m.Name == g => m.Expression,
                _ => null,
            };
            if (left is not null && !IsotopeNamespace(ctx, left)) return;
            // A generic Reactor type Isotope lacks (IDataSource<T>, #194).
            if (renamed is null)
            {
                if (!_t.WinUI.ByName.ContainsKey(g.Identifier.ValueText)) ReactorType(ctx, g, g.Identifier.ValueText);
                return;
            }
            if (!Unbound(ctx.SemanticModel, g)) return;
            ReportTypeRename(ctx, g.Identifier, renamed);
        }

        static bool IsotopeNamespace(SyntaxNodeAnalysisContext ctx, ExpressionSyntax node)
        {
            if (ctx.SemanticModel.GetSymbolInfo(node, ctx.CancellationToken).Symbol is not INamespaceSymbol ns) return false;
            var name = ns.ToDisplayString();
            return name == "Isotope.UI" || name.StartsWith("Isotope.UI.", StringComparison.Ordinal);
        }

        static void ReportTypeRename(SyntaxNodeAnalysisContext ctx, SyntaxToken identifier, NameEntry renamed)
        {
            var text = identifier.ValueText;
            if (renamed.Avalonia is null) Report(ctx, Rules.NameRemoved, identifier.GetLocation(), args: ["Type", text, renamed.Note ?? ""]);
            else Report(ctx, Rules.NameRenamed, identifier.GetLocation(), replace: renamed.Avalonia, args: ["Type", text, renamed.Avalonia]);
        }

        // ── element members: with and object initializers, member access ────────────────────────────────

        public void Initializer(SyntaxNodeAnalysisContext ctx)
        {
            var init = (InitializerExpressionSyntax)ctx.Node;
            var type = init.Parent switch
            {
                WithExpressionSyntax w => ctx.SemanticModel.GetTypeInfo(w.Expression, ctx.CancellationToken).Type,
                BaseObjectCreationExpressionSyntax oc => ctx.SemanticModel.GetTypeInfo(oc, ctx.CancellationToken).Type,
                _ => null,
            };
            if (type is null or IErrorTypeSymbol) return;
            var assigned = init.Expressions.OfType<AssignmentExpressionSyntax>().Select(a => a.Left).OfType<IdentifierNameSyntax>()
                .Select(l => l.Identifier.ValueText).ToList();
            foreach (var expr in init.Expressions)
                if (expr is AssignmentExpressionSyntax { Left: IdentifierNameSyntax left } assignment)
                    MemberUse(ctx, type, left, assignment.Right, assigned);
        }

        public void MemberBinding(SyntaxNodeAnalysisContext ctx)
        {
            // `box?.Value`: the receiver is the conditional access's expression.
            var binding = (MemberBindingExpressionSyntax)ctx.Node;
            if (binding.Name is not IdentifierNameSyntax name) return;
            if (binding.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>() is not { } access || access.WhenNotNull.SpanStart != binding.SpanStart) return;
            var receiver = Constraint(ctx.SemanticModel.GetTypeInfo(access.Expression, ctx.CancellationToken).Type);
            if (receiver is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable) receiver = nullable.TypeArguments[0];
            if (receiver is null or IErrorTypeSymbol) return;
            if (!IsIsotope(receiver) && WinUIMember(ctx, name, receiver, null)) return;
            if (binding.Parent is InvocationExpressionSyntax inv && inv.Expression == binding)
                InvokedMember(ctx, binding, receiver, name, isStatic: false);
            else
                MemberUse(ctx, receiver, name, null);
        }

        public void ObjectCreation(SyntaxNodeAnalysisContext ctx)
        {
            // `new TextBoxElement(Value: "x")`: a record's positional parameters have its members' names.
            var creation = (BaseObjectCreationExpressionSyntax)ctx.Node;
            if (creation.ArgumentList is not { } list) return;
            var model = ctx.SemanticModel;
            // Reactor's new SymbolIconData("Add"), the record SymbolIcon("Add") builds (#194): rewritten as the call is.
            if (creation is ObjectCreationExpressionSyntax symbolIcon && SymbolIconDataGlyph(model, symbolIcon, out var symbol) is { } glyph)
            {
                ReportGlyph(ctx, symbolIcon.GetLocation(), symbolIcon, symbol, FontIconFactory(model, symbolIcon) + "(\"" + glyph + "\")");
                return;
            }
            if (model.GetTypeInfo(creation, ctx.CancellationToken).Type is not { } type || type is IErrorTypeSymbol || !IsIsotope(type)) return;
            var info = model.GetSymbolInfo(creation, ctx.CancellationToken);
            if (info.Symbol is not null) return;
            var ctors = info.CandidateSymbols.OfType<IMethodSymbol>().ToList();
            var named = list.Arguments.Where(a => a.NameColon is not null).Select(a => a.NameColon!.Name.Identifier.ValueText).ToList();
            foreach (var arg in list.Arguments)
            {
                if (arg.NameColon is null) continue;
                var parameter = arg.NameColon.Name.Identifier.ValueText;
                if (ctors.Any(c => c.Parameters.Any(p => p.Name == parameter))) continue;
                var entry = FindMember(type, parameter, out var record);
                if (entry is null || entry.Kind == "kept") continue;
                if (entry.Kind == "removed")
                {
                    Report(ctx, Rules.NameRemoved, arg.NameColon.Name.GetLocation(), args: ["Member", record + "." + parameter, entry.Note ?? ""]);
                    continue;
                }
                var target = entry.SingleAvalonia;
                // A target already named here would be named twice: leave it to the compiler's error.
                if (target is not null && named.Contains(target)) continue;
                var targetParameter = target is null ? null : ctors.SelectMany(c => c.Parameters).FirstOrDefault(p => p.Name == target);
                var fits = entry.Kind == "rename" || (targetParameter is not null && Converts(model, arg.Expression, targetParameter.Type));
                if (target is not null && target != parameter && targetParameter is not null && fits)
                    Report(ctx, Rules.MemberRenamed, arg.NameColon.Name.GetLocation(), replace: target, args: [record, parameter, target]);
                else
                    Report(ctx, Rules.MemberShape, arg.NameColon.Name.GetLocation(), args: [record, parameter, entry.Note ?? ""]);
            }
            // A value a retyped member no longer takes, by name or position (#147: `new AppBarButtonData(label, onClick, "Add")`).
            RetypedArguments(ctx, list.Arguments, ctors);
        }

        public void MemberAccess(SyntaxNodeAnalysisContext ctx)
        {
            var ma = (MemberAccessExpressionSyntax)ctx.Node;
            if (ma.Name is not IdentifierNameSyntax name) return;
            var model = ctx.SemanticModel;
            var receiverSymbol = model.GetSymbolInfo(ma.Expression, ctx.CancellationToken).Symbol;
            if (receiverSymbol is INamespaceSymbol) return;
            var receiver = Constraint(receiverSymbol as INamedTypeSymbol ?? model.GetTypeInfo(ma.Expression, ctx.CancellationToken).Type);
            if (receiver is null or IErrorTypeSymbol)
            {
                // x.Range(0, 100).SpinButtons(): a link Isotope lacks (Range) leaves the rest of the chain unresolved. Reactor's
                // modifiers return the record they are called on, so the rename table's modifier entries are looked up on
                // the last receiver that resolves (#68), and so are Reactor's other modifiers, found by name (#173); any
                // other name is left to the compiler.
                if (ma.Parent is InvocationExpressionSyntax chainCall && chainCall.Expression == ma
                    && Constraint(ChainReceiver(model, ma.Expression, ctx.CancellationToken)) is { } chained and not IErrorTypeSymbol
                    && IsIsotope(chained) && IsOrDerivesFrom(chained, "Element", _recordAliases))
                    InvokedMember(ctx, ma, chained, name, isStatic: false, fromChain: true);
                return;
            }
            if (!IsIsotope(receiver) && WinUIMember(ctx, name, receiver, ma.Expression)) return;
            if (ma.Parent is InvocationExpressionSyntax inv && inv.Expression == ma)
            {
                InvokedMember(ctx, ma, receiver, name, isStatic: receiverSymbol is INamedTypeSymbol);
                return;
            }
            var value = ma.Parent is AssignmentExpressionSyntax a && a.Left == ma ? a.Right : null;
            MemberUse(ctx, receiver, name, value);
        }

        /// <summary>
        /// A WinUI member used on its Avalonia type, which doesn't have it under that name (#174): the event args a
        /// handler gets (<c>e.KeyStatus</c> on Avalonia's KeyEventArgs), a control's member (<c>tb.LineStackingStrategy</c>
        /// in a <c>.Set</c>), an enum member (<c>Key.Number0</c>). Renamed where the table names the Avalonia member,
        /// else reported with what to use.
        /// </summary>
        bool WinUIMember(SyntaxNodeAnalysisContext ctx, IdentifierNameSyntax name, ITypeSymbol receiver, ExpressionSyntax? receiverExpression)
        {
            if (_t.WinUI.ByAvalonia.Count == 0 || !Unbound(ctx.SemanticModel, name)) return false;
            if (receiverExpression is not null && ElementSetterType(ctx, receiverExpression) is { } control) receiver = control;
            var member = name.Identifier.ValueText;
            var types = new List<ITypeSymbol>();
            for (var t = receiver; t is not null; t = t.BaseType) types.Add(t);
            types.AddRange(receiver.AllInterfaces);
            if (receiver.TypeKind == TypeKind.Interface) types.Add(receiver);
            foreach (var t in types)
            {
                if (!_t.WinUI.ByAvalonia.TryGetValue(t.OriginalDefinition.ToDisplayString(), out var winuis)) continue;
                // Several WinUI types can share one Avalonia type (ListView's and TreeView's selection modes): one with a
                // note on the member says more.
                foreach (var winui in winuis.OrderBy(w => w.NoteFor(member) is null ? 1 : 0))
                {
                    if (!winui.Members.TryGetValue(member, out var mapped)) continue;
                    if (mapped is null)
                        Report(ctx, Rules.NoAvaloniaType, name.GetLocation(), args: [winui.FullName + "." + member, Note(winui.NoteFor(member))]);
                    else if (mapped == member || mapped.Contains('|')) continue;
                    else Report(ctx, Rules.WinUIType, name.GetLocation(), replace: mapped, args: [winui.FullName + "." + member, winui.Avalonia + "." + mapped]);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The control a <c>.Set(c =&gt; ...)</c> lambda's parameter is, where the lambda has an error (a WinUI member, #174):
        /// the call then doesn't bind, and the semantic model types the parameter from any overload (an AutoCompleteBox
        /// for a TextBlock's <c>.Set</c>). Isotope's modifier of that name for the element the call is on says which.
        /// </summary>
        ITypeSymbol? ElementSetterType(SyntaxNodeAnalysisContext ctx, ExpressionSyntax receiver)
        {
            var model = ctx.SemanticModel;
            if (receiver is not IdentifierNameSyntax id || model.GetSymbolInfo(id, ctx.CancellationToken).Symbol is not IParameterSymbol parameter) return null;
            var lambda = id.Ancestors().OfType<LambdaExpressionSyntax>().FirstOrDefault(l => l switch
            {
                SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText == parameter.Name,
                ParenthesizedLambdaExpressionSyntax p => p.ParameterList.Parameters.Any(x => x.Identifier.ValueText == parameter.Name && x.Type is null),
                _ => false,
            });
            if (lambda?.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } inv } args } arg
                || model.GetSymbolInfo(inv, ctx.CancellationToken).Symbol is not null) return null;
            var at = lambda is ParenthesizedLambdaExpressionSyntax pl ? pl.ParameterList.Parameters.IndexOf(x => x.Identifier.ValueText == parameter.Name) : 0;
            if (model.GetTypeInfo(ma.Expression, ctx.CancellationToken).Type is not { } element || element is IErrorTypeSymbol) return null;
            var index = args.Arguments.IndexOf(arg) + 1;
            var types = IsotopeModifiers(ma.Name.Identifier.ValueText)
                .Where(m => SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, element) && index < m.Parameters.Length)
                .Select(m => (m.Parameters[index].Type as INamedTypeSymbol)?.DelegateInvokeMethod is { } invoke && at < invoke.Parameters.Length ? invoke.Parameters[at].Type : null)
                .ToList();
            return types.Count == 1 ? types[0] : null;
        }

        /// <summary>
        /// The type a lambda's parameter gets from the delegate the lambda is given to, where the code says it: a call's
        /// argument (every overload agreeing; for a call that doesn't bind yet, Isotope's modifiers of that name, so
        /// <c>.OnPointerPressed((object s, PointerRoutedEventArgs e) =&gt; ...)</c> is PointerPressedEventArgs before the
        /// Reactor names are migrated), or an event's <c>+=</c>. Only an Avalonia type; else null (#174).
        /// </summary>
        ITypeSymbol? LambdaParameterType(SyntaxNodeAnalysisContext ctx, SyntaxNode type)
        {
            // A typed lambda's parameter, or an anonymous method's (delegate (object s, PointerRoutedEventArgs e) { }).
            if (type.Parent is not ParameterSyntax { Parent: ParameterListSyntax { Parent: ParenthesizedLambdaExpressionSyntax or AnonymousMethodExpressionSyntax } list } parameter
                || parameter.Type != type) return null;
            var lambda = list.Parent!;
            var at = list.Parameters.IndexOf(parameter);
            var model = ctx.SemanticModel;
            SyntaxNode outer = lambda;
            while (outer.Parent is ParenthesizedExpressionSyntax p) outer = p;
            var delegates = new List<ITypeSymbol?>();
            switch (outer.Parent)
            {
                case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax inv } args } arg:
                {
                    var index = args.Arguments.IndexOf(arg);
                    var named = arg.NameColon?.Name.Identifier.ValueText;
                    var info = model.GetSymbolInfo(inv, ctx.CancellationToken);
                    var methods = (info.Symbol is IMethodSymbol bound ? [bound] : info.CandidateSymbols.OfType<IMethodSymbol>()).ToList();
                    // As written: a reduced extension method's parameters leave out its receiver.
                    var offset = 0;
                    if (methods.Count == 0 && inv.Expression is MemberAccessExpressionSyntax ma)
                    {
                        // Isotope's modifier of that name, or of the name the rename table gives it (OnPointerCanceled is
                        // OnPointerCaptureLost). Called on its class (ElementExtensions.OnX(el, handler)), the element is an
                        // argument too.
                        var called = ma.Name.Identifier.ValueText;
                        methods = IsotopeModifiers(called);
                        // Only a name with one rename: per-target entries could each give another delegate.
                        if (methods.Count == 0 && _t.Renames.Modifiers.Where(m => m.Applied && m.Reactor == called && m.Avalonia is not null).ToList() is { Count: 1 } renames)
                            methods = IsotopeModifiers(renames[0].Avalonia!);
                        var on = ReceiverName(ma.Expression);
                        offset = methods.Any(m => m.ContainingType.Name == on) ? 0 : 1;
                    }
                    foreach (var m in methods)
                    {
                        var ps = m.Parameters;
                        var p = named is not null ? ps.FirstOrDefault(x => x.Name == named) : index + offset < ps.Length ? ps[index + offset] : null;
                        delegates.Add(p?.Type);
                    }
                    break;
                }
                case AssignmentExpressionSyntax a when (a.IsKind(SyntaxKind.AddAssignmentExpression) || a.IsKind(SyntaxKind.SubtractAssignmentExpression)) && a.Right == outer:
                {
                    // The event on the control: a .Set lambda's parameter is typed by the element's modifier (see
                    // ElementSetterType), as the semantic model can't bind that call while the handler's type is WinUI's.
                    var controls = new List<ITypeSymbol>();
                    string eventName;
                    if (a.Left is MemberAccessExpressionSyntax target)
                    {
                        eventName = target.Name.Identifier.ValueText;
                        var control = ElementSetterType(ctx, target.Expression) ?? model.GetTypeInfo(target.Expression, ctx.CancellationToken).Type;
                        // A control not known yet (the element's Reactor name isn't migrated, or never binds): every
                        // control Isotope's modifier of that name can give, where they agree on the event (a
                        // PointerWheelChanged is every control's).
                        if (control is null or IErrorTypeSymbol) controls.AddRange(SetterControls(ctx, target.Expression));
                        else controls.Add(control);
                    }
                    else if (a.Left is IdentifierNameSyntax own)
                    {
                        // An event of the class itself (a control subclass's PointerWheelChanged += ...).
                        if (model.GetEnclosingSymbol(a.SpanStart, ctx.CancellationToken)?.ContainingType is { } self) controls.Add(self);
                        eventName = own.Identifier.ValueText;
                    }
                    else break;
                    foreach (var control in controls)
                        for (ITypeSymbol? t = control; t is not null; t = t.BaseType)
                            if (t.GetMembers(eventName).OfType<IEventSymbol>().FirstOrDefault() is { } e)
                            {
                                delegates.Add(e.Type);
                                break;
                            }
                    break;
                }
            }
            var types = delegates.Select(d => (d as INamedTypeSymbol)?.DelegateInvokeMethod is { } invoke && at < invoke.Parameters.Length ? invoke.Parameters[at].Type : null).ToList();
            if (types.Count == 0 || types.Any(t => t is null or IErrorTypeSymbol or ITypeParameterSymbol)) return null;
            var first = types[0]!;
            if (types.Any(t => !SymbolEqualityComparer.Default.Equals(t, first))) return null;
            var ns = first.ContainingNamespace?.ToDisplayString() ?? "";
            return ns == "Avalonia" || ns.StartsWith("Avalonia.", StringComparison.Ordinal) ? first : null;
        }

        /// <summary>
        /// The controls a lambda's parameter can be when it is given to a call of Isotope's modifier of that name
        /// (<c>.Set(b =&gt; ...)</c>) that doesn't bind: each overload's delegate's parameter type. Empty for anything else.
        /// </summary>
        List<ITypeSymbol> SetterControls(SyntaxNodeAnalysisContext ctx, ExpressionSyntax receiver)
        {
            // The lambda that declares the parameter, which may be outside a nested one (.Set(b => Post(() => b.E += ...))).
            if (receiver is not IdentifierNameSyntax id
                || id.Ancestors().OfType<LambdaExpressionSyntax>().FirstOrDefault(l => l switch
                    {
                        SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText == id.Identifier.ValueText,
                        ParenthesizedLambdaExpressionSyntax p => p.ParameterList.Parameters.Any(x => x.Identifier.ValueText == id.Identifier.ValueText),
                        _ => false,
                    }) is not { Parent: ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } } args } arg } lambda)
                return [];
            var at = lambda switch
            {
                SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText == id.Identifier.ValueText ? 0 : -1,
                ParenthesizedLambdaExpressionSyntax p => p.ParameterList.Parameters.IndexOf(x => x.Identifier.ValueText == id.Identifier.ValueText && x.Type is null),
                _ => -1,
            };
            if (at < 0) return [];
            var index = args.Arguments.IndexOf(arg) + 1;
            return [.. IsotopeModifiers(ma.Name.Identifier.ValueText)
                .Select(m => index < m.Parameters.Length && (m.Parameters[index].Type as INamedTypeSymbol)?.DelegateInvokeMethod is { } invoke && at < invoke.Parameters.Length ? invoke.Parameters[at].Type : null)
                .OfType<ITypeSymbol>()];
        }

        Dictionary<string, List<IMethodSymbol>>? _isotopeModifiers;

        /// <summary>Isotope's public extension methods of a name, in its namespaces.</summary>
        List<IMethodSymbol> IsotopeModifiers(string name)
        {
            if (_isotopeModifiers is null)
            {
                var all = new Dictionary<string, List<IMethodSymbol>>(StringComparer.Ordinal);
                var pending = new Stack<INamespaceSymbol>([_isotope]);
                while (pending.Count > 0)
                {
                    var ns = pending.Pop();
                    foreach (var child in ns.GetNamespaceMembers()) pending.Push(child);
                    foreach (var type in ns.GetTypeMembers())
                        if (type.MightContainExtensionMethods && type.DeclaredAccessibility == Accessibility.Public)
                            foreach (var m in type.GetMembers().OfType<IMethodSymbol>())
                                if (m.IsExtensionMethod && m.DeclaredAccessibility == Accessibility.Public)
                                {
                                    if (!all.TryGetValue(m.Name, out var list)) all[m.Name] = list = [];
                                    list.Add(m);
                                }
                }
                System.Threading.Interlocked.CompareExchange(ref _isotopeModifiers, all, null);
            }
            return _isotopeModifiers!.TryGetValue(name, out var found) ? found : [];
        }

        /// <summary>
        /// The receiver type of an unresolved modifier chain: past each unresolved call (a.B().C()) to the first receiver
        /// that resolves, or null. A call that binds ends the walk: past it the chain binds again (an app's own method,
        /// overloaded or generic, binds past an unresolved link, the error type converting to its receiver's), and the
        /// bound rules see it. The walk also stops at one of Reactor's methods that returns something else than the record
        /// it is called on (<c>Semantics</c>), since the links after it aren't on that record (#173).
        /// </summary>
        ITypeSymbol? ChainReceiver(SemanticModel model, ExpressionSyntax e, System.Threading.CancellationToken ct)
        {
            for (var depth = 0; depth < 64 && e is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax inner } call; depth++)
            {
                var info = model.GetSymbolInfo(call, ct);
                if (info.Symbol is not null || !info.CandidateSymbols.IsEmpty) return null;
                if (_t.ReactorModifiers.NotChained.Contains(inner.Name.Identifier.ValueText)) return null;
                var t = model.GetTypeInfo(inner.Expression, ct).Type;
                if (t is not null and not IErrorTypeSymbol) return t;
                e = inner.Expression;
            }
            return null;
        }

        /// <summary>`el.HeaderContent(x)` or `el?.HeaderContent(x)`: a modifier the table renamed, or a member Isotope lacks.</summary>
        void InvokedMember(SyntaxNodeAnalysisContext ctx, ExpressionSyntax call, ITypeSymbol receiver, IdentifierNameSyntax name, bool isStatic,
            bool fromChain = false)
        {
            var model = ctx.SemanticModel;
            var text = name.Identifier.ValueText;
            {
                var info = model.GetSymbolInfo(call, ctx.CancellationToken);
                if (info.Symbol is not null || !info.CandidateSymbols.IsEmpty) return;
                if (!isStatic)
                {
                    var modifier = _t.Renames.Modifiers.FirstOrDefault(m => m.Applied && m.Reactor == text && (m.Target is null || IsOrDerivesFrom(receiver, m.Target, _recordAliases)));
                    if (modifier is not null)
                    {
                        var inv = call.Parent as InvocationExpressionSyntax;
                        if (modifier.Avalonia is null) Report(ctx, Rules.NameRemoved, name.GetLocation(), args: ["Modifier", text, modifier.Note ?? ""]);
                        // #172: a handler of another shape (OnLongPress's gesture, OnHolding's event args) is a hand fix.
                        else if (modifier.Shape
                            || (modifier.Conflicts.Length > 0 && (inv is null || !FromFactoryCall(model, inv, ctx.CancellationToken) || ChainCalls(inv).Any(c => Conflicts(modifier, c)))))
                            Report(ctx, Rules.MemberShape, name.GetLocation(), args: [receiver.Name, text, modifier.Note ?? ""]);
                        else if (inv is not null && RewrittenArguments(inv, modifier) is { } arguments)
                        {
                            // The name and its arguments in one edit (#142): Reactor's default written out, or a named
                            // argument's name dropped.
                            var span = TextSpan.FromBounds(name.SpanStart, inv.ArgumentList.Span.End);
                            Report(ctx, Rules.NameRenamed, Location.Create(name.SyntaxTree, span), replace: modifier.Avalonia + arguments,
                                args: ["Modifier", text, modifier.Avalonia]);
                        }
                        else Report(ctx, Rules.NameRenamed, name.GetLocation(), replace: modifier.Avalonia, args: ["Modifier", text, modifier.Avalonia]);
                        return;
                    }
                }
                if (fromChain)
                {
                    // #173: past an unresolved link nothing binds, so the compiler reports only the first. A Reactor
                    // modifier for the element with nothing of its name in scope is Isotope's gap too; any other name
                    // may be the app's own method, so it is left to the compiler.
                    if (!isStatic && MissingReactorModifier(model, receiver, name))
                        Report(ctx, Rules.NoIsotopeMember, name.GetLocation(), args: [receiver.Name, text, Rules.FoundByName]);
                    return;
                }
                if (receiver.Name is "IsotopeApp" && text is "Run" or "OpenWindow") return; // Invocation's
                if (receiver.Name is "Factories" && IsFactoryEntry(text)) return; // Invocation's
                if (IsIsotope(receiver)) Report(ctx, Rules.NoIsotopeMember, name.GetLocation(), args: [receiver.Name, text, HookTail(receiver, text)]);
            }
        }

        /// <summary>
        /// Whether a link past an unresolved one is a Reactor modifier Isotope lacks: a name of Reactor's modifier table for
        /// the chain's element (<paramref name="receiver"/>, the last receiver that resolves; see <see cref="ChainReceiver"/>),
        /// with nothing of that name in scope for it that can be called, Isotope's or the app's own: a method, or a property
        /// or field of a delegate type. A property of the record by that name (with no modifier) doesn't take the call.
        /// </summary>
        bool MissingReactorModifier(SemanticModel model, ITypeSymbol receiver, IdentifierNameSyntax name)
        {
            var text = name.Identifier.ValueText;
            if (!_t.ReactorModifiers.Targets.TryGetValue(text, out var targets)
                || !targets.Any(t => t == "Element" || IsOrDerivesFrom(receiver, t, _recordAliases))) return false;
            return !model.LookupSymbols(name.SpanStart, receiver, text, includeReducedExtensionMethods: true).Any(s => s switch
            {
                IMethodSymbol => true,
                IPropertySymbol p => p.Type.TypeKind == TypeKind.Delegate,
                IFieldSymbol f => f.Type.TypeKind == TypeKind.Delegate,
                _ => false,
            });
        }

        /// <summary>Whether another member of the initializer is, or becomes, <paramref name="target"/> too.</summary>
        bool Merged(ITypeSymbol type, string member, string target, List<string>? siblings) =>
            siblings is not null && siblings.Any(s => s != member &&
                (s == target || (FindMember(type, s, out _) is { } other && other.SingleAvalonia == target)));

        void MemberUse(SyntaxNodeAnalysisContext ctx, ITypeSymbol type, IdentifierNameSyntax name, ExpressionSyntax? value,
            List<string>? siblings = null)
        {
            var model = ctx.SemanticModel;
            var member = name.Identifier.ValueText;
            var info = model.GetSymbolInfo(name, ctx.CancellationToken);
            var entry = FindMember(type, member, out var record);
            if (entry is not null)
            {
                if (entry.Kind == "kept") return;
                if (entry.Kind == "removed")
                {
                    // No counterpart (IsTextSelectionEnabled, #65): say what to do instead.
                    if (info.Symbol is null) Report(ctx, Rules.NameRemoved, name.GetLocation(), args: ["Member", record + "." + member, entry.Note ?? ""]);
                    return;
                }
                var target = entry.SingleAvalonia;
                if (target == member)
                {
                    // Retyped: flag it only where the value no longer fits, and rewrite a WinUI symbol name (#150), unless
                    // another member of the initializer becomes this one (Reactor's IconElement, which upstream draws
                    // instead): then both are a hand fix.
                    if (info.Symbol is IPropertySymbol p && value is not null && !Converts(model, value, p.Type)
                        && !RewrittenSymbolIcon(model, value)
                        && (Merged(type, member, member, siblings) || !SymbolIcon(ctx, record, member, value)))
                        Report(ctx, Rules.MemberShape, name.GetLocation(), args: [record, member, entry.Note ?? ""]);
                    return;
                }
                if (info.Symbol is not null) return;
                // Two members of one initializer becoming one (Label and ContentElement are Content): merge them by hand.
                if (target is not null && Merged(type, member, target, siblings))
                {
                    Report(ctx, Rules.MemberShape, name.GetLocation(), args: [record, member, "it and another member here are both " + target + " in Isotope: keep one."]);
                    return;
                }
                if (entry.Kind == "rename" && target is not null)
                {
                    Report(ctx, Rules.MemberRenamed, name.GetLocation(), replace: target, args: [record, member, target]);
                    return;
                }
                // A shape change is a rename where the value fits the new member (Label and ContentElement are Content).
                if (target is not null && value is not null && FindProperty(type, target) is { } property && Converts(model, value, property.Type))
                {
                    Report(ctx, Rules.MemberRenamed, name.GetLocation(), replace: target, args: [record, member, target]);
                    return;
                }
                Report(ctx, Rules.MemberShape, name.GetLocation(), args: [record, member, entry.Note ?? ""]);
                return;
            }
            if (info.Symbol is not null || !info.CandidateSymbols.IsEmpty) return;
            if (IsIsotope(type)) Report(ctx, Rules.NoIsotopeMember, name.GetLocation(), args: [type.Name, member, ""]);
        }

        // ── invocations: factories, named arguments, hosting ─────────────────────────────────────────────

        public void Invocation(SyntaxNodeAnalysisContext ctx)
        {
            var inv = (InvocationExpressionSyntax)ctx.Node;
            var model = ctx.SemanticModel;
            switch (inv.Expression)
            {
                case SimpleNameSyntax simple:
                {
                    var info = model.GetSymbolInfo(inv, ctx.CancellationToken);
                    var name = simple.Identifier.ValueText;
                    var location = simple.Identifier.GetLocation();
                    // A Reactor hook a class component calls on itself (UseIntl()), which Isotope's Component lacks (#191):
                    // in an instance member of a class derived from it.
                    if (info.Symbol is null && info.CandidateSymbols.IsEmpty && _t.ReactorApi.HookNotes.ContainsKey(name) && !IsFactoryEntry(name)
                        && Unbound(model, simple) && EnclosingMember(model.GetEnclosingSymbol(inv.SpanStart, ctx.CancellationToken)) is { IsStatic: false } member
                        && IsHookOwner(member.ContainingType))
                    {
                        Report(ctx, Rules.NoIsotopeMember, location, args: ["Component", name, _t.ReactorApi.HookNote(name)]);
                        return;
                    }
                    // A call that names only a type is a factory Isotope lacks under that name: with `using System;`,
                    // Reactor's Progress(0.5) names System.Progress<T> once the project is Isotope's (#46).
                    if (info.Symbol is null && (info.CandidateSymbols.IsEmpty && Unbound(model, simple) || NamesOnlyTypes(model, simple, info, ctx.CancellationToken)))
                    {
                        FactoryCall(ctx, name, location, inv);
                        return;
                    }
                    if (info.Symbol is null) NamedArguments(ctx, inv, name, info.CandidateSymbols);
                    return;
                }
                case MemberAccessExpressionSyntax ma:
                {
                    var name = ma.Name.Identifier.ValueText;
                    var receiver = ReceiverName(ma.Expression);
                    var info = model.GetSymbolInfo(inv, ctx.CancellationToken);
                    if (receiver == "Factories" && info.Symbol is null && info.CandidateSymbols.IsEmpty
                        && model.GetSymbolInfo(ma.Expression, ctx.CancellationToken).Symbol is INamedTypeSymbol factories && IsIsotope(factories))
                        FactoryCall(ctx, name, ma.Name.Identifier.GetLocation(), inv);
                    else if (receiver == "Factories" && info.Symbol is null) NamedArguments(ctx, inv, name, info.CandidateSymbols);
                    // Reactor's name before the type rename's fix, Isotope's after it (#161).
                    else if (receiver is "ReactorApp" or "IsotopeApp") Hosting(ctx, inv, receiver, name, info);
                    else if (receiver == "Application" && name == "Start" && info.Symbol is null)
                        Report(ctx, Rules.Startup, inv.GetLocation(), args: ["Application.Start (WinUI startup)", ""]);
                    return;
                }
            }
        }

        /// <summary>An unbound factory call: a factory the table renamed or removed, or a control Isotope lacks.</summary>
        void FactoryCall(SyntaxNodeAnalysisContext ctx, string name, Location location, InvocationExpressionSyntax inv)
        {
            if (name == "SymbolIcon" && SymbolIconCall(ctx, inv)) return;
            var arguments = inv.ArgumentList.Arguments.Count;
            var factory = _t.Renames.Factories.FirstOrDefault(f => f.Applied && f.Reactor == name && (f.Arguments is null || f.Arguments == arguments));
            if (factory is not null)
            {
                if (factory.Avalonia is null) Report(ctx, Rules.NameRemoved, location, args: ["Factory", name, factory.Note ?? ""]);
                else if (factory.With is { } with)
                {
                    // The whole call, renamed and given the initializer, in one edit: an edit inside it waits for the next
                    // run of the fix, so the parentheses can't be split.
                    var text = inv.ToString();
                    var at = location.SourceSpan.Start - inv.SpanStart;
                    var renamed = text.Substring(0, at) + factory.Avalonia + text.Substring(at + name.Length);
                    Report(ctx, Rules.NameRenamed, inv.GetLocation(), replace: "(" + renamed + " with { " + with + " })",
                        args: ["Factory", name, factory.Avalonia]);
                }
                else Report(ctx, Rules.NameRenamed, location, replace: factory.Avalonia, args: ["Factory", name, factory.Avalonia]);
            }
            else if (_t.Controls.Factories.TryGetValue(name, out var control))
                Report(ctx, control.WinUIOnly ? Rules.WinUIOnlyControl : Rules.ControlNotPorted, location, args: [name, control.Alternative ?? ""]);
            else if (_t.Renames.Factories.Where(f => f.Applied && f.Reactor == name && f.Avalonia is not null && f.Arguments is not null).ToList() is { Count: > 0 } byCount)
            {
                // Entries for other argument counts only (#142): say this count has none, and what each count becomes.
                var counts = string.Join("; ", byCount.Select(f => $"{Count(f.Arguments!.Value)} it is {f.Avalonia}"));
                Report(ctx, Rules.MemberShape, location, args: ["Factories", name, $"{Count(arguments)} it has no counterpart; {counts}"]);
            }
        }

        /// <summary>
        /// A renamed modifier's argument list, when it must change: null when it can stay as it is. Only for an entry with
        /// an <c>argument</c> (Reactor's one parameter, with a default): its call's one named argument loses the name.
        /// </summary>
        static string? RewrittenArguments(InvocationExpressionSyntax inv, NameEntry modifier)
        {
            if (modifier.Argument is not { } argument) return null;
            var args = inv.ArgumentList.Arguments;
            if (args.Count == 0) return "(" + argument + ")";
            if (args.Count == 1 && args[0].NameColon is not null) return "(" + args[0].Expression + ")";
            return null;
        }

        /// <summary>Whether a call in the chain is one of the entry's conflicts, under its Reactor name or the one it is renamed to.</summary>
        bool Conflicts(NameEntry modifier, string call) =>
            modifier.Conflicts.Contains(call)
            || _t.Renames.Modifiers.Any(m => m.Applied && m.Reactor == call && m.Avalonia is { } to && modifier.Conflicts.Contains(to));

        /// <summary>
        /// Whether the chain an invocation is in starts at one of Isotope's factories (<c>ProgressBar(...)</c>), so every
        /// modifier on the element is in sight; a local, a parameter, an app's own method, a <c>?.</c> call or a
        /// parenthesised part could hold one that isn't (#142: a ring's IsVisible set on a variable).
        /// </summary>
        bool FromFactoryCall(SemanticModel model, InvocationExpressionSyntax inv, System.Threading.CancellationToken ct)
        {
            ExpressionSyntax e = inv;
            while (e is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax inner } }) e = inner;
            return e is InvocationExpressionSyntax root && root != inv
                && model.GetSymbolInfo(root, ct).Symbol is IMethodSymbol { ContainingType: { Name: "Factories" } factories } && IsIsotope(factories);
        }

        /// <summary>The names of the calls in the fluent chain an invocation is part of: those it is called on, and after it.</summary>
        static IEnumerable<string> ChainCalls(InvocationExpressionSyntax inv)
        {
            // Down: a.B().C() from C, through B to a.
            for (ExpressionSyntax? e = inv; e is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } call; e = ma.Expression)
                if (call != inv) yield return ma.Name.Identifier.ValueText;
            // Up: from B, the calls made on its result.
            for (SyntaxNode node = inv; node.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax outer } ma && ma.Expression == node; node = outer)
                yield return ma.Name.Identifier.ValueText;
        }

        // As the MCP lookup words it.
        static string Count(int n) => n switch { 0 => "with no argument", 1 => "with 1 argument", _ => $"with {n} arguments" };

        bool IsFactoryEntry(string name) =>
            _t.Controls.Factories.ContainsKey(name) || _t.Renames.Factories.Any(f => f.Applied && f.Reactor == name);

        void NamedArguments(SyntaxNodeAnalysisContext ctx, InvocationExpressionSyntax inv, string factory, ImmutableArray<ISymbol> candidates)
        {
            var methods = candidates.OfType<IMethodSymbol>().ToList();
            if (methods.Count == 0 || !methods.Any(m => m.ContainingType?.Name == "Factories" && IsIsotope(m.ContainingType))) return;
            // Every Reactor factory this one replaced: ProgressBar is Progress's and ProgressRing(value)'s (#142).
            var reactorFactories = _t.Renames.Factories.Where(f => f.Applied && f.Avalonia == factory).Select(f => f.Reactor).ToList();
            var named = inv.ArgumentList.Arguments.Where(a => a.NameColon is not null).Select(a => a.NameColon!.Name.Identifier.ValueText).ToList();
            foreach (var arg in inv.ArgumentList.Arguments)
            {
                if (arg.NameColon is null) continue;
                var parameter = arg.NameColon.Name.Identifier.ValueText;
                if (methods.Any(m => m.Parameters.Any(p => p.Name == parameter))) continue;
                var entry = _t.Renames.Parameters.FirstOrDefault(p => (p.Factory == factory || reactorFactories.Contains(p.Factory)) && p.Reactor == parameter);
                if (entry is null) continue;
                if (entry.Avalonia is null)
                    Report(ctx, Rules.NameRemoved, arg.GetLocation(), args: ["Parameter", factory + "(" + parameter + ": …)", entry.Note ?? ""]);
                // A target already named here would be named twice: leave it to the compiler's error.
                else if (!named.Contains(entry.Avalonia))
                    Report(ctx, Rules.ParameterRenamed, arg.NameColon.Name.GetLocation(), replace: entry.Avalonia, args: [factory, parameter, entry.Avalonia]);
            }
            // A positional argument for a parameter with no counterpart, where no overload takes that many (#68). By index: a
            // named argument before it stands in its own position (C# 7.2), so the index is still the position.
            var arguments = inv.ArgumentList.Arguments;
            foreach (var gone in _t.Renames.Parameters.Where(p => p.Avalonia is null && p.Position is not null && (p.Factory == factory || reactorFactories.Contains(p.Factory))))
            {
                var at = gone.Position!.Value;
                if (at < arguments.Count && arguments[at].NameColon is null && methods.All(m => m.Parameters.Length <= at && !m.Parameters.Any(p => p.IsParams)))
                    Report(ctx, Rules.NameRemoved, arguments[at].GetLocation(), args: ["Parameter", factory + "(" + gone.Reactor + ": …)", gone.Note ?? ""]);
            }
            // #91: Reactor's Icon(string symbol) names a WinUI symbol, which Isotope has no font for: what to use instead is
            // the Symbol type's note.
            if (factory == "Icon" && arguments.Count == 1 && arguments[0].NameColon is null
                && ctx.SemanticModel.GetTypeInfo(arguments[0].Expression, ctx.CancellationToken).Type?.SpecialType == SpecialType.System_String
                && _t.WinUI.ByFullName.TryGetValue("Microsoft.UI.Xaml.Controls.Symbol", out var symbol))
                Report(ctx, Rules.NameRemoved, arguments[0].GetLocation(), args: ["Factory", "Icon(string symbol)", symbol.Note ?? ""]);
            RetypedArguments(ctx, arguments, methods);
        }

        /// <summary>
        /// An argument for a factory or record constructor parameter whose record member was retyped (a <c>shape</c> entry
        /// that keeps the name) where the value no longer fits, as for the member in an initializer: Reactor's
        /// <c>AppBarButton(label, onClick, "Add")</c>, a WinUI symbol name, where Isotope's <c>CommandBarButton</c> takes
        /// IconData (#147). The parameter is found by name or position in each overload, and an overload that takes the
        /// value means the call fails for another reason. Only a parameter of the member's own type tells: a factory's
        /// parameter of another type (CheckBox's Action&lt;bool&gt; for the record's Action&lt;bool?&gt;) isn't the retyped member. Only a value whose type is known is judged: a lambda, or a value
        /// built from a Reactor name not migrated yet, could fail to convert for another reason.
        /// </summary>
        void RetypedArguments(SyntaxNodeAnalysisContext ctx, SeparatedSyntaxList<ArgumentSyntax> arguments, List<IMethodSymbol> methods)
        {
            for (var i = 0; i < arguments.Count; i++)
            {
                var arg = arguments[i];
                if (ctx.SemanticModel.GetTypeInfo(arg.Expression, ctx.CancellationToken).Type is null or IErrorTypeSymbol) continue;
                var name = arg.NameColon?.Name.Identifier.ValueText;
                (string Record, string Member, MemberEntry Entry)? retyped = null;
                var fits = false;
                foreach (var m in methods)
                {
                    var p = name is null ? (i < m.Parameters.Length ? m.Parameters[i] : null) : m.Parameters.FirstOrDefault(x => x.Name == name);
                    if (p is null || p.IsParams) continue;
                    if (Converts(ctx.SemanticModel, arg.Expression, p.Type))
                    {
                        fits = true;
                        break;
                    }
                    var member = char.ToUpperInvariant(p.Name[0]) + p.Name.Substring(1);
                    var record = m.MethodKind == MethodKind.Constructor ? m.ContainingType : m.ReturnType;
                    if (FindMember(record, member, out var recordName) is { Kind: "shape" } entry && entry.SingleAvalonia == member
                        && FindProperty(record, member) is { } property && SymbolEqualityComparer.Default.Equals(property.Type, p.Type))
                        retyped ??= (recordName, member, entry);
                }
                if (retyped is { } r && !fits && !SymbolIcon(ctx, r.Record, r.Member, arg.Expression))
                    Report(ctx, Rules.MemberShape, arg.GetLocation(), args: [r.Record, r.Member, r.Entry.Note ?? ""]);
            }
        }

        /// <summary>
        /// An icon string for a member that took a WinUI symbol name (Reactor's <c>AppBarButtonData.Icon</c>), where
        /// Isotope's takes IconData: a string literal whose glyph is exact (<see cref="Glyph"/>: a symbol's name, #150, or
        /// a glyph already, #158) becomes <c>FontIcon("\uE710")</c>, in WinUI's own icon fonts (the factory's default).
        /// Anything else is left to the caller's hand fix: an unknown name, a variable, an interpolated string, a number
        /// (which upstream would also parse).
        /// </summary>
        bool SymbolIcon(SyntaxNodeAnalysisContext ctx, string record, string member, ExpressionSyntax value)
        {
            if (!_t.Symbols.Members.Contains(record + "." + member)) return false;
            if (value is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression)) return false;
            if (Glyph(literal.Token.ValueText, out var symbol) is not { } glyph) return false;
            var replacement = FontIconFactory(ctx.SemanticModel, literal) + "(\"" + glyph + "\")";
            ReportGlyph(ctx, literal.GetLocation(), literal, symbol, replacement);
            return true;
        }

        /// <summary>
        /// Reactor's <c>SymbolIcon(symbol)</c> (#158), IconData that upstream draws as it draws an item's icon string (its
        /// <c>ResolveIconString</c>): a string literal whose glyph is exact (<see cref="Glyph"/>), or a member of WinUI's
        /// Symbol enum (<c>SymbolIcon(Symbol.Add)</c>, which Reactor's factory doesn't take but its <c>Icon(Symbol)</c>
        /// does), becomes <c>FontIcon("\uE710")</c> where it is given as IconData (<see cref="GivenAsIconData"/>). Anything
        /// else is left to ISOMIG011.
        /// </summary>
        bool SymbolIconCall(SyntaxNodeAnalysisContext ctx, InvocationExpressionSyntax inv)
        {
            var model = ctx.SemanticModel;
            if (SymbolIconGlyph(model, inv, out var symbol) is not { } glyph) return false;
            // Factories.SymbolIcon(...) keeps its receiver where it is Isotope's Factories.
            var (span, factory) = inv.Expression is MemberAccessExpressionSyntax ma && IsIsotopeFactories(model, ma.Expression)
                ? (TextSpan.FromBounds(ma.Name.SpanStart, inv.Span.End), "FontIcon")
                : (inv.Span, FontIconFactory(model, inv));
            ReportGlyph(ctx, Location.Create(inv.SyntaxTree, span), inv, symbol, factory + "(\"" + glyph + "\")");
            return true;
        }

        /// <summary>The glyph, as escapes, of a SymbolIcon call the rewrite takes (<see cref="SymbolIconCall"/>), else null.</summary>
        string? SymbolIconGlyph(SemanticModel model, InvocationExpressionSyntax inv, out SymbolTable.Symbol? symbol)
        {
            symbol = null;
            var args = inv.ArgumentList.Arguments;
            if (args.Count != 1 || (args[0].NameColon is { } named && named.Name.Identifier.ValueText != "symbol")) return null;
            if (!GivenAsIconData(model, inv)) return null;
            return GlyphOf(model, args[0].Expression, out symbol);
        }

        /// <summary>
        /// The glyph, as escapes, of Reactor's <c>new SymbolIconData("Add")</c> the rewrite takes (#194), as for the
        /// <c>SymbolIcon("Add")</c> call that builds it: the record unbound (Isotope has no SymbolIconData), one argument
        /// (positional, or named Symbol), no initializer, given as IconData; else null.
        /// </summary>
        string? SymbolIconDataGlyph(SemanticModel model, ObjectCreationExpressionSyntax creation, out SymbolTable.Symbol? symbol)
        {
            symbol = null;
            var name = creation.Type switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                QualifiedNameSyntax q => q.Right.Identifier.ValueText,
                _ => null,
            };
            if (name != "SymbolIconData" || creation.Initializer is not null || creation.ArgumentList is not { } list) return null;
            if (model.GetTypeInfo(creation.Type).Type is not (null or IErrorTypeSymbol)) return null;
            var args = list.Arguments;
            if (args.Count != 1 || (args[0].NameColon is { } named && named.Name.Identifier.ValueText != "Symbol")) return null;
            if (!GivenAsIconData(model, creation)) return null;
            return GlyphOf(model, args[0].Expression, out symbol);
        }

        /// <summary>A symbol's glyph given as a string literal (a name, or a glyph already) or as WinUI's Symbol enum.</summary>
        string? GlyphOf(SemanticModel model, ExpressionSyntax value, out SymbolTable.Symbol? symbol)
        {
            symbol = null;
            if (value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
                return Glyph(literal.Token.ValueText, out symbol);
            return (symbol = EnumSymbol(model, value)) is null ? null : "\\u" + symbol.Glyph;
        }

        /// <summary>
        /// Whether a value is a SymbolIcon call that ISOMIG017 rewrites (an unbound <c>SymbolIcon(...)</c> or Isotope's
        /// <c>Factories.SymbolIcon(...)</c>, as Invocation reaches it), so the member it is given to isn't reported too.
        /// </summary>
        bool RewrittenSymbolIcon(SemanticModel model, ExpressionSyntax value) =>
            value is ObjectCreationExpressionSyntax creation ? SymbolIconDataGlyph(model, creation, out _) is not null :
            value is InvocationExpressionSyntax inv
            && inv.Expression switch
            {
                IdentifierNameSyntax { Identifier.ValueText: "SymbolIcon" } => true,
                MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SymbolIcon" } ma => IsIsotopeFactories(model, ma.Expression),
                _ => false,
            }
            && model.GetSymbolInfo(inv) is { Symbol: null, CandidateSymbols.IsEmpty: true }
            && SymbolIconGlyph(model, inv, out _) is not null;

        static bool IsIsotopeFactories(SemanticModel model, ExpressionSyntax receiver) =>
            model.GetSymbolInfo(receiver).Symbol is INamedTypeSymbol { Name: "Factories" } factories && IsIsotope(factories);

        /// <summary>
        /// Whether a value is given where the code says Isotope's IconData goes, so a FontIcon fits it there: a property or
        /// field assigned (in an initializer, a <c>with</c> or an assignment), a parameter it is passed to (by some
        /// overload), a variable or property declared with that type, or a method's, local function's or property's return
        /// (#158). Anywhere else (a <c>var</c> local, a lambda, a conditional, a collection, a member read from it) it could
        /// be used as Reactor's SymbolIconData, so it is left to the hand fix. Reactor's types bind only once the
        /// namespaces are migrated, so the rewrite comes in a later run of the fix.
        /// </summary>
        static bool GivenAsIconData(SemanticModel model, ExpressionSyntax value)
        {
            SyntaxNode node = value;
            while (node.Parent is ParenthesizedExpressionSyntax p) node = p;
            switch (node.Parent)
            {
                case AssignmentExpressionSyntax a when a.Right == node && a.IsKind(SyntaxKind.SimpleAssignmentExpression):
                    return model.GetSymbolInfo(a.Left).Symbol switch
                    {
                        IPropertySymbol property => IsIconData(property.Type),
                        IFieldSymbol field => IsIconData(field.Type),
                        ILocalSymbol local => IsIconData(local.Type),
                        IParameterSymbol parameter => IsIconData(parameter.Type),
                        _ => false,
                    };
                case ArgumentSyntax arg when arg.Parent is ArgumentListSyntax { Parent: { } call } list:
                {
                    var info = model.GetSymbolInfo(call);
                    var methods = (info.Symbol is { } bound ? ImmutableArray.Create(bound) : info.CandidateSymbols).OfType<IMethodSymbol>();
                    var at = list.Arguments.IndexOf(arg);
                    var name = arg.NameColon?.Name.Identifier.ValueText;
                    // Every overload that has the parameter takes IconData there: else the FontIcon could pick another overload.
                    var parameters = methods.Select(m => name is null ? (at < m.Parameters.Length ? m.Parameters[at] : null) : m.Parameters.FirstOrDefault(x => x.Name == name))
                        .Where(x => x is not null).ToList();
                    return parameters.Count > 0 && parameters.All(x => !x!.IsParams && IsIconData(x.Type));
                }
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax d } }:
                    // `var` takes the call's type, which Isotope doesn't have.
                    return IsIconData(model.GetTypeInfo(d.Type).Type);
                case EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property }:
                    return IsIconData(model.GetTypeInfo(property.Type).Type);
                case ArrowExpressionClauseSyntax arrow:
                    return IsIconData(ReturnType(model, arrow.Parent is AccessorDeclarationSyntax accessor ? Getter(accessor) : arrow.Parent));
                case ReturnStatementSyntax ret:
                {
                    // The nearest function: a lambda's return type isn't written, so it is left alone.
                    var function = ret.Ancestors().FirstOrDefault(n => n is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax
                        or AnonymousFunctionExpressionSyntax or AccessorDeclarationSyntax);
                    return IsIconData(ReturnType(model, function is AccessorDeclarationSyntax get ? Getter(get) : function));
                }
                default:
                    return false;
            }
        }

        /// <summary>A get accessor's property or indexer; null for a set, init, add or remove accessor, which returns nothing.</summary>
        static SyntaxNode? Getter(AccessorDeclarationSyntax accessor) =>
            accessor.IsKind(SyntaxKind.GetAccessorDeclaration) ? accessor.Parent?.Parent : null;

        /// <summary>The declared type a method, local function, property or indexer returns.</summary>
        static ITypeSymbol? ReturnType(SemanticModel model, SyntaxNode? member) => member switch
        {
            MethodDeclarationSyntax m => model.GetTypeInfo(m.ReturnType).Type,
            LocalFunctionStatementSyntax f => model.GetTypeInfo(f.ReturnType).Type,
            BasePropertyDeclarationSyntax p => model.GetTypeInfo(p.Type).Type,
            _ => null,
        };

        static bool IsIconData(ITypeSymbol? type) => type is { Name: "IconData" } && IsIsotope(type);

        /// <summary>WinUI's <c>Symbol.Add</c> (or <c>Microsoft.UI.Xaml.Controls.Symbol.Add</c>), unbound, as the project no
        /// longer references WinUI: the table's symbol of that name, in the enum's own case.</summary>
        SymbolTable.Symbol? EnumSymbol(SemanticModel model, ExpressionSyntax value)
        {
            if (value is not MemberAccessExpressionSyntax { Name: IdentifierNameSyntax name } ma || !ma.IsKind(SyntaxKind.SimpleMemberAccessExpression)) return null;
            var type = string.Concat(ma.Expression.ToString().Where(c => !char.IsWhiteSpace(c)));
            if (type.StartsWith("global::", StringComparison.Ordinal)) type = type.Substring("global::".Length);
            if (type is not ("Symbol" or "Microsoft.UI.Xaml.Controls.Symbol") || !Unbound(model, ma.Expression)) return null;
            return _t.Symbols.ByName.TryGetValue(name.Identifier.ValueText, out var symbol) && symbol.Name == name.Identifier.ValueText ? symbol : null;
        }

        /// <summary>
        /// The glyph an icon string draws in WinUI's symbol fonts, as C# escapes, where it is exact: a symbol's name, matched
        /// as upstream's <c>Enum.TryParse(..., ignoreCase: true)</c> reads it (without regard to case or the white space
        /// around it), is the table's glyph (#150); a string of private-use characters, a glyph already (<c>"\uE710"</c>),
        /// is itself, as upstream's <c>ResolveIconString</c> draws any other string as a glyph in the same fonts (#158).
        /// Null for anything else: an unknown name, a number (which <c>Enum.TryParse</c> reads as a value), an empty
        /// string (no icon), other text.
        /// </summary>
        string? Glyph(string value, out SymbolTable.Symbol? symbol)
        {
            if (_t.Symbols.ByName.TryGetValue(value.Trim(), out var named))
            {
                symbol = named;
                return "\\u" + named.Glyph;
            }
            symbol = null;
            return AllPrivateUse(value) ? EscapePrivateUse(value) : null;
        }

        static void ReportGlyph(SyntaxNodeAnalysisContext ctx, Location location, SyntaxNode written, SymbolTable.Symbol? symbol, string replacement) =>
            Report(ctx, Rules.SymbolIcon, location, replace: replacement, args: [
                EscapePrivateUse(written.ToString()),
                symbol is null ? "is a glyph of" : "names WinUI's " + symbol.Name + " symbol, a glyph of",
                replacement]);

        /// <summary>The Basic Multilingual Plane's private use area, where the Segoe icon fonts put their glyphs.</summary>
        static bool IsPrivateUse(char c) => c >= '\uE000' && c <= '\uF8FF';

        /// <summary>A private-use code point of planes 15 and 16 (U+F0000 and up), as a surrogate pair at <paramref name="i"/>.</summary>
        static bool IsSupplementaryPrivateUse(string text, int i) =>
            i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]) && char.ConvertToUtf32(text[i], text[i + 1]) >= 0xF0000;

        /// <summary>Whether text is one or more private-use characters and nothing else.</summary>
        static bool AllPrivateUse(string text)
        {
            for (var i = 0; i < text.Length; i++)
            {
                if (IsPrivateUse(text[i])) continue;
                if (!IsSupplementaryPrivateUse(text, i)) return false;
                i++;
            }
            return text.Length > 0;
        }

        /// <summary>Text with each private-use character as its C# escape (<c>\uE710</c>, <c>\U000F0001</c>), so a glyph is never
        /// written raw.</summary>
        static string EscapePrivateUse(string text)
        {
            var result = new System.Text.StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                if (IsPrivateUse(text[i])) result.Append("\\u").Append(((int)text[i]).ToString("X4"));
                else if (IsSupplementaryPrivateUse(text, i))
                {
                    result.Append("\\U").Append(char.ConvertToUtf32(text[i], text[i + 1]).ToString("X8"));
                    i++;
                }
                else result.Append(text[i]);
            }
            return result.ToString();
        }

        /// <summary>How Isotope's FontIcon factory is named at a node: by its name where a call by that name binds to it
        /// there (a <c>using static Isotope.UI.Factories;</c>), else in full.</summary>
        static string FontIconFactory(SemanticModel model, SyntaxNode at)
        {
            var call = SyntaxFactory.ParseExpression("FontIcon(\"x\")");
            var bound = model.GetSpeculativeSymbolInfo(at.SpanStart, call, SpeculativeBindingOption.BindAsExpression).Symbol;
            return bound is IMethodSymbol { ContainingType: { Name: "Factories" } factories } && IsIsotope(factories)
                ? "FontIcon"
                : "global::Isotope.UI.Factories.FontIcon";
        }

        void Hosting(SyntaxNodeAnalysisContext ctx, InvocationExpressionSyntax inv, string app, string name, SymbolInfo info)
        {
            if (name == "OpenWindow" && info.Symbol is null)
            {
                Report(ctx, Rules.Startup, inv.GetLocation(), args: [app + ".OpenWindow (another window)", "; another window opens with IsotopeApp.OpenWindow(title, root), which has no WindowSpec yet"]);
                return;
            }
            if (name != "Run") return;
            var args = inv.ArgumentList.Arguments;
            if (info.Symbol is null && args.Count > 0)
            {
                var first = args[0].Expression;
                if ((first is SimpleLambdaExpressionSyntax || first is ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 }) && args.Count == 1)
                {
                    Report(ctx, Rules.Startup, inv.GetLocation(), args: [app + ".Run(startup) (several windows)", "; Run opens the first window, and IsotopeApp.OpenWindow(title, root) the others"]);
                    return;
                }
                if (first is BaseObjectCreationExpressionSyntax creation && (creation is ImplicitObjectCreationExpressionSyntax || ReceiverName(((ObjectCreationExpressionSyntax)creation).Type) == "WindowSpec"))
                {
                    Report(ctx, Rules.Startup, inv.GetLocation(), args: [app + ".Run(WindowSpec)", "; Isotope has no WindowSpec yet"]);
                    return;
                }
            }
            foreach (var arg in args)
            {
                if (arg.Expression is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax fromPath } call) continue;
                if (fromPath.Name.Identifier.ValueText != "FromPath" || ReceiverName(fromPath.Expression) != "WindowIcon" || call.ArgumentList.Arguments.Count != 1) continue;
                if (arg.NameColon is not null && arg.NameColon.Name.Identifier.ValueText != "icon") continue;
                var replacement = "() => new Avalonia.Controls.WindowIcon(" + call.ArgumentList.Arguments[0].Expression.ToString() + ")";
                Report(ctx, Rules.WindowIcon, call.GetLocation(), replace: replacement, args: [call.ToString(), replacement]);
            }
        }

        public void ClassDeclaration(SyntaxNodeAnalysisContext ctx)
        {
            var c = (ClassDeclarationSyntax)ctx.Node;
            if (c.BaseList is null || !c.BaseList.Types.Any(t => ReceiverName(t.Type) == "Application")) return;
            if (!c.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == "OnLaunched" && m.Modifiers.Any(SyntaxKind.OverrideKeyword))) return;
            Report(ctx, Rules.Startup, c.Identifier.GetLocation(), args: ["WinUI Application '" + c.Identifier.ValueText + "' with OnLaunched", ""]);
        }

        // WinUI classes that are structs in Avalonia: Reactor code checks them for null (#218).
        static readonly string[] StructsInAvalonia = ["Avalonia.Input.PointerPoint", "Avalonia.Input.PointerPointProperties"];

        /// <summary>
        /// A null check on a value of one of <see cref="StructsInAvalonia"/>: <c>c ? null : e.GetCurrentPoint(x)</c>,
        /// <c>p is null</c>, <c>p == null</c>, <c>p?.Properties</c> or <c>p ?? q</c>. Each is a compile error in Avalonia,
        /// which doesn't say why (#218).
        /// </summary>
        public void NullCheck(SyntaxNodeAnalysisContext ctx)
        {
            var model = ctx.SemanticModel;
            switch (ctx.Node)
            {
                // Only a conditional with no type: one target-typed to the nullable struct (PointerPoint? p = c ? null : q) compiles.
                case ConditionalExpressionSyntax c when (IsNull(c.WhenTrue) || IsNull(c.WhenFalse))
                                                        && model.GetTypeInfo(c) is { Type: null or IErrorTypeSymbol } info
                                                        && info.ConvertedType is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }:
                    if (StructName(model, IsNull(c.WhenTrue) ? c.WhenFalse : c.WhenTrue) is { } inBranch)
                        ReportNullCheck(ctx, c, inBranch, "a conditional with a null branch can't hold it (CS0173), so the branch and the null check after it can go");
                    break;
                case IsPatternExpressionSyntax p when NullPattern(p.Pattern):
                    if (StructName(model, p.Expression) is { } tested) ReportNullCheck(ctx, p, tested, "the check can go");
                    break;
                case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.CoalesceExpression):
                    if (StructName(model, b.Left) is { } coalesced) ReportNullCheck(ctx, b, coalesced, "'??' never takes its right side, so it can go");
                    break;
                case BinaryExpressionSyntax b when IsNull(b.Left) || IsNull(b.Right):
                    if (StructName(model, IsNull(b.Left) ? b.Right : b.Left) is { } compared) ReportNullCheck(ctx, b, compared, "the check can go");
                    break;
                case ConditionalAccessExpressionSyntax a:
                    if (StructName(model, a.Expression) is { } accessed) ReportNullCheck(ctx, a, accessed, "'?.' is '.'");
                    break;
            }
        }

        static bool IsNull(ExpressionSyntax e)
        {
            while (e is ParenthesizedExpressionSyntax p) e = p.Expression;
            return e.IsKind(SyntaxKind.NullLiteralExpression);
        }

        // "is null" or "is not null".
        static bool NullPattern(PatternSyntax pattern) => pattern switch
        {
            ConstantPatternSyntax c => IsNull(c.Expression),
            UnaryPatternSyntax u when u.IsKind(SyntaxKind.NotPattern) => NullPattern(u.Pattern),
            _ => false,
        };

        static string? StructName(SemanticModel model, ExpressionSyntax e) =>
            model.GetTypeInfo(e).Type is INamedTypeSymbol { IsValueType: true } t
            && Array.IndexOf(StructsInAvalonia, t.ToDisplayString()) >= 0 ? t.ToDisplayString() : null;

        static void ReportNullCheck(SyntaxNodeAnalysisContext ctx, ExpressionSyntax check, string type, string what) =>
            Report(ctx, Rules.StructNullCheck, check.GetLocation(), args: ["'" + Shorten(check) + "' checks for null, but its value", type, what]);

        static string Shorten(SyntaxNode n)
        {
            var text = string.Join(" ", n.ToString().Split((char[])['\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
            return text.Length <= 60 ? text : text.Substring(0, 57) + "...";
        }

        // ── helpers ──────────────────────────────────────────────────────────────────────────────────────

        WinUIType? Pick(List<WinUIType> types, SyntaxNode node)
        {
            if (types.Count == 1) return types[0];
            var imported = Imported(node);
            var inScope = types.Where(t => imported.Contains(t.Namespace)).ToList();
            if (inScope.Count == 1) return inScope[0];
            var avalonia = types.Select(t => t.Avalonia).Distinct().ToList();
            return avalonia.Count == 1 ? types[0] : null;
        }

        HashSet<string> Imported(SyntaxNode node)
        {
            var result = new HashSet<string>(_globalUsings.Value, StringComparer.Ordinal);
            foreach (var u in node.AncestorsAndSelf().SelectMany(a => a switch
                     {
                         CompilationUnitSyntax cu => cu.Usings,
                         BaseNamespaceDeclarationSyntax nd => nd.Usings,
                         _ => default(SyntaxList<UsingDirectiveSyntax>),
                     }))
                if (u.Alias is null && u.StaticKeyword == default && u.Name is not null) result.Add(NameText(u.Name));
            return result;
        }

        /// <summary>
        /// A mapped member as code: <c>SelectionMode.Single</c>, or for a combination of flags (<c>"Multiple | Toggle"</c>,
        /// #94) each flag qualified, in parentheses, so the expression keeps its meaning wherever the member stood.
        /// </summary>
        static string Flags(string qualifier, string mapped, SyntaxNode? at = null)
        {
            var flags = mapped.Split('|');
            if (flags.Length == 1) return qualifier + mapped;
            // In nameof(...) only the name counts, and a combination isn't a name: the first flag has the same one.
            if (at?.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault() is { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } })
                return qualifier + flags[0].Trim();
            return "(" + string.Join(" | ", flags.Select(f => qualifier + f.Trim())) + ")";
        }

        bool MemberExists(WinUIType type, string member)
        {
            if (_compilation.GetTypeByMetadataName(type.Avalonia!) is not { } avalonia) return true; // Avalonia not referenced: can't tell
            for (ITypeSymbol? t = avalonia; t is not null; t = t.BaseType)
                if (!t.GetMembers(member).IsEmpty) return true;
            return avalonia.AllInterfaces.Any(i => !i.GetMembers(member).IsEmpty);
        }

        MemberEntry? FindMember(ITypeSymbol type, string member, out string record)
        {
            for (ITypeSymbol? t = type; t is not null; t = t.BaseType)
            {
                foreach (var name in _recordAliases.TryGetValue(t.Name, out var reactors) ? [t.Name, .. reactors] : new[] { t.Name })
                {
                    var entry = _t.Renames.Members.FirstOrDefault(m => m.Record == name && m.Reactor == member);
                    if (entry is not null)
                    {
                        record = name;
                        return entry;
                    }
                }
            }
            record = type.Name;
            return null;
        }

        /// <summary>A type parameter's first constraint (`T` in `where T : Element` is an Element here), else the type.</summary>
        static ITypeSymbol? Constraint(ITypeSymbol? type) =>
            type is ITypeParameterSymbol p ? p.ConstraintTypes.FirstOrDefault() : type;

        static IPropertySymbol? FindProperty(ITypeSymbol type, string name)
        {
            for (ITypeSymbol? t = type; t is not null; t = t.BaseType)
                if (t.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } p) return p;
            return null;
        }

        static bool IsOrDerivesFrom(ITypeSymbol type, string name, Dictionary<string, List<string>> aliases)
        {
            for (ITypeSymbol? t = type; t is not null; t = t.BaseType)
                if (t.Name == name || (aliases.TryGetValue(t.Name, out var reactors) && reactors.Contains(name))) return true;
            return false;
        }

        static bool Converts(SemanticModel model, ExpressionSyntax value, ITypeSymbol target)
        {
            var conversion = model.ClassifyConversion(value, target);
            return conversion.Exists && conversion.IsImplicit;
        }

        static bool IsIsotope(ITypeSymbol type)
        {
            var ns = type.ContainingNamespace?.ToDisplayString() ?? "";
            return ns == "Isotope.UI" || ns.StartsWith("Isotope.UI.", StringComparison.Ordinal);
        }

        /// <summary>Whether an invoked name binds only to types, which can't be called.</summary>
        static bool NamesOnlyTypes(SemanticModel model, ExpressionSyntax name, SymbolInfo call, System.Threading.CancellationToken ct)
        {
            var own = model.GetSymbolInfo(name, ct);
            var symbols = call.CandidateSymbols.Concat(own.CandidateSymbols).ToList();
            if (own.Symbol is not null) symbols.Add(own.Symbol);
            return symbols.Count > 0 && symbols.All(s => s is ITypeSymbol);
        }

        static bool Unbound(SemanticModel model, ExpressionSyntax node)
        {
            var info = model.GetSymbolInfo(node);
            return info.Symbol is null && info.CandidateSymbols.IsEmpty;
        }

        internal static INamespaceSymbol? FindNamespace(INamespaceSymbol global, string dotted)
        {
            var current = global;
            foreach (var part in dotted.Split('.'))
            {
                current = current.GetNamespaceMembers().FirstOrDefault(n => n.Name == part)!;
                if (current is null) return null;
            }
            return current;
        }

        /// <summary>Whether a name is the first of its dotted chain (not a member name, a named argument or an initializer's member).</summary>
        static bool IsLeftmost(IdentifierNameSyntax id) => id.Parent switch
        {
            QualifiedNameSyntax q => q.Left == id,
            MemberAccessExpressionSyntax m => m.Expression == id,
            MemberBindingExpressionSyntax => false,
            AliasQualifiedNameSyntax a => a.Name == id && a.Alias.Identifier.IsKind(SyntaxKind.GlobalKeyword),
            NameColonSyntax or NameEqualsSyntax => false,
            AssignmentExpressionSyntax asg when asg.Left == id && asg.Parent is InitializerExpressionSyntax => false,
            _ => true,
        };

        static bool IsInvoked(SyntaxNode node) => node.Parent is InvocationExpressionSyntax inv && inv.Expression == node;

        static bool InUsing(SyntaxNode node) => node.FirstAncestorOrSelf<UsingDirectiveSyntax>() is not null;

        /// <summary>The nodes of a dotted chain from its first name: element k spans segments 0 to k.</summary>
        static List<SyntaxNode> ChainFrom(IdentifierNameSyntax root)
        {
            SyntaxNode current = root.Parent is AliasQualifiedNameSyntax aq ? aq : root;
            var nodes = new List<SyntaxNode> { current };
            while (true)
            {
                if (current.Parent is QualifiedNameSyntax q && q.Left == current) current = q;
                else if (current.Parent is MemberAccessExpressionSyntax m && m.Expression == current && m.IsKind(SyntaxKind.SimpleMemberAccessExpression)) current = m;
                else break;
                nodes.Add(current);
            }
            return nodes;
        }

        static string Segment(SyntaxNode node) => node switch
        {
            QualifiedNameSyntax q => q.Right.Identifier.ValueText,
            MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
            AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
            SimpleNameSyntax s => s.Identifier.ValueText,
            _ => node.ToString(),
        };

        /// <summary>The last name of a dotted chain's node: <c>C&lt;T&gt;</c> in <c>A.B.C&lt;T&gt;</c>.</summary>
        static SimpleNameSyntax? LastName(SyntaxNode node) => node switch
        {
            QualifiedNameSyntax q => q.Right,
            MemberAccessExpressionSyntax m => m.Name,
            AliasQualifiedNameSyntax a => a.Name,
            SimpleNameSyntax s => s,
            _ => null,
        };

        static string Prefix(List<SyntaxNode> nodes) => nodes[0] is AliasQualifiedNameSyntax ? "global::" : "";

        static string NameText(NameSyntax name) => name switch
        {
            AliasQualifiedNameSyntax a => NameText(a.Name),
            QualifiedNameSyntax q => NameText(q.Left) + "." + q.Right.Identifier.ValueText,
            SimpleNameSyntax s => s.Identifier.ValueText,
            _ => name.ToString(),
        };

        /// <summary>The last name of a type or receiver expression (`WindowSpec`, `Avalonia.Controls.WindowIcon`).</summary>
        static string? ReceiverName(SyntaxNode node) => node switch
        {
            SimpleNameSyntax s => s.Identifier.ValueText,
            QualifiedNameSyntax q => q.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
            MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
            _ => null,
        };

        static string Note(string? note) => note is null ? "" : ": " + note;

        static void Report(SyntaxNodeAnalysisContext ctx, DiagnosticDescriptor rule, Location location, string? replace = null,
            IEnumerable<string>? usings = null, bool removeLine = false, object[]? args = null)
        {
            var props = ImmutableDictionary.CreateBuilder<string, string?>();
            if (replace is not null) props[Props.Replace] = replace;
            if (removeLine) props[Props.RemoveLine] = "1";
            var list = usings?.ToList();
            if (list is { Count: > 0 }) props[Props.Usings] = string.Join(";", list);
            ctx.ReportDiagnostic(Diagnostic.Create(rule, location, props.ToImmutable(), args ?? []));
        }
    }
}
