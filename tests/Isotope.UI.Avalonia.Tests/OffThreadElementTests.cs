using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Isotope.UI.Core;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Elements made off the UI thread (#112). Avalonia 12 registers a control's properties from an unlocked id counter the
/// first time its type is used, and expects that on one thread; making an element record must not do it, since an app
/// can build elements on any thread (data work in a task that returns elements). These tests load fresh copies of
/// Avalonia and the library into a load context of their own, so its statics start unregistered whatever the other
/// tests did, make elements there on a plain thread, and count the property ids Avalonia handed out.
/// </summary>
public sealed class OffThreadElementTests
{
    [Fact]
    public void Factories_and_modifiers_called_off_the_UI_thread_register_no_Avalonia_properties()
    {
        var (report, made, registered) = InFreshAvalonia<(string, int, int)>(nameof(Fresh.CallEveryFactoryAndModifier));
        Assert.True(made >= 90, $"only {made} elements were made, so the sweep doesn't cover the factories\n{report}");
        Assert.True(registered == 0, $"{registered} Avalonia properties were registered\n{report}");
    }

    [Fact]
    public void A_records_descriptor_is_built_at_its_first_read_not_when_the_record_is_made()
    {
        var (afterRecord, afterDescriptor) = InFreshAvalonia<(int, int)>(nameof(Fresh.MakeATextBlockThenReadItsDescriptor));
        Assert.Equal(0, afterRecord);
        // Reading the descriptor (as the first mount does, on the UI thread) registers the text block's properties.
        Assert.True(afterDescriptor > 50, $"{afterDescriptor} properties registered by TextBlockElement.Descriptor");
    }

    // Runs one of Fresh's methods on a new thread, in a fresh copy of Avalonia and the library.
    private static T InFreshAvalonia<T>(string method)
    {
        var context = new FreshContext(Path.GetDirectoryName(typeof(OffThreadElementTests).Assembly.Location)!);
        try
        {
            var copy = context.LoadFromAssemblyPath(typeof(OffThreadElementTests).Assembly.Location);
            var run = copy.GetType(typeof(Fresh).FullName!)!.GetMethod(method)!;
            object? result = null;
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { result = run.Invoke(null, null); }
                catch (TargetInvocationException e) { failure = e.InnerException; }
            });
            thread.Start();
            thread.Join();
            if (failure is not null) throw new InvalidOperationException("failed in the fresh context", failure);
            // The result's types are the runtime's own (ints, strings, tuples), shared with this context.
            return (T)result!;
        }
        finally { context.Unload(); }
    }

    // Avalonia's assemblies and ours come from the test's folder, afresh; everything else is shared.
    private sealed class FreshContext(string folder) : AssemblyLoadContext(nameof(FreshContext), isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name is not { } n || !(n.StartsWith("Avalonia", StringComparison.Ordinal) || n.StartsWith("Isotope", StringComparison.Ordinal)))
                return null;
            var path = Path.Combine(folder, n + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }

    /// <summary>The code that runs inside the fresh context (public so the copy's methods can be found by name).</summary>
    public static class Fresh
    {
        private static readonly FieldInfo s_nextId =
            typeof(global::Avalonia.AvaloniaProperty).GetField("s_nextId", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("Avalonia's property id counter (AvaloniaProperty.s_nextId) wasn't found");

        private static int Registered() => (int)s_nextId.GetValue(null)!;

        public static (int, int) MakeATextBlockThenReadItsDescriptor()
        {
            if (AssemblyLoadContext.GetLoadContext(typeof(global::Avalonia.AvaloniaProperty).Assembly)?.Name != nameof(FreshContext))
                throw new InvalidOperationException("not in the fresh context");
            var start = Registered();
            _ = Factories.TextBlock("a").FontSize(14);
            var afterRecord = Registered() - start;
            _ = TextBlockElement.Descriptor;
            return (afterRecord, Registered() - start);
        }

        /// <summary>
        /// Calls every public factory, then every public modifier (an extension method on an element) on an element of
        /// its type, with made-up arguments; a call that throws on them is skipped. Returns a line for each call that
        /// registered properties, the elements made, and the properties registered in all.
        /// </summary>
        public static (string, int, int) CallEveryFactoryAndModifier()
        {
            if (AssemblyLoadContext.GetLoadContext(typeof(global::Avalonia.AvaloniaProperty).Assembly)?.Name != nameof(FreshContext))
                throw new InvalidOperationException("not in the fresh context");
            var start = Registered();
            var report = new System.Text.StringBuilder();
            var made = new List<Element>();
            void Call(MethodInfo method, bool modifier)
            {
                var before = Registered();
                try
                {
                    var m = method.IsGenericMethodDefinition ? method.MakeGenericMethod(method.GetGenericArguments().Select(TypeFor).ToArray()) : method;
                    var ps = m.GetParameters();
                    var args = ps.Select((p, i) => modifier && i == 0 ? made.FirstOrDefault(p.ParameterType.IsInstanceOfType) : Arg(p)).ToArray();
                    if (modifier && args[0] is null) return;
                    if (m.Invoke(null, args) is Element e && !modifier) made.Add(e);
                }
                catch (Exception e) when (e is TargetInvocationException or ArgumentException or InvalidOperationException) { }
                if (Registered() != before)
                    report.AppendLine($"{method.DeclaringType!.Name}.{method.Name}({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name))}) registered {Registered() - before}");
            }
            var library = typeof(Factories).Assembly;
            foreach (var f in typeof(Factories).GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.Name).ThenBy(m => m.GetParameters().Length))
                Call(f, modifier: false);
            var modifiers = library.GetExportedTypes()
                .Where(t => t is { IsAbstract: true, IsSealed: true })
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.IsDefined(typeof(ExtensionAttribute), false) && ReceivesAnElement(m))
                .OrderBy(m => m.DeclaringType!.Name).ThenBy(m => m.Name).ThenBy(m => m.GetParameters().Length);
            foreach (var m in modifiers) Call(m, modifier: true);
            return (report.ToString(), made.Count, Registered() - start);
        }

        private static bool ReceivesAnElement(MethodInfo m)
        {
            var receiver = m.GetParameters()[0].ParameterType;
            if (receiver.IsGenericParameter) return receiver.GetGenericParameterConstraints().Any(typeof(Element).IsAssignableFrom);
            return typeof(Element).IsAssignableFrom(receiver);
        }

        // A type argument: the constraint's class (an element type), else a string, or an int for a struct.
        private static Type TypeFor(Type parameter) =>
            parameter.GetGenericParameterConstraints().FirstOrDefault(c => !c.IsInterface)
            ?? (parameter.GenericParameterAttributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) ? typeof(int) : typeof(string));

        private static object? Arg(ParameterInfo p) =>
            p.HasDefaultValue && !(p.ParameterType == typeof(string) && p.DefaultValue is null) ? (p.DefaultValue is DBNull ? null : p.DefaultValue) : Make(p.ParameterType, 0);

        // A made-up value of a type: a colour name for a string (a brush modifier parses it), empty collections, a delegate
        // that returns a default or a text block, a record made with its smallest constructor (for an abstract one of ours, the first type deriving from it). Never an Avalonia object
        // (a brush, a control): making one would register its type's properties here, which the test would then count.
        private static object? Make(Type t, int depth)
        {
            if (depth > 3) return null;
            if (t == typeof(string)) return "Red";
            if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 0);
            if (t.IsValueType) return Activator.CreateInstance(t);
            if (t.IsGenericType && t.GetGenericTypeDefinition() is var g && (g == typeof(IReadOnlyList<>) || g == typeof(IEnumerable<>) || g == typeof(IList<>)))
                return Array.CreateInstance(t.GetGenericArguments()[0], 0);
            if (t == typeof(Element) || t == typeof(object)) return new TextBlockElement("a");
            if (typeof(Delegate).IsAssignableFrom(t))
            {
                var invoke = t.GetMethod("Invoke")!;
                var ps = invoke.GetParameters().Select(p => System.Linq.Expressions.Expression.Parameter(p.ParameterType)).ToArray();
                System.Linq.Expressions.Expression body = invoke.ReturnType == typeof(void)
                    ? System.Linq.Expressions.Expression.Empty()
                    : invoke.ReturnType != typeof(object) && invoke.ReturnType.IsAssignableFrom(typeof(TextBlockElement))
                        ? System.Linq.Expressions.Expression.Constant(new TextBlockElement("a"), invoke.ReturnType)
                        : System.Linq.Expressions.Expression.Default(invoke.ReturnType);
                return System.Linq.Expressions.Expression.Lambda(t, body, ps).Compile();
            }
            if (t.Assembly.GetName().Name!.StartsWith("Avalonia", StringComparison.Ordinal)) return null;
            if (t.IsAbstract || t.IsInterface)
            {
                // One of the library's own types that derives from it (an IconData, say).
                var concrete = t.Assembly.GetExportedTypes().FirstOrDefault(c => !c.IsAbstract && !c.IsGenericTypeDefinition && t.IsAssignableFrom(c));
                return concrete is null || t.Assembly != typeof(Factories).Assembly ? null : Make(concrete, depth + 1);
            }
            foreach (var c in t.GetConstructors().OrderBy(c => c.GetParameters().Length))
            {
                try { return c.Invoke(c.GetParameters().Select(p => p.HasDefaultValue ? (p.DefaultValue is DBNull ? null : p.DefaultValue) : Make(p.ParameterType, depth + 1)).ToArray()); }
                catch (TargetInvocationException) { }
            }
            return null;
        }
    }
}
