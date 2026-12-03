using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Navigation;

namespace Isotope.UI.Core;

// NavigationHost (#189), our own version (tier 3) of upstream's Reconciler.Navigation.cs (the host's node and the
// lifecycle walks) and V1Protocol/NavigationHostLifecycle.cs (its mount, update and route swap), on Avalonia. The order
// of a route change is upstream's: onNavigatingFrom on the page left (the handle's lifecycle guard, before the stack
// changes), the new page mounted or taken back from the cache, onNavigatingTo on it, the transition, then onNavigatedTo
// on the new page and onNavigatedFrom on the old one, and the old page cached or unmounted.
//
// Where ours differs:
// - transitions are Avalonia page transitions on the pages' NavigationHostPage, and connected (shared-element)
//   animations aren't played;
// - a page put back from the cache is reconciled with the route map's element for its route, as an in-place update is
//   (upstream's does that only for a connected animation), and renders through its components after a resource refresh
//   it missed while cached;
// - a page whose onNavigatingTo cancels goes back to the cache it came from, and the host keeps showing the page it had
//   until the next navigation (upstream's tried the cancelled route again on every render);
// - the host's own settings (transition, cache) apply to the navigation of the render that changes them;
// - a host that lets go of a handle (unmounted, or given another) clears only its own lifecycle guard, not the stack's
//   other delegates, which belong to the component that owns the stack, and only while the guard is still its own (a
//   new host over the same stack sets its guard when it mounts, before the old host unmounts in a child list and after
//   in a single slot, #284);
// - a host given another handle drops the old stack's pages (cached and shown) and its pending navigation;
// - a smaller CacheSize evicts at once;
// - the lifecycle walk also reaches what a control's handler hosts (named slots, items) and element tooltips.
public sealed partial class Reconciler
{
    /// <summary>A mounted navigation host: its route, its pages, its cache and the transition playing.</summary>
    internal sealed class NavigationHostNode
    {
        /// <summary>The type-erased navigation handle.</summary>
        public INavigationHandle Handle { get; set; } = null!;
        /// <summary>The route whose page the host shows.</summary>
        public object LastRenderedRoute { get; set; } = null!;
        /// <summary>The element <see cref="RouteMap"/> gave for that route at the last render.</summary>
        public Element? CurrentChildElement { get; set; }
        /// <summary>The page's control (inside <see cref="CurrentPage"/>); null for an empty page.</summary>
        public UIElement? CurrentChildControl { get; set; }
        /// <summary>The page's place in the host's panel.</summary>
        public NavigationHostPage? CurrentPage { get; set; }
        /// <summary>The route-mapping function (type-erased).</summary>
        public Func<object, Element> RouteMap { get; set; } = null!;
        /// <summary>The host's rerender, from its last mount or update.</summary>
        public Action? RequestRerender { get; set; }
        /// <summary>Attached to the handle's RouteChanged.</summary>
        public Action? RouteChangedHandler { get; set; }
        /// <summary>The lifecycle guard this host gave the handle.</summary>
        public Action<NavigatingFromContext>? LifecycleGuard { get; set; }
        /// <summary>The route the pending navigation goes to: a route change to another one isn't that navigation.</summary>
        public object? PendingTarget { get; set; }
        /// <summary>True when the next update changes the route whatever it is (the host was given another handle).</summary>
        public bool ForceRouteChange { get; set; }
        /// <summary>Counts the handles the host has followed: a page shown under an earlier one isn't cached.</summary>
        public long HandleGeneration { get; set; }
        /// <summary>The <see cref="HandleGeneration"/> the page shown was shown under.</summary>
        public long CurrentPageGeneration { get; set; }
        /// <summary>The resource-refresh count when each cached page was last rendered (by its control).</summary>
        public Dictionary<UIElement, long> CachedAtRefresh { get; } = new(ReferenceEqualityComparer.Instance);
        /// <summary>Navigation mode recorded by the lifecycle guard before the stack changed.</summary>
        public NavigationMode? PendingNavigationMode { get; set; }
        /// <summary>The route the lifecycle guard saw left.</summary>
        public object? PendingPreviousRoute { get; set; }
        /// <summary>The host's own transition.</summary>
        public NavigationTransition HostTransition { get; set; } = NavigationTransition.Default;
        /// <summary>The host's own Avalonia page transition (<see cref="NavigationHostElement.PageTransition"/>), or null.</summary>
        public IPageTransition? PageTransition { get; set; }
        /// <summary>The host's cache mode.</summary>
        public NavigationCacheMode CacheMode { get; set; } = NavigationCacheMode.Disabled;
        /// <summary>The page cache; null when <see cref="CacheMode"/> is Disabled.</summary>
        public NavigationCache? Cache { get; set; }
        /// <summary>The transition playing, or null.</summary>
        public PageTransitionRun? ActiveTransition { get; set; }
        /// <summary>How many times the handle's route changed (its RouteChanged).</summary>
        public long Navigations { get; set; }
        /// <summary>The value of <see cref="Navigations"/> when a destination's onNavigatingTo cancelled; -1 when none did since.</summary>
        public long RejectedAt { get; set; } = -1;
        /// <summary>True once the host is unmounted: a transition finishing late leaves its pages alone.</summary>
        public bool Disposed { get; set; }
    }

    /// <summary>A transition playing between two pages, and what finishing it does (once).</summary>
    internal sealed class PageTransitionRun(CancellationTokenSource cancel, Action<bool> complete, Action arrive)
    {
        public CancellationTokenSource Cancel { get; } = cancel;
        public Action<bool> Complete { get; } = complete;
        /// <summary>onNavigatedTo on its destination: for an interrupted run whose destination stays shown after all.</summary>
        public Action Arrive { get; } = arrive;
        public bool Done { get; set; }
    }

    private readonly Dictionary<UIElement, NavigationHostNode> _navigationHostNodes = new(ReferenceEqualityComparer.Instance);

    /// <summary>The number of mounted navigation hosts (diagnostics and tests).</summary>
    internal int NavigationHostNodeCount => _navigationHostNodes.Count;

    /// <summary>The node of a mounted host's panel (tests and diagnostics).</summary>
    internal NavigationHostNode? NavigationHostNodeOf(UIElement panel) => _navigationHostNodes.GetValueOrDefault(panel);

    // ════════════════════════════════════════════════════════════════════
    //  Mount, update, unmount
    // ════════════════════════════════════════════════════════════════════

    internal NavigationHostPanel MountNavigationHost(NavigationHostElement element, Action requestRerender)
    {
        var panel = new NavigationHostPanel();
        var handle = (INavigationHandle)element.NavigationHandle;
        var currentRoute = handle.CurrentRoute;
        var childElement = element.RouteMap(currentRoute);
        var childControl = Mount(childElement, requestRerender);
        var node = new NavigationHostNode
        {
            Handle = handle,
            LastRenderedRoute = currentRoute,
            CurrentChildElement = childElement,
            CurrentChildControl = childControl,
            CurrentPage = childControl is null ? null : AddPage(panel, childControl),
            RouteMap = element.RouteMap,
            RequestRerender = requestRerender,
            HostTransition = element.Transition,
            PageTransition = element.PageTransition,
            CacheMode = element.CacheMode,
        };
        if (element.CacheMode != NavigationCacheMode.Disabled)
            node.Cache = NewNavigationCache(node, element.CacheSize);
        AttachNavigationHandle(node, handle);
        _navigationHostNodes[panel] = node;
        return panel;
    }

    internal void UpdateNavigationHost(NavigationHostElement newEl, NavigationHostPanel panel, Action requestRerender)
    {
        // Mount registered the node, and only the handler's Unmount removes it.
        if (!_navigationHostNodes.TryGetValue(panel, out var node)) return;

        var handle = (INavigationHandle)newEl.NavigationHandle;
        node.RouteMap = newEl.RouteMap;
        node.RequestRerender = requestRerender;
        if (!ReferenceEquals(node.Handle, handle))
        {
            // Another navigation stack: the host follows it. The old one's guard goes, and so do its cached pages and
            // the navigation its guard recorded, which aren't the new stack's.
            DetachNavigationHandle(node);
            node.Handle = handle;
            node.RejectedAt = -1;
            node.PendingNavigationMode = null;
            node.PendingPreviousRoute = null;
            node.Cache?.Clear();
            node.HandleGeneration++;
            // Its current route is a navigation, even when it equals the old stack's: the old stack's page goes.
            node.ForceRouteChange = true;
            AttachNavigationHandle(node, handle);
        }

        // The host's own settings first: a render that changes them and navigates applies them to its navigation.
        node.HostTransition = newEl.Transition;
        node.PageTransition = newEl.PageTransition;
        if (node.CacheMode != newEl.CacheMode)
        {
            node.CacheMode = newEl.CacheMode;
            if (newEl.CacheMode == NavigationCacheMode.Disabled && node.Cache is not null)
            {
                node.Cache.Clear();
                node.Cache = null;
            }
            else if (newEl.CacheMode != NavigationCacheMode.Disabled && node.Cache is null)
                node.Cache = NewNavigationCache(node, newEl.CacheSize);
        }
        if (node.Cache is not null && node.Cache.MaxSize != newEl.CacheSize)
        {
            // A smaller cache lets its least recently used pages go now, not at the next page cached. (A changed
            // CacheMode applies to the pages cached from then on, as upstream's.)
            node.Cache.MaxSize = newEl.CacheSize;
            while (node.Cache.Count > node.Cache.MaxSize && node.Cache.Evict()) { }
        }

        var currentRoute = handle.CurrentRoute;
        bool rejected = node.RejectedAt == node.Navigations;
        bool force = node.ForceRouteChange;
        node.ForceRouteChange = false;
        if (!force && (rejected || (Equals(currentRoute, node.LastRenderedRoute) && node.CurrentChildElement is not null)))
            UpdateCurrentPage(node, panel, rejected ? node.LastRenderedRoute : currentRoute, requestRerender);
        else
            ChangeRoute(node, panel, handle, currentRoute, requestRerender);
    }

    /// <summary>
    /// Tears a host down (its handler's Unmount): the handle's delegates, the transition playing, the cached pages and
    /// the pages in the panel. Its pages get no lifecycle callbacks, as upstream's.
    /// </summary>
    internal void CleanupNavigationHostNode(NavigationHostPanel panel)
    {
        if (!_navigationHostNodes.Remove(panel, out var node)) return;
        node.Disposed = true;
        if (node.ActiveTransition is { } run)
        {
            run.Done = true;
            node.ActiveTransition = null;
            run.Cancel.Cancel();
            run.Cancel.Dispose();
        }
        DetachNavigationHandle(node);
        node.Cache?.Clear();
        node.Cache = null;
        foreach (var page in panel.Children.OfType<NavigationHostPage>().ToArray())
            if (page.Child is { } child)
                UnmountChild(child);
    }

    // An evicted page (or one the cache lets go when it is emptied) is unmounted.
    private NavigationCache NewNavigationCache(NavigationHostNode node, int size) => new(size, page =>
    {
        node.CachedAtRefresh.Remove(page);
        UnmountChild(page);
    });

    private void AttachNavigationHandle(NavigationHostNode node, INavigationHandle handle)
    {
        // The route can change while a component between the host and the component that owns the stack skips its
        // render: the host asks for its own, as upstream's.
        void onRouteChanged()
        {
            node.Navigations++;
            // What the guard recorded belongs to this change only if it went where that navigation was going: a guard
            // after it (the stack's own) can still have cancelled it, and a change that runs no guards (a restored
            // state) records nothing.
            if (node.PendingNavigationMode is not null && !Equals(node.PendingTarget, node.Handle.CurrentRoute))
            {
                node.PendingNavigationMode = null;
                node.PendingPreviousRoute = null;
            }
            node.RequestRerender?.Invoke();
        }
        handle.RouteChanged += onRouteChanged;
        node.RouteChangedHandler = onRouteChanged;

        // onNavigatingFrom on the page shown, before the stack changes; the mode and the route left are kept for the
        // callbacks that follow the swap.
        // One delegate for both, so DetachNavigationHandle can tell its own.
        Action<NavigatingFromContext> guard = ctx =>
        {
            if (node.Disposed) return;
            InvokeNavigatingFrom(node.CurrentChildControl, ctx);
            if (!ctx.IsCancelled)
            {
                node.PendingNavigationMode = ctx.Mode;
                node.PendingPreviousRoute = ctx.Route;
                node.PendingTarget = ctx.TargetRoute;
            }
        };
        handle.LifecycleGuard = guard;
        node.LifecycleGuard = guard;
    }

    // Only what this host attached goes: the stack's OnChanged and Guard are its owner's, and its lifecycle guard may
    // already be another host's (see the file's header).
    private static void DetachNavigationHandle(NavigationHostNode node)
    {
        if (node.RouteChangedHandler is not null)
            node.Handle.RouteChanged -= node.RouteChangedHandler;
        node.RouteChangedHandler = null;
        if (node.LifecycleGuard is not null && ReferenceEquals(node.Handle.LifecycleGuard, node.LifecycleGuard))
            node.Handle.LifecycleGuard = null;
        node.LifecycleGuard = null;
    }

    private static NavigationHostPage AddPage(NavigationHostPanel panel, UIElement control)
    {
        var page = new NavigationHostPage { Child = control };
        panel.Children.Add(page);
        return page;
    }

    // The route is the same: its page is reconciled in place, so its components keep their state.
    private void UpdateCurrentPage(NavigationHostNode node, NavigationHostPanel panel, object route, Action requestRerender)
    {
        var newChildElement = node.RouteMap(route);
        if (node.CurrentChildControl is { } control && node.CurrentChildElement is { } oldChildElement)
        {
            var replacement = UpdateChildTracked(oldChildElement, newChildElement, control, requestRerender, out bool unmountedByUpdate);
            if (replacement is not null || newChildElement is EmptyElement)
            {
                // Another control (the element's type changed), or none at all.
                if (replacement is null)
                {
                    panel.Children.Remove(node.CurrentPage!);
                    node.CurrentPage!.Child = null;
                    node.CurrentPage = null;
                }
                else
                    node.CurrentPage!.Child = replacement;
                if (!unmountedByUpdate) UnmountChild(control);
                node.CurrentChildControl = replacement;
            }
        }
        else if (Mount(newChildElement, requestRerender) is { } mounted)
        {
            node.CurrentPage = AddPage(panel, mounted);
            node.CurrentChildControl = mounted;
        }
        node.CurrentChildElement = newChildElement;
    }

    // The route changed: the page swap and its lifecycle (the order is in the file's header).
    private void ChangeRoute(NavigationHostNode node, NavigationHostPanel panel, INavigationHandle handle, object currentRoute,
        Action requestRerender)
    {
        // The navigations so far: a callback below that navigates again (a redirect) counts one more, which a cancel
        // here mustn't swallow.
        var navigations = node.Navigations;
        // This navigation's options, consumed first, so a callback that navigates keeps its own for the next render.
        var pendingMode = node.PendingNavigationMode;
        var pendingPreviousRoute = node.PendingPreviousRoute;
        var transitionOverride = handle.PendingTransitionOverride;
        node.PendingNavigationMode = null;
        node.PendingPreviousRoute = null;
        handle.PendingTransitionOverride = null;
        handle.PendingConnectedAnimationKey = null; // connected animations aren't played on Avalonia

        // A transition still playing ends now: the page it was leaving goes (cached or unmounted) with its
        // onNavigatedFrom; its destination, which this navigation leaves, gets no onNavigatedTo.
        var interrupted = node.ActiveTransition;
        if (interrupted is not null)
        {
            FinishTransition(node, interrupted, wasInterrupted: true);
            if (node.CurrentPage is { } shown)
                node.CurrentPage = RenewPage(panel, shown);
        }

        var oldChildControl = node.CurrentChildControl;
        var oldChildElement = node.CurrentChildElement;
        var oldPage = node.CurrentPage;
        var previousRoute = node.LastRenderedRoute;
        // The old page is cached only if it is the current stack's, and with the refresh count it was last rendered at
        // (a refresh pass running now hasn't rendered it).
        bool oldPageCacheable = node.CurrentPageGeneration == node.HandleGeneration;
        long oldPageRenderedAt = _resourceRefreshActive ? ResourceRefreshPasses - 1 : ResourceRefreshPasses;
        // The old page's callbacks, collected before it is detached or unmounted.
        var oldHooks = pendingMode is not null ? CollectLifecycleHooks(oldChildControl) : null;
        var transition = transitionOverride ?? node.HostTransition;
        var mode = pendingMode ?? NavigationMode.Push;

        // The new page: from the cache, or mounted.
        UIElement? newChildControl;
        Element? newChildElement;
        CachedPage cached = default;
        bool wasCacheHit = false;
        if (node.Cache is not null && node.Cache.TryGet(currentRoute, out cached))
        {
            node.Cache.Remove(currentRoute);
            wasCacheHit = true;
            newChildControl = cached.MountedControl;
            newChildElement = node.RouteMap(currentRoute);
            node.CachedAtRefresh.Remove(newChildControl, out var cachedAtRefresh);
            // Reconciled with the route's element now, as an in-place update is: the page keeps its controls and state,
            // and shows what the route map gives today. A resource refresh it missed while cached renders it through.
            bool refresh = cachedAtRefresh != ResourceRefreshPasses && !_resourceRefreshActive;
            if (refresh) _resourceRefreshActive = true;
            try
            {
                if (newChildElement is EmptyElement)
                {
                    // The route maps to nothing now: no page.
                    UnmountChild(newChildControl);
                    newChildControl = null;
                }
                else if (cached.LastElement is { } lastElement
                    && UpdateChildTracked(lastElement, newChildElement, newChildControl, requestRerender, out bool unmountedByUpdate) is { } swapped)
                {
                    if (!unmountedByUpdate) UnmountChild(newChildControl);
                    newChildControl = swapped;
                }
            }
            finally
            {
                if (refresh) _resourceRefreshActive = false;
            }
            cached.MountedControl = newChildControl!;
            cached.LastElement = newChildElement;
        }
        else
        {
            newChildElement = node.RouteMap(currentRoute);
            newChildControl = Mount(newChildElement, requestRerender);
        }

        // The destination's guard: a cancel keeps the page shown.
        if (!InvokeNavigatingTo(newChildControl, currentRoute, pendingPreviousRoute, mode))
        {
            if (wasCacheHit && newChildControl is not null)
            {
                // Rendered just now, in this pass.
                node.CachedAtRefresh[newChildControl] = ResourceRefreshPasses;
                node.Cache!.Add(currentRoute, cached);
            }
            else if (newChildControl is not null)
                UnmountChild(newChildControl);
            node.RejectedAt = navigations;
            // The destination of a transition this navigation interrupted stays shown after all: it has arrived.
            interrupted?.Arrive();
            return;
        }

        node.RejectedAt = -1;
        node.CurrentChildElement = newChildElement;
        node.CurrentChildControl = newChildControl;
        node.LastRenderedRoute = currentRoute;
        node.CurrentPageGeneration = node.HandleGeneration;
        var newPage = newChildControl is null ? null : AddPage(panel, newChildControl);
        node.CurrentPage = newPage;

        void Complete(bool wasInterrupted)
        {
            // An unmounted host's cleanup has torn its pages down.
            if (node.Disposed) return;
            FinishOldPage(node, panel, oldPage, oldChildControl, oldChildElement, previousRoute, oldPageCacheable, oldPageRenderedAt);
            // Every page left gets its onNavigatedFrom; only the latest destination its onNavigatedTo, on the control it
            // has now (a render during the transition may have replaced it).
            InvokePostNavigationLifecycle(wasInterrupted ? null : node.CurrentChildControl, oldHooks, currentRoute, pendingPreviousRoute, mode);
        }

        // A host outside a window has nothing to show: its pages swap at once.
        var (pageTransition, forward) = oldPage is null || newPage is null || !panel.IsAttachedToVisualTree() ? (null, true)
            : transitionOverride is null && node.PageTransition is { } own ? (own, mode != NavigationMode.Pop)
            : NavigationTransitions.For(transition, mode);
        if (pageTransition is null)
        {
            Complete(false);
            return;
        }

        // Both pages are in the panel while it plays, the old one under the new one, taking no input; a slide's pages move
        // past the host's edges, so the host clips them until it ends.
        oldPage!.IsHitTestVisible = false;
        bool clipped = panel.ClipToBounds;
        panel.ClipToBounds = true;
        var run = new PageTransitionRun(new CancellationTokenSource(), wasInterrupted =>
        {
            panel.ClipToBounds = clipped;
            Complete(wasInterrupted);
        }, () =>
        {
            if (!node.Disposed && Equals(node.LastRenderedRoute, currentRoute))
                InvokePostNavigationLifecycle(node.CurrentChildControl, null, currentRoute, pendingPreviousRoute, mode);
        });
        node.ActiveTransition = run;
        Task playing;
        try
        {
            playing = pageTransition.Start(oldPage, newPage, forward, run.Cancel.Token);
        }
        catch
        {
            FinishTransition(node, run, wasInterrupted: false);
            throw;
        }
        // It finishes on the UI thread, after the work in hand (the transition can end inside a render).
        playing.ContinueWith(_ => Dispatcher.UIThread.Post(() => FinishTransition(node, run, wasInterrupted: false)),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private static void FinishTransition(NavigationHostNode node, PageTransitionRun run, bool wasInterrupted)
    {
        if (run.Done) return;
        run.Done = true;
        if (ReferenceEquals(node.ActiveTransition, run)) node.ActiveTransition = null;
        if (wasInterrupted) run.Cancel.Cancel();
        run.Cancel.Dispose();
        run.Complete(wasInterrupted);
    }

    // The page a navigation left: out of the panel, then cached (when the host caches) or unmounted.
    private void FinishOldPage(NavigationHostNode node, NavigationHostPanel panel, NavigationHostPage? oldPage, UIElement? oldControl,
        Element? oldElement, object? oldRoute, bool cacheable, long renderedAtRefresh)
    {
        if (oldPage is not null)
        {
            panel.Children.Remove(oldPage);
            oldPage.Child = null;
        }
        if (oldControl is null || ReferenceEquals(oldControl, node.CurrentChildControl)) return;
        if (node.Cache is not null && oldRoute is not null && cacheable && oldElement is not EmptyElement)
        {
            node.CachedAtRefresh[oldControl] = renderedAtRefresh;
            node.Cache.Add(oldRoute, new CachedPage
            {
                MountedControl = oldControl,
                LastElement = oldElement,
                LastAccessed = DateTime.UtcNow,
                CacheMode = node.CacheMode,
            });
        }
        else
            UnmountChild(oldControl);
    }

    // A page that an interrupted transition left part-way (faded, offset) gets a new place in the panel, at the same index.
    private static NavigationHostPage RenewPage(NavigationHostPanel panel, NavigationHostPage page)
    {
        var child = page.Child;
        var index = panel.Children.IndexOf(page);
        page.Child = null;
        var fresh = new NavigationHostPage { Child = child };
        if (index >= 0) panel.Children[index] = fresh;
        else panel.Children.Add(fresh);
        return fresh;
    }

    // ════════════════════════════════════════════════════════════════════
    //  Navigation lifecycle hook traversal (upstream's, over Avalonia's controls)
    // ════════════════════════════════════════════════════════════════════

    /// <summary>The navigation lifecycle hooks of the components in the subtree rooted at <paramref name="root"/>.</summary>
    internal List<RenderContext.NavigationLifecycleHookState> CollectLifecycleHooks(UIElement? root)
    {
        var hooks = new List<RenderContext.NavigationLifecycleHookState>();
        CollectLifecycleHooksRecursive(root, hooks);
        return hooks;
    }

    private void CollectLifecycleHooksRecursive(UIElement? control, List<RenderContext.NavigationLifecycleHookState> hooks)
    {
        // A nested host owns its pages' lifecycle: its route contexts and guards belong to its stack.
        if (control is null || _navigationHostNodes.ContainsKey(control)) return;

        if (_componentNodes.TryGetValue(control, out var node))
        {
            var ctx = node.Component?.Context ?? node.Context;
            if (ctx?.GetNavigationLifecycleHook() is { } hook)
                hooks.Add(hook);
        }

        ForEachReactorChildControl(control, child =>
        {
            CollectLifecycleHooksRecursive(child, hooks);
            return true;
        });
    }

    /// <summary>onNavigatedTo on the new page, then onNavigatedFrom on the old one (its hooks collected before it left).</summary>
    internal void InvokePostNavigationLifecycle(UIElement? newChildControl, List<RenderContext.NavigationLifecycleHookState>? oldHooks,
        object currentRoute, object? previousRoute, NavigationMode mode)
    {
        var navigatedToCtx = new NavigatedToContext(currentRoute, previousRoute, mode);
        foreach (var hook in CollectLifecycleHooks(newChildControl))
            hook.OnNavigatedTo?.Invoke(navigatedToCtx);

        if (oldHooks is not null)
        {
            var navigatedFromCtx = new NavigatedFromContext(previousRoute!, currentRoute, mode);
            foreach (var hook in oldHooks)
                hook.OnNavigatedFrom?.Invoke(navigatedFromCtx);
        }
    }

    /// <summary>onNavigatingTo (the destination's guard) on the new page; false when a callback cancelled.</summary>
    internal bool InvokeNavigatingTo(UIElement? newChildControl, object currentRoute, object? previousRoute, NavigationMode mode)
    {
        var ctx = new NavigatingToContext(currentRoute, previousRoute, mode);
        foreach (var hook in CollectLifecycleHooks(newChildControl))
        {
            hook.OnNavigatingTo?.Invoke(ctx);
            if (ctx.IsCancelled)
            {
                NavigationDiagnostics.OnNavigationCancelled(previousRoute ?? currentRoute, currentRoute, mode, "destination guard");
                return false;
            }
        }
        return true;
    }

    /// <summary>onNavigatingFrom on the subtree's components, until one cancels.</summary>
    internal void InvokeNavigatingFrom(UIElement? root, NavigatingFromContext ctx)
    {
        if (root is null || _navigationHostNodes.ContainsKey(root)) return;

        if (_componentNodes.TryGetValue(root, out var node))
        {
            var renderCtx = node.Component?.Context ?? node.Context;
            renderCtx?.GetNavigationLifecycleHook()?.OnNavigatingFrom?.Invoke(ctx);
            if (ctx.IsCancelled) return;
        }

        ForEachReactorChildControl(root, child =>
        {
            InvokeNavigatingFrom(child, ctx);
            return !ctx.IsCancelled;
        });
    }

    /// <summary>
    /// The controls the reconciler mounted directly under <paramref name="control"/>, in order, until
    /// <paramref name="visit"/> returns false: its element tooltip, an open dialog's body, its flyouts' content, the controls its
    /// generated element slots hold (in the order they were put there), the children its handler hosts
    /// (named slots, items), a panel's children, a decorator's child, a content control's content, the controls in a text
    /// block's inlines, a list box's and a lazy stack's mounted items.
    /// </summary>
    internal void ForEachReactorChildControl(UIElement control, Func<UIElement, bool> visit)
    {
        if (OwnedToolTipOf(control) is { } tip && !visit(tip)) return; // #29
        if (OwnedDialogBodyOf(control) is { } body && !visit(body)) return; // #144
        foreach (var content in OwnedFlyoutContentsOf(control)) // #225
            if (!visit(content)) return;
        // The controls its generated element slots hold (#295); one that is also a child the walk below visits (a slot on
        // a content control's Content, say) isn't visited twice.
        var slots = SlotChildrenOf(control).ToArray(); // a snapshot: a visit can change the slots
        if (slots.Length > 0)
        {
            foreach (var slotChild in slots)
                if (!visit(slotChild)) return;
            var inner = visit;
            visit = child => Array.IndexOf(slots, child) >= 0 || inner(child);
        }
        // The children a control's handler hosts: a named slot (a split view's pane), an items host's items (a tab
        // control's tabs), a single content set through the handler. Others are the generic walk's below.
        if (GetMountedElement(control) is { } element && TryGetV1Handler(element.GetType(), out var entry)
            && entry is IV1ChildEnumerator children)
        {
            var hosted = new List<UIElement>();
            children.VisitLiveChildren(control, hosted.Add);
            if (hosted.Count > 0)
            {
                foreach (var child in hosted)
                    if (!visit(child)) return;
                return;
            }
        }
        switch (control)
        {
            case Avalonia.Controls.Panel panel:
                foreach (var child in panel.Children.ToArray())
                    if (!visit(child)) return;
                return;
            case Decorator { Child: { } child }:
                visit(child);
                return;
            case ContentControl { Content: Control content }:
                visit(content);
                return;
            case Avalonia.Controls.Primitives.Popup { Child: { } popupChild }: // #225
                visit(popupChild);
                return;
            case TextBlock text:
                var go = true;
                VisitInlineUI(text, child => go = go && visit(child));
                return;
            case Avalonia.Controls.ListBox list when list.GetValue(ReactorAttached.StateProperty)?.ListBoxItems is { } items:
                foreach (var slot in items.Slots.ToArray())
                    if (slot.Control is { } item && !visit(item)) return;
                return;
            case Avalonia.Controls.ItemsControl lazy when lazy.GetValue(ReactorAttached.StateProperty)?.LazyStack is { } rows:
                foreach (var mounted in rows.Mounted.Values.ToArray())
                    if (mounted.Control is { } row && !visit(row)) return;
                return;
        }
    }
}
