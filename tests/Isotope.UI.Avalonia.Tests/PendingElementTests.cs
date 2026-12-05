using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Xunit;
using static Isotope.UI.Factories;
using static Isotope.UI.Hooks.PendingFactory;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Reactor's <c>Pending(fallback, child)</c>, vendored (#286): the fallback shows while a resource under it loads. After
/// upstream's WinUI self-test fixtures (PendingFixtures), which can't be vendored.
/// </summary>
public sealed class PendingElementTests
{
    // A child whose resource completes when the test says.
    private static Element Child(RenderContext ctx, TaskCompletionSource<string> fetch, Action rendered)
    {
        rendered();
        var r = ctx.UseResource(_ => fetch.Task, []);
        return TextBlock(r.Match(loading: () => "no data yet", loaded: d => d, error: _ => "no data yet"));
    }

    private static TestHost Host(Func<Element> render)
    {
        var cache = new QueryCache(); // each test its own: the default one is the process's
        return new TestHost(() => render().Provide(AppContexts.QueryCache, cache));
    }

    private static void Until(TestHost host, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            host.Flush();
            if (done()) return;
            if (clock.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("never settled");
            Thread.Sleep(5);
        }
    }

    private static TextBlock Text(TestHost host, string text) => host.All<TextBlock>().Single(t => t.Text == text);

    [AvaloniaFact]
    public void The_fallback_shows_while_the_child_s_resource_loads_and_the_child_once_it_has()
    {
        var fetch = new TaskCompletionSource<string>();
        var renders = 0;
        var host = Host(() => Pending(TextBlock("Loading…"), Component(ctx => Child(ctx, fetch, () => renders++))));
        host.Flush();

        // Both are mounted: the child runs (its hooks keep going) under the fallback.
        var fallback = Text(host, "Loading…");
        Assert.True(fallback.IsVisible);
        Assert.False(Text(host, "no data yet").IsEffectivelyVisible);
        Assert.True(renders > 0);

        fetch.SetResult("Ada");
        Until(host, () => host.All<TextBlock>().Any(t => t.Text == "Ada" && t.IsEffectivelyVisible));
        Assert.False(fallback.IsVisible);
    }

    [AvaloniaFact]
    public void With_nothing_loading_under_it_the_child_shows_at_once()
    {
        var host = Host(() => Pending(TextBlock("Loading…"), TextBlock("Ready")));
        host.Flush();
        Assert.True(Text(host, "Ready").IsEffectivelyVisible);
        Assert.False(Text(host, "Loading…").IsVisible);
    }

    [AvaloniaFact]
    public void A_failed_load_leaves_loading_and_shows_the_child()
    {
        var fetch = new TaskCompletionSource<string>();
        var host = Host(() => Pending(TextBlock("Loading…"), Component(ctx => Child(ctx, fetch, () => { }))));
        host.Flush();
        Assert.True(Text(host, "Loading…").IsVisible);

        fetch.SetException(new InvalidOperationException("offline"));
        Until(host, () => !Text(host, "Loading…").IsVisible);
        Assert.True(Text(host, "no data yet").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void A_nested_Pending_holds_only_its_own_fallback()
    {
        // The inner Pending provides its own scope, so the outer one doesn't wait on the hooks inside it.
        var outerFetch = new TaskCompletionSource<string>();
        var innerFetch = new TaskCompletionSource<string>();
        var host = Host(() => Pending(TextBlock("Outer loading"),
            VStack(
                Component(ctx => Child(ctx, outerFetch, () => { })),
                Pending(TextBlock("Inner loading"), Component(ctx => Child(ctx, innerFetch, () => { }))))));
        host.Flush();
        bool Shown(string text) => host.All<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);
        Assert.True(Shown("Outer loading"));

        outerFetch.SetResult("Ada");
        Until(host, () => Shown("Ada"));
        Assert.False(Shown("Outer loading")); // the inner resource still loads, under its own fallback
        Assert.True(Shown("Inner loading"));

        innerFetch.SetResult("Grace");
        Until(host, () => Shown("Grace"));
        Assert.False(Shown("Inner loading"));
    }
}
