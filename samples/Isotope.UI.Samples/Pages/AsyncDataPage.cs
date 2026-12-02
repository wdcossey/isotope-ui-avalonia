using Avalonia.Threading;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// The async data hooks (#237) against a pretend server that answers after a delay: a user fetched again when the user
/// changes, a list that an add invalidates, and a long list fetched a page at a time as it scrolls. A check box makes the
/// server's next answer fail, to show each hook's error.
/// </summary>
public static class AsyncDataPage
{
    /// <summary>How long the pretend server takes to answer (the tests shorten it).</summary>
    public static TimeSpan Latency { get; set; } = TimeSpan.FromMilliseconds(700);

    public const int PageSize = 40;
    public const int CommitCount = 200;

    /// <summary>The pretend server: one per mounted page, so a remount starts again.</summary>
    public sealed class Server
    {
        private readonly List<string> _todos = ["Water the plants"];
        private int _requests;

        public bool FailNext { get; set; }
        public int Requests => _requests;

        /// <summary>Called when an answer fails on purpose, using up <see cref="FailNext"/> (on the UI thread).</summary>
        public Action? FailedOnPurpose { get; set; }

        private async Task Answer(CancellationToken ct)
        {
            Interlocked.Increment(ref _requests);
            await Task.Delay(Latency, ct);
            if (FailNext)
            {
                FailNext = false;
                if (FailedOnPurpose is { } failed) Dispatcher.UIThread.Post(failed);
                throw new InvalidOperationException("the server is down");
            }
        }

        public async Task<string> GetUserAsync(int id, CancellationToken ct)
        {
            await Answer(ct);
            return Users[id];
        }

        public async Task<IReadOnlyList<string>> ListTodosAsync(CancellationToken ct)
        {
            await Answer(ct);
            lock (_todos) return _todos.ToArray();
        }

        public async Task<string> AddTodoAsync(string title, CancellationToken ct)
        {
            await Answer(ct);
            lock (_todos) _todos.Add(title);
            return title;
        }

        // The page that starts at the cursor (null: the first), with the next page's cursor (null: the last page).
        public async Task<Page<string, string>> GetCommitsAsync(string? cursor, CancellationToken ct)
        {
            await Answer(ct);
            var start = cursor is null ? 0 : int.Parse(cursor, System.Globalization.CultureInfo.InvariantCulture);
            var end = Math.Min(start + PageSize, CommitCount);
            return new Page<string, string>(
                [.. Enumerable.Range(start, end - start).Select(i => $"Commit {i + 1}")],
                end < CommitCount ? end.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
        }
    }

    public static readonly string[] Users = ["Ada", "Grace", "Linus", "Margaret"];

    public static Element Render(RenderContext ctx)
    {
        var server = ctx.UseMemo(() => new Server());
        var cache = ctx.UseMemo(() => new QueryCache()); // this page's own cache, not the app's
        var (failNext, setFailNext) = ctx.UseState(false);
        server.FailedOnPurpose = () => setFailNext(false); // whichever request used it up, the box follows
        return VStack(12,
            TextBlock($"The pretend server answers after {Latency.TotalMilliseconds:0} ms."),
            CheckBox(failNext, on =>
            {
                server.FailNext = on;
                setFailNext(on);
            }, "Make the server's next answer fail"),
            FlexRow(
                VStack(12, Component(c => UserCard(c, server)), Component(c => TodoList(c, server))).Width(320),
                Component(c => CommitLog(c, server)).Width(260)) with { ColumnGap = 16 })
            .Provide(AppContexts.QueryCache, cache)
            .Margin(12);
    }

    public static Element UserCard(RenderContext ctx, Server server)
    {
        var (id, setId) = ctx.UseState(0);
        // Fetched again when the id changes: a fetch the page no longer needs is cancelled.
        var user = ctx.UseResource(ct => server.GetUserAsync(id, ct), [id]);
        return VStack(6,
            TextBlock("A user").SemiBold(),
            SampleApp.Row(
                Button("Previous user", () => setId((id + Users.Length - 1) % Users.Length)),
                Button("Next user", () => setId((id + 1) % Users.Length))),
            user.Match(
                loading: () => TextBlock("Loading the user…"),
                loaded: name => TextBlock($"User {id + 1}: {name}"),
                error: ex => TextBlock($"Couldn't load the user: {ex.Message}")));
    }

    public static Element TodoList(RenderContext ctx, Server server)
    {
        // Cached under "todos"; an add that succeeds invalidates it, so the list is fetched again.
        var list = ctx.UseResource(server.ListTodosAsync, [], new ResourceOptions(CacheKey: "todos"));
        var add = ctx.UseMutation<string, string>(server.AddTodoAsync,
            new MutationOptions<string, string>(InvalidateKeys: ["todos"]));
        var (count, setCount) = ctx.UseState(1);
        return VStack(6,
            TextBlock("A list").SemiBold(),
            list.Match(
                loading: () => TextBlock("Loading the list…"),
                loaded: titles => TextBlock(string.Join(", ", titles)),
                error: ex => TextBlock($"Couldn't load the list: {ex.Message}"),
                reloading: titles => TextBlock(string.Join(", ", titles) + " (updating)")),
            Button(add.IsPending ? "Adding…" : "Add a task", async () =>
            {
                try
                {
                    await add.RunAsync($"Task {count + 1}");
                    setCount(count + 1); // a failed add takes no number
                }
                catch (Exception) { } // a failed add shows from add.Error, below
            }).IsEnabled(!add.IsPending),
            add.Error is { } error ? TextBlock($"Couldn't add: {error.Message}") : null);
    }

    public static Element CommitLog(RenderContext ctx, Server server)
    {
        var log = ctx.UseInfiniteResource<string, string>(server.GetCommitsAsync, ["main"], new InfiniteResourceOptions(PageSize));
        // Items holds a placeholder (null) for each row of a page still being fetched: count the rows that arrived.
        var fetched = log.Items.Count(item => item is not null);
        return VStack(6,
            TextBlock($"A long list: {fetched} of {CommitCount} fetched").SemiBold(),
            VirtualList(
                itemCount: log.Items.Count + (log.HasMore ? 1 : 0), // one more row while there are more pages
                renderItem: i => TextBlock(log.ItemAt(i) ?? "Loading…"), // ItemAt fetches the page a row needs
                itemHeight: 24,
                onVisibleRangeChanged: log.EnsureRange)
                .Height(260),
            log.LoadState is LoadState.Error failed
                ? HStack(8, TextBlock($"Couldn't load commits: {failed.Exception.Message}"), Button("Retry", log.Retry))
                : null);
    }
}
