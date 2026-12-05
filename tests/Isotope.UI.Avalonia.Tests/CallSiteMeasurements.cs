using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Xunit;
using F = Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// What stamping <see cref="Element.CallSite"/> costs a render (#155, research): one tree of 1,101 elements (a column of
/// 100 rows, each a row of 9 children: texts, a button, a check box, a progress bar and a border around a text) built
/// five ways:
/// <list type="bullet">
/// <item><c>none</c>: Isotope's factories as they are; nothing stamps.</item>
/// <item><c>intercept-off</c> and <c>intercept-on</c>: each factory call through a method with the body upstream's
/// source-map generator emits for it (spec 010: call the factory; return it when the runtime flag is off or it already has
/// a call site; else <c>with { CallSite = … }</c>, a copy), with the flag off and on. An interceptor is an ordinary static
/// call once compiled, so a hand-written one costs what a generated one does.</item>
/// <item><c>inplace-on</c>: the same, but writing the call site into the element the factory just built instead of copying
/// it (what an interceptor could do through a stamp method of the library's).</item>
/// <item><c>callerinfo</c>: factories with <c>[CallerFilePath]</c> and <c>[CallerLineNumber]</c> parameters that write the
/// call site as they build the element. The containers take <c>params</c>, so they can't have them, and stay unstamped.</item>
/// </list>
/// For each: the elements built and their allocation, the first render (mount), an equal render (every element skipped)
/// and a render that changes one text per row, through the reconciler into a detached root (no layout), timed as the
/// median of many after a warm-up; then the mounted controls whose element the reconciler recorded, and those whose
/// element has a call site. Rounds interleave the ways, so a drift in the machine reaches each alike. Last, for scale, the
/// tree built with each call site read from the stack (<c>stackframe</c>, spec 010's approach 5).
/// <para>
/// With the real generator (#155): a build with <c>IsotopeSourceMap</c> (<c>-p:IsotopeSourceMap=true</c> in Release)
/// intercepts every factory call here, so <c>none</c> becomes <c>generator-off</c> (the real interceptors with
/// <see cref="Diagnostics.IsotopeSourceMap.Enabled"/> off) and <c>generator-on</c> is added; the hand-written ways, whose
/// factory calls would go through the real interceptors too, are left out of that build.
/// </para>
/// Not tests: they run only when ISOTOPE_MEASURE names the file to append the lines to
/// (<c>DOTNET_TieredCompilation=0 ISOTOPE_MEASURE=&lt;file&gt; dotnet test tests/Isotope.UI.Avalonia.Tests -c Release
/// -f net10.0 --filter FullyQualifiedName~CallSiteMeasurements</c>; see <see cref="FlexPanelMeasurements"/> for why
/// optimised).
/// </summary>
public sealed class CallSiteMeasurements
{
    public static bool Measuring => Environment.GetEnvironmentVariable("ISOTOPE_MEASURE") is { Length: > 0 };

    private static void Log(string s) => File.AppendAllText(Environment.GetEnvironmentVariable("ISOTOPE_MEASURE")!, s + "\n");

    private const int Rows = 100;

    // A path as a deterministic build maps it: what a generated interceptor's literal holds.
    private const string File_ = "/_/tests/Isotope.UI.Avalonia.Tests/CallSiteMeasurements.cs";

    // The element's CallSite is init-only, in its bucket of rarely set members (#160): the bucket's field, for the in-place
    // stamp and the caller-info factories, which write a bucket holding the call site as the init setter does. Resolved
    // only at run time: ElementExtrasTests calls SetCallSite, so a rename of the field fails a test that isn't skipped.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_extras")]
    private static extern ref ElementExtras? ExtrasField(Element element);

    internal static void SetCallSite(Element element, SourceLocation site)
    {
        ref var extras = ref ExtrasField(element);
        extras = (extras ?? ElementExtras.Empty) with { CallSite = site };
    }

    private static readonly Action OnEdit = () => { };
    private static readonly Action<bool> OnChecked = _ => { };

    // ── The runtime flag, as the vendored IsotopeSourceMap.Enabled (upstream's ReactorSourceMap) reads it ──────────

    private static int s_enabled;
    private static bool Enabled => Volatile.Read(ref s_enabled) != 0;

    // ── none ──────────────────────────────────────────────────────────────────────────────────────────

    private static Element BuildNone(int tick)
    {
        var rows = new Element?[Rows];
        for (int i = 0; i < Rows; i++)
            rows[i] = F.HStack(
                F.TextBlock("name"),
                F.TextBlock(tick % 2 == 0 ? "even" : "odd"),
                F.TextBlock("unit").Margin(4),
                F.Button("Edit", OnEdit),
                F.CheckBox(true, OnChecked),
                F.ProgressBar(50),
                F.TextBlock("a"),
                F.TextBlock("b"),
                F.Border(F.TextBlock("c")));
        return F.VStack(rows);
    }

    // ── intercept: upstream's emitted body, one method per call site ──────────────────────────────────

    private static T Intercept<T>(T e, int line, int column) where T : Element
    {
        if (!Enabled) return e;
        if (e.CallSite is not null) return e;
        return e with { CallSite = new SourceLocation(File_, line, column) };
    }

    // Each call site's interceptor is its own method with its own literal, as the generator writes them; the shared
    // Intercept<T> above is inlined into each.
    private static StackPanelElement I_VStack(Element?[] c) => Intercept(F.VStack(c), 101, 9);
    private static StackPanelElement I_HStack(params Element?[] c) => Intercept(F.HStack(c), 102, 9);
    private static TextBlockElement I_Text1(string t) => Intercept(F.TextBlock(t), 103, 13);
    private static TextBlockElement I_Text2(string t) => Intercept(F.TextBlock(t), 104, 13);
    private static TextBlockElement I_Text3(string t) => Intercept(F.TextBlock(t), 105, 13);
    private static ButtonElement I_Button(string t, Action a) => Intercept(F.Button(t, a), 106, 13);
    private static CheckBoxElement I_CheckBox(bool v, Action<bool> a) => Intercept(F.CheckBox(v, a), 107, 13);
    private static ProgressBarElement I_Progress(double v) => Intercept(F.ProgressBar(v), 108, 13);
    private static TextBlockElement I_Text4(string t) => Intercept(F.TextBlock(t), 109, 13);
    private static TextBlockElement I_Text5(string t) => Intercept(F.TextBlock(t), 110, 13);
    private static BorderElement I_Border(Element c) => Intercept(F.Border(c), 111, 13);
    private static TextBlockElement I_Text6(string t) => Intercept(F.TextBlock(t), 111, 20);

    private static Element BuildIntercept(int tick)
    {
        var rows = new Element?[Rows];
        for (int i = 0; i < Rows; i++)
            rows[i] = I_HStack(
                I_Text1("name"),
                I_Text2(tick % 2 == 0 ? "even" : "odd"),
                I_Text3("unit").Margin(4),
                I_Button("Edit", OnEdit),
                I_CheckBox(true, OnChecked),
                I_Progress(50),
                I_Text4("a"),
                I_Text5("b"),
                I_Border(I_Text6("c")));
        return I_VStack(rows);
    }

    // ── inplace: the same, writing the stamp into the element just built ─────────────────────────────

    private static T InPlace<T>(T e, int line, int column) where T : Element
    {
        if (!Enabled) return e;
        if (e.CallSite is not null) return e;
        SetCallSite(e, new SourceLocation(File_, line, column));
        return e;
    }

    private static StackPanelElement P_VStack(Element?[] c) => InPlace(F.VStack(c), 101, 9);
    private static StackPanelElement P_HStack(params Element?[] c) => InPlace(F.HStack(c), 102, 9);
    private static TextBlockElement P_Text1(string t) => InPlace(F.TextBlock(t), 103, 13);
    private static TextBlockElement P_Text2(string t) => InPlace(F.TextBlock(t), 104, 13);
    private static TextBlockElement P_Text3(string t) => InPlace(F.TextBlock(t), 105, 13);
    private static ButtonElement P_Button(string t, Action a) => InPlace(F.Button(t, a), 106, 13);
    private static CheckBoxElement P_CheckBox(bool v, Action<bool> a) => InPlace(F.CheckBox(v, a), 107, 13);
    private static ProgressBarElement P_Progress(double v) => InPlace(F.ProgressBar(v), 108, 13);
    private static TextBlockElement P_Text4(string t) => InPlace(F.TextBlock(t), 109, 13);
    private static TextBlockElement P_Text5(string t) => InPlace(F.TextBlock(t), 110, 13);
    private static BorderElement P_Border(Element c) => InPlace(F.Border(c), 111, 13);
    private static TextBlockElement P_Text6(string t) => InPlace(F.TextBlock(t), 111, 20);

    private static Element BuildInPlace(int tick)
    {
        var rows = new Element?[Rows];
        for (int i = 0; i < Rows; i++)
            rows[i] = P_HStack(
                P_Text1("name"),
                P_Text2(tick % 2 == 0 ? "even" : "odd"),
                P_Text3("unit").Margin(4),
                P_Button("Edit", OnEdit),
                P_CheckBox(true, OnChecked),
                P_Progress(50),
                P_Text4("a"),
                P_Text5("b"),
                P_Border(P_Text6("c")));
        return P_VStack(rows);
    }

    // ── callerinfo: factories with caller-info parameters, writing the stamp as they build ────────────

    private static T Stamped<T>(T e, string file, int line) where T : Element
    {
        SetCallSite(e, new SourceLocation(file, line, 0)); // what `new(...) { CallSite = … }` in the factory writes
        return e;
    }

    private static TextBlockElement C_TextBlock(string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Stamped(F.TextBlock(text), file, line);
    private static ButtonElement C_Button(string content, Action? onClick = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Stamped(F.Button(content, onClick), file, line);
    private static CheckBoxElement C_CheckBox(Optional<bool?> isChecked = default, Action<bool>? onIsCheckedChanged = null, string? content = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Stamped(F.CheckBox(isChecked, onIsCheckedChanged, content), file, line);
    private static ProgressBarElement C_ProgressBar(double value, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Stamped(F.ProgressBar(value), file, line);
    private static BorderElement C_Border(Element? child, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Stamped(F.Border(child), file, line);

    private static Element BuildCallerInfo(int tick)
    {
        var rows = new Element?[Rows];
        for (int i = 0; i < Rows; i++)
            rows[i] = F.HStack( // params: no caller-info parameter can follow it
                C_TextBlock("name"),
                C_TextBlock(tick % 2 == 0 ? "even" : "odd"),
                C_TextBlock("unit").Margin(4),
                C_Button("Edit", OnEdit),
                C_CheckBox(true, OnChecked),
                C_ProgressBar(50),
                C_TextBlock("a"),
                C_TextBlock("b"),
                C_Border(C_TextBlock("c")));
        return F.VStack(rows);
    }

    // ── stackframe: the call site read from the stack (spec 010's approach 5), for scale ──────────────

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T Frame<T>(T e) where T : Element
    {
        var frame = new StackFrame(2, needFileInfo: true);
        SetCallSite(e, new SourceLocation(frame.GetFileName() ?? "", frame.GetFileLineNumber(), frame.GetFileColumnNumber()));
        return e;
    }

    [MethodImpl(MethodImplOptions.NoInlining)] private static TextBlockElement S_TextBlock(string t) => Frame(F.TextBlock(t));
    [MethodImpl(MethodImplOptions.NoInlining)] private static ButtonElement S_Button(string t, Action a) => Frame(F.Button(t, a));
    [MethodImpl(MethodImplOptions.NoInlining)] private static CheckBoxElement S_CheckBox(bool v, Action<bool> a) => Frame(F.CheckBox(v, a));
    [MethodImpl(MethodImplOptions.NoInlining)] private static ProgressBarElement S_Progress(double v) => Frame(F.ProgressBar(v));
    [MethodImpl(MethodImplOptions.NoInlining)] private static BorderElement S_Border(Element c) => Frame(F.Border(c));
    [MethodImpl(MethodImplOptions.NoInlining)] private static StackPanelElement S_HStack(params Element?[] c) => Frame(F.HStack(c));
    [MethodImpl(MethodImplOptions.NoInlining)] private static StackPanelElement S_VStack(Element?[] c) => Frame(F.VStack(c));

    private static Element BuildStackFrame(int tick)
    {
        var rows = new Element?[Rows];
        for (int i = 0; i < Rows; i++)
            rows[i] = S_HStack(
                S_TextBlock("name"),
                S_TextBlock(tick % 2 == 0 ? "even" : "odd"),
                S_TextBlock("unit").Margin(4),
                S_Button("Edit", OnEdit),
                S_CheckBox(true, OnChecked),
                S_Progress(50),
                S_TextBlock("a"),
                S_TextBlock("b"),
                S_Border(S_TextBlock("c")));
        return S_VStack(rows);
    }

    // ── Measuring ─────────────────────────────────────────────────────────────────────────────────────

    // Flag: the hand-written interceptors' flag; SourceMap: the real one, IsotopeSourceMap.Enabled.
    private sealed record Way(string Name, Func<int, Element> Build, bool Flag, bool SourceMap = false);

    private static readonly Way[] Ways = SourceMapTests.Intercepted
        ?
        [
            new("generator-off", BuildNone, false),
            new("generator-on", BuildNone, false, SourceMap: true),
        ]
        :
        [
            new("none", BuildNone, false),
            new("intercept-off", BuildIntercept, false),
            new("intercept-on", BuildIntercept, true),
            new("inplace-on", BuildInPlace, true),
            new("callerinfo", BuildCallerInfo, false),
        ];

    private static int CountElements(Element e, out int stamped)
    {
        int count = 1;
        stamped = e.CallSite is null ? 0 : 1;
        IEnumerable<Element> children = e switch
        {
            StackPanelElement s => s.Children,
            BorderElement { Child: { } c } => [c],
            _ => [],
        };
        foreach (var child in children)
        {
            count += CountElements(child, out var s);
            stamped += s;
        }
        return count;
    }

    // The median time and the bytes allocated per call, of `reps` calls after `warmup` untimed ones.
    private static (double Ms, double Bytes) Time(int warmup, int reps, Action<int> act)
    {
        for (int i = 0; i < warmup; i++) act(i);
        var times = new double[reps];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < reps; i++)
        {
            var start = Stopwatch.GetTimestamp(); // no Stopwatch object, so the bytes are the call's alone
            act(warmup + i);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)reps;
        Array.Sort(times);
        return (times[reps / 2], bytes);
    }

    private static IEnumerable<Control> Controls(Control? root)
    {
        if (root is null) yield break;
        yield return root;
        IEnumerable<Control> children = root switch
        {
            Panel p => p.Children,
            Decorator { Child: { } c } => [c],
            ContentControl { Content: Control c } => [c],
            _ => [],
        };
        foreach (var child in children)
            foreach (var c in Controls(child))
                yield return c;
    }

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Render_cost()
    {
        Log($"call sites, {Environment.Version}, tiered compilation {(Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") == "0" ? "off" : "on")}");
        try
        {
            for (int round = 1; round <= 3; round++)
            {
                foreach (var way in Ways)
                {
                    Volatile.Write(ref s_enabled, way.Flag ? 1 : 0);
                    Diagnostics.IsotopeSourceMap.Enabled = way.SourceMap;
                    var sample = way.Build(0);
                    var elements = CountElements(sample, out var stamped);

                    var build = Time(20, 101, tick => GC.KeepAlive(way.Build(tick)));

                    // The first render of a fresh host, a few times.
                    var mounts = new double[7];
                    TestHost? host = null;
                    for (int m = 0; m < mounts.Length; m++)
                    {
                        if (host is not null) host.Unmount();
                        var start = Stopwatch.GetTimestamp();
                        host = new TestHost(() => way.Build(0));
                        mounts[m] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    }
                    Array.Sort(mounts);

                    int tick = 0;
                    var current = host!;
                    var renderTick = 0;
                    var equalHost = new TestHost(() => way.Build(renderTick));
                    var skippedBefore = equalHost.Reconciler.DebugElementsSkipped;
                    var equal = Time(20, 101, _ => equalHost.Render());
                    var skipped = (equalHost.Reconciler.DebugElementsSkipped - skippedBefore) / 121;
                    var changeHost = new TestHost(() => way.Build(++tick));
                    var change = Time(20, 101, _ => changeHost.Render());

                    // Which mounted controls carry their element, and which of those elements carry a call site.
                    var controls = Controls(changeHost.Root.Child).ToList();
                    int tagged = controls.Count(c => Reconciler.GetMountedElement(c) is not null);
                    int located = controls.Count(c => Reconciler.GetMountedElement(c)?.CallSite is not null);
                    var read = Time(20, 101, _ =>
                    {
                        int found = 0;
                        foreach (var c in controls)
                            if (Reconciler.GetMountedElement(c)?.CallSite is { } site) found += site.LineNumber;
                        GC.KeepAlive(found);
                    });

                    Log($"round {round} {way.Name}: {elements} elements, {stamped} stamped; build {build.Ms:F3} ms, {build.Bytes:F0} B; " +
                        $"mount {mounts[mounts.Length / 2]:F2} ms; equal render {equal.Ms:F3} ms, {equal.Bytes:F0} B, {skipped} skips; " +
                        $"one text per row changed {change.Ms:F3} ms, {change.Bytes:F0} B; " +
                        $"{controls.Count} controls, {tagged} with their element, {located} with a call site; reading them {read.Ms * 1000:F1} µs");
                    current.Unmount();
                    equalHost.Unmount();
                    changeHost.Unmount();
                }
            }

            // The stack read, for scale: building only, fewer runs (it is slow).
            Volatile.Write(ref s_enabled, 0);
            var frameElements = CountElements(BuildStackFrame(0), out var frameStamped);
            var frame = Time(2, 11, tick => GC.KeepAlive(BuildStackFrame(tick)));
            Log($"stackframe: {frameElements} elements, {frameStamped} stamped; build {frame.Ms:F3} ms, {frame.Bytes:F0} B");
        }
        finally
        {
            Volatile.Write(ref s_enabled, 0);
            Diagnostics.IsotopeSourceMap.Enabled = false;
        }
    }

    // Two records alike but for a `SourceLocation?` property: what the slot adds to every element, stamped or not.
    private sealed record WithSlot(string Text) { public SourceLocation? CallSite { get; init; } }
    private sealed record WithoutSlot(string Text);

    /// <summary>
    /// The size of the call-site slot every element carries today, stamped or not, and of a few elements; and the factories'
    /// shape: how many there are, how many take <c>params</c> (and so can't take caller-info parameters after it), and how
    /// many are generic.
    /// </summary>
    [Fact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Slot_and_factories()
    {
        static double Bytes(Func<object> make)
        {
            for (int i = 0; i < 100; i++) GC.KeepAlive(make());
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++) GC.KeepAlive(make());
            return (GC.GetAllocatedBytesForCurrentThread() - before) / 10_000.0;
        }
        var text = "x";
        Log($"slot: record with a SourceLocation? {Bytes(() => new WithSlot(text)):F0} B, without {Bytes(() => new WithoutSlot(text)):F0} B; " +
            $"TextBlockElement {Bytes(() => new TextBlockElement(text)):F0} B, ButtonElement {Bytes(() => new ButtonElement(text)):F0} B, " +
            $"ProgressBarElement {Bytes(() => new ProgressBarElement(1)):F0} B");

        var factories = typeof(Factories).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(m => typeof(Element).IsAssignableFrom(m.ReturnType))
            .ToList();
        int withParams = factories.Count(m => m.GetParameters().Any(p => p.IsDefined(typeof(ParamArrayAttribute), false)));
        int generic = factories.Count(m => m.IsGenericMethodDefinition);
        int names = factories.Select(m => m.Name).Distinct().Count();
        int paramsNames = factories.Where(m => m.GetParameters().Any(p => p.IsDefined(typeof(ParamArrayAttribute), false)))
            .Select(m => m.Name).Distinct().Count();
        Log($"factories: {factories.Count} public methods returning an element ({names} names), {withParams} with params ({paramsNames} names), {generic} generic");
    }
}
