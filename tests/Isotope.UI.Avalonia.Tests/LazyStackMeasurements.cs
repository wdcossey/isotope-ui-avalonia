using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The lazy stacks' long-list numbers in FINDINGS (#121), three runs each, in a 300-high list in a 400 by 400 headless
/// window: mount, show, an equal render, an update of every shown row, a keyed reverse and an item added at the end, for
/// 10,000 and 100,000 rows of a LazyVStack and a VirtualList (<see cref="Long_list"/>); and the recycle policy
/// (<see cref="Scrolling"/>): a scroll through 10,000 rows, a page at a time, of a LazyVStack (which unmounts the rows that
/// leave the view) and of a ListBox of the same element rows (#102: which keeps them mounted), with the time, the rows
/// left mounted, the component cleanups that ran and the managed memory after. Not tests: they run only when
/// ISOTOPE_MEASURE names the file to append the lines to
/// (<c>ISOTOPE_MEASURE=&lt;file&gt; dotnet test tests/Isotope.UI.Avalonia.Tests -f net10.0 --filter LazyStackMeasurements</c>).
/// </summary>
public sealed class LazyStackMeasurements
{
    public static bool Measuring => Environment.GetEnvironmentVariable("ISOTOPE_MEASURE") is { Length: > 0 };

    private static void Log(string s) => File.AppendAllText(Environment.GetEnvironmentVariable("ISOTOPE_MEASURE")!, s + "\n");

    private static Window Show(TestHost host)
    {
        var w = new Window { Width = 400, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        w.Show();
        Layout(w);
        return w;
    }

    private static void Layout(Window w)
    {
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static Control? Row(ItemsControl list, int index) => list.ContainerFromIndex(index) switch
    {
        ContentPresenter p => p.Content as Control,
        ContentControl c => c.Content as Control,
        _ => null,
    };

    private static string? FirstText(Control? c) => c switch
    {
        TextBlock t => t.Text,
        Decorator d => FirstText(d.Child),
        Panel p => p.Children.Count > 0 ? FirstText(p.Children[0]) : null,
        _ => null,
    };

    private static long Memory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(forceFullCollection: true);
    }

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Long_list()
    {
        foreach (var n in new[] { 10_000, 100_000 })
        foreach (var kind in new[] { "LazyVStack", "VirtualList" })
        for (int run = 0; run < 3; run++)
        {
            var keys = Enumerable.Range(0, n).Select(i => "k" + i).ToArray();
            var label = "x";
            int built = 0;
            Element RowOf(string key)
            {
                built++;
                return HStack(TextBlock(key), TextBlock(label));
            }
            var sw = Stopwatch.StartNew();
            var host = new TestHost(() => (kind == "LazyVStack"
                ? (Element)(LazyVStack(keys, k => k, (k, _) => RowOf(k)) with { Spacing = 0 })
                : VirtualList(keys.Length, i => RowOf(keys[i]), getItemKey: i => keys[i])).Height(300));
            var mount = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var w = Show(host);
            var show = sw.Elapsed.TotalMilliseconds;
            var list = host.All<ItemsControl>()[0];
            var realized = list.GetRealizedContainers().Count();
            var builtShown = built;
            var top = Row(list, 0);

            sw.Restart();
            host.Render();
            var same = sw.Elapsed.TotalMilliseconds;

            label = "y";
            sw.Restart();
            host.Render();
            var update = sw.Elapsed.TotalMilliseconds;
            var updated = list.GetRealizedContainers().All(c => c is ContentPresenter { Content: StackPanel { Children: [_, TextBlock { Text: "y" }] } });

            keys = Enumerable.Reverse(keys).ToArray();
            sw.Restart();
            host.Render();
            var reverse = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            Layout(w);
            var layoutAfter = sw.Elapsed.TotalMilliseconds;
            var firstAfter = FirstText(Row(list, 0));

            keys = [.. keys, "added"];
            sw.Restart();
            host.Render();
            Layout(w);
            var append = sw.Elapsed.TotalMilliseconds;
            var topSurvived = ReferenceEquals(top, Row(list, n));

            Log($"{kind} n={n} run={run} mount={mount:F1}ms show={show:F1}ms realized={realized} built={builtShown} render-same={same:F1}ms " +
                $"update={update:F1}ms updatedAll={updated} reverse={reverse:F1}ms layout-after={layoutAfter:F1}ms firstAfter={firstAfter} " +
                $"append={append:F1}ms mounted={LazyStackItemsHost.StateOf(list)!.Mounted.Count} k0ControlAtEndIsOld={topSurvived}");
            w.Close(); Dispatcher.UIThread.RunJobs();
        }

        // Positional VirtualList: no keys to diff.
        foreach (var n in new[] { 100_000 })
        for (int run = 0; run < 3; run++)
        {
            var count = n;
            var label = "x";
            var sw = Stopwatch.StartNew();
            var host = new TestHost(() => VirtualList(count, i => HStack(TextBlock("k" + i), TextBlock(label)), itemHeight: 30).Height(300));
            var mount = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var w = Show(host);
            var show = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            host.Render();
            var same = sw.Elapsed.TotalMilliseconds;
            label = "y";
            sw.Restart();
            host.Render();
            var update = sw.Elapsed.TotalMilliseconds;
            count++;
            sw.Restart();
            host.Render();
            Layout(w);
            var append = sw.Elapsed.TotalMilliseconds;
            Log($"VirtualList positional n={n} run={run} mount={mount:F1}ms show={show:F1}ms render-same={same:F1}ms update={update:F1}ms append={append:F1}ms");
            w.Close(); Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Scrolling()
    {
        const int n = 10_000;
        foreach (var kind in new[] { "LazyVStack", "ListBox" })
        for (int run = 0; run < 3; run++)
        {
            var keys = Enumerable.Range(0, n).Select(i => "k" + i).ToArray();
            int mounts = 0, cleanups = 0;
            Element RowOf(string key) => Component(ctx =>
            {
                var (count, _) = ctx.UseState(0);
                ctx.UseEffect(() =>
                {
                    mounts++;
                    return () => cleanups++;
                });
                return HStack(TextBlock(key + " " + count), TextBlock("x"));
            });
            var before = Memory();
            var host = new TestHost(() => (kind == "LazyVStack"
                ? (Element)(LazyVStack(keys, k => k, (k, _) => RowOf(k)) with { Spacing = 0 })
                : ListBox(keys, k => k, (k, _) => RowOf(k))).Height(300));
            var w = Show(host);
            var list = host.All<ItemsControl>()[0];
            var shown = mounts;

            // A page at a time to the end: each step brings the next rows into view.
            var page = list.GetRealizedContainers().Count();
            var sw = Stopwatch.StartNew();
            int steps = 0;
            for (int index = page; index < n; index += page, steps++)
            {
                list.ScrollIntoView(index);
                Layout(w);
            }
            list.ScrollIntoView(n - 1);
            Layout(w);
            var scroll = sw.Elapsed.TotalMilliseconds;
            var mountedAfter = mounts - cleanups;
            var memory = Memory() - before;

            // And back to the top, to see what a row's state became.
            sw.Restart();
            list.ScrollIntoView(0);
            Layout(w);
            var back = sw.Elapsed.TotalMilliseconds;

            Log($"{kind} scroll n={n} run={run} shown={shown} steps={steps} scroll={scroll:F1}ms perStep={scroll / Math.Max(steps, 1):F2}ms " +
                $"mounts={mounts} cleanups={cleanups} mountedAfter={mountedAfter} memoryAfter={memory / 1024.0 / 1024.0:F1}MiB back={back:F1}ms");
            host.Unmount();
            w.Close(); Dispatcher.UIThread.RunJobs();
        }
    }
}
