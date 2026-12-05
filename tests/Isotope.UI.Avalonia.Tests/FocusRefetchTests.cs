using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// A window's activation refetches the stale resources that opted in with <c>RefetchOnWindowFocus</c>, when
/// <see cref="IsotopeFeatureFlags.FocusRevalidation"/> is on (#286). The flag and the default revalidation service are
/// the process's, so these run in the globals collection and put both back.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class FocusRefetchTests : IDisposable
{
    private readonly List<Window> _windows = [];
    private readonly List<IsotopeHostControl> _hosts = [];
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher; // a host sets it; later tests expect it back
    private readonly bool _flagWas = IsotopeFeatureFlags.FocusRevalidation;
    private readonly FocusRevalidationService _service = AppContexts.FocusRevalidation.DefaultValue!;
    private readonly TimeSpan _throttleWas;

    public FocusRefetchTests()
    {
        _throttleWas = _service.ThrottleWindow;
        _service.ThrottleWindow = TimeSpan.Zero; // every activation sweeps (upstream's default is 30 s)
    }

    public void Dispose()
    {
        foreach (var h in _hosts) h.Dispose();
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
        IsotopeApp.UIDispatcher = _previousDispatcher;
        IsotopeFeatureFlags.FocusRevalidation = _flagWas;
        _service.ThrottleWindow = _throttleWas;
    }

    // A shown window whose root fetches through the default cache (the one the default service sweeps), counting fetches.
    private (Window Window, IsotopeHostControl Host, Func<int> Fetches) Show(bool refetchOnFocus)
    {
        var fetches = 0;
        var key = $"focus-refetch-{Guid.NewGuid():N}";
        var host = new IsotopeHostControl(ctx =>
        {
            var r = ctx.UseResource(_ => Task.FromResult(Interlocked.Increment(ref fetches)), [],
                new ResourceOptions(CacheKey: key, RefetchOnWindowFocus: refetchOnFocus));
            return r.Match(loading: () => TextBlock("loading"), loaded: n => TextBlock($"fetch {n}"), error: e => TextBlock(e.Message));
        });
        _hosts.Add(host);
        var window = new Window { Content = host };
        _windows.Add(window);
        IsotopeFeatureFlags.FocusRevalidation = false; // showing activates the window: no sweep for that
        window.Show();
        Until(() => Volatile.Read(ref fetches) == 1 && TextOf(host) == "fetch 1", () => $"show: {fetches} {TextOf(host)}");
        return (window, host, () => Volatile.Read(ref fetches));
    }

    private static string? TextOf(IsotopeHostControl host) => host.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;

    private static void Until(Func<bool> done, Func<string>? state = null)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Dispatcher.UIThread.RunJobs();
            if (clock.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("never settled: " + state?.Invoke());
            Thread.Sleep(5);
        }
    }

    // Long enough for a refetch that would come to have come (the fetch completes inline; its result is posted).
    private static void Settle()
    {
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    [AvaloniaFact]
    public void Activating_the_window_refetches_a_stale_resource_that_opted_in()
    {
        var (window, host, fetches) = Show(refetchOnFocus: true);
        IsotopeFeatureFlags.FocusRevalidation = true;

        window.Activate();
        Until(() => fetches() == 2 && TextOf(host) == "fetch 2");
    }

    [AvaloniaFact]
    public void With_the_flag_off_activation_refetches_nothing()
    {
        var (window, _, fetches) = Show(refetchOnFocus: true);

        window.Activate();
        Settle();
        Assert.Equal(1, fetches());
    }

    [AvaloniaFact]
    public void A_resource_that_did_not_opt_in_is_not_refetched()
    {
        var (window, _, fetches) = Show(refetchOnFocus: false);
        IsotopeFeatureFlags.FocusRevalidation = true;

        window.Activate();
        Settle();
        Assert.Equal(1, fetches());
    }

    [AvaloniaFact]
    public void A_host_taken_out_of_its_window_no_longer_listens_to_it()
    {
        var (window, host, fetches) = Show(refetchOnFocus: true);
        IsotopeFeatureFlags.FocusRevalidation = true;
        window.Content = null; // the host leaves the window; its tree (and the enrolment) stays live
        Dispatcher.UIThread.RunJobs();

        window.Activate();
        Settle();
        Assert.Equal(1, fetches());

        window.Content = host; // shown again: listens again
        Dispatcher.UIThread.RunJobs();
        window.Activate();
        Until(() => fetches() == 2);
    }
}
