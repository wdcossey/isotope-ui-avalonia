# Async data

Loading and saving data from a component: `UseResource` reads, `UseMutation` writes, and `UseInfiniteResource` reads a
long list a page at a time. They are Reactor's own hooks, vendored, so they behave as Reactor's do. Each one owns the
async work: it cancels a fetch that's no longer needed, drops a result that lands after the component unmounted, caches
what it fetched, and renders the component again when a result arrives, on the UI thread.

Every code block on this page is a region of the test project, run by `AsyncDataExampleTests` in a headless window.
The hooks come from `using Isotope.UI.Hooks;`; `AsyncValue`, `Page` and `QueryCache` from `using Isotope.UI.Core;`.

## Reading: UseResource

<!-- snippet: use-resource -->
```csharp
public sealed record User(int Id, string Name);

public interface IUsers
{
    Task<User> GetAsync(int id, CancellationToken ct);
}

public static Element UserName(RenderContext ctx, IUsers users, int userId)
{
    // Fetched again when userId changes; the fetch it no longer needs is cancelled.
    var user = ctx.UseResource(ct => users.GetAsync(userId, ct), [userId]);
    return user.Match(
        loading: () => TextBlock("Loading…"),
        loaded: u => TextBlock(u.Name),
        error: ex => TextBlock($"Couldn't load the user: {ex.Message}"));
}
```

`UseResource(fetcher, deps)` runs the fetcher on the first render and again whenever a dependency changes, as
`UseEffect` does, and passes it a cancellation token that fires when the dependencies change or the component unmounts.
A fetcher whose task has already completed shows its value on the same render, with no loading state.

It returns an `AsyncValue<T>`, one of four records: `Loading` (the first fetch), `Data(value)`, `Error(exception)`, and
`Reloading(previous)` (fetching again with the last value still there). `Match(loading, loaded, error, reloading)`
picks one; with no `reloading` handler, a reload shows the loading one. `AsyncValue<T>` is a `closed` hierarchy, so
with C# 15 a `switch` over its four records needs no default arm.

Keep the dependencies values that compare equal from one render to the next (ids, strings, records): a new list or
lambda on each render is a new dependency each time, and fetches each time. With a `CacheKey` (below), the key replaces
the dependencies: only a change of the key fetches again, so put everything that selects the data in it.

`ResourceOptions` tunes it: `CacheKey`, `StaleTime` and `CacheTime` (the cache, below), `RetryCount` and
`RefetchOnMount`. Use `UseResource` only to read: it may retry and fetch
again, so a fetcher that changes something would change it twice.

## Writing: UseMutation

<!-- snippet: use-mutation -->
```csharp
public interface ITodos
{
    Task<IReadOnlyList<string>> ListAsync(CancellationToken ct);
    Task<string> AddAsync(string title, CancellationToken ct);
}

public static Element TodoList(RenderContext ctx, ITodos todos)
{
    // The list is cached under "todos"; an add that succeeds invalidates it, so the list is fetched again.
    var list = ctx.UseResource(todos.ListAsync, [], new ResourceOptions(CacheKey: "todos"));
    var add = ctx.UseMutation<string, string>(todos.AddAsync,
        new MutationOptions<string, string>(InvalidateKeys: ["todos"]));
    return VStack(
        list.Match(
            loading: () => TextBlock("Loading…"),
            loaded: titles => TextBlock(string.Join(", ", titles)),
            error: ex => TextBlock($"Couldn't load the list: {ex.Message}"),
            reloading: titles => TextBlock(string.Join(", ", titles) + " (updating)")),
        Button(add.IsPending ? "Adding…" : "Add", async () =>
        {
            try { await add.RunAsync("Buy milk"); }
            catch (Exception) { } // a failed add shows from add.Error, below
        }).IsEnabled(!add.IsPending),
        add.Error is { } error ? TextBlock($"Couldn't add: {error.Message}") : null);
}
```

`UseMutation(mutator, options)` returns a `Mutation` whose `RunAsync(input)` runs the mutator, typically from a click.
`IsPending`, `Error` and `LastResult` describe the last runs, and the component renders again when they change.
`MutationOptions` takes callbacks and the keys to refresh:

- `OnOptimistic(input)` runs at once, before the mutator, to show the change before the server confirms it;
  `OnSuccess(result, input)` and `OnError(exception, input)` run on the UI thread when it completes.
- `InvalidateKeys` names cache keys to invalidate when the mutator succeeds (not when it fails: the data didn't
  change). A `UseResource` with one of those `CacheKey`s fetches again, showing `Reloading` with the old value meanwhile.

`RunAsync` returns a task that completes with the mutator's result or faults with its error, which is in `Error` and
`OnError` too. Await it, as the example does, rather than discard it: a faulted task that nothing observes raises
`TaskScheduler.UnobservedTaskException` when it is collected. Unmounting the component cancels a mutator still
running, and a cancelled one reports no error.

## Long lists: UseInfiniteResource

<!-- snippet: use-infinite-resource -->
```csharp
public interface ICommits
{
    // The page that starts at the cursor (null: the first page), with the next page's cursor (null: the last page).
    Task<Page<string, string>> GetPageAsync(string? cursor, CancellationToken ct);
}

public static Element CommitLog(RenderContext ctx, ICommits commits)
{
    var log = ctx.UseInfiniteResource<string, string>(commits.GetPageAsync, ["main"]);
    return VirtualList(
        itemCount: log.Items.Count + (log.HasMore ? 1 : 0), // one more row while there are more pages
        renderItem: i => TextBlock(log.ItemAt(i) ?? "Loading…"), // ItemAt fetches the page a row needs
        itemHeight: 30,
        onVisibleRangeChanged: log.EnsureRange) // the pages of all the rows in view at once
        .Height(300);
}
```

`UseInfiniteResource(fetchPage, deps)` reads a list a page at a time: the fetcher takes a cursor (null for the first
page) and returns a `Page(items, nextCursor, totalCount)`, where a null next cursor ends the list. Every page but the
last must hold `PageSize` items (`InfiniteResourceOptions`, 50 by default), since a row's page is its index over the
page size: set it to the server's page size. Pages load in order, since each page's cursor comes from the one before. The `InfiniteResource` it returns has `Items` (null where a page
isn't loaded yet), `ItemAt(i)`, `HasMore`, `TotalCount` (when the pages give one) and `LoadState` (`Idle`, `Loading`,
`Error` or `EndOfList`, for a footer). `ItemAt(i)` fetches the page row `i` needs, so rendering a row is enough;
`EnsureRange(first, last)` fetches a range's pages at once, and fits a `VirtualList`'s `onVisibleRangeChanged`;
`FetchNext()` fetches the next page; `Refresh()` starts again from the first
page; `Retry()` fetches a failed page again. `InfiniteResourceOptions` also sets how many pages stay loaded
(`MaxLoadedPages`).

## One placeholder for several: Pending

<!-- snippet: pending -->
```csharp
public static Element TwoUsers(RenderContext ctx, IUsers users) =>
    // One placeholder until both names have loaded, rather than one per name.
    Pending(
        TextBlock("Loading the team…"),
        VStack(8,
            Component(c => UserName(c, users, 1)),
            Component(c => UserName(c, users, 2))));
```

`Pending(fallback, child)` (`using static Isotope.UI.Hooks.PendingFactory;`) shows the fallback while any
`UseResource` or `UseInfiniteResource` under it is loading with no value yet (`Loading`, not `Reloading`), and the child
once none is. The hooks tell it they are loading as they first render, so it switches to the fallback on the render
right after. Both stay mounted, one of them hidden, so the child's hooks keep running (and its fetches keep going) under
the fallback. A load that fails counts as done: the child shows, with its error.

## The cache

Results are kept in a `QueryCache`. Without a key, a hook's entry is its own, for as long as its component is mounted:
a component that mounts again starts from `Loading`. A `CacheKey` (`UseResource`) or `CacheKeyPrefix`
(`UseInfiniteResource`) names the entry instead: hooks with one key share it, `InvalidateKeys` names it, and it
outlives its component. A component that mounts again then shows the cached value at once, and fetches it again once
it is older than `StaleTime` (zero by default: always); an entry no component uses is dropped after `CacheTime` (five
minutes by default). Include what selects the data in the key (`$"user:{userId}"`), since the key replaces the
dependencies. The app has one cache
(`AppContexts.QueryCache`); `.Provide(AppContexts.QueryCache, new QueryCache())` gives a subtree its own, as each test of
this page does.

**Refetching when the window comes back.** `ResourceOptions(RefetchOnWindowFocus: true)` marks a resource to fetch
again when the user returns to the window, if its entry is older than its `StaleTime`. It is off for the whole app until
`IsotopeFeatureFlags.FocusRevalidation = true` (`using Isotope.UI.Core;`, once at startup), as in Reactor: refetching on
every Alt+Tab surprises in a desktop app. A window's activation then sweeps at most once every 30 seconds, counting every window's
(`AppContexts.FocusRevalidation`'s `ThrottleWindow`, one for the app). It sweeps the app's cache only: a subtree given a
cache of its own (above) isn't refetched on activation.

Class components have the same hooks as members: `UseResource(...)`, `UseMutation(...)` and `UseInfiniteResource(...)`.

> **Coming from Reactor?** The hooks, their options and `Pending` are Reactor's. `ReactorFeatureFlags` is
> `IsotopeFeatureFlags`, with only `FocusRevalidation`: Reactor's other switches have nothing to act on in Isotope.
