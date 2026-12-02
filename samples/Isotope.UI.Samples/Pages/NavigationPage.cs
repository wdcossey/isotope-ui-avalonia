using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Navigation;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Navigation (#86): a stack of routes in a navigation host, with a slide between pages, an inbox that keeps its state
/// while a message is open, and a compose page that cancels leaving while it holds a draft.
/// </summary>
public static class NavigationPage
{
    public abstract record Route;
    public sealed record Inbox : Route;
    public sealed record Message(int Id) : Route;
    public sealed record Compose : Route;

    public static Element Render(RenderContext ctx)
    {
        var nav = ctx.UseNavigation<Route>(new Inbox());
        var (note, setNote) = ctx.UseState("");
        return VStack(10,
            TextBlock("Open a message or write one; Back goes back. A draft stops you leaving the compose page."),
            SampleApp.Row(
                Button("Back", () =>
                {
                    setNote("");
                    nav.GoBack();
                }).IsEnabled(nav.CanGoBack),
                TextBlock($"Depth {nav.BackStack.Count + 1}: {Name(nav.CurrentRoute)}")),
            (NavigationHost(nav, route => route switch
            {
                Message m => Component(c => MessagePage(c, m.Id)),
                Compose => Component(c => ComposePage(c, setNote)),
                _ => Component(InboxPage),
            }) with
            {
                CacheMode = NavigationCacheMode.Enabled, // the inbox keeps its state while a message is open
                Transition = NavigationTransition.Slide(SlideDirection.FromRight),
            }).Height(240),
            TextBlock(note))
            .Margin(12);
    }

    private static string Name(Route route) => route switch
    {
        Message m => $"message {m.Id}",
        Compose => "compose",
        _ => "inbox",
    };

    public static Element InboxPage(RenderContext ctx)
    {
        var nav = ctx.UseNavigation<Route>(); // the host this page is in
        var (read, setRead) = ctx.UseState<int[]>([]);
        return VStack(6,
            TextBlock("Inbox").SemiBold(),
            VStack(4, new[] { 1, 2, 3 }.Select(id => (Element)Button(
                $"Message {id}{(read.Contains(id) ? " (read)" : "")}",
                () =>
                {
                    setRead([.. read.Where(r => r != id), id]);
                    nav.Navigate(new Message(id));
                })).ToArray()),
            Button("New message", () => nav.Navigate(new Compose())));
    }

    public static Element MessagePage(RenderContext ctx, int id) =>
        VStack(6, TextBlock($"Message {id}").SemiBold(), TextBlock($"The text of message {id}."));

    public static Element ComposePage(RenderContext ctx, Action<string> note)
    {
        var (draft, setDraft) = ctx.UseState("");
        ctx.UseNavigationLifecycle(
            onNavigatingFrom: leaving =>
            {
                if (draft.Length == 0) return;
                leaving.Cancel(); // the page stays while it has a draft
                note("There's a draft: clear it to leave.");
            });
        return VStack(6,
            TextBlock("New message").SemiBold(),
            TextBox(draft, setDraft, placeholderText: "Write something").Width(300));
    }
}
