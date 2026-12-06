using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using static Isotope.UI.Factories;
using static Isotope.UI.Hooks.PendingFactory;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The async data hooks (#237), for docs/guide/async-data.md (DocSnippetTests checks they match);
/// AsyncDataExampleTests runs them.
/// </summary>
internal static class AsyncDataExamples
{
    #region use-resource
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
    #endregion

    #region use-mutation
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
    #endregion

    #region use-infinite-resource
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
    #endregion

    #region pending
    public static Element TwoUsers(RenderContext ctx, IUsers users) =>
        // One placeholder until both names have loaded, rather than one per name.
        Pending(
            TextBlock("Loading the team…"),
            VStack(8,
                Component(c => UserName(c, users, 1)),
                Component(c => UserName(c, users, 2))));
    #endregion
}
