using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Isotope.UI.Core;
using Xunit;
using F = Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// What writing each property's effective value once costs an update (#305): one tree of 1,001 elements (a column of 200
/// rows, each a row of four: a border with its own background and padding under background, padding, margin, opacity and
/// tooltip modifiers, a text block with its own font size under foreground and font size modifiers, a button with width,
/// help text and automation name modifiers, and a text box with a margin) rendered through the reconciler into a detached
/// root (no layout):
/// <list type="bullet">
/// <item><c>mount</c>: the first render of a fresh host.</item>
/// <item><c>same modifiers</c>: a render that changes each row's texts and leaves every modifier as it was, so each
/// element is updated and its modifiers compared, and nothing is written.</item>
/// <item><c>changed modifiers</c>: a render that changes every modifier and the border's own members, so each property
/// is written again.</item>
/// </list>
/// Each is timed as the median of many after a warm-up, with the bytes allocated per render.
/// Not tests: they run only when ISOTOPE_MEASURE names the file to append the lines to
/// (<c>DOTNET_TieredCompilation=0 ISOTOPE_MEASURE=&lt;file&gt; dotnet test tests/Isotope.UI.Avalonia.Tests -c Release
/// -f net10.0 --filter FullyQualifiedName~SourceTableMeasurements</c>; see <see cref="FlexPanelMeasurements"/> for why
/// optimised).
/// </summary>
public sealed class SourceTableMeasurements
{
    public static bool Measuring => Environment.GetEnvironmentVariable("ISOTOPE_MEASURE") is { Length: > 0 };

    private static void Log(string s) => File.AppendAllText(Environment.GetEnvironmentVariable("ISOTOPE_MEASURE")!, s + "\n");

    private const int Rows = 200;

    private static readonly Action OnClick = () => { };
    private static readonly Action<string> OnText = _ => { };

    private static Element Build(int text, int look)
    {
        var rows = new Element?[Rows];
        bool odd = look % 2 == 1;
        for (int i = 0; i < Rows; i++)
            rows[i] = F.HStack(
                (F.Border(F.TextBlock(text % 2 == 0 ? "even" : "odd")) with
                    {
                        Background = odd ? Brushes.Red : Brushes.Orange,
                        Padding = odd ? new(2) : new(3),
                    })
                    .Background(odd ? Brushes.Blue : Brushes.Green)
                    .Padding(odd ? 4 : 5)
                    .Margin(odd ? 1 : 2)
                    .Opacity(odd ? 0.9 : 0.8)
                    .ToolTip(odd ? "a" : "b"),
                (F.TextBlock(text % 2 == 0 ? "x" : "y") with { FontSize = odd ? 12 : 13 })
                    .Foreground(odd ? Brushes.Black : Brushes.Gray)
                    .FontSize(odd ? 14 : 15),
                F.Button(text % 2 == 0 ? "Go" : "Run", OnClick)
                    .Width(odd ? 80 : 90)
                    .HelpText(odd ? "go" : "run")
                    .AutomationName(odd ? "go" : "run"),
                F.TextBox(text % 2 == 0 ? "p" : "q", OnText).Margin(odd ? 1 : 2));
        return F.VStack(rows);
    }

    // The median time and the bytes allocated per call, of `reps` calls after `warmup` untimed ones.
    private static (double Ms, double Bytes) Time(int warmup, int reps, Action act)
    {
        for (int i = 0; i < warmup; i++) act();
        var times = new double[reps];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < reps; i++)
        {
            var start = Stopwatch.GetTimestamp();
            act();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)reps;
        Array.Sort(times);
        return (times[reps / 2], bytes);
    }

    [AvaloniaFact(SkipUnless = nameof(Measuring), Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Update_cost()
    {
        Log($"source table, {Environment.Version}, tiered compilation {(Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") == "0" ? "off" : "on")}");
        for (int round = 1; round <= 3; round++)
        {
            var mount = Time(3, 15, () => new TestHost(() => Build(0, 0)).Unmount());

            int text = 0;
            var sameHost = new TestHost(() => Build(text, 0));
            var same = Time(20, 101, () => { text++; sameHost.Render(); });

            int look = 0;
            var changedHost = new TestHost(() => Build(0, look));
            var changed = Time(20, 101, () => { look++; changedHost.Render(); });

            Log($"round {round}: mount+unmount {mount.Ms:F2} ms {mount.Bytes / 1024:F0} KiB; "
                + $"same modifiers {same.Ms:F2} ms {same.Bytes / 1024:F0} KiB; "
                + $"changed modifiers {changed.Ms:F2} ms {changed.Bytes / 1024:F0} KiB");
            sameHost.Unmount();
            changedHost.Unmount();
        }
    }
}
