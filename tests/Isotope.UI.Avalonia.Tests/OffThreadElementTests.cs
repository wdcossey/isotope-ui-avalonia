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
        var (report, threw, made, registered) = InFreshAvalonia<(string, string[], int, int)>(nameof(Fresh.CallEveryFactoryAndModifier));
        Assert.True(made >= 90, $"only {made} elements were made, so the sweep doesn't cover the factories\n{report}");
        Assert.True(registered == 0, $"{registered} Avalonia properties were registered\n{report}");
        // A call that throws on the made-up arguments never reaches what it would register, so the sweep doesn't cover it.
        // None does today: teach the sweep to call a new one (Make, StandIns), or list it in NotCovered with the reason.
        Assert.Equal(NotCovered, threw);
    }

    [Fact]
    public void A_records_descriptor_is_built_at_its_first_read_not_when_the_record_is_made()
    {
        var (afterRecord, afterDescriptor) = InFreshAvalonia<(int, int)>(nameof(Fresh.MakeATextBlockThenReadItsDescriptor));
        Assert.Equal(0, afterRecord);
        // Reading the descriptor (as the first mount does, on the UI thread) registers the text block's properties.
        Assert.True(afterDescriptor > 50, $"{afterDescriptor} properties registered by TextBlockElement.Descriptor");
    }

    // The factories and modifiers the sweep can't call, each with the reason; none today.
    private static readonly string[] NotCovered = [];

    [Fact]
    public void The_sweep_skips_only_the_listed_extensions_that_take_an_element_and_return_none()
    {
        // The sweep calls modifiers: extension methods that take an element and return one. These take one and return
        // something else, so it skips them; a new one is listed here with the reason, so it can't slip past unseen.
        var skipped = typeof(Factories).Assembly.GetExportedTypes()
            .Where(t => t is { IsAbstract: true, IsSealed: true })
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.IsDefined(typeof(ExtensionAttribute), false) && Fresh.ReceivesAnElement(m) && !Fresh.ReturnsAnElement(m))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(NotModifiers.Keys.Order(StringComparer.Ordinal).ToArray(), skipped);
    }

    // Extensions that take an element but aren't modifiers, each with what it does instead.
    private static readonly Dictionary<string, string> NotModifiers = new()
    {
        ["FocusExtensions.GetFocus"] = "reads the focus name a .Focus(...) modifier set",
        ["ValidateExtensions.GetValidation"] = "reads the validation a .Validate(...) modifier set (#319)",
        ["ValidationRuleDsl.Evaluate"] = "evaluates a validation rule against a context (#319)",
        ["ValidationRuleDsl.EvaluateAsync"] = "evaluates an async validation rule against a context (#319)",
    };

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
        /// Calls every public factory, then every public modifier (an extension method on an element that returns one) on one element of
        /// each type it takes, with made-up arguments. Returns a line for each call that registered properties, the
        /// methods that threw on every call (so never ran to the end), the elements made, and the properties registered.
        /// </summary>
        public static (string, string[], int, int) CallEveryFactoryAndModifier()
        {
            if (AssemblyLoadContext.GetLoadContext(typeof(global::Avalonia.AvaloniaProperty).Assembly)?.Name != nameof(FreshContext))
                throw new InvalidOperationException("not in the fresh context");
            var start = Registered();
            var report = new System.Text.StringBuilder();
            var made = new List<Element>();
            var threw = new SortedSet<string>(StringComparer.Ordinal);
            string Name(MethodInfo m) => $"{m.DeclaringType!.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})";
            // Calls the method once; false when it threw.
            bool Call(MethodInfo method, Element? receiver)
            {
                var before = Registered();
                var ran = true;
                try
                {
                    var m = method.IsGenericMethodDefinition ? Closed(method, receiver) : method;
                    var args = m.GetParameters().Select((p, i) => receiver is not null && i == 0 ? receiver : Arg(p)).ToArray();
                    if (m.Invoke(null, args) is Element e && receiver is null) made.Add(e);
                }
                catch (Exception e) when (e is TargetInvocationException or ArgumentException or InvalidOperationException) { ran = false; }
                if (Registered() != before) report.AppendLine($"{Name(method)} registered {Registered() - before}");
                return ran;
            }
            var library = typeof(Factories).Assembly;
            foreach (var f in typeof(Factories).GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.Name).ThenBy(m => m.GetParameters().Length))
                if (!Call(f, null)) threw.Add(Name(f));
            var modifiers = library.GetExportedTypes()
                .Where(t => t is { IsAbstract: true, IsSealed: true })
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.IsDefined(typeof(ExtensionAttribute), false) && ReceivesAnElement(m) && ReturnsAnElement(m))
                .OrderBy(m => m.DeclaringType!.Name).ThenBy(m => m.Name).ThenBy(m => m.GetParameters().Length);
            // One element of each type made, so a modifier that branches on the element's type runs each branch.
            var kinds = made.GroupBy(e => e.GetType()).Select(g => g.First()).ToArray();
            foreach (var m in modifiers)
            {
                var receivers = kinds.Where(e => Accepts(m, e)).ToArray();
                if (receivers.Length == 0) { threw.Add(Name(m) + " (no element of its type)"); continue; }
                var ranOnce = false;
                foreach (var r in receivers) ranOnce |= Call(m, r);
                if (!ranOnce) threw.Add(Name(m));
            }
            return (report.ToString(), threw.ToArray(), made.Count, Registered() - start);
        }

        // Whether the modifier takes the element as its receiver (for a generic receiver, as its type argument).
        private static bool Accepts(MethodInfo m, Element e)
        {
            var receiver = m.GetParameters()[0].ParameterType;
            if (!receiver.IsGenericParameter) return receiver.IsInstanceOfType(e);
            return receiver.GetGenericParameterConstraints().All(c => c.IsAssignableFrom(e.GetType()));
        }

        // A modifier returns an element; an extension that does something with one (a validation rule's Evaluate, #319) isn't.
        internal static bool ReturnsAnElement(MethodInfo m) =>
            m.ReturnType.IsGenericParameter
                ? m.ReturnType.GetGenericParameterConstraints().Any(typeof(Element).IsAssignableFrom)
                : typeof(Element).IsAssignableFrom(m.ReturnType);

        internal static bool ReceivesAnElement(MethodInfo m)
        {
            var receiver = m.GetParameters()[0].ParameterType;
            if (receiver.IsGenericParameter) return receiver.GetGenericParameterConstraints().Any(typeof(Element).IsAssignableFrom);
            return typeof(Element).IsAssignableFrom(receiver);
        }

        // The generic method closed over the receiver's type (for a modifier's receiver) and, for each other type parameter,
        // the first of a few stand-ins its constraints accept.
        private static MethodInfo Closed(MethodInfo method, Element? receiver)
        {
            var receiverType = receiver is null ? null : method.GetParameters()[0].ParameterType;
            var parameters = method.GetGenericArguments();
            var choices = parameters.Select(g => g == receiverType ? [receiver!.GetType()] : StandIns).ToArray();
            foreach (var combination in Combinations(choices))
            {
                try { return method.MakeGenericMethod(combination); }
                catch (ArgumentException) { } // a constraint isn't met
            }
            throw new ArgumentException($"no stand-in types meet {method.Name}'s constraints");
        }

        private static IEnumerable<Type[]> Combinations(Type[][] choices) => choices.Length == 0
            ? [[]]
            : from first in choices[0] from rest in Combinations(choices[1..]) select (Type[])[first, .. rest];

        // Control (last) for a typed ref's control type (#157): naming the type registers nothing, making one would.
        private static readonly Type[] StandIns =
            [typeof(string), typeof(int), typeof(Keyed), typeof(Plain), typeof(WithProps), typeof(Element), typeof(global::Avalonia.Controls.Control)];

        public sealed record Keyed(string Key) : IIsotopeKeyed
        {
            public Keyed() : this("k") { }
        }

        public sealed class Plain : Component
        {
            public override Element Render() => new TextBlockElement("a");
        }

        public sealed class WithProps : Component<string>
        {
            public override Element Render() => new TextBlockElement(Props);
        }

        private static object? Arg(ParameterInfo p) =>
            p.HasDefaultValue && !(p.ParameterType == typeof(string) && p.DefaultValue is null) ? (p.DefaultValue is DBNull ? null : p.DefaultValue) : Make(p.ParameterType, 0);

        // A made-up value of a type: a colour name for a string (a brush modifier parses it), empty collections, a delegate
        // that returns a default or a text block, a record made with its smallest constructor (for an abstract one of
        // ours, the first type deriving from it). Never an Avalonia object (a brush, a control): null instead, since making
        // one would register its type's properties, hiding the same registration by the call. So a branch that runs
        // only with a non-null Avalonia argument isn't covered.
        private static object? Make(Type t, int depth)
        {
            if (depth > 3) return null;
            if (t == typeof(string)) return "Red";
            if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 0);
            if (t.IsValueType) return Activator.CreateInstance(t);
            if (t.IsGenericType && t.GetGenericTypeDefinition() is var g && (g == typeof(IReadOnlyList<>) || g == typeof(IEnumerable<>) || g == typeof(IList<>)))
                return Array.CreateInstance(t.GetGenericArguments()[0], 0);
            if (t == typeof(Element) || t == typeof(object)) return new TextBlockElement("a");
            // A typed element ref (#157) has no public constructor: TypedElementRef makes one.
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Isotope.UI.Input.ElementRef<>))
                return typeof(Isotope.UI.Input.TypedElementRef).GetMethod(nameof(Isotope.UI.Input.TypedElementRef.Create))!
                    .MakeGenericMethod(t.GetGenericArguments()).Invoke(null, null);
            // A navigation handle (#189) has no public constructor: one over a stack of a made-up route.
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Isotope.UI.Navigation.NavigationHandle<>))
            {
                var route = t.GetGenericArguments()[0];
                var stack = Activator.CreateInstance(typeof(Isotope.UI.Navigation.NavigationStack<>).MakeGenericType(route), Make(route, depth + 1));
                return Activator.CreateInstance(t, BindingFlags.NonPublic | BindingFlags.Instance, null, [stack], null);
            }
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
