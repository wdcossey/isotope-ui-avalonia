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
/// flat (one column), wrapped (rows wrapping in 400 DIPs) and nested (10 columns of 10 rows of 10 leaves). For each: the
/// first layout, then a change of one leaf's size, timed and with the leaves' Measure calls counted. Not tests: they run
/// only when ISOTOPE_MEASURE names the file to append the lines to
/// (<c>ISOTOPE_MEASURE=&lt;file&gt; dotnet test tests/Isotope.UI.Avalonia.Tests -f net10.0 --filter FlexPanelMeasurements</c>).
/// </summary>
public sealed class FlexPanelMeasurements
{
    public static bool Measuring => Environment.GetEnvironmentVariable("ISOTOPE_MEASURE") is { Length: > 0 };

    private static void Log(string s) => File.AppendAllText(Environment.GetEnvironmentVariable("ISOTOPE_MEASURE")!, s + "\n");

    /// <summary>A leaf of a fixed size that counts its measures.</summary>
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

    private static void Measure(string shape, Func<bool, (Panel Root, Leaf[] Leaves)> build)
    {
        foreach (var flex in new[] { true, false })
        {
            for (int run = 1; run <= 3; run++)
            {
                var (root, leaves) = build(flex);
                // Unbounded in both directions, so neither panel shrinks or stretches the leaves: the same job.
                var window = new Window { Width = 400, Height = 400, Content = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = root,
                } };
                Leaf.Measures = 0;
                var clock = Stopwatch.StartNew();
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var first = clock.Elapsed.TotalMilliseconds;
                var firstMeasures = Leaf.Measures;

                Leaf.Measures = 0;
                clock.Restart();
                var leaf = leaves[leaves.Length / 2];
                leaf.Want = new Size(60, 30);
                leaf.InvalidateMeasure();
                window.UpdateLayout();
                var change = clock.Elapsed.TotalMilliseconds;
                Log($"{shape} {(flex ? "FlexPanel" : root.GetType().Name)} run {run}: first layout {first:F1} ms, {firstMeasures / (double)leaves.Length:F2} measures per leaf; one leaf's change {change:F1} ms, {Leaf.Measures} leaf measures");
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }
    }

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Flat() => Measure("flat", BuildFlat);

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Wrapped() => Measure("wrapped", BuildWrapped);

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Nested() => Measure("nested", BuildNested);
}
