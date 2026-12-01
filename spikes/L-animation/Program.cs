// Run from this folder: dotnet run -c Release [-- <controls> <runs>]   (defaults 1000 and 5; README.md)
// Spike L (#234): how Reactor's animation maps onto Avalonia 12. Headless (no OS window), Skia and the Fluent theme, as
// the library's tests. Time is real: Avalonia's headless render timer pulses the animation clock with a stopwatch's
// elapsed time on each ForceRenderTimerTick, so a probe writes a value, ticks once (the transition's time 0), waits,
// ticks again and reads the animated value. Every probe prints what it measured, and a check that fails is counted.
//   1. The recommended mechanism, per channel: Opacity with a DoubleTransition on the control, Scale, Rotation and
//      Translation as a TransformGroup (ScaleTransform, RotateTransform, TranslateTransform) in RenderTransform, each
//      transform with its own Transitions. Mid-flight values, final values.
//   2. The alternative: one TransformOperations in RenderTransform with one TransformOperationsTransition.
//   3. The rules the reconciler has to keep: no animation on mount, a retarget starts where the value is, an equal
//      write doesn't restart, rebuilding the Transitions mid-flight cuts the animation, transitions per channel, a
//      value declared with its transition animates, removal clears, and the theme's transitions stay beside ours.
//   4. End to end through the library's reconciler: the existing .Opacity() modifier with a transition attached.
//   5. The Fluent theme: which controls set Transitions or RenderTransform on themselves (what a local value replaces).
//   6. Cost: <controls> Borders updated (all four channels, then translation only) with no transitions, per channel
//      and as operations, and the frames that follow; a baseline rewrites the values every frame without transitions.
//   7. The compositor (the "later" route): implicit animations on a control's composition visual (Offset, the
//      layout animation; Translation; Opacity), read from rendered frames.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

int controls = 1000, runs = 5;
if ((args.Length > 0 && !int.TryParse(args[0], out controls)) || (args.Length > 1 && !int.TryParse(args[1], out runs))
    || controls < 10 || runs < 1)
{
    Console.Error.WriteLine("usage: [<controls> (at least 10)] [<runs> (at least 1)]");
    return 1;
}

var session = HeadlessUnitTestSession.StartNew(typeof(ProbeApp));
var failures = await session.Dispatch(() => new Probes(controls, runs).Run(), CancellationToken.None);
// The headless session's dispatcher thread keeps the process alive (disposing the session waits on it), so exit.
Environment.Exit(failures == 0 ? 0 : 2);
return 0;

sealed class ProbeApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ProbeApp>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>A transition as the alpha's modifiers would declare it: a duration and an easing.</summary>
sealed record TransitionSpec(TimeSpan Duration, Easing Easing);

/// <summary>
/// The prototype of the modifiers the alpha adds to ElementModifiers, with Avalonia value types: Scale and Translation
/// as <see cref="Vector"/> (x, y), Rotation in degrees clockwise (Avalonia's RotateTransform.Angle, Reactor's unit).
/// </summary>
sealed record VisualMods(
    double? Opacity = null, Vector? Scale = null, double? Rotation = null, Vector? Translation = null,
    TransitionSpec? OpacityTransition = null, TransitionSpec? ScaleTransition = null,
    TransitionSpec? RotationTransition = null, TransitionSpec? TranslationTransition = null)
{
    public bool HasTransform => Scale is not null || Rotation is not null || Translation is not null
        || ScaleTransition is not null || RotationTransition is not null || TranslationTransition is not null;
}

/// <summary>
/// The recommended write path, as the reconciler's ApplyModifiers would run it. A value is written only when it differs
/// from the last render's (as the library's other modifiers), and a transition is rebuilt only when its declaration
/// changed. The transforms are created at the first transform modifier and dropped, with RenderTransform cleared, when
/// the last one goes. On a control in the visual tree the transitions go first, so a value declared together with its
/// transition animates; on a control not yet in the tree the values go first, because a transform isn't a visual and
/// its transitions run while detached (a control's own transitions are off until it is attached). The opacity
/// transition joins the transitions the theme sets on the control rather than replacing them.
/// </summary>
static class PerChannel
{
    internal sealed class Channels
    {
        public ScaleTransform Scale { get; } = new();
        public RotateTransform Rotate { get; } = new();
        public TranslateTransform Translate { get; } = new();
        public TransformGroup Group { get; } = new();

        public Channels()
        {
            // Scale, then rotation, about RenderTransformOrigin, then the translation: WinUI's order for a visual's
            // Scale, RotationAngle and Translation. A translation after the conjugation by the origin is the same.
            Group.Children.Add(Scale);
            Group.Children.Add(Rotate);
            Group.Children.Add(Translate);
        }
    }

    /// <summary>The control's declared opacity transition, kept so the theme's can be merged in again on attach.</summary>
    private sealed class OpacityState
    {
        public DoubleTransition? Transition;
        public bool Hooked;
    }

    private static readonly ConditionalWeakTable<Control, Channels> s_channels = new();
    private static readonly ConditionalWeakTable<Control, OpacityState> s_opacity = new();

    public static Channels? Of(Control c) => s_channels.TryGetValue(c, out var ch) ? ch : null;

    public static void Apply(Control c, VisualMods? old, VisualMods mods)
    {
        bool attached = c.IsAttachedToVisualTree();
        if (attached) WriteTransitions(c, old, mods);
        WriteValues(c, old, mods);
        if (!attached) WriteTransitions(c, old, mods);
        if (!mods.HasTransform && s_channels.TryGetValue(c, out _))
        {
            s_channels.Remove(c);
            c.ClearValue(Visual.RenderTransformProperty);
        }
    }

    private static void WriteValues(Control c, VisualMods? old, VisualMods mods)
    {
        if (old?.Opacity != mods.Opacity)
        {
            if (mods.Opacity is { } o) c.Opacity = o;
            else c.ClearValue(Visual.OpacityProperty);
        }
        if (!mods.HasTransform) return;
        var ch = Ensure(c);
        if (old?.Scale != mods.Scale)
        {
            var s = mods.Scale ?? new Vector(1, 1);
            ch.Scale.ScaleX = s.X;
            ch.Scale.ScaleY = s.Y;
        }
        if (old?.Rotation != mods.Rotation) ch.Rotate.Angle = mods.Rotation ?? 0;
        if (old?.Translation != mods.Translation)
        {
            var t = mods.Translation ?? default;
            ch.Translate.X = t.X;
            ch.Translate.Y = t.Y;
        }
    }

    private static void WriteTransitions(Control c, VisualMods? old, VisualMods mods)
    {
        if (old?.OpacityTransition != mods.OpacityTransition) SetOpacityTransition(c, mods.OpacityTransition);
        if (!mods.HasTransform) return;
        var ch = Ensure(c);
        if (old?.ScaleTransition != mods.ScaleTransition)
            ch.Scale.Transitions = Build(mods.ScaleTransition, ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty);
        if (old?.RotationTransition != mods.RotationTransition)
            ch.Rotate.Transitions = Build(mods.RotationTransition, RotateTransform.AngleProperty);
        if (old?.TranslationTransition != mods.TranslationTransition)
            ch.Translate.Transitions = Build(mods.TranslationTransition, TranslateTransform.XProperty, TranslateTransform.YProperty);
    }

    private static Channels Ensure(Control c)
    {
        if (!s_channels.TryGetValue(c, out var ch))
        {
            ch = new Channels();
            s_channels.Add(c, ch);
            c.RenderTransform = ch.Group;
        }
        return ch;
    }

    private static void SetOpacityTransition(Control c, TransitionSpec? spec)
    {
        var state = s_opacity.GetOrCreateValue(c);
        state.Transition = spec is null ? null
            : new DoubleTransition { Property = Visual.OpacityProperty, Duration = spec.Duration, Easing = spec.Easing };
        Merge(c, state);
        // The theme's styles reach the control when it is attached: merge again then, keeping the same transition
        // object, so the collection change doesn't restart or cut it.
        if (!state.Hooked)
        {
            state.Hooked = true;
            c.AttachedToVisualTree += (_, _) => Merge(c, state);
        }
    }

    // The theme's transitions (its style value, read with the local value cleared) plus the declared one, as a new
    // collection: the theme's is shared between controls and never mutated.
    private static void Merge(Control c, OpacityState state)
    {
        c.ClearValue(Animatable.TransitionsProperty);
        if (state.Transition is null) return;
        var list = new Transitions();
        if (c.Transitions is { } theme) list.AddRange(theme);
        list.Add(state.Transition);
        c.Transitions = list;
    }

    public static Transitions? Build(TransitionSpec? spec, params AvaloniaProperty[] properties)
    {
        if (spec is null) return null;
        var list = new Transitions();
        foreach (var p in properties)
            list.Add(new DoubleTransition { Property = p, Duration = spec.Duration, Easing = spec.Easing });
        return list;
    }
}

/// <summary>The alternative: the three channels as one TransformOperations, with one transition for all of them.</summary>
static class AsOperations
{
    public static TransformOperations Build(VisualMods m)
    {
        var b = TransformOperations.CreateBuilder(3);
        var s = m.Scale ?? new Vector(1, 1);
        var t = m.Translation ?? default;
        b.AppendScale(s.X, s.Y);
        b.AppendRotate((m.Rotation ?? 0) * Math.PI / 180);
        b.AppendTranslate(t.X, t.Y);
        return b.Build();
    }

    // The control's transitions list, kept and edited entry by entry, so changing one transition doesn't cut the other.
    private static readonly ConditionalWeakTable<Control, Transitions> s_lists = new();

    public static void Apply(Control c, VisualMods? old, VisualMods mods, bool skipEqual = true)
    {
        if (old?.Opacity != mods.Opacity)
        {
            if (mods.Opacity is { } o) c.Opacity = o;
            else c.ClearValue(Visual.OpacityProperty);
        }
        if (!skipEqual || old?.Scale != mods.Scale || old?.Rotation != mods.Rotation || old?.Translation != mods.Translation)
            c.RenderTransform = Build(mods);
        // One transition for the property: the first declared channel's timing stands for all three.
        var spec = mods.ScaleTransition ?? mods.RotationTransition ?? mods.TranslationTransition;
        var oldSpec = old is null ? null : old.ScaleTransition ?? old.RotationTransition ?? old.TranslationTransition;
        if (old is null || old.OpacityTransition != mods.OpacityTransition)
            Replace(c, Visual.OpacityProperty, mods.OpacityTransition is { } ot
                ? new DoubleTransition { Property = Visual.OpacityProperty, Duration = ot.Duration, Easing = ot.Easing } : null);
        if (old is null || spec != oldSpec)
            Replace(c, Visual.RenderTransformProperty, spec is not null
                ? new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = spec.Duration, Easing = spec.Easing } : null);
    }

    private static void Replace(Control c, AvaloniaProperty property, ITransition? transition)
    {
        if (!s_lists.TryGetValue(c, out var list))
        {
            if (transition is null) return;
            list = new Transitions();
            s_lists.Add(c, list);
            c.Transitions = list;
        }
        for (int i = list.Count - 1; i >= 0; i--)
            if (list[i] is TransitionBase t && t.Property == property) list.RemoveAt(i);
        if (transition is not null) list.Add(transition);
    }
}

sealed class Probes(int n, int runs)
{
    private static readonly Easing Linear = new LinearEasing();
    private static readonly TimeSpan D = TimeSpan.FromMilliseconds(600);
    private int _failures;
    private readonly List<Window> _windows = [];

    public int Run()
    {
        Console.WriteLine($"Spike L probes; Avalonia {typeof(Visual).Assembly.GetName().Version}; transitions {D.TotalMilliseconds} ms, linear");
        Section("1. Recommended: per-channel transitions (TransformGroup in RenderTransform, Opacity on the control)", PerChannelChannels);
        Section("2. Alternative: TransformOperations with one TransformOperationsTransition", OperationsChannels);
        Section("3. Rules the reconciler keeps", Rules);
        Section("4. End to end: the library's .Opacity() modifier, a transition attached in .Set(...)", EndToEnd);
        Section("5. Fluent theme census: Transitions and RenderTransform the theme sets on the control itself", ThemeCensus);
        Section($"6. Cost: {n} Borders in a window, medians of {runs} runs after a warm-up", Cost);
        Section("7. Compositor implicit animations, read from rendered frames", Compositor);
        foreach (var w in _windows) w.Close();
        Pump();
        Console.WriteLine(_failures == 0 ? "all checks passed" : $"{_failures} CHECK(S) FAILED");
        return _failures;
    }

    private void Section(string title, Action body)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        try { body(); }
        catch (Exception ex)
        {
            _failures++;
            Console.WriteLine($"  FAILED with {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void Check(bool ok, string what)
    {
        if (!ok) _failures++;
        Console.WriteLine($"  [{(ok ? "ok" : "FAIL")}] {what}");
    }

    // ════════════════════════════════════════════════════════════════════
    //  Time
    // ════════════════════════════════════════════════════════════════════

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Waits until <paramref name="since"/> reads <paramref name="ms"/>, then ticks; returns the elapsed ms.</summary>
    private static double At(Stopwatch since, double ms)
    {
        while (since.Elapsed.TotalMilliseconds < ms) Thread.Sleep(2);
        Pump();
        return since.Elapsed.TotalMilliseconds;
    }

    private Window Show(Control content, double width = 600, double height = 400)
    {
        var w = new Window { Width = width, Height = height, Background = Brushes.White, Content = content };
        w.Show();
        _windows.Add(w);
        Pump();
        return w;
    }

    private static Border Box() => new()
    {
        Width = 40, Height = 40, Background = Brushes.Red,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };

    private static double Progress(double from, double to, double value) => (value - from) / (to - from);

    // A mid-flight sample: the observed progress against the progress a linear transition started at the first tick
    // predicts for the elapsed time. A transition restarted on the way would lag it.
    private void OnTrack(string what, double p, double elapsed, double tolerance = 0.15)
    {
        var expected = Math.Min(1, elapsed / D.TotalMilliseconds);
        Check(p > 0.05 && p < 0.95 && Math.Abs(p - expected) < tolerance,
            $"{what}: at {elapsed:F0} ms progress {p:F2} (linear predicts {expected:F2})");
    }

    // ════════════════════════════════════════════════════════════════════
    //  1 and 2: the channels
    // ════════════════════════════════════════════════════════════════════

    private void PerChannelChannels()
    {
        var spec = new TransitionSpec(D, Linear);
        var boxes = Enumerable.Range(0, 4).Select(_ => Box()).ToArray();
        var start = new VisualMods(Opacity: 1, Scale: new Vector(1, 1), Rotation: 0, Translation: default,
            OpacityTransition: spec, ScaleTransition: spec, RotationTransition: spec, TranslationTransition: spec);
        foreach (var b in boxes) PerChannel.Apply(b, null, start);
        Show(new StackPanel { Children = { boxes[0], boxes[1], boxes[2], boxes[3] } });

        // One channel per box, so each reads its own progress.
        PerChannel.Apply(boxes[0], start, start with { Opacity = 0 });
        PerChannel.Apply(boxes[1], start, start with { Scale = new Vector(2, 2) });
        PerChannel.Apply(boxes[2], start, start with { Rotation = 90 });
        PerChannel.Apply(boxes[3], start, start with { Translation = new Vector(200, 0) });
        var t0 = Stopwatch.StartNew();
        Pump();
        var elapsed = At(t0, D.TotalMilliseconds / 2);
        var reads = new (string Name, double From, double To, double Value)[]
        {
            ("Opacity 1 -> 0", 1, 0, boxes[0].Opacity),
            ("Scale 1 -> 2", 1, 2, PerChannel.Of(boxes[1])!.Scale.ScaleX),
            ("Rotation 0 -> 90", 0, 90, PerChannel.Of(boxes[2])!.Rotate.Angle),
            ("Translation 0 -> 200", 0, 200, PerChannel.Of(boxes[3])!.Translate.X),
        };
        foreach (var (name, from, to, value) in reads)
            OnTrack($"{name}: value {value:F3}", Progress(from, to, value), elapsed);
        // The animated transform reaches the rendered matrix, not only the transform objects.
        var m = boxes[3].RenderTransform!.Value;
        Check(m.M31 > 10 && m.M31 < 190, $"Translation reaches RenderTransform.Value mid-flight: M31 = {m.M31:F1}");

        At(t0, D.TotalMilliseconds + 100);
        Check(boxes[0].Opacity == 0 && PerChannel.Of(boxes[1])!.Scale.ScaleX == 2
            && PerChannel.Of(boxes[2])!.Rotate.Angle == 90 && PerChannel.Of(boxes[3])!.Translate.X == 200,
            "final values reached after the duration");
    }

    private void OperationsChannels()
    {
        var spec = new TransitionSpec(D, Linear);
        var boxes = Enumerable.Range(0, 3).Select(_ => Box()).ToArray();
        var start = new VisualMods(Scale: new Vector(1, 1), Rotation: 0, Translation: default, ScaleTransition: spec);
        foreach (var b in boxes) AsOperations.Apply(b, null, start);
        Show(new StackPanel { Children = { boxes[0], boxes[1], boxes[2] } });

        AsOperations.Apply(boxes[0], start, start with { Scale = new Vector(2, 2) });
        AsOperations.Apply(boxes[1], start, start with { Rotation = 90 });
        AsOperations.Apply(boxes[2], start, start with { Translation = new Vector(200, 0) });
        var t0 = Stopwatch.StartNew();
        Pump();
        var elapsed = At(t0, D.TotalMilliseconds / 2);
        var scale = boxes[0].RenderTransform!.Value.M11;
        var m1 = boxes[1].RenderTransform!.Value;
        var angle = Math.Atan2(m1.M12, m1.M11) * 180 / Math.PI;
        var tx = boxes[2].RenderTransform!.Value.M31;
        foreach (var (name, from, to, value) in new (string, double, double, double)[]
                 { ("Scale 1 -> 2", 1, 2, scale), ("Rotation 0 -> 90", 0, 90, angle), ("Translation 0 -> 200", 0, 200, tx) })
            OnTrack($"{name}: value {value:F3}", Progress(from, to, value), elapsed);
        // Only .ScaleTransition() was declared, yet the rotation and the translation animated: one property, one
        // transition. Reactor animates only the channels whose transition is declared.
        Console.WriteLine("  note: only ScaleTransition was declared here; rotation and translation animated with it");
        At(t0, D.TotalMilliseconds + 100);
        var end = boxes[1].RenderTransform!.Value;
        Check(Math.Abs(boxes[0].RenderTransform!.Value.M11 - 2) < 1e-9
            && Math.Abs(Math.Atan2(end.M12, end.M11) * 180 / Math.PI - 90) < 1e-6
            && Math.Abs(boxes[2].RenderTransform!.Value.M31 - 200) < 1e-9,
            "final values reached after the duration");
    }

    // ════════════════════════════════════════════════════════════════════
    //  3: the rules
    // ════════════════════════════════════════════════════════════════════

    private void Rules()
    {
        var spec = new TransitionSpec(D, Linear);

        // Mount: values and transitions written before the control enters the tree, as the reconciler mounts.
        var mounted = Box();
        var mods = new VisualMods(Opacity: 0.4, Scale: new Vector(1.5, 1.5), Translation: new Vector(50, 0),
            OpacityTransition: spec, ScaleTransition: spec, TranslationTransition: spec);
        PerChannel.Apply(mounted, null, mods);
        Show(mounted);
        Check(mounted.Opacity == 0.4 && PerChannel.Of(mounted)!.Scale.ScaleX == 1.5 && PerChannel.Of(mounted)!.Translate.X == 50,
            "mount: the first frame shows the declared values (no animation from the defaults)");

        // The order matters for the transforms: they aren't visuals, so their transitions run while detached.
        var wrongOrder = Box();
        var ch = new PerChannel.Channels();
        wrongOrder.RenderTransform = ch.Group;
        ch.Scale.Transitions = PerChannel.Build(spec, ScaleTransform.ScaleXProperty);
        ch.Scale.ScaleX = 1.5;
        Pump();
        Show(wrongOrder);
        Check(ch.Scale.ScaleX < 1.5, $"contrast: a transform's transition attached before its first value animates on mount (ScaleX {ch.Scale.ScaleX:F3} on the first frame)");

        // A retarget mid-flight starts from where the value is.
        var box = Box();
        var start = new VisualMods(Translation: default, TranslationTransition: spec);
        PerChannel.Apply(box, null, start);
        Show(box);
        var right = start with { Translation = new Vector(200, 0) };
        PerChannel.Apply(box, start, right);
        var t0 = Stopwatch.StartNew();
        Pump();
        At(t0, D.TotalMilliseconds / 2);
        var before = PerChannel.Of(box)!.Translate.X;
        PerChannel.Apply(box, right, start);
        Pump();
        var after = PerChannel.Of(box)!.Translate.X;
        Check(Math.Abs(after - before) < 40 && after > 10,
            $"retarget mid-flight continues from the current value: {before:F1} before, {after:F1} on the next frame (jump {Math.Abs(after - before):F1} px)");
        At(t0, D.TotalMilliseconds * 2 + 100);

        // An equal value written again mid-flight (the reconciler skips it anyway): no restart. Read late, a restart
        // from the midpoint would lag the original track by 0.17 at 85 %.
        PerChannel.Apply(box, start, right);
        t0 = Stopwatch.StartNew();
        Pump();
        At(t0, D.TotalMilliseconds / 2);
        PerChannel.Of(box)!.Translate.X = 200;
        var e2 = At(t0, D.TotalMilliseconds * 0.85);
        OnTrack($"an equal double written at mid-flight doesn't restart: {PerChannel.Of(box)!.Translate.X:F1} px",
            Progress(0, 200, PerChannel.Of(box)!.Translate.X), e2, tolerance: 0.1);
        At(t0, D.TotalMilliseconds + 100);

        // TransformOperations has no value equality: a new, equal instance restarts the transition from where it is.
        var ops = Box();
        var o0 = new VisualMods(Translation: default, TranslationTransition: spec);
        AsOperations.Apply(ops, null, o0);
        Show(ops);
        var o1 = o0 with { Translation = new Vector(200, 0) };
        AsOperations.Apply(ops, o0, o1);
        t0 = Stopwatch.StartNew();
        Pump();
        At(t0, D.TotalMilliseconds / 2);
        AsOperations.Apply(ops, o1, o1, skipEqual: false);
        Pump();
        At(t0, D.TotalMilliseconds + 60);
        var late = ops.RenderTransform!.Value.M31;
        Check(late < 199,
            $"operations: an equal TransformOperations written mid-flight restarts it: {late:F1} px at {D.TotalMilliseconds + 60} ms (200 without the write); the reconciler must skip equal values");
        At(t0, D.TotalMilliseconds * 2 + 100);

        // Rebuilding the Transitions mid-flight (new, equal objects) cuts the running animation to its end value.
        var cut = Box();
        var c0 = new VisualMods(Opacity: 1, OpacityTransition: spec);
        PerChannel.Apply(cut, null, c0);
        Show(cut);
        PerChannel.Apply(cut, c0, c0 with { Opacity = 0 });
        t0 = Stopwatch.StartNew();
        Pump();
        At(t0, D.TotalMilliseconds / 2);
        var mid = cut.Opacity;
        cut.Transitions = PerChannel.Build(new TransitionSpec(D, Linear), Visual.OpacityProperty);
        Pump();
        Check(mid > 0.05 && cut.Opacity == 0,
            $"rebuilt Transitions cut the animation: opacity {mid:F2} mid-flight, {cut.Opacity:F2} after the rebuild; the reconciler must keep transition objects while their declaration is equal");
        At(t0, D.TotalMilliseconds + 100);

        // Per channel: a scale transition alone doesn't animate a translation change.
        var only = Box();
        var s0 = new VisualMods(Scale: new Vector(1, 1), Translation: default, ScaleTransition: spec);
        PerChannel.Apply(only, null, s0);
        Show(only);
        PerChannel.Apply(only, s0, s0 with { Scale = new Vector(2, 2), Translation = new Vector(200, 0) });
        t0 = Stopwatch.StartNew();
        Pump();
        At(t0, D.TotalMilliseconds / 2);
        var sx = PerChannel.Of(only)!.Scale.ScaleX;
        var tx = PerChannel.Of(only)!.Translate.X;
        Check(sx > 1.05 && sx < 1.95 && tx == 200,
            $"per channel: with only ScaleTransition, scale is mid-flight ({sx:F2}) and the translation snapped ({tx:F0}), as Reactor");
        At(t0, D.TotalMilliseconds + 100);

        // A value declared in the same render as its transition, on a control in the tree, animates: the transitions
        // go first there. Opacity and an existing transform, then transforms created by this render.
        var together = Box();
        var g0 = new VisualMods(Opacity: 1, Scale: new Vector(1, 1));
        PerChannel.Apply(together, null, g0);
        var fresh = Box();
        Show(new StackPanel { Children = { together, fresh } });
        PerChannel.Apply(together, g0, g0 with { Opacity = 0, Scale = new Vector(2, 2), OpacityTransition = spec, ScaleTransition = spec });
        var f1 = new VisualMods(Translation: new Vector(200, 0), TranslationTransition: spec);
        PerChannel.Apply(fresh, new VisualMods(), f1);
        t0 = Stopwatch.StartNew();
        Pump();
        var eg = At(t0, D.TotalMilliseconds / 2);
        OnTrack($"declared with its transition: opacity {together.Opacity:F2}", Progress(1, 0, together.Opacity), eg);
        OnTrack($"declared with its transition: scale {PerChannel.Of(together)!.Scale.ScaleX:F2}", Progress(1, 2, PerChannel.Of(together)!.Scale.ScaleX), eg);
        OnTrack($"first transform, declared with its transition: translation {PerChannel.Of(fresh)!.Translate.X:F1}",
            Progress(0, 200, PerChannel.Of(fresh)!.Translate.X), eg);
        At(t0, D.TotalMilliseconds + 100);

        // Every transform modifier removed: RenderTransform cleared and the transforms dropped.
        PerChannel.Apply(fresh, f1, new VisualMods());
        Check(fresh.RenderTransform is null && PerChannel.Of(fresh) is null, "every transform modifier removed: RenderTransform cleared");

        // The theme's transitions on the control are kept: a Button's own RenderTransform transition stays beside the
        // declared opacity transition, and comes back alone when that is removed.
        var button = new Button { Content = "theme" };
        var b0 = new VisualMods(Opacity: 1, OpacityTransition: spec);
        PerChannel.Apply(button, null, b0);
        Show(button);
        string Names(Control c) => c.Transitions is { } ts
            ? string.Join(", ", ts.Select(t => (t as TransitionBase)?.Property?.Name)) : "none";
        var withOurs = Names(button);
        PerChannel.Apply(button, b0, b0 with { Opacity = 0 });
        t0 = Stopwatch.StartNew();
        Pump();
        var eb = At(t0, D.TotalMilliseconds / 2);
        var bp = Progress(1, 0, button.Opacity);
        At(t0, D.TotalMilliseconds + 100);
        PerChannel.Apply(button, b0 with { Opacity = 0 }, b0 with { Opacity = 0, OpacityTransition = null });
        var themeOnly = Names(button);
        Check(withOurs == "RenderTransform, Opacity" && themeOnly == "RenderTransform",
            $"Button: transitions with .OpacityTransition() [{withOurs}], after removing it [{themeOnly}]");
        OnTrack("Button: opacity animates beside the theme's transition", bp, eb);

        // A transition removed mid-flight: the value goes to its target.
        var removed = Box();
        var r0 = new VisualMods(Opacity: 1, OpacityTransition: spec);
        PerChannel.Apply(removed, null, r0);
        Show(removed);
        var r1 = r0 with { Opacity = 0.2 };
        PerChannel.Apply(removed, r0, r1);
        t0 = Stopwatch.StartNew();
        Pump();
        At(t0, D.TotalMilliseconds / 2);
        PerChannel.Apply(removed, r1, r1 with { OpacityTransition = null });
        Pump();
        Check(Math.Abs(removed.Opacity - 0.2) < 1e-9, $"a transition removed mid-flight leaves the target value ({removed.Opacity:F2})");
    }

    // ════════════════════════════════════════════════════════════════════
    //  4: end to end
    // ════════════════════════════════════════════════════════════════════

    private void EndToEnd()
    {
        var reconciler = new Reconciler();
        var root = new Border();
        Element? last = null;
        double opacity = 0.4;
        int setterRuns = 0;
        void Render()
        {
            var element = Border(TextBlock("fade"))
                .Opacity(opacity)
                .Set(b =>
                {
                    setterRuns++;
                    // Attached once and kept: rebuilding it cuts a running animation (section 3).
                    b.Transitions ??= PerChannel.Build(new TransitionSpec(D, Linear), Visual.OpacityProperty);
                });
            var next = reconciler.Reconcile(last, element, root.Child, () => { });
            if (!ReferenceEquals(next, root.Child)) root.Child = (Control?)next;
            last = element;
        }

        Render();
        Show(root);
        var control = (Border)root.Child!;
        Check(control.Opacity == 0.4, $"mount: opacity {control.Opacity:F2} on the first frame, no animation");

        opacity = 1;
        Render();
        var t0 = Stopwatch.StartNew();
        Pump();
        var e1 = At(t0, D.TotalMilliseconds / 3);
        OnTrack("an update animates", Progress(0.4, 1, control.Opacity), e1);
        Render(); // same opacity: the reconciler doesn't write it, so the animation runs on
        var e2 = At(t0, D.TotalMilliseconds * 0.85);
        // A restart at the re-render would lag the original track by about 0.17 here.
        OnTrack("an unchanged re-render at a third doesn't restart it", Progress(0.4, 1, control.Opacity), e2, tolerance: 0.1);
        At(t0, D.TotalMilliseconds + 100);
        Check(control.Opacity == 1 && ReferenceEquals(root.Child, control), "ends at 1 on the same control");
        Console.WriteLine($"  setter ran {setterRuns} times over 3 renders");
    }

    // ════════════════════════════════════════════════════════════════════
    //  5: the theme
    // ════════════════════════════════════════════════════════════════════

    private void ThemeCensus()
    {
        var types = typeof(Button).Assembly.GetExportedTypes()
            .Where(t => typeof(Control).IsAssignableFrom(t) && !t.IsAbstract && !t.ContainsGenericParameters
                && t.GetConstructor(Type.EmptyTypes) is not null && !typeof(TopLevel).IsAssignableFrom(t)
                && !typeof(Avalonia.Controls.Primitives.PopupRoot).IsAssignableFrom(t))
            .OrderBy(t => t.Name)
            .ToList();
        var host = new StackPanel();
        Show(host);
        int tried = 0, failed = 0;
        var withTransitions = new List<string>();
        var withTransform = new List<string>();
        foreach (var type in types)
        {
            Control c;
            try
            {
                c = (Control)Activator.CreateInstance(type)!;
                host.Children.Add(c);
                Pump();
            }
            catch
            {
                failed++;
                host.Children.Clear();
                continue;
            }
            tried++;
            // What the theme sets in each state: Transitions (by property) and whether RenderTransform is set.
            var transitionStates = new SortedSet<string>();
            var states = new List<string>();
            void Read(string state)
            {
                if (c.Transitions is { Count: > 0 } ts)
                    foreach (var t in ts) transitionStates.Add((t as TransitionBase)?.Property?.Name ?? t.GetType().Name);
                if (c.RenderTransform is not null) states.Add(state);
            }
            Read("base");
            var transitionsInBase = transitionStates.Count;
            foreach (var pc in new[] { ":pointerover", ":pressed", ":checked" })
            {
                var pseudo = (IPseudoClasses)c.Classes;
                try
                {
                    pseudo.Add(pc);
                    Pump();
                    Read(pc);
                }
                catch { }
                finally
                {
                    try
                    {
                        pseudo.Remove(pc);
                        Pump();
                    }
                    catch { }
                }
            }
            if (transitionStates.Count > 0)
                withTransitions.Add($"{type.Name} ({string.Join(", ", transitionStates)}{(transitionsInBase == transitionStates.Count ? "" : ", some only in a pseudo-class")})");
            if (states.Count > 0) withTransform.Add($"{type.Name} ({string.Join(" ", states)})");
            host.Children.Clear();
        }
        Console.WriteLine($"  {tried} control types placed in a window ({failed} more threw on creation or attach)");
        Console.WriteLine($"  {withTransitions.Count} set Transitions on themselves (in base, :pointerover, :pressed or :checked): {string.Join("; ", withTransitions)}");
        Console.WriteLine($"  {withTransform.Count} set RenderTransform on themselves (in base, :pointerover, :pressed or :checked): {string.Join("; ", withTransform)}");
    }

    // ════════════════════════════════════════════════════════════════════
    //  6: cost
    // ════════════════════════════════════════════════════════════════════

    private void Cost()
    {
        var spec = new TransitionSpec(TimeSpan.FromSeconds(3), Linear);
        var cases = new (string Name, Action<Control, VisualMods?, VisualMods> Apply, bool Transitions, bool EveryFrame)[]
        {
            ("no transitions, written once (values snap)", (c, o, m) => PerChannel.Apply(c, o, m), false, false),
            ("no transitions, rewritten every frame (render baseline)", (c, o, m) => PerChannel.Apply(c, o, m), false, true),
            ("per channel (recommended)", (c, o, m) => PerChannel.Apply(c, o, m), true, false),
            ("operations (alternative)", (c, o, m) => AsOperations.Apply(c, o, m), true, false),
        };
        var changes = new (string Name, Func<VisualMods, VisualMods> Change)[]
        {
            ("all four channels", m => m with { Opacity = 0.5, Scale = new Vector(1.2, 1.2), Rotation = 30, Translation = new Vector(20, 0) }),
            ("translation only", m => m with { Translation = new Vector(20, 0) }),
        };
        foreach (var (changeName, change) in changes)
        {
            Console.WriteLine($"  {changeName}: case | update ms | update KB | ms per frame | KB per frame");
            foreach (var (name, apply, withTransitions, everyFrame) in cases)
            {
                var update = new List<double>();
                var kb = new List<double>();
                var frame = new List<double>();
                var frameKb = new List<double>();
                for (int run = 0; run < runs + 1; run++)
                {
                    var a = new VisualMods(Opacity: 1, Scale: new Vector(1, 1), Rotation: 0, Translation: default);
                    if (withTransitions)
                        a = a with { OpacityTransition = spec, ScaleTransition = spec, RotationTransition = spec, TranslationTransition = spec };
                    var b = change(a);
                    var panel = new WrapPanel { Width = 800 };
                    for (int i = 0; i < n; i++)
                    {
                        var box = new Border { Width = 16, Height = 16, Background = Brushes.SteelBlue, Margin = new Thickness(2) };
                        apply(box, null, a);
                        panel.Children.Add(box);
                    }
                    var w = new Window { Width = 800, Height = 600, Content = panel };
                    w.Show();
                    Pump();
                    Pump();

                    var bytes = GC.GetAllocatedBytesForCurrentThread();
                    var sw = Stopwatch.StartNew();
                    foreach (Control box in panel.Children) apply(box, a, b);
                    sw.Stop();
                    var updateBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    Pump(); // time 0 of the transitions

                    const int frames = 10;
                    bytes = GC.GetAllocatedBytesForCurrentThread();
                    var fsw = Stopwatch.StartNew();
                    for (int f = 0; f < frames; f++)
                    {
                        // The baseline writes new values every frame, so each frame renders changed transforms as an
                        // animation's frames do, without the transitions' machinery.
                        if (everyFrame)
                        {
                            var (from, to) = f % 2 == 0 ? (b, a) : (a, b);
                            foreach (Control box in panel.Children) apply(box, from, to);
                        }
                        Pump();
                    }
                    fsw.Stop();
                    var framesBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    w.Close();
                    Pump();
                    if (run == 0) continue; // warm-up
                    update.Add(sw.Elapsed.TotalMilliseconds);
                    kb.Add(updateBytes / 1024.0);
                    frame.Add(fsw.Elapsed.TotalMilliseconds / frames);
                    frameKb.Add(framesBytes / 1024.0 / frames);
                }
                Console.WriteLine($"    {name} | {Median(update):F2} | {Median(kb):F0} | {Median(frame):F2} | {Median(frameKb):F0}");
            }
        }
        Console.WriteLine($"  managed heap after: {GC.GetTotalMemory(true) / 1024.0 / 1024.0:F1} MB");
    }

    private static double Median(List<double> xs)
    {
        var s = xs.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    // ════════════════════════════════════════════════════════════════════
    //  7: the compositor
    // ════════════════════════════════════════════════════════════════════

    private void Compositor()
    {
        // Offset: a layout move (a spacer above grows) animated by an implicit animation, as .LayoutAnimation() would.
        var spacer = new Border { Height = 0 };
        var moving = Box();
        var window = Show(new StackPanel { Children = { spacer, moving } }, 300, 400);
        var visual = ElementComposition.GetElementVisual(moving);
        if (visual is null)
        {
            Check(false, "the control has a composition visual once rendered");
            return;
        }
        var compositor = visual.Compositor;
        var offset = compositor.CreateVector3DKeyFrameAnimation();
        offset.InsertExpressionKeyFrame(1f, "this.FinalValue", Linear);
        offset.Duration = D;
        offset.Target = "Offset";
        var translation = compositor.CreateVector3DKeyFrameAnimation();
        translation.InsertExpressionKeyFrame(1f, "this.FinalValue", Linear);
        translation.Duration = D;
        translation.Target = "Translation";
        var opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertExpressionKeyFrame(1f, "this.FinalValue", Linear);
        opacity.Duration = D;
        opacity.Target = "Opacity";
        var implicits = compositor.CreateImplicitAnimationCollection();
        implicits["Offset"] = offset;
        implicits["Translation"] = translation;
        implicits["Opacity"] = opacity;
        visual.ImplicitAnimations = implicits;
        Check(Top(window) == 0, $"before: the box's top row is {Top(window)}");

        spacer.Height = 200;
        var t0 = Stopwatch.StartNew();
        Pump(); // layout runs on this tick, and the synced Offset starts the implicit animation
        var e = At(t0, D.TotalMilliseconds / 2);
        var y = Top(window);
        Check(y > 20 && y < 180, $"Offset (layout move 0 -> 200 px): top row {y} at {e:F0} ms; layout already says {moving.Bounds.Top}");
        At(t0, D.TotalMilliseconds + 100);
        Check(Top(window) == 200, $"Offset: top row {Top(window)} after the duration");

        // Translation: written on the composition visual by hand, a channel Avalonia's own sync never writes.
        visual.Translation = new Vector3D(150, 0, 0);
        t0 = Stopwatch.StartNew();
        Pump();
        e = At(t0, D.TotalMilliseconds / 2);
        var x = Left(window);
        Check(x > 15 && x < 135, $"Translation (0 -> 150 px on the visual): left column {x} at {e:F0} ms, Bounds.Left still {moving.Bounds.Left}");
        At(t0, D.TotalMilliseconds + 100);
        Check(Left(window) == 150, $"Translation: left column {Left(window)} after the duration");

        // Opacity: the control's Opacity, synced by Avalonia to the visual, picks up the implicit animation.
        moving.Opacity = 0;
        t0 = Stopwatch.StartNew();
        Pump();
        e = At(t0, D.TotalMilliseconds / 2);
        var shade = Shade(window, 170, 220);
        Check(shade > 0.1 && shade < 0.9 && moving.Opacity == 0,
            $"Opacity (Visual.Opacity 1 -> 0, synced): rendered alpha {shade:F2} at {e:F0} ms while Visual.Opacity already reads {moving.Opacity}");
        At(t0, D.TotalMilliseconds + 100);
    }

    /// <summary>A pixel reader over the window's last rendered frame.</summary>
    private static T ReadFrame<T>(Window window, Func<Func<int, int, (byte R, byte G, byte B)>, int, int, T> read)
    {
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame rendered");
        using var fb = frame.Lock();
        bool bgra = fb.Format == PixelFormat.Bgra8888;
        (byte, byte, byte) Pixel(int x, int y)
        {
            var v = Marshal.ReadInt32(fb.Address, y * fb.RowBytes + x * 4);
            byte b0 = (byte)v, b1 = (byte)(v >> 8), b2 = (byte)(v >> 16);
            return bgra ? (b2, b1, b0) : (b0, b1, b2);
        }
        return read(Pixel, fb.Size.Width, fb.Size.Height);
    }

    private static bool IsRed((byte R, byte G, byte B) p) => p.R > 200 && p.G < 80 && p.B < 80;

    private static int Top(Window w) => ReadFrame(w, (px, width, height) =>
    {
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (IsRed(px(x, y))) return y;
        return -1;
    });

    private static int Left(Window w) => ReadFrame(w, (px, width, height) =>
    {
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                if (IsRed(px(x, y))) return x;
        return -1;
    });

    // How opaque red is over white at (x, y): 1 is full red, 0 is white.
    private static double Shade(Window w, int x, int y) => ReadFrame(w, (px, _, _) => 1 - px(x, y).G / 255.0);
}
