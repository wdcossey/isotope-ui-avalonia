using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Isotope.UI.Layout;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// FlexPanel's layout cost (#116) against Avalonia's panels doing the same job, headless, 1,000 fixed-size leaves:
/// flat (one column), wrapped (rows wrapping in the window's 400 DIPs) and nested (10 columns of 10 rows of 10 leaves).
/// For each, after an untimed warm-up: the first layout of the panel, then a change of one leaf's size, timed and with the
/// leaves' Measure calls counted. Not tests: they run
/// only when ISOTOPE_MEASURE names the file to append the lines to
/// (<c>DOTNET_TieredCompilation=0 ISOTOPE_MEASURE=&lt;file&gt; dotnet test tests/Isotope.UI.Avalonia.Tests -c Release
/// -f net10.0 --filter FullyQualifiedName~FlexPanelMeasurements</c>). <c>DOTNET_TieredCompilation=0</c> compiles every
/// method optimised from its first call: a run this short otherwise times much of its code before .NET's tiered JIT
/// has optimised it (#139: one change in the flat column took 20 to 50 ms that way, and 2.3 ms optimised).
/// </summary>
public sealed class FlexPanelMeasurements
{
    public static bool Measuring => Environment.GetEnvironmentVariable("ISOTOPE_MEASURE") is { Length: > 0 };

    private static void Log(string s) => File.AppendAllText(Environment.GetEnvironmentVariable("ISOTOPE_MEASURE")!, s + "\n");

    /// <summary>
    /// A leaf of a fixed size that counts its measures (a static count: the measurements run one at a time, on the
    /// headless session's one thread).
    /// </summary>
    private sealed class Leaf : Control
    {
        public static int Measures;
        public Size Want = new(40, 20);

        protected override Size MeasureOverride(Size availableSize)
        {
            Measures++;
            return Want;
        }
    }

    private const int Count = 1000;

    private static (Panel Root, Leaf[] Leaves) BuildFlat(bool flex)
    {
        var leaves = Enumerable.Range(0, Count).Select(_ => new Leaf()).ToArray();
        Panel panel = flex ? new FlexPanel { Direction = FlexDirection.Column } : new StackPanel { Orientation = Orientation.Vertical };
        panel.Children.AddRange(leaves);
        return (panel, leaves);
    }

    private static (Panel Root, Leaf[] Leaves) BuildWrapped(bool flex)
    {
        var leaves = Enumerable.Range(0, Count).Select(_ => new Leaf()).ToArray();
        Panel panel = flex ? new FlexPanel { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap } : new WrapPanel { Orientation = Orientation.Horizontal };
        panel.Children.AddRange(leaves);
        return (panel, leaves);
    }

    // 10 columns side by side, each 10 rows, each row 10 leaves: three levels of panels.
    private static (Panel Root, Leaf[] Leaves) BuildNested(bool flex)
    {
        var leaves = new List<Leaf>();
        Panel Make(bool row) => flex
            ? new FlexPanel { Direction = row ? FlexDirection.Row : FlexDirection.Column }
            : new StackPanel { Orientation = row ? Orientation.Horizontal : Orientation.Vertical };
        var root = Make(row: true);
        for (int c = 0; c < 10; c++)
        {
            var column = Make(row: false);
            for (int r = 0; r < 10; r++)
            {
                var line = Make(row: true);
                for (int i = 0; i < 10; i++) { var leaf = new Leaf(); leaves.Add(leaf); line.Children.Add(leaf); }
                column.Children.Add(line);
            }
            root.Children.Add(column);
        }
        return (root, leaves.ToArray());
    }

    // Each panel kind: an untimed warm-up (the JIT), then 3 timed runs. Only the panel's layout is timed: the window and
    // its scroll viewer are shown first, then the panel becomes the content.
    private static void Measure(string shape, Func<bool, (Panel Root, Leaf[] Leaves)> build, bool boundedWidth)
    {
        foreach (var flex in new[] { true, false })
        {
            for (int run = 0; run <= 3; run++)
            {
                var (root, leaves) = build(flex);
                // Unbounded height, so no panel shrinks or stretches the leaves; the width is the window's (400) for the
                // wrapped shape, so its rows wrap, and unbounded for the others.
                var viewer = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = boundedWidth
                        ? global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                        : global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                };
                var window = new Window { Width = 400, Height = 400, Content = viewer };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                Leaf.Measures = 0;
                var clock = Stopwatch.StartNew();
                viewer.Content = root;
                window.UpdateLayout();
                var first = clock.Elapsed.TotalMilliseconds;
                var firstMeasures = Leaf.Measures;
                var lines = root is WrapPanel or FlexPanel { Wrap: FlexWrap.Wrap } ? $", {root.Bounds.Height / 20:F0} rows" : "";

                Leaf.Measures = 0;
                clock.Restart();
                var leaf = leaves[leaves.Length / 2];
                leaf.Want = new Size(60, 30);
                leaf.InvalidateMeasure();
                window.UpdateLayout();
                var change = clock.Elapsed.TotalMilliseconds;
                if (run > 0)
                    Log($"{shape} {(flex ? "FlexPanel" : root.GetType().Name)} run {run}: first layout {first:F1} ms, {firstMeasures / (double)leaves.Length:F2} measures per leaf{lines}; one leaf's change {change:F1} ms, {Leaf.Measures} leaf measures");
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }
    }

    /// <summary>A text block that counts its measures, as <see cref="Leaf"/> does.</summary>
    private sealed class CountingText : TextBlock
    {
        public static int Measures;

        protected override Type StyleKeyOverride => typeof(TextBlock);

        protected override Size MeasureOverride(Size availableSize)
        {
            Measures++;
            return base.MeasureOverride(availableSize);
        }
    }

    // #133: 1,000 texts ("item 0" to "item 999") wrapping in 400 DIPs, against a WrapPanel; the change is one text growing.
    // Besides the time and the measures, whether the grown text's slot followed (before #133 a wrapped FlexPanel never
    // heard of it).
    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void WrappedText()
    {
        foreach (var flex in new[] { true, false })
        {
            for (int run = 0; run <= 3; run++)
            {
                var texts = Enumerable.Range(0, Count).Select(i => new CountingText { Text = "item " + i }).ToArray();
                Panel panel = flex ? new FlexPanel { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, ColumnGap = 8 }
                    : new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8 };
                panel.Children.AddRange(texts);
                var viewer = new ScrollViewer { HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
                var window = new Window { Width = 400, Height = 400, Content = viewer };
                try
                {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                CountingText.Measures = 0;
                var clock = Stopwatch.StartNew();
                viewer.Content = panel;
                window.UpdateLayout();
                var first = clock.Elapsed.TotalMilliseconds;
                var firstMeasures = CountingText.Measures;

                var text = texts[Count / 2];
                var before = text.Bounds.Width;
                CountingText.Measures = 0;
                clock.Restart();
                text.Text += ", now longer";
                window.UpdateLayout();
                var change = clock.Elapsed.TotalMilliseconds;
                if (run > 0)
                    Log($"wrapped text {(flex ? "FlexPanel" : "WrapPanel")} run {run}: first layout {first:F1} ms, {firstMeasures / (double)Count:F2} measures per text; one text grows {change:F1} ms, {CountingText.Measures} text measures, its slot {before:F0} -> {text.Bounds.Width:F0}");
                }
                finally
                {
                    window.Close(); // also when a run throws, so the next measurements don't share the session with it
                    Dispatcher.UIThread.RunJobs();
                }
            }
        }
    }

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Flat() => Measure("flat", BuildFlat, boundedWidth: false);

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Wrapped() => Measure("wrapped", BuildWrapped, boundedWidth: true);

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Nested() => Measure("nested", BuildNested, boundedWidth: false);

    /// <summary>
    /// The vendored Yoga alone (#139), with no FlexPanel and no Avalonia control: a column of leaf nodes whose measure
    /// function returns a fixed size. After an untimed warm-up, for each child count: a layout with nothing dirty, a layout
    /// with one leaf dirtied (its size changed), and a layout at another width (as FlexPanel's arrange does when the panel
    /// is arranged wider than it measured), each the median of 21, with the measure function's calls counted per layout.
    /// </summary>
    [Fact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void YogaAlone()
    {
        // The first two counts are a warm-up, not logged.
        var counts = new[] { 100, 1000, 100, 1000, 10000 };
        for (int c = 0; c < counts.Length; c++)
        {
            var count = counts[c];
            int calls = 0;
            var config = new YogaConfig();
            var root = new YogaNode(config) { FlexDirection = FlexDirection.Column };
            var sizes = new float[count];
            var leaves = new YogaNode[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                sizes[i] = 20;
                leaves[i] = new YogaNode(config)
                {
                    MeasureFunction = (_, _, _, _, _) => { calls++; return new YogaSize(40, sizes[index]); },
                };
                root.InsertChild(leaves[i], i);
            }
            root.CalculateLayout(float.NaN, float.NaN);

            double Median(Action layout, out double perLayout)
            {
                var times = new double[21];
                calls = 0;
                for (int r = 0; r < times.Length; r++)
                {
                    var clock = Stopwatch.StartNew();
                    layout();
                    times[r] = clock.Elapsed.TotalMilliseconds;
                }
                perLayout = calls / (double)times.Length;
                Array.Sort(times);
                return times[times.Length / 2];
            }

            var clean = Median(() => root.CalculateLayout(float.NaN, float.NaN), out var cleanCalls);
            var middle = count / 2;
            var oneDirty = Median(() =>
            {
                sizes[middle] = sizes[middle] == 20 ? 30 : 20;
                leaves[middle].MarkDirty();
                root.CalculateLayout(float.NaN, float.NaN);
            }, out var dirtyCalls);
            bool wide = false;
            var otherWidth = Median(() =>
            {
                wide = !wide;
                root.CalculateLayout(wide ? 400 : float.NaN, float.NaN);
            }, out var widthCalls);
            if (c >= 2) Log($"yoga alone, {count} leaves: nothing dirty {clean:F2} ms ({cleanCalls:F1} measure calls a layout); one leaf dirty {oneDirty:F2} ms ({dirtyCalls:F1}); width alternating {otherWidth:F2} ms ({widthCalls:F1})");
        }
    }
}
