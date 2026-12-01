using Isotope.UI.Core;
using Isotope.UI.Navigation;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The navigation guide's examples (docs/guide/navigation.md), run by NavigationHostTests.</summary>
internal static class NavigationExamples
{
    /// <summary>What the examples' lifecycle callbacks saw, in order (the tests read it).</summary>
    public static readonly List<string> Log = new();

    #region navigation-routes
    // A route is a value: a record per page, with what the page needs.
    public abstract record Route;
    public sealed record Inbox : Route;
    public sealed record Message(int Id) : Route;
    public sealed record Compose : Route;
    #endregion

    #region navigation-host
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
    #endregion

    public static Element MessagePage(RenderContext ctx, int id) => TextBlock($"Message {id}");

    #region navigation-lifecycle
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
    #endregion
}
