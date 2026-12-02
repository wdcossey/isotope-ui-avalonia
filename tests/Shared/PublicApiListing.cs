using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Isotope.UI.Tests.PublicApi;

/// <summary>
/// The public API of an assembly as text (#236): one block per type a user can see, its members one per line, in a
/// stable order. The listings in <c>api/</c> are compared with this, so a change to the API shows in the PR's diff.
/// Written over reflection, so it needs no package. It shows what a C# user can call (public and protected members of
/// public types) as C# would write it: nullable annotations and tuple element names are read from the compiler's
/// metadata, and what the compiler makes (record clones, extension groupings) is left out.
/// </summary>
internal static class PublicApiListing
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static string For(Assembly assembly) =>
        "// The public API of " + assembly.GetName().Name
        + ". Written by PublicApiTests (#236): update it with ISOTOPE_UPDATE_API=1, never by hand.\n"
        + For(assembly.GetTypes());

    /// <summary>The listing of those of <paramref name="types"/> a user can see, without the header.</summary>
    public static string For(IEnumerable<Type> types)
    {
        var text = new StringBuilder();
        var visible = types.Where(t => IsVisible(t) && !IsCompilerGenerated(t))
            .OrderBy(t => t.Namespace, StringComparer.Ordinal).ThenBy(TypeKey, StringComparer.Ordinal);
        string? ns = null;
        foreach (var type in visible)
        {
            if (type.Namespace != ns)
            {
                ns = type.Namespace;
                text.Append('\n').Append("namespace ").Append(ns ?? "<global>").Append('\n');
            }
            text.Append('\n');
            WriteType(text, type);
        }
        return text.ToString();
    }

    // `Outer`1+Inner`1` after `Outer`1`: a nested type after its outer type, and overloads on arity apart.
    private static string TypeKey(Type type) => type.FullName ?? type.Name;

    private static bool IsVisible(Type type)
    {
        for (var t = type; t is not null; t = t.DeclaringType)
        {
            var visible = t.IsNested ? t.IsNestedPublic || t.IsNestedFamily || t.IsNestedFamORAssem : t.IsPublic;
            if (!visible) return false;
        }
        return true;
    }

    // Types the compiler makes (closures, extension groupings) are left out. Of members only the unspeakable ones are
    // (`<Clone>$`): a record's synthesized Equals, Deconstruct or PrintMembers are part of its API.
    private static bool IsCompilerGenerated(Type type) =>
        type.Name.Contains('<') || type.IsDefined(typeof(CompilerGeneratedAttribute), false);

    private static bool IsCompilerGenerated(MemberInfo member) => member.Name.Contains('<');

    // ---- types ----

    private static void WriteType(StringBuilder text, Type type)
    {
        foreach (var attribute in Attributes(type.CustomAttributes)) text.Append(attribute).Append('\n');
        if (type.BaseType == typeof(MulticastDelegate))
        {
            var invoke = type.GetMethod("Invoke")!;
            text.Append(Access(type)).Append(" delegate ").Append(ReturnType(invoke)).Append(' ')
                .Append(NestedName(type)).Append(GenericParameters(type)).Append(Parameters(invoke.GetParameters(), false, '(', ')'))
                .Append(Constraints(type.GetGenericArguments())).Append('\n');
            return;
        }
        // A nested type is named with its outer types (`Outer.Inner`), so its block reads on its own.
        text.Append(Access(type)).Append(TypeModifiers(type)).Append(' ').Append(Kind(type)).Append(' ')
            .Append(NestedName(type)).Append(GenericParameters(type));
        var bases = Bases(type);
        if (bases.Count > 0) text.Append(" : ").Append(string.Join(", ", bases));
        text.Append(Constraints(type.GetGenericArguments())).Append('\n');
        var extensions = Extensions(type);
        foreach (var member in Members(type, extensions.Implementations)) text.Append("    ").Append(member).Append('\n');
        foreach (var block in extensions.Blocks) text.Append(block);
    }

    private static bool IsRecord(Type type) =>
        type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null
        || (type.IsValueType && type.GetMethod("PrintMembers", Declared) is { } print && print.IsDefined(typeof(CompilerGeneratedAttribute)));

    private static string Kind(Type type) =>
        type.IsInterface ? "interface"
        : type.IsEnum ? "enum"
        : type.IsValueType ? (IsRecord(type) ? "record struct" : "struct")
        : IsRecord(type) ? "record"
        : "class";

    private static string NestedName(Type type) =>
        type.IsNested ? NestedName(type.DeclaringType!) + GenericParameters(type.DeclaringType!) + "." + Name(type) : Name(type);

    private static string Name(Type type)
    {
        var name = type.Name;
        var tick = name.IndexOf('`');
        return tick < 0 ? name : name[..tick];
    }

    private static string TypeModifiers(Type type)
    {
        if (type.IsInterface || type.IsEnum) return "";
        var modifiers = new StringBuilder();
        if (type.IsValueType)
        {
            if (type.IsDefined(typeof(IsReadOnlyAttribute), false)) modifiers.Append(" readonly");
            if (type.IsByRefLike) modifiers.Append(" ref");
            return modifiers.ToString();
        }
        if (type.IsAbstract && type.IsSealed) return " static";
        if (type.IsAbstract) modifiers.Append(" abstract");
        if (type.IsSealed) modifiers.Append(" sealed");
        // `closed` (C# 15): the attribute is the runtime's on .NET 11 and a polyfill below it, so match it by name.
        if (type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.IsClosedTypeAttribute"))
            modifiers.Append(" closed");
        return modifiers.ToString();
    }

    private static List<string> Bases(Type type)
    {
        var bases = new List<string>();
        if (type.IsEnum)
        {
            var underlying = Enum.GetUnderlyingType(type);
            if (underlying != typeof(int)) bases.Add(TypeName(underlying, null));
            return bases;
        }
        if (type.BaseType is { } baseType && baseType != typeof(object) && baseType != typeof(ValueType))
            bases.Add(TypeName(baseType, Annotations.Of(type.CustomAttributes, type))); // the type's [Nullable] is its base's
        // Only the interfaces the type adds to its base's, as C# writes a base list. Reflection can't read the nullability
        // of an interface's arguments, so a change to that alone doesn't show.
        var inherited = type.BaseType?.GetInterfaces() ?? [];
        bases.AddRange(type.GetInterfaces().Except(inherited).Where(IsVisible).Select(i => TypeName(i, null)).Order(StringComparer.Ordinal));
        return bases;
    }

    private static string GenericParameters(Type type)
    {
        // A nested type repeats its outer type's parameters: show only its own.
        var all = type.GetGenericArguments();
        var outer = type.IsNested ? type.DeclaringType!.GetGenericArguments().Length : 0;
        return GenericParameters(all[outer..]);
    }

    private static string GenericParameters(Type[] parameters)
    {
        if (parameters.Length == 0) return "";
        return "<" + string.Join(", ", parameters.Select(p =>
        {
            var variance = p.GenericParameterAttributes & GenericParameterAttributes.VarianceMask;
            var prefix = variance == GenericParameterAttributes.Covariant ? "out "
                : variance == GenericParameterAttributes.Contravariant ? "in " : "";
            return prefix + p.Name;
        })) + ">";
    }

    private static string Constraints(Type[] parameters)
    {
        var text = new StringBuilder();
        foreach (var p in parameters.Where(p => p.IsGenericParameter))
        {
            var parts = new List<string>();
            var flags = p.GenericParameterAttributes;
            if (p.CustomAttributes.Any(a => a.AttributeType.Name == "IsUnmanagedAttribute")) parts.Add("unmanaged");
            else if ((flags & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0) parts.Add("struct");
            // A parameter's own flag, or its method's or type's context: 1 on an otherwise unconstrained one is
            // `notnull`, 2 on a class constraint is `class?`.
            else if ((flags & GenericParameterAttributes.ReferenceTypeConstraint) != 0) parts.Add(ParameterFlag(p) == 2 ? "class?" : "class");
            else if (ParameterFlag(p) == 1 && p.GetGenericParameterConstraints().Length == 0) parts.Add("notnull");
            parts.AddRange(p.GetGenericParameterConstraints().Where(c => c != typeof(ValueType))
                .Select(c => TypeName(c, null)).Order(StringComparer.Ordinal));
            if ((flags & GenericParameterAttributes.DefaultConstructorConstraint) != 0
                && (flags & GenericParameterAttributes.NotNullableValueTypeConstraint) == 0) parts.Add("new()");
            if (((int)flags & 0x20) != 0) parts.Add("allows ref struct"); // GenericParameterAttributes.AllowByRefLike
            if (parts.Count > 0) text.Append(" where ").Append(p.Name).Append(" : ").Append(string.Join(", ", parts));
        }
        return text.ToString();
    }

    private static byte? ParameterFlag(Type parameter) =>
        (NullableFlags(parameter.CustomAttributes) ?? NullableContext((MemberInfo?)parameter.DeclaringMethod ?? parameter.DeclaringType))?[0];

    // ---- members ----

    private static IEnumerable<string> Members(Type type, HashSet<string> hidden)
    {
        if (type.IsEnum)
        {
            return type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .OrderBy(f => Convert.ToDecimal(f.GetRawConstantValue(), CultureInfo.InvariantCulture)).ThenBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => f.Name + " = " + Convert.ToString(f.GetRawConstantValue(), CultureInfo.InvariantCulture));
        }
        var lines = new List<(int Order, string Name, string Text)>();
        foreach (var field in type.GetFields(Declared).Where(f => IsVisibleMember(f) && !IsCompilerGenerated(f)))
            lines.Add((0, field.Name, Field(field)));
        foreach (var ctor in type.GetConstructors(Declared).Where(c => !c.IsStatic && IsVisibleMember(c)))
            lines.Add((1, "", Prefix(ctor) + Access(ctor) + " " + Name(type) + Parameters(ctor.GetParameters(), false, '(', ')')));
        foreach (var property in type.GetProperties(Declared))
            if (Property(type, property) is { } line) lines.Add((2, property.Name, line));
        foreach (var e in type.GetEvents(Declared))
            if (Event(type, e) is { } line) lines.Add((3, e.Name, line));
        foreach (var method in type.GetMethods(Declared)
                     .Where(m => IsVisibleMember(m) && !IsCompilerGenerated(m) && (!m.IsSpecialName || m.Name.StartsWith("op_", StringComparison.Ordinal))
                                 && !hidden.Contains(Key(m.Name, m.GetGenericArguments().Length, m.GetParameters().Select(p => p.ParameterType)))))
            lines.Add((4, method.Name, Method(type, method)));
        return lines.OrderBy(l => l.Order).ThenBy(l => l.Name, StringComparer.Ordinal).ThenBy(l => l.Text, StringComparer.Ordinal)
            .Select(l => l.Text);
    }

    private static bool IsVisibleMember(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;

    private static bool IsVisibleMember(FieldInfo field) => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly;

    private static string Access(Type type) =>
        !type.IsNested || type.IsNestedPublic ? "public" : type.IsNestedFamily ? "protected" : "protected internal";

    private static string Access(MethodBase method) =>
        method.IsPublic ? "public" : method.IsFamily ? "protected" : "protected internal";

    private static string Access(FieldInfo field) =>
        field.IsPublic ? "public" : field.IsFamily ? "protected" : "protected internal";

    private static int Rank(MethodBase method) => method.IsPublic ? 2 : method.IsFamilyOrAssembly ? 1 : 0;

    private static string Prefix(MemberInfo member)
    {
        var attributes = Attributes(member.CustomAttributes).ToList();
        return attributes.Count == 0 ? "" : string.Join(" ", attributes) + " ";
    }

    private static string Field(FieldInfo field)
    {
        var text = new StringBuilder(Prefix(field)).Append(Access(field));
        if (field.IsLiteral) text.Append(" const");
        else
        {
            if (field.IsStatic) text.Append(" static");
            if (field.IsInitOnly) text.Append(" readonly");
        }
        if (field.IsDefined(typeof(RequiredMemberAttribute), false)) text.Append(" required");
        text.Append(' ').Append(TypeName(field.FieldType, Annotations.Of(field.CustomAttributes, field))).Append(' ').Append(field.Name);
        if (field.IsLiteral) text.Append(" = ").Append(Literal(field.GetRawConstantValue(), field.FieldType));
        return text.ToString();
    }

    private static string? Property(Type type, PropertyInfo property)
    {
        var getter = property.GetMethod is { } g && IsVisibleMember(g) ? g : null;
        var setter = property.SetMethod is { } s && IsVisibleMember(s) ? s : null;
        if (getter is null && setter is null || IsCompilerGenerated(property)) return null;
        // The property's accessibility is its most accessible accessor's; the other one shows its own when it differs.
        var main = getter is null ? setter! : setter is null ? getter : Rank(setter) > Rank(getter) ? setter : getter;
        var text = new StringBuilder(Prefix(property)).Append(Access(main)).Append(MethodModifiers(type, main));
        if (property.IsDefined(typeof(RequiredMemberAttribute), false)) text.Append(" required");
        var returned = (getter ?? setter!).ReturnParameter;
        text.Append(' ').Append(getter is not null ? ByRef(returned) : "")
            .Append(TypeName(property.PropertyType, Annotations.Of(property.CustomAttributes, property))).Append(' ');
        var index = property.GetIndexParameters();
        text.Append(index.Length == 0 ? property.Name : "this" + Parameters(index, false, '[', ']'));
        text.Append(" {");
        if (getter is not null) text.Append(AccessorAccess(main, getter)).Append(" get;");
        if (setter is not null)
        {
            var init = setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
            text.Append(AccessorAccess(main, setter)).Append(init ? " init;" : " set;");
        }
        return text.Append(" }").ToString();
    }

    private static string AccessorAccess(MethodBase main, MethodBase accessor) =>
        Access(main) == Access(accessor) ? "" : " " + Access(accessor);

    private static string? Event(Type type, EventInfo e)
    {
        if (e.AddMethod is not { } add || !IsVisibleMember(add) || IsCompilerGenerated(e)) return null;
        return Prefix(e) + Access(add) + MethodModifiers(type, add) + " event "
               + TypeName(e.EventHandlerType!, Annotations.Of(e.CustomAttributes, e)) + " " + e.Name;
    }

    private static string Method(Type type, MethodInfo method)
    {
        var text = new StringBuilder(Prefix(method)).Append(Access(method)).Append(MethodModifiers(type, method)).Append(' ');
        if (method.Name is "op_Implicit" or "op_Explicit")
        {
            text.Append(method.Name == "op_Implicit" ? "implicit" : "explicit").Append(" operator ").Append(ReturnType(method));
        }
        else
        {
            text.Append(ReturnType(method)).Append(' ');
            text.Append(OperatorName(method.Name) is { } op ? "operator " + op : method.Name);
            text.Append(GenericParameters(method.GetGenericArguments()));
        }
        text.Append(Parameters(method.GetParameters(), method.IsDefined(typeof(ExtensionAttribute), false), '(', ')'));
        text.Append(Constraints(method.GetGenericArguments()));
        return text.ToString();
    }

    private static string MethodModifiers(Type type, MethodInfo method)
    {
        if (method.IsStatic)
            return method.IsAbstract ? " static abstract" : type.IsInterface && method.IsVirtual ? " static virtual" : " static";
        if (type.IsInterface) return method.IsAbstract ? "" : method.IsVirtual ? " virtual" : " sealed";
        var isOverride = method.GetBaseDefinition().DeclaringType != method.DeclaringType;
        if (method.IsAbstract) return isOverride ? " abstract override" : " abstract";
        if (isOverride) return method.IsFinal ? " sealed override" : " override";
        if (method.IsVirtual && !method.IsFinal) return " virtual";
        return "";
    }

    private static string ReturnType(MethodInfo method) =>
        ByRef(method.ReturnParameter) + TypeName(method.ReturnType, Annotations.Of(method.ReturnParameter.CustomAttributes, method));

    private static string ByRef(ParameterInfo returned)
    {
        if (!returned.ParameterType.IsByRef) return "";
        return returned.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.InteropServices.InAttribute))
               || returned.IsDefined(typeof(IsReadOnlyAttribute), false) ? "ref readonly " : "ref ";
    }

    private static string Parameters(ParameterInfo[] parameters, bool isExtension, char open, char close)
    {
        var text = new StringBuilder().Append(open);
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i > 0) text.Append(", ");
            if (i == 0 && isExtension) text.Append("this ");
            text.Append(Parameter(parameters[i]));
        }
        return text.Append(close).ToString();
    }

    private static string Parameter(ParameterInfo parameter)
    {
        var text = new StringBuilder();
        foreach (var attribute in Attributes(parameter.CustomAttributes)) text.Append(attribute).Append(' ');
        if (parameter.IsDefined(typeof(ParamArrayAttribute), false) || parameter.CustomAttributes.Any(a => a.AttributeType.Name == "ParamCollectionAttribute"))
            text.Append("params ");
        if (parameter.CustomAttributes.Any(a => a.AttributeType.Name == "ScopedRefAttribute")) text.Append("scoped ");
        var type = parameter.ParameterType;
        if (type.IsByRef)
        {
            text.Append(parameter.IsOut ? "out "
                : parameter.IsIn && parameter.IsDefined(typeof(IsReadOnlyAttribute), false) ? "in "
                : parameter.CustomAttributes.Any(a => a.AttributeType.Name == "RequiresLocationAttribute") ? "ref readonly "
                : "ref ");
        }
        // An indexer's parameters take their context from its accessor, where the compiler writes it, not the property.
        var owner = parameter.Member is PropertyInfo indexer ? (MemberInfo?)indexer.GetMethod ?? indexer.SetMethod! : parameter.Member;
        text.Append(TypeName(type, Annotations.Of(parameter.CustomAttributes, owner)));
        if (!string.IsNullOrEmpty(parameter.Name)) text.Append(' ').Append(ReservedWords.Contains(parameter.Name) ? "@" : "").Append(parameter.Name);
        if (parameter.HasDefaultValue) text.Append(" = ").Append(Literal(parameter.RawDefaultValue, type.IsByRef ? type.GetElementType()! : type));
        return text.ToString();
    }

    private static string Literal(object? value, Type type)
    {
        if (value is null or DBNull or Missing)
            return type.IsGenericParameter || type.IsValueType && Nullable.GetUnderlyingType(type) is null ? "default" : "null";
        var target = Nullable.GetUnderlyingType(type) ?? type;
        if (target.IsEnum)
        {
            var name = Enum.GetName(target, value);
            return name is null ? "(" + TypeName(target, null) + ")" + Convert.ToString(value, CultureInfo.InvariantCulture)
                : TypeName(target, null) + "." + name;
        }
        return value switch
        {
            string s => "\"" + Escape(s, '"') + "\"",
            char c => "'" + Escape(c.ToString(), '\'') + "'",
            bool b => b ? "true" : "false",
            double d when double.IsNaN(d) => "double.NaN",
            double d when double.IsInfinity(d) => d > 0 ? "double.PositiveInfinity" : "double.NegativeInfinity",
            float f when float.IsNaN(f) => "float.NaN",
            float f when float.IsInfinity(f) => f > 0 ? "float.PositiveInfinity" : "float.NegativeInfinity",
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            float f => f.ToString("R", CultureInfo.InvariantCulture) + "f",
            decimal m => m.ToString(CultureInfo.InvariantCulture) + "m",
            Type t => "typeof(" + TypeName(t, null) + ")",
            ReadOnlyCollection<CustomAttributeTypedArgument> items => "[" + string.Join(", ", items.Select(i => Literal(i.Value, i.ArgumentType))) + "]",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
    }

    /// <summary>A string or char literal's text as C# escapes it, so a listing stays plain text.</summary>
    private static string Escape(string text, char quote)
    {
        var escaped = new StringBuilder();
        foreach (var c in text)
        {
            escaped.Append(c switch
            {
                '\\' => "\\\\", '\0' => "\\0", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t",
                _ when c == quote => "\\" + c,
                _ when char.IsControl(c) || char.IsSurrogate(c) => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                _ => c.ToString(),
            });
        }
        return escaped.ToString();
    }

    private static string? OperatorName(string name) => name switch
    {
        "op_Addition" => "+", "op_Subtraction" => "-", "op_Multiply" => "*", "op_Division" => "/", "op_Modulus" => "%",
        "op_Equality" => "==", "op_Inequality" => "!=", "op_LessThan" => "<", "op_GreaterThan" => ">",
        "op_LessThanOrEqual" => "<=", "op_GreaterThanOrEqual" => ">=", "op_UnaryNegation" => "-", "op_UnaryPlus" => "+",
        "op_LogicalNot" => "!", "op_OnesComplement" => "~", "op_BitwiseAnd" => "&", "op_BitwiseOr" => "|",
        "op_ExclusiveOr" => "^", "op_LeftShift" => "<<", "op_RightShift" => ">>", "op_True" => "true", "op_False" => "false",
        "op_Increment" => "++", "op_Decrement" => "--",
        _ => null,
    };

    // ---- extension blocks (C# 14) ----

    /// <summary>
    /// A method's name, arity and parameter types, to match an extension block's member with the method that implements
    /// it. A member's own type parameters follow the block's in the implementation: <paramref name="offset"/> moves them.
    /// </summary>
    private static string Key(string name, int arity, IEnumerable<Type> parameters, int offset = 0) =>
        name + "`" + arity + "(" + string.Join(",", parameters.Select(p => Position(p, offset))) + ")";

    private static string Position(Type type, int offset) =>
        type.IsGenericParameter ? "!" + (type.GenericParameterPosition + (type.IsGenericMethodParameter ? offset : 0))
        : type.IsGenericType && !type.IsGenericTypeDefinition
            ? type.GetGenericTypeDefinition().FullName + "[" + string.Join(",", type.GetGenericArguments().Select(a => Position(a, offset))) + "]"
            : type.HasElementType ? Position(type.GetElementType()!, offset) + (type.IsArray ? "[]" : type.IsByRef ? "&" : "*")
            : type.ToString();

    /// <summary>
    /// An <c>extension(T)</c> block compiles to a nested grouping type that holds its members as declared (with bodies
    /// that throw), a marker type whose <c>&lt;Extension&gt;$</c> method names the receiver, and the callable methods on
    /// the enclosing class (an instance member's take the receiver first). The listing shows each block as written,
    /// and leaves out the methods that implement it.
    /// </summary>
    private static (List<string> Blocks, HashSet<string> Implementations) Extensions(Type type)
    {
        var blocks = new List<string>();
        var implementations = new HashSet<string>(StringComparer.Ordinal);
        if (!(type.IsAbstract && type.IsSealed)) return (blocks, implementations);
        foreach (var grouping in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Where(t => t.Name.StartsWith("<G>$", StringComparison.Ordinal)))
        {
            foreach (var marker in grouping.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Where(t => t.Name.StartsWith("<M>$", StringComparison.Ordinal)))
            {
                if (marker.GetMethod("<Extension>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) is not { } receiverMethod) continue;
                var receiver = receiverMethod.GetParameters()[0];
                var methods = grouping.GetMethods(Declared).Where(m => IsVisibleMember(m) && IsMarkedWith(m, marker)).ToList();
                var members = methods.Where(m => !m.IsSpecialName).Select(m => Method(grouping, m))
                    .Concat(grouping.GetProperties(Declared)
                        .Where(p => p.GetMethod is { } g && IsMarkedWith(g, marker) || p.SetMethod is { } s && IsMarkedWith(s, marker))
                        .Select(p => Property(grouping, p)).OfType<string>())
                    .Order(StringComparer.Ordinal).ToList();
                if (members.Count == 0) continue;
                foreach (var m in methods)
                {
                    var parameters = m.GetParameters().Select(p => p.ParameterType);
                    if (!m.IsStatic) parameters = parameters.Prepend(receiver.ParameterType);
                    // The implementation is generic over the block's parameters, then the member's own.
                    var blockArity = grouping.GetGenericArguments().Length;
                    implementations.Add(Key(m.Name, blockArity + m.GetGenericArguments().Length, parameters, blockArity));
                }
                // The marker redeclares the grouping's type parameters (`$T0`) with the block's names and constraints as
                // written, and its receiver uses them.
                var blockParameters = marker.GetGenericArguments();
                var block = new StringBuilder("    extension").Append(GenericParameters(blockParameters)).Append('(')
                    .Append(Parameter(receiver)).Append(')').Append(Constraints(blockParameters)).Append('\n');
                foreach (var member in members) block.Append("        ").Append(member).Append('\n');
                blocks.Add(block.ToString());
            }
        }
        blocks.Sort(StringComparer.Ordinal);
        return (blocks, implementations);
    }

    private static bool IsMarkedWith(MethodInfo method, Type marker) =>
        method.CustomAttributes.Any(a => a.AttributeType.Name == "ExtensionMarkerAttribute"
                                         && a.ConstructorArguments is [{ Value: string name }] && name == marker.Name);

    // ---- attributes worth showing ----

    private static IEnumerable<string> Attributes(IEnumerable<CustomAttributeData> attributes)
    {
        var all = attributes.ToList();
        // The compiler marks what an older compiler mustn't use (required members, ref structs) with an [Obsolete] of its
        // own text and a [CompilerFeatureRequired]: that one isn't the author's (an author's own [Obsolete] stays, and
        // then the compiler adds none).
        var compilerMarked = all.Any(a => a.AttributeType.Name == "CompilerFeatureRequiredAttribute");
        foreach (var attribute in all)
        {
            switch (attribute.AttributeType.FullName)
            {
                case "System.ObsoleteAttribute" when compilerMarked && attribute.ConstructorArguments is [{ Value: string message }, ..]
                                                     && (message.StartsWith("Constructors of types with required members", StringComparison.Ordinal)
                                                         || message.StartsWith("Types with embedded references", StringComparison.Ordinal)):
                    break;
                case "System.ObsoleteAttribute":
                case "System.FlagsAttribute":
                case "System.Diagnostics.CodeAnalysis.ExperimentalAttribute":
                case "System.ComponentModel.EditorBrowsableAttribute":
                case "System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute":
                case "System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute":
                case "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute":
                    var args = attribute.ConstructorArguments.Select(a => Literal(a.Value, a.ArgumentType))
                        .Concat(attribute.NamedArguments.Select(a => a.MemberName + " = " + Literal(a.TypedValue.Value, a.TypedValue.ArgumentType)))
                        .ToList();
                    var shortName = attribute.AttributeType.Name[..^"Attribute".Length];
                    yield return "[" + shortName + (args.Count == 0 ? "" : "(" + string.Join(", ", args) + ")") + "]";
                    break;
            }
        }
    }

    // ---- type names ----

    // C#'s reserved words, which a parameter name takes with an @ (`ref`).
    private static readonly HashSet<string> ReservedWords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
        "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected",
        "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
        "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
        "using", "virtual", "void", "volatile", "while",
    };

    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void", [typeof(object)] = "object", [typeof(string)] = "string", [typeof(bool)] = "bool",
        [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte", [typeof(char)] = "char", [typeof(short)] = "short",
        [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long",
        [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double", [typeof(decimal)] = "decimal",
        [typeof(nint)] = "nint", [typeof(nuint)] = "nuint",
    };

    /// <summary>
    /// The type as C# writes it, with its nullable annotations and tuple element names read from
    /// <paramref name="annotations"/> as the walk reaches each position; <c>null</c> where the compiler records none
    /// (base types, constraints), and then nothing is marked.
    /// </summary>
    private static string TypeName(Type type, Annotations? annotations)
    {
        if (type.IsByRef) return TypeName(type.GetElementType()!, annotations);
        if (type.IsPointer) return TypeName(type.GetElementType()!, annotations) + "*";
        // Each position takes one flag in a depth-first walk (Roslyn's nullable-metadata.md), except a value type that
        // isn't generic (int, a plain struct), which takes none, and Nullable<T>, whose argument stands for it. Another
        // generic value type (a tuple) takes one, always 0, before its arguments.
        if (Nullable.GetUnderlyingType(type) is { } underlying) return TypeName(underlying, annotations) + "?";
        var takesFlag = !type.IsValueType || type.IsGenericType;
        var mark = takesFlag && annotations?.NextIsAnnotated() == true && !type.IsValueType ? "?" : "";
        if (type.IsArray)
        {
            return TypeName(type.GetElementType()!, annotations) + "[" + new string(',', type.GetArrayRank() - 1) + "]" + mark;
        }
        if (type.IsGenericParameter) return type.Name + mark;
        if (Keywords.TryGetValue(type, out var keyword)) return keyword + mark;
        var arguments = type.GetGenericArguments();
        if (type.IsConstructedGenericType && type.GetGenericTypeDefinition().FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal)
                                          && arguments.Length < 8)
        {
            // A tuple's own element names come before those of the tuples inside it.
            var names = arguments.Select(_ => annotations?.NextTupleName()).ToList();
            return "(" + string.Join(", ", arguments.Select((a, i) => TypeName(a, annotations) + (names[i] is { } n ? " " + n : ""))) + ")" + mark;
        }
        var rendered = type.IsGenericTypeDefinition
            ? arguments.Select(a => a.Name).ToList()
            : arguments.Select(a => TypeName(a, annotations)).ToList();
        return QualifiedName(type, rendered) + mark;
    }

    /// <summary>The type's full name with its generic arguments, which list the outer types' first.</summary>
    private static string QualifiedName(Type type, List<string> arguments)
    {
        var count = type.IsGenericType ? type.GetGenericTypeDefinition().GetGenericArguments().Length : 0;
        var outerCount = type.IsNested ? type.DeclaringType!.GetGenericArguments().Length : 0;
        var prefix = type.IsNested
            ? QualifiedName(type.DeclaringType!, arguments.Take(outerCount).ToList()) + "."
            : type.Namespace is { Length: > 0 } ns ? ns + "." : "";
        var own = arguments.Skip(outerCount).Take(count - outerCount).ToList();
        return prefix + Name(type) + (own.Count == 0 ? "" : "<" + string.Join(", ", own) + ">");
    }

    private static byte[]? NullableFlags(IEnumerable<CustomAttributeData> attributes)
    {
        var attribute = attributes.FirstOrDefault(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.NullableAttribute");
        return attribute?.ConstructorArguments[0].Value switch
        {
            byte single => [single],
            ReadOnlyCollection<CustomAttributeTypedArgument> many => many.Select(f => (byte)f.Value!).ToArray(),
            _ => null,
        };
    }

    /// <summary>The nearest <c>[NullableContext]</c>: the member's, else its type's, else an outer type's.</summary>
    private static byte[]? NullableContext(MemberInfo? member)
    {
        for (; member is not null; member = member.DeclaringType)
        {
            var context = member.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.NullableContextAttribute");
            if (context?.ConstructorArguments[0].Value is byte value) return [value];
        }
        return null;
    }

    /// <summary>
    /// The compiler's record of one signature position's annotations: <c>[Nullable]</c> flags (0 oblivious, 1 not
    /// annotated, 2 annotated; one flag stands for every position), falling back to the nearest
    /// <c>[NullableContext]</c>; and <c>[TupleElementNames]</c>.
    /// </summary>
    private sealed class Annotations
    {
        private readonly byte[] flags;
        private readonly string?[] names;
        private int flag, name;

        private Annotations(byte[] flags, string?[] names) => (this.flags, this.names) = (flags, names);

        public static Annotations Of(IEnumerable<CustomAttributeData> attributes, MemberInfo owner)
        {
            var list = attributes.ToList();
            var flags = NullableFlags(list) ?? NullableContext(owner) ?? [0];
            var names = list.FirstOrDefault(a => a.AttributeType == typeof(TupleElementNamesAttribute))?.ConstructorArguments[0].Value
                is ReadOnlyCollection<CustomAttributeTypedArgument> tuple ? tuple.Select(n => (string?)n.Value).ToArray() : [];
            return new Annotations(flags, names);
        }

        public bool NextIsAnnotated() => (flags.Length == 1 ? flags[0] : flag < flags.Length ? flags[flag++] : 0) == 2;

        public string? NextTupleName() => name < names.Length ? names[name++] : null;
    }
}
