using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using static Isotope.UI.Avalonia.Tests.AsyncDataExamples;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>Runs the async data examples of docs/guide/async-data.md (AsyncDataExamples) headless (#237).</summary>
public sealed class AsyncDataExampleTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // Each test its own cache: the default one (AppContexts.QueryCache) is the process's.
    private static TestHost Host(Func<RenderContext, Element> render)
    {
        var cache = new QueryCache();
        return new TestHost(() => Component(render).Provide(AppContexts.QueryCache, cache));
    }

    // A fetch completes on the thread pool or inline, and the hook posts its result to the UI thread: pump until it shows.
    private static void Until(TestHost host, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            host.Flush();
            if (done()) return;
            if (clock.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("the async example never settled");
            Thread.Sleep(5);
        }
    }

    private sealed class Users : IUsers
    {
        public readonly List<(int Id, TaskCompletionSource<User> Fetch, CancellationToken Token)> Calls = [];

        public Task<User> GetAsync(int id, CancellationToken ct)
        {
            var fetch = new TaskCompletionSource<User>();
            Calls.Add((id, fetch, ct));
            return fetch.Task;
        }
    }

    [AvaloniaFact]
    public void UseResource_shows_loading_then_the_user_and_fetches_again_for_another_id()
    {
        var users = new Users();
        var id = 1;
        var host = Host(ctx => UserName(ctx, users, id));
        Assert.Equal(["Loading…"], host.Texts());
        users.Calls[0].Fetch.SetResult(new User(1, "Ada"));
        Until(host, () => host.Texts() is ["Ada"]);

        id = 2;
        host.Render();
        Assert.Equal(2, users.Calls.Count);
        Assert.Equal(2, users.Calls[1].Id);
        users.Calls[1].Fetch.SetResult(new User(2, "Grace"));
        Until(host, () => host.Texts() is ["Grace"]);
    }

    [AvaloniaFact]
    public void UseResource_cancels_the_fetch_it_no_longer_needs_and_shows_an_error()
    {
        var users = new Users();
        var id = 1;
        var host = Host(ctx => UserName(ctx, users, id));

        id = 2;
        host.Render();
        Assert.True(users.Calls[0].Token.IsCancellationRequested);
        users.Calls[1].Fetch.SetException(new InvalidOperationException("offline"));
        Until(host, () => host.Texts() is ["Couldn't load the user: offline"]);
    }

    private sealed class Todos : ITodos
    {
        public readonly List<string> Titles = ["Write the docs"];
        public readonly List<TaskCompletionSource<IReadOnlyList<string>>> Lists = [];
        public readonly List<(string Title, TaskCompletionSource<string> Add)> Adds = [];

        public Task<IReadOnlyList<string>> ListAsync(CancellationToken ct)
        {
            var list = new TaskCompletionSource<IReadOnlyList<string>>();
            Lists.Add(list);
            return list.Task;
        }

        public Task<string> AddAsync(string title, CancellationToken ct)
        {
            var add = new TaskCompletionSource<string>();
            Adds.Add((title, add));
            return add.Task;
        }

        public void Reply() => Lists[^1].SetResult([.. Titles]);
    }

    [AvaloniaFact]
    public void UseMutation_adds_and_the_invalidated_list_is_fetched_again()
    {
        var todos = new Todos();
        var host = Host(ctx => TodoList(ctx, todos));
        todos.Reply();
        Until(host, () => host.Texts() is ["Write the docs"]);

        var button = host.All<Button>()[0];
        TestHost.Click(button);
        Until(host, () => "Adding…".Equals(button.Content));
        Assert.False(button.IsEnabled);
        Assert.Equal("Buy milk", Assert.Single(todos.Adds).Title);

        todos.Titles.Add("Buy milk");
        todos.Adds[0].Add.SetResult("Buy milk");
        Until(host, () => todos.Lists.Count == 2 && host.Texts() is ["Write the docs (updating)"]);
        todos.Reply();
        Until(host, () => host.Texts() is ["Write the docs, Buy milk"]);
        Assert.Equal("Add", button.Content);
        Assert.True(button.IsEnabled);
    }

    // The example awaits RunAsync: a failed add's task, discarded, would raise UnobservedTaskException when collected,
    // in whichever test ran then (#273).
    [AvaloniaFact]
    public void UseMutation_shows_a_failed_add_leaves_the_list_and_observes_the_failure()
    {
        var failure = new InvalidOperationException("offline");
        var unobserved = 0;
        void Count(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            if (e.Exception.InnerExceptions.Contains(failure)) unobserved++;
        }
        TaskScheduler.UnobservedTaskException += Count;
        try
        {
            var todos = new Todos();
            var host = Host(ctx => TodoList(ctx, todos));
            todos.Reply();
            Until(host, () => host.Texts() is ["Write the docs"]);

            TestHost.Click(host.All<Button>()[0]);
            host.Flush();
            todos.Adds[0].Add.SetException(failure);
            Until(host, () => host.Texts() is ["Write the docs", "Couldn't add: offline"]);
            Assert.Single(todos.Lists);

            host.Unmount();
            UnobservedTasks.Surface();
            Assert.Equal(0, unobserved);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Count;
        }
    }

    private sealed class Commits : ICommits
    {
        public readonly List<(string? Cursor, TaskCompletionSource<Page<string, string>> Page)> Calls = [];

        public Task<Page<string, string>> GetPageAsync(string? cursor, CancellationToken ct)
        {
            var page = new TaskCompletionSource<Page<string, string>>();
            Calls.Add((cursor, page));
            return page.Task;
        }
    }

    // The texts of the rows the list has realized (TestHost.Texts doesn't walk into an items control).
    private static List<string?> Rows(ItemsControl list) => list.GetRealizedContainers()
        .Select(c => ((ContentPresenter)c).Content)
        .Select(content => content is TextBlock text ? text.Text : null)
        .ToList();

    [AvaloniaFact]
    public void UseInfiniteResource_fetches_the_first_page_then_the_next_when_the_list_scrolls_to_its_end()
    {
        var commits = new Commits();
        var host = Host(ctx => CommitLog(ctx, commits));
        var window = new Window { Width = 300, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Until(host, () => commits.Calls.Count == 1);
        Assert.Null(commits.Calls[0].Cursor);

        commits.Calls[0].Page.SetResult(new Page<string, string>([.. Enumerable.Range(0, 50).Select(i => $"commit {i}")], "page-2"));
        var list = host.All<ItemsControl>()[0];
        Until(host, () => { window.UpdateLayout(); return list.ItemCount == 51; });
        Assert.Contains("commit 0", Rows(list));

        list.ScrollIntoView(50);
        Until(host, () => { window.UpdateLayout(); return commits.Calls.Count == 2; });
        Assert.Equal("page-2", commits.Calls[1].Cursor);
        commits.Calls[1].Page.SetResult(new Page<string, string>(["commit 50"], null));
        Until(host, () => { window.UpdateLayout(); return list.ItemCount == 51 && Rows(list).Contains("commit 50"); });
    }

    [AvaloniaFact]
    public void Pending_shows_one_placeholder_until_both_users_have_loaded()
    {
        var users = new Users();
        var host = Host(ctx => TwoUsers(ctx, users));
        bool Shown(string text) => host.All<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);
        host.Flush(); // the users' hooks tell Pending they are loading as they render, and it renders again
        Assert.True(Shown("Loading the team…"));
        Assert.Equal(2, users.Calls.Count); // both fetch under the placeholder

        users.Calls[0].Fetch.SetResult(new User(1, "Ada"));
        Until(host, () => host.Texts().Contains("Ada"));
        Assert.True(Shown("Loading the team…")); // one still loading
        Assert.False(Shown("Ada"));

        users.Calls[1].Fetch.SetResult(new User(2, "Grace"));
        Until(host, () => Shown("Ada") && Shown("Grace"));
        Assert.False(Shown("Loading the team…"));
    }
}
