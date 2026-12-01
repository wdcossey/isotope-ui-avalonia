using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Navigation;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// NavigationHost (#189), headless: the current route's page, swapped on a navigation and reconciled in place otherwise;
/// child-mode UseNavigation in a page; the cache (state kept, LRU eviction, Required pages); the lifecycle callbacks and
/// both guards in upstream's order; the transitions (Avalonia's page transitions, both pages in the host while one plays,
/// the callbacks after it, an interrupted one); the handle followed when it changes; and the teardown.
/// </summary>
public sealed class NavigationHostTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private abstract record R;
    private sealed record A : R;
    private sealed record B : R;
    private sealed record C(int N = 0) : R;

    // A page with a counter (state to keep or lose) and an effect whose cleanup says when it unmounts.
    private static Element Page(RenderContext ctx, string name, List<string> log, Action<Action>? bump = null)
    {
        var (count, setCount) = ctx.UseState(0);
        bump?.Invoke(() => setCount(count + 1));
        ctx.UseEffect(() =>
        {
            log.Add("mount " + name);
            return () => log.Add("unmount " + name);
        }, Array.Empty<object>());
        return TextBlock($"{name}:{count}");
    }

    private static List<string?> Texts(TestHost host) => host.All<TextBlock>().Select(t => t.Text).ToList();

    private static Window Show(TestHost host)
    {
        var window = new Window { Width = 400, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void The_current_route_is_rendered_and_a_navigation_swaps_the_page()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                B => Component(c => Page(c, "B", log)),
                _ => Component(c => Page(c, "A", log)),
            }) with { Transition = NavigationTransition.None };
        }));
        Assert.Equal(["A:0"], Texts(host));

        nav!.Navigate(new B());
        host.Flush();
        Assert.Equal(["B:0"], Texts(host));
        Assert.Equal(["mount A", "mount B", "unmount A"], log);

        nav.GoBack();
        host.Flush();
        Assert.Equal(["A:0"], Texts(host));
        Assert.Equal("unmount B", log[^1]);
        Assert.Single(host.All<NavigationHostPage>());
    }

    [AvaloniaFact]
    public void A_page_gets_the_hosts_handle_from_the_parameterless_UseNavigation_and_keeps_its_state_while_the_route_stays()
    {
        Action? bumpParent = null;
        Action? bumpPage = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bumpParent = () => setN(n + 1);
            var nav = ctx.UseNavigation<R>(new A());
            return VStack(
                TextBlock($"parent:{n}"),
                NavigationHost(nav, route => route switch
                {
                    A => Component(c =>
                    {
                        var child = c.UseNavigation<R>(); // child mode: the host's handle
                        return VStack(
                            Component(p => Page(p, "A", new List<string>(), b => bumpPage = b)),
                            Button("next", () => child.Navigate(new B())));
                    }),
                    _ => TextBlock("B page"),
                }) with { Transition = NavigationTransition.None });
        }));
        bumpPage!();
        host.Flush();
        bumpParent!();
        host.Flush();
        Assert.Equal(["parent:1", "A:1"], Texts(host).Take(2));

        var next = host.All<global::Avalonia.Controls.Button>().Single();
        next.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        host.Flush();
        Assert.Equal(["parent:1", "B page"], Texts(host));
    }

    [AvaloniaFact]
    public void A_cached_page_keeps_its_state_and_effects_and_the_least_recently_used_is_evicted()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        Action? bumpA = null;
        var cacheMode = NavigationCacheMode.Enabled;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Page(c, "A", log, b => bumpA = b)),
                B => Component(c => Page(c, "B", log)),
                C k => Component(c => Page(c, "C" + k.N, log)),
                _ => TextBlock("?"),
            }) with { Transition = NavigationTransition.None, CacheMode = cacheMode, CacheSize = 1 };
        }));
        bumpA!();
        host.Flush();
        nav!.Navigate(new B());
        host.Flush();
        // A is cached: mounted still (no cleanup), out of the host.
        Assert.Equal(["B:0"], Texts(host));
        Assert.DoesNotContain("unmount A", log);

        nav.GoBack();
        host.Flush();
        Assert.Equal(["A:1"], Texts(host)); // its state came back with it
        Assert.Equal(["mount A", "mount B"], log);

        // Size 1: B is cached; C pushes A in and B, least recently used, out.
        nav.Navigate(new C());
        host.Flush();
        Assert.Equal("unmount B", log[^1]);
        Assert.DoesNotContain("unmount A", log);

        // Disabled: the cache is emptied, and a page left is unmounted.
        cacheMode = NavigationCacheMode.Disabled;
        host.Render();
        Assert.Contains("unmount A", log);
        nav.GoBack();
        host.Flush();
        Assert.Equal("unmount C0", log[^1]);
    }

    [AvaloniaFact]
    public void A_required_page_is_never_evicted()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Page(c, "A", log)),
                B => Component(c => Page(c, "B", log)),
                C k => Component(c => Page(c, "C" + k.N, log)),
                _ => TextBlock("?"),
            }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Required, CacheSize = 1 };
        }));
        nav!.Navigate(new B());
        host.Flush();
        nav.Navigate(new C(1));
        host.Flush();
        nav.Navigate(new C(2));
        host.Flush();
        Assert.DoesNotContain(log, l => l.StartsWith("unmount", StringComparison.Ordinal));
        host.Unmount();
        Assert.Equal(4, log.Count(l => l.StartsWith("unmount", StringComparison.Ordinal)));
    }

    // A page that records its lifecycle callbacks, and can refuse to be left or entered.
    private static Element Tracked(RenderContext ctx, string name, List<string> log, Func<bool>? blockLeave = null, Func<bool>? blockEnter = null)
    {
        ctx.UseNavigationLifecycle(
            onNavigatingTo: e =>
            {
                log.Add($"{name} navigatingTo {e.Mode}");
                if (blockEnter?.Invoke() == true) e.Cancel();
            },
            onNavigatedTo: e => log.Add($"{name} navigatedTo {e.Mode}"),
            onNavigatingFrom: e =>
            {
                log.Add($"{name} navigatingFrom {e.Mode}");
                if (blockLeave?.Invoke() == true) e.Cancel();
            },
            onNavigatedFrom: e => log.Add($"{name} navigatedFrom {e.Mode}"));
        return TextBlock(name);
    }

    [AvaloniaFact]
    public void The_lifecycle_callbacks_run_in_upstreams_order_and_a_page_can_refuse_to_be_left()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        bool blockLeave = false;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log, () => blockLeave)),
                _ => Component(c => Tracked(c, "B", log)),
            }) with { Transition = NavigationTransition.None };
        }));
        Assert.Empty(log);

        nav!.Navigate(new B());
        host.Flush();
        Assert.Equal(["A navigatingFrom Push", "B navigatingTo Push", "B navigatedTo Push", "A navigatedFrom Push"], log);

        log.Clear();
        nav.GoBack();
        host.Flush();
        Assert.Equal(["B navigatingFrom Pop", "A navigatingTo Pop", "A navigatedTo Pop", "B navigatedFrom Pop"], log);

        // A refuses: the stack doesn't move and A stays.
        blockLeave = true;
        log.Clear();
        Assert.False(nav.Navigate(new B()));
        host.Flush();
        Assert.Equal(["A navigatingFrom Push"], log);
        Assert.IsType<A>(nav.CurrentRoute);
        Assert.Equal(["A"], Texts(host));
    }

    [AvaloniaFact]
    public void A_destination_that_refuses_keeps_the_page_shown_until_the_next_navigation()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        int bRenders = 0;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log)),
                B => Component(c =>
                {
                    bRenders++;
                    return Tracked(c, "B", log, blockEnter: () => true);
                }),
                _ => Component(c => Tracked(c, "C", log)),
            }) with { Transition = NavigationTransition.None };
        }));
        nav!.Navigate(new B());
        host.Flush();
        Assert.Equal(["A navigatingFrom Push", "B navigatingTo Push"], log);
        Assert.Equal(["A"], Texts(host));
        Assert.Equal(1, bRenders);

        // Another render doesn't try B again.
        host.Render();
        Assert.Equal(1, bRenders);
        Assert.Equal(["A"], Texts(host));

        // The next navigation does go.
        log.Clear();
        nav.Navigate(new C());
        host.Flush();
        Assert.Equal(["C"], Texts(host));
        Assert.Equal("C navigatedTo Push", log[^2]);
    }

    [AvaloniaFact]
    public void A_nested_hosts_pages_belong_to_its_own_stack()
    {
        NavigationHandle<R>? outer = null;
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            outer = ctx.UseNavigation<R>(new A());
            return NavigationHost(outer, route => route switch
            {
                A => Component(c =>
                {
                    var inner = c.UseNavigation<string>("inner-1");
                    return VStack(
                        Tracked(c, "A", log),
                        NavigationHost(inner, page => Component(p => Tracked(p, page, log))) with { Transition = NavigationTransition.None });
                }),
                _ => Component(c => Tracked(c, "B", log)),
            }) with { Transition = NavigationTransition.None };
        }));
        outer!.Navigate(new B());
        host.Flush();
        // The inner page's callbacks aren't the outer navigation's.
        Assert.DoesNotContain(log, l => l.StartsWith("inner", StringComparison.Ordinal));
        Assert.Contains("A navigatedFrom Push", log);
        Assert.Equal(1, host.Reconciler.NavigationHostNodeCount);
    }

    [AvaloniaFact]
    public void Unmounting_the_host_tears_down_its_pages_and_lets_go_of_the_handle()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var show = true;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return show
                ? NavigationHost(nav, route => route switch
                {
                    A => Component(c => Page(c, "A", log)),
                    _ => Component(c => Page(c, "B", log)),
                }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled }
                : TextBlock("gone");
        }));
        nav!.Navigate(new B());
        host.Flush();
        Assert.Equal(1, host.Reconciler.NavigationHostNodeCount);

        show = false;
        host.Render();
        // The cached page, then the one shown.
        Assert.Equal(["mount A", "mount B", "unmount A", "unmount B"], log);
        Assert.Equal(0, host.Reconciler.NavigationHostNodeCount);
        Assert.Null(((INavigationHandle)nav).LifecycleGuard);
    }

    [AvaloniaFact]
    public void A_new_handle_is_followed()
    {
        var first = new List<string>();
        NavigationHandle<R>? a = null, b = null;
        bool useB = false;
        var host = new TestHost(() => Component(ctx =>
        {
            a = ctx.UseNavigation<R>(new A());
            b = ctx.UseNavigation<R>(new B());
            return NavigationHost(useB ? b : a, route => TextBlock(route.GetType().Name)) with { Transition = NavigationTransition.None };
        }));
        Assert.Equal(["A"], Texts(host));
        useB = true;
        host.Render();
        Assert.Equal(["B"], Texts(host));
        Assert.Null(((INavigationHandle)a!).LifecycleGuard);
        Assert.NotNull(((INavigationHandle)b!).LifecycleGuard);
        b!.Navigate(new C(3));
        host.Flush();
        Assert.Equal(["C"], Texts(host));
    }

    [Fact]
    public void Transitions_map_to_Avalonias_page_transitions()
    {
        var (entrance, forward) = NavigationTransitions.For(NavigationTransition.Default, NavigationMode.Push);
        Assert.Equal(NavigationTransitions.EntranceDuration, Assert.IsType<CrossFade>(entrance).Duration);
        Assert.True(forward);
        Assert.Equal(TimeSpan.FromMilliseconds(80),
            Assert.IsType<CrossFade>(NavigationTransitions.For(NavigationTransition.Fade(TimeSpan.FromMilliseconds(80)), NavigationMode.Push).Transition).Duration);
        Assert.IsType<CrossFade>(NavigationTransitions.For(NavigationTransition.DrillIn(), NavigationMode.Push).Transition);

        var (right, rightForward) = NavigationTransitions.For(NavigationTransition.Slide(SlideDirection.FromRight), NavigationMode.Push);
        Assert.Equal(PageSlide.SlideAxis.Horizontal, Assert.IsType<PageSlide>(right).Orientation);
        Assert.True(rightForward);
        // A back navigation plays it the other way, as upstream's ReverseDirection.
        Assert.False(NavigationTransitions.For(NavigationTransition.Slide(SlideDirection.FromRight), NavigationMode.Pop).Forward);
        Assert.False(NavigationTransitions.For(NavigationTransition.Slide(SlideDirection.FromLeft), NavigationMode.Push).Forward);
        var (bottom, bottomForward) = NavigationTransitions.For(NavigationTransition.Slide(), NavigationMode.Push);
        Assert.Equal(PageSlide.SlideAxis.Vertical, Assert.IsType<PageSlide>(bottom).Orientation);
        Assert.True(bottomForward);
        Assert.False(NavigationTransitions.For(NavigationTransition.Slide(SlideDirection.FromTop), NavigationMode.Push).Forward);
        Assert.IsType<PageSlide>(NavigationTransitions.For(NavigationTransition.Spring(), NavigationMode.Push).Transition);

        Assert.Null(NavigationTransitions.For(NavigationTransition.None, NavigationMode.Push).Transition);
        Assert.Null(NavigationTransitions.For(NavigationTransition.Connected("hero"), NavigationMode.Push).Transition);
    }

    // A page transition whose end the test decides (Avalonia's animation clock doesn't advance in a headless test).
    private sealed class HeldTransition : IPageTransition
    {
        public readonly List<(Visual? From, Visual? To, bool Forward, TaskCompletionSource Done, CancellationToken Token)> Runs = new();

        public Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
        {
            var done = new TaskCompletionSource();
            cancellationToken.Register(() => done.TrySetCanceled());
            Runs.Add((from, to, forward, done, cancellationToken));
            return done.Task;
        }

        public void End()
        {
            foreach (var run in Runs) run.Done.TrySetResult();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void A_transition_holds_both_pages_until_it_ends_and_the_callbacks_follow_it()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var held = new HeldTransition();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log)),
                _ => Component(c => Tracked(c, "B", log)),
            }) with { PageTransition = held };
        }));
        _windows.Add(Show(host)); // a host outside a window swaps its pages at once

        nav!.Navigate(new B());
        host.Flush();
        // The old page under the new one, taking no input, the host clipping them; the callbacks wait for the end.
        Assert.Equal(["A", "B"], Texts(host));
        Assert.Equal(["A navigatingFrom Push", "B navigatingTo Push"], log);
        var pages = host.All<NavigationHostPage>();
        Assert.False(pages[0].IsHitTestVisible);
        Assert.True(host.All<NavigationHostPanel>().Single().ClipToBounds);
        var run = Assert.Single(held.Runs);
        Assert.Same(pages[0], run.From);
        Assert.Same(pages[1], run.To);
        Assert.True(run.Forward);

        held.End();
        Assert.Equal(["B"], Texts(host));
        Assert.Equal(["A navigatingFrom Push", "B navigatingTo Push", "B navigatedTo Push", "A navigatedFrom Push"], log);
        Assert.False(host.All<NavigationHostPanel>().Single().ClipToBounds);

        // A back navigation plays it backward.
        nav.GoBack();
        host.Flush();
        Assert.False(held.Runs[1].Forward);
        held.End();
        Assert.Equal(["A"], Texts(host));

        // A navigation's own transition replaces the host's: none swaps at once.
        log.Clear();
        nav.Navigate(new B(), new NavigateOptions { Transition = NavigationTransition.None });
        host.Flush();
        Assert.Equal(["B"], Texts(host));
        Assert.Equal(2, held.Runs.Count);
        Assert.Equal("A navigatedFrom Push", log[^1]);
    }

    [AvaloniaFact]
    public void A_navigation_during_a_transition_ends_it_and_only_the_last_destination_is_navigated_to()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var held = new HeldTransition();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log)),
                B => Component(c => Tracked(c, "B", log)),
                _ => Component(c => Tracked(c, "C", log)),
            }) with { PageTransition = held };
        }));
        _windows.Add(Show(host)); // a host outside a window swaps its pages at once

        nav!.Navigate(new B());
        host.Flush();
        nav.Navigate(new C());
        host.Flush();
        // A's transition ended when C came: A is gone, with its onNavigatedFrom; B, interrupted, gets no onNavigatedTo.
        Assert.True(held.Runs[0].Token.IsCancellationRequested);
        Assert.Equal(["B", "C"], Texts(host));
        Assert.Contains("A navigatedFrom Push", log);
        Assert.DoesNotContain("B navigatedTo Push", log);
        // B, left part-way, is in a new place, which the second transition plays from.
        Assert.Same(host.All<NavigationHostPage>()[0], held.Runs[1].From);
        Assert.NotSame(held.Runs[0].To, held.Runs[1].From);

        held.End();
        Assert.Equal(["C"], Texts(host));
        Assert.Equal(["C navigatedTo Push", "B navigatedFrom Push"], log.TakeLast(2));
        Assert.True(Assert.Single(host.All<NavigationHostPage>()).IsHitTestVisible);
    }

    [AvaloniaFact]
    public void Avalonias_page_transition_plays_between_the_pages_in_a_window()
    {
        NavigationHandle<R>? nav = null;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => TextBlock(route.GetType().Name)) with
            {
                Transition = NavigationTransition.Slide(SlideDirection.FromRight, TimeSpan.FromSeconds(10)),
            };
        }));
        _windows.Add(Show(host));

        nav!.Navigate(new B());
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        // Playing: both pages, the new one coming in from the right.
        Assert.Equal(["A", "B"], Texts(host));
        Assert.True(host.All<NavigationHostPanel>().Single().ClipToBounds);

        // A navigation that swaps at once ends it.
        nav.Navigate(new C(), new NavigateOptions { Transition = NavigationTransition.None });
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["C"], Texts(host));
        Assert.False(host.All<NavigationHostPanel>().Single().ClipToBounds);
    }

    [AvaloniaFact]
    public void A_destination_that_cancels_and_redirects_is_left_for_the_redirect()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log)),
                B => Component(c =>
                {
                    c.UseNavigationLifecycle(onNavigatingTo: e =>
                    {
                        e.Cancel();
                        nav!.Navigate(new C());
                    });
                    return TextBlock("B");
                }),
                _ => Component(c => Tracked(c, "C", log)),
            }) with { Transition = NavigationTransition.None };
        }));
        nav!.Navigate(new B());
        host.Flush();
        Assert.Equal(["C"], Texts(host));
        Assert.Contains("C navigatedTo Push", log);
    }

    [AvaloniaFact]
    public void A_host_mounted_again_over_the_same_handle_keeps_its_lifecycle_guard()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        bool wide = false;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            var navHost = NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log, blockLeave: () => true)),
                _ => Component(c => Tracked(c, "B", log)),
            }) with { Transition = NavigationTransition.None };
            // Another key (as another layout would): a new host is mounted before the old one is unmounted.
            return wide ? navHost with { Key = "wide" } : navHost;
        }));
        wide = true;
        host.Render();
        Assert.Equal(1, host.Reconciler.NavigationHostNodeCount);
        Assert.NotNull(((INavigationHandle)nav!).LifecycleGuard);
        Assert.False(nav.Navigate(new B())); // A's guard still runs
        host.Flush();
        Assert.Equal(["A"], Texts(host));
    }

    [AvaloniaFact]
    public void A_render_that_changes_the_hosts_settings_and_navigates_applies_them_to_that_navigation()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var cacheMode = NavigationCacheMode.Disabled;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Page(c, "A", log)),
                _ => Component(c => Page(c, "B", log)),
            }) with { Transition = NavigationTransition.None, CacheMode = cacheMode };
        }));
        cacheMode = NavigationCacheMode.Enabled;
        nav!.Navigate(new B());
        host.Flush();
        Assert.DoesNotContain("unmount A", log); // cached, not unmounted
    }

    [AvaloniaFact]
    public void A_page_from_the_cache_is_updated_with_the_route_maps_element()
    {
        NavigationHandle<R>? nav = null;
        var label = "first";
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => VStack(Component(p => Page(p, "A", log)), TextBlock(label))),
                _ => TextBlock("B"),
            }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled };
        }));
        nav!.Navigate(new B());
        host.Flush();
        label = "second";
        nav.GoBack();
        host.Flush();
        Assert.Equal(["A:0", "second"], Texts(host));
        Assert.Equal(["mount A"], log); // the same page: its component wasn't mounted again
    }

    [AvaloniaFact]
    public void A_page_from_the_cache_renders_through_after_a_resource_refresh_it_missed()
    {
        NavigationHandle<R>? nav = null;
        int memoRenders = 0;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Memo(_ =>
                {
                    memoRenders++;
                    return TextBlock("A");
                })),
                _ => TextBlock("B"),
            }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled };
        }));
        nav!.Navigate(new B());
        host.Flush();
        Assert.Equal(1, memoRenders);
        // Theme.NotifyResourcesChanged()'s pass, as the real host runs it: the cached page isn't in it.
        host.Reconciler.RequestResourceRefresh();
        host.Reconciler.BeginResourceRefreshPass();
        host.Render();
        host.Reconciler.EndResourceRefreshPass(reconciled: true);
        nav.GoBack();
        host.Flush();
        Assert.Equal(2, memoRenders); // the memo, unchanged, renders again on the way back

        nav.Navigate(new B());
        host.Flush();
        nav.GoBack();
        host.Flush();
        Assert.Equal(2, memoRenders); // no refresh missed this time
    }

    [AvaloniaFact]
    public void A_host_given_another_handle_drops_the_old_stacks_cached_pages()
    {
        var log = new List<string>();
        NavigationHandle<R>? a = null;
        bool useB = false;
        var host = new TestHost(() => Component(ctx =>
        {
            a = ctx.UseNavigation<R>(new A());
            var b = ctx.UseNavigation<R>(new B());
            return NavigationHost(useB ? b : a, route => route switch
            {
                A => Component(c => Page(c, "A", log)),
                _ => Component(c => Page(c, "B", log)),
            }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled };
        }));
        a!.Navigate(new B());
        host.Flush();
        useB = true;
        host.Render();
        // A, cached, and B, the old stack's page that was shown, both go: neither is the new stack's.
        Assert.Contains("unmount A", log);
        Assert.Contains("unmount B", log);
    }

    [AvaloniaFact]
    public void An_interrupted_destination_that_stays_shown_gets_its_onNavigatedTo()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var held = new HeldTransition();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log)),
                B => Component(c => Tracked(c, "B", log)),
                _ => Component(c => Tracked(c, "C", log, blockEnter: () => true)),
            }) with { PageTransition = held };
        }));
        _windows.Add(Show(host));
        nav!.Navigate(new B());
        host.Flush();
        nav.Navigate(new C());
        host.Flush();
        Assert.Equal(["B"], Texts(host));
        Assert.Equal(["C navigatingTo Push", "B navigatedTo Push"], log.TakeLast(2));
    }

    [AvaloniaFact]
    public void A_page_left_during_a_resource_refresh_renders_through_when_it_comes_back()
    {
        NavigationHandle<R>? nav = null;
        int memoRenders = 0;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Memo(_ =>
                {
                    memoRenders++;
                    return TextBlock("A");
                })),
                _ => TextBlock("B"),
            }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled };
        }));
        // The refresh pass is the one that leaves A: it never renders A.
        host.Reconciler.RequestResourceRefresh();
        nav!.Navigate(new B());
        host.Reconciler.BeginResourceRefreshPass();
        host.Flush();
        host.Reconciler.EndResourceRefreshPass(reconciled: true);
        Assert.Equal(1, memoRenders);
        nav.GoBack();
        host.Flush();
        Assert.Equal(2, memoRenders);
    }

    [AvaloniaFact]
    public void The_lifecycle_reaches_components_in_a_handlers_slots()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                // The guard is in a split view's pane, a named slot of its handler.
                A => SplitView(pane: Component(c => Tracked(c, "pane", log, blockLeave: () => true)), content: TextBlock("A")),
                _ => TextBlock("B"),
            }) with { Transition = NavigationTransition.None };
        }));
        Assert.False(nav!.Navigate(new B()));
        Assert.Equal(["pane navigatingFrom Push"], log);
    }

    [AvaloniaFact]
    public void A_page_replaced_during_its_transition_gets_the_onNavigatedTo()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        var held = new HeldTransition();
        bool loaded = false;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => Component(c => Tracked(c, "A", log)),
                // A loading view, then the page: another element type for the same route.
                _ => loaded ? Component(c => Tracked(c, "B", log)) : TextBlock("loading"),
            }) with { PageTransition = held };
        }));
        _windows.Add(Show(host));
        nav!.Navigate(new B());
        host.Flush();
        loaded = true;
        host.Render();
        held.End();
        Assert.Equal(["B"], Texts(host));
        Assert.Contains("B navigatedTo Push", log);
    }

    [AvaloniaFact]
    public void A_cached_page_whose_route_maps_to_nothing_now_is_unmounted()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        bool gone = false;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new A());
            return NavigationHost(nav, route => route switch
            {
                A => gone ? Empty() : Component(c => Page(c, "A", log)),
                _ => TextBlock("B"),
            }) with { Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled };
        }));
        nav!.Navigate(new B());
        host.Flush();
        gone = true;
        nav.GoBack();
        host.Flush();
        Assert.Empty(Texts(host));
        Assert.Contains("unmount A", log);
    }

    [AvaloniaFact]
    public void A_navigation_the_stacks_own_guard_cancelled_leaves_nothing_for_the_next()
    {
        var log = new List<string>();
        var stack = new NavigationStack<R>(new A()) { Guard = e => e.Cancel() };
        var nav = new NavigationHandle<R>(stack);
        var host = new TestHost(() => NavigationHost(nav, route => route switch
        {
            A => Component(c => Tracked(c, "A", log)),
            _ => Component(c => Tracked(c, "C", log)),
        }) with { Transition = NavigationTransition.None });
        Assert.False(nav.Navigate(new B())); // A allows it; the stack's guard doesn't
        host.Render();
        // A restored state runs no guards: its navigation is a Reset with no page told it left.
        nav.SetState(new NavigationState<R>([], new C(), []));
        host.Render();
        Assert.Equal(["C"], Texts(host));
        Assert.DoesNotContain("A navigatedFrom Push", log);
    }

    [AvaloniaFact]
    public void A_smaller_cache_size_evicts_at_once()
    {
        NavigationHandle<R>? nav = null;
        var log = new List<string>();
        int size = 5;
        var host = new TestHost(() => Component(ctx =>
        {
            nav = ctx.UseNavigation<R>(new C(0));
            return NavigationHost(nav, route => Component(c => Page(c, "C" + ((C)route).N, log))) with
            {
                Transition = NavigationTransition.None, CacheMode = NavigationCacheMode.Enabled, CacheSize = size,
            };
        }));
        for (int i = 1; i <= 3; i++)
        {
            nav!.Navigate(new C(i));
            host.Flush();
        }
        Assert.DoesNotContain(log, l => l.StartsWith("unmount", StringComparison.Ordinal));
        size = 1;
        host.Render();
        Assert.Equal(["unmount C0", "unmount C1"], log.Where(l => l.StartsWith("unmount", StringComparison.Ordinal)));
    }

    private static void Click(TestHost host, string label)
    {
        var button = host.All<global::Avalonia.Controls.Button>().First(b => Equals(b.Content, label));
        button.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void The_guides_mail_example_navigates_caches_the_inbox_and_keeps_an_unsent_draft()
    {
        NavigationExamples.Log.Clear();
        var host = new TestHost(() => Component(NavigationExamples.Mail));
        Assert.False(host.All<global::Avalonia.Controls.Button>().First().IsEnabled); // nothing to go back to

        var inbox = host.All<global::Avalonia.Controls.Button>().First(b => Equals(b.Content, "Open message 7"));
        Click(host, "Open message 7");
        Assert.Contains("Message 7", Texts(host));
        Click(host, "Back");
        // The inbox came back from the cache: the same controls.
        Assert.Same(inbox, host.All<global::Avalonia.Controls.Button>().First(b => Equals(b.Content, "Open message 7")));
        Click(host, "New message");
        Assert.Equal("composing (from Inbox { })", NavigationExamples.Log.Single());

        // An unsent draft keeps the page.
        host.All<global::Avalonia.Controls.TextBox>().Single().Text = "Hello"; // as typing does
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Click(host, "Back");
        Assert.Single(host.All<global::Avalonia.Controls.TextBox>());
        Assert.DoesNotContain("compose closed", NavigationExamples.Log);
    }
}
