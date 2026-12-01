# Navigation

Isotope has Microsoft.UI.Reactor's navigation:

- a stack of routes, from `ctx.UseNavigation<TRoute>(initial)`;
- `NavigationHost(nav, route => element)`, which renders the current route's page;
- the lifecycle callbacks a page registers with `ctx.UseNavigationLifecycle(...)`.

The types and members have Reactor's names, in `Isotope.UI.Navigation`: `NavigationHandle<TRoute>`, `NavigateOptions`,
`NavigationTransition`, `NavigationCacheMode` and `DeepLinkMap<TRoute>`.

The code blocks on this page are regions of the test project, run by `NavigationHostTests`.

## Routes, the stack and the host

A route is a value. A record per page works well, because routes are compared by value: the host compares them to tell
a new route from the one it shows, and its cache looks pages up by them.

<!-- snippet: navigation-routes -->
```csharp
// A route is a value: a record per page, with what the page needs.
public abstract record Route;
public sealed record Inbox : Route;
public sealed record Message(int Id) : Route;
public sealed record Compose : Route;
```

`ctx.UseNavigation<Route>(initial)` (root mode) creates the stack once and returns the same handle on every render. A
navigation re-renders the component that owns the stack:

- `nav.Navigate(route)` pushes a route;
- `nav.GoBack()` and `nav.GoForward()` move along the stack;
- `nav.Replace(route)`, `nav.Reset(route)` and `nav.PopTo(route => ...)` rewrite it;
- `nav.CanGoBack` and `nav.CurrentRoute` read it.

`NavigationHost(nav, routeMap)` renders `routeMap(nav.CurrentRoute)`. It also provides the handle to its pages, so a
component inside a page gets it with the parameterless `ctx.UseNavigation<Route>()` (child mode).

<!-- snippet: navigation-host -->
```csharp
public static Element Mail(RenderContext ctx)
{
    // Root mode: the stack, starting at the inbox.
    var nav = ctx.UseNavigation<Route>(new Inbox());
    return VStack(
        Button("Back", () => nav.GoBack()).IsEnabled(nav.CanGoBack),
        NavigationHost(nav, route => route switch
        {
            Message m => Component(c => MessagePage(c, m.Id)),
            Compose => Component(ComposePage),
            _ => Component(InboxPage),
        }) with
        {
            // The inbox keeps its scroll position and state when a message is opened and closed.
            CacheMode = NavigationCacheMode.Enabled,
            Transition = NavigationTransition.Slide(SlideDirection.FromRight),
        });
}

public static Element InboxPage(RenderContext ctx)
{
    // Child mode: the handle of the host this page is in.
    var nav = ctx.UseNavigation<Route>();
    return VStack(
        Button("Open message 7", () => nav.Navigate(new Message(7))),
        Button("New message", () => nav.Navigate(new Compose())));
}
```

- **While the route stays the same,** a render reconciles its page in place, so the page's components keep their state.
- **When the route changes,** the host mounts the new route's page and unmounts the old one; the old page's effect
  cleanups run.
- **Child mode needs a host above it.** `UseNavigation<Route>()` outside every host's pages throws, and says so.
- **Hosts can nest.** A page can hold a host of its own, over its own stack: its pages belong to that stack. When the
  outer host navigates, the outer page's lifecycle callbacks run, not the inner host's.

## The page cache

`CacheMode` keeps the pages the host leaves, with their controls and their components' state. When a page's route
comes back, the page comes back with them, and is updated with the route map's element for the route, as a render
updates the page shown in place.

- `NavigationCacheMode.Disabled` (the default): a page left is unmounted.
- `NavigationCacheMode.Enabled`: up to `CacheSize` pages (10 by default) are kept. The least recently used page goes
  first, and is unmounted when it goes.
- `NavigationCacheMode.Required`: pages are kept and never evicted.

A cached page is still mounted: its effects keep running. These empty the cache and unmount the pages in it:

- setting `CacheMode` back to `Disabled`;
- giving the host another navigation handle (the page shown goes too, even when the new stack's route equals its
  route);
- unmounting the host.

A smaller `CacheSize` lets the least recently used pages go at once. A changed `CacheMode` applies to the pages
cached from then on.

A render that changes the host's `CacheMode`, `CacheSize` or `Transition` and navigates applies them to that
navigation.

## Lifecycle callbacks

A page's component registers callbacks with `ctx.UseNavigationLifecycle`. They run in Reactor's order:

1. `onNavigatingFrom` on the page shown, before the stack changes. `Cancel()` stops the navigation: the stack doesn't
   move, and `Navigate` returns `false`.
2. `onNavigatingTo` on the new page, once it is mounted (or taken back from the cache). `Cancel()` keeps the page that
   was shown.
3. The transition plays.
4. `onNavigatedTo` on the new page.
5. `onNavigatedFrom` on the old page.
6. The old page is cached or unmounted.

Each callback gets the route, the other route and the `NavigationMode` (`Push`, `Pop`, `Forward`, `Replace`, `Reset`).

<!-- snippet: navigation-lifecycle -->
```csharp
public static Element ComposePage(RenderContext ctx)
{
    var (draft, setDraft) = ctx.UseState("");
    ctx.UseNavigationLifecycle(
        onNavigatedTo: arrived => Log.Add($"composing (from {arrived.PreviousRoute})"),
        // Leaving with unsent text is cancelled: the page stays.
        onNavigatingFrom: leaving =>
        {
            if (draft.Length > 0) leaving.Cancel();
        },
        onNavigatedFrom: left => Log.Add("compose closed"));
    return TextBox(draft, setDraft);
}
```

- **A navigation during a transition ends it.** The page it was leaving goes at once, with its `onNavigatedFrom`. Its
  destination, which the new navigation leaves, gets no `onNavigatedTo`.
- **When `onNavigatingTo` cancels,** the stack has already moved to the new route, as in Reactor. The host keeps
  showing the page it had, and doesn't try the cancelled page again until the next navigation. A callback can
  navigate elsewhere as it cancels (a redirect): the host follows that navigation. When the cancelled navigation
  interrupted a transition, the page that stays gets its `onNavigatedTo` then.
- **Unmounting the host** runs no lifecycle callbacks. Its pages' effect cleanups run.

## Transitions

`Transition` is the transition a route change plays. A navigation can give its own instead:
`nav.Navigate(route, new NavigateOptions { Transition = NavigationTransition.None })`. Both pages are in the host while
it plays, and the page leaving takes no input. Avalonia's page transitions play Reactor's:

| Reactor's transition | On Avalonia |
|---|---|
| `NavigationTransition.Default`, `Entrance()` | `CrossFade`, 300 ms |
| `Fade(duration)` | `CrossFade`, the duration or 200 ms |
| `DrillIn(duration)` | `CrossFade`, the duration or 333 ms |
| `Slide(direction, duration, easing)` | `PageSlide` on the direction's axis, the duration or 250 ms, with the easing. From the right or the bottom it plays forward, from the left or the top backward. A back navigation plays it the other way |
| `Spring(direction: ...)` | `PageSlide` on the direction's axis, 250 ms, with Avalonia's default easing |
| `None`, `Connected(key)` | none: the pages swap at once |

- **A host outside a window swaps its pages at once:** there is nothing to show.
- **The host clips its pages** while a transition plays, so a slide doesn't draw past the host's edges.

## What differs from Reactor

- **Transitions are Avalonia's.** Reactor plays WinUI's composition animations: an entrance slides the new page up
  as it fades in, a drill-in scales it, and a spring slide follows spring physics. Avalonia's `CrossFade` and
  `PageSlide` are the nearest it has, as in the table above. Reactor's slide distance (`Distance`) isn't used:
  `PageSlide` moves a whole page.
- **Connected (shared-element) animations aren't played.** `Connected(key)` swaps the pages as `None` does. A
  navigation's `NavigateOptions.ConnectedAnimationKey` is ignored: its transition plays as it would without the key.
- **A page put back from the cache is updated with the route map's element.** Reactor's restores the page as it was
  left (it updates it only for a connected animation). A `Theme.NotifyResourcesChanged()` refresh the page missed while
  cached renders it through when it comes back.
- **A host lets go of only its own delegates.** When a host is unmounted or given another handle, it clears its own
  lifecycle guard, and leaves the stack's change notification and guard to the component that owns the stack.
  Reactor's clears them all, including those of a new host over the same stack.
- **A host given another handle drops the old stack's pages,** cached or shown. Reactor's keeps them, and could show
  one for an equal route of the new stack.
- **A smaller `CacheSize` evicts at once.** Reactor's evicts at the next page it caches.
- **When `onNavigatingTo` cancels,** Reactor's host tries the cancelled route again on every render, and a page that
  came from the cache leaves it. Isotope's waits for the next navigation and puts the page back in the cache.
- **The system back button** (`UseSystemBackButton`) and `NavigationView`'s `WithNavigation` aren't on Avalonia.
