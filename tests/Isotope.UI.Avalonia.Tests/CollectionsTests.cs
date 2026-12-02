using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvCarousel = Avalonia.Controls.Carousel;
using AvListBox = Avalonia.Controls.ListBox;
using AvRefreshContainer = Avalonia.Controls.RefreshContainer;
using AvTextBlock = Avalonia.Controls.TextBlock;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The collections of #229: Carousel (Reactor's FlipView) on Avalonia's, every page mounted and keyed, with a controlled
/// page whose engine changes don't echo; RefreshContainer on Avalonia's; and GridView, a list box over a WrapPanel.
/// </summary>
public sealed class CollectionsTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private void Show(TestHost host, double width = 600)
    {
        var window = new Window { Width = width, Height = 400, Content = host.Root };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed record Photo(string Id, string Title);

    // The texts of the text blocks a carousel shows (its realised page).
    private static List<string?> Shown(AvCarousel carousel) => carousel.GetVisualDescendants().OfType<AvTextBlock>()
        .Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    // ── Carousel ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Carousel_mounts_every_page_and_shows_the_controlled_one()
    {
        var host = new TestHost(() => Carousel(1, null, TextBlock("A"), null, TextBlock("B"), TextBlock("C")));
        Show(host);
        var carousel = Assert.IsType<AvCarousel>(host.Root.Child);
        Assert.Equal(3, carousel.ItemCount);
        Assert.Equal(["A", "B", "C"], carousel.Items.Cast<AvTextBlock>().Select(t => t.Text));
        Assert.Equal(1, carousel.SelectedIndex);
        Assert.Equal(["B"], Shown(carousel));
    }

    [AvaloniaFact]
    public void Carousel_reports_the_users_page_but_not_the_one_the_state_writes()
    {
        var page = 0;
        var reported = new List<int>();
        var host = new TestHost(() => Carousel(page, reported.Add, TextBlock("A"), TextBlock("B"), TextBlock("C")));
        Show(host);
        var carousel = (AvCarousel)host.Root.Child!;

        page = 2;
        host.Render();
        Assert.Equal(2, carousel.SelectedIndex);
        Assert.Empty(reported);

        carousel.Previous();
        Assert.Equal([1], reported);

        // Controlled: a render whose state didn't take the user's page puts the state's back, unreported.
        host.Render();
        Assert.Equal(2, carousel.SelectedIndex);
        Assert.Equal([1], reported);
    }

    [AvaloniaFact]
    public void When_the_shown_page_leaves_the_carousel_shows_the_one_now_at_its_index_and_reports_it_once()
    {
        string[] pages = ["a", "b", "c", "d"];
        var reported = new List<int>();
        var host = new TestHost(() => Carousel(Optional<int>.Unset, reported.Add, pages.Select(p => TextBlock(p).WithKey(p)).ToArray()));
        Show(host);
        var carousel = (AvCarousel)host.Root.Child!;
        carousel.SelectedIndex = 1;
        Assert.Equal([1], reported);

        // Avalonia, always selected, would pick the first page, unreported: the next page takes the shown one's place.
        pages = ["a", "c", "d"];
        host.Render();
        Assert.Equal((1, "c"), (carousel.SelectedIndex, ((AvTextBlock)carousel.SelectedItem!).Text));
        Assert.Equal([1], reported);

        // The last page leaves while it is shown: the one before it, reported.
        carousel.SelectedIndex = 2;
        pages = ["a", "c"];
        host.Render();
        Assert.Equal((1, "c"), (carousel.SelectedIndex, ((AvTextBlock)carousel.SelectedItem!).Text));
        Assert.Equal([1, 2, 1], reported);
    }

    [AvaloniaFact]
    public void The_shown_page_stays_shown_when_the_keyed_pages_move_and_its_new_index_is_reported()
    {
        string[] pages = ["a", "b", "c"];
        var reported = new List<int>();
        var host = new TestHost(() => Carousel(Optional<int>.Unset, reported.Add, pages.Select(p => TextBlock(p).WithKey(p)).ToArray()));
        Show(host);
        var carousel = (AvCarousel)host.Root.Child!;
        carousel.SelectedIndex = 2;

        pages = ["c", "b", "a"];
        host.Render();
        Assert.Equal((0, "c"), (carousel.SelectedIndex, ((AvTextBlock)carousel.SelectedItem!).Text));
        Assert.Equal([2, 0], reported);

        // The shown page's element changes type: its replacement, at the same index, is shown.
        var replaced = false;
        host = new TestHost(() => Carousel(Optional<int>.Unset, reported.Add, TextBlock("a"), replaced ? Button("b") : TextBlock("b"), TextBlock("c")));
        Show(host);
        carousel = (AvCarousel)host.Root.Child!;
        carousel.SelectedIndex = 1;
        reported.Clear();
        replaced = true;
        host.Render();
        Assert.Equal(1, carousel.SelectedIndex);
        Assert.IsType<Button>(carousel.SelectedItem);
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_controlled_carousel_shows_the_states_page_when_the_state_edits_the_pages_too()
    {
        string[] pages = ["a", "b"];
        var page = 1;
        var reported = new List<int>();
        var host = new TestHost(() => Carousel(page, reported.Add, pages.Select(p => TextBlock(p).WithKey(p)).ToArray()));
        Show(host);
        var carousel = (AvCarousel)host.Root.Child!;

        // One state change adds a page at the start and shows it.
        pages = ["new", "a", "b"];
        page = 0;
        host.Render();
        Assert.Equal((0, "new"), (carousel.SelectedIndex, ((AvTextBlock)carousel.SelectedItem!).Text));
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_negative_controlled_page_is_left_to_the_carousel_and_not_reported()
    {
        var page = 1;
        var reported = new List<int>();
        var host = new TestHost(() => Carousel(page, reported.Add, TextBlock("A"), TextBlock("B")));
        Show(host);
        var carousel = (AvCarousel)host.Root.Child!;

        page = -1;
        host.Render();
        host.Render();
        Assert.Equal(1, carousel.SelectedIndex);
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_component_on_a_page_keeps_its_state_when_the_keyed_pages_move()
    {
        string[] keys = ["a", "b", "c"];
        var setters = new Dictionary<string, Action<int>>();
        var mounts = 0;
        Element Page(string key) => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            setters[key] = setN;
            ctx.UseEffect(() => { mounts++; });
            return TextBlock(key + " " + n);
        }).WithKey(key);
        var host = new TestHost(() => Carousel(keys.Select(Page).ToArray()));
        Show(host);
        var carousel = (AvCarousel)host.Root.Child!;
        Assert.Equal(3, mounts);

        setters["c"](4);
        host.Flush();
        keys = ["c", "b", "a"];
        host.Render();
        Assert.Equal(["c 4", "b 0", "a 0"], carousel.GetLogicalTexts());
        Assert.Equal(3, mounts);
    }

    [AvaloniaFact]
    public void A_list_box_on_a_page_doesnt_change_the_carousels_page()
    {
        var reported = new List<int>();
        var host = new TestHost(() => Carousel(0, reported.Add, ListBox(["x", "y"]), TextBlock("B")));
        Show(host);
        var list = Assert.IsType<AvListBox>(((AvCarousel)host.Root.Child!).Items[0]);
        list.SelectedIndex = 1;
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void Carousel_of_data_items_builds_a_keyed_page_per_item()
    {
        Photo[] photos = [new("p1", "One"), new("p2", "Two"), new("p3", "Three")];
        var element = Carousel(photos, p => p.Id, (p, i) => p.Id == "p2" ? Empty() : TextBlock(i + " " + p.Title));
        Assert.Same(photos, element.ItemsSource);
        Assert.Equal(["p1", "p3"], element.Items.Select(e => e.Key));

        var host = new TestHost(() => element);
        var carousel = (AvCarousel)host.Root.Child!;
        Assert.Equal(["0 One", "2 Three"], carousel.Items.Cast<AvTextBlock>().Select(t => t.Text));
        Assert.Throws<InvalidOperationException>(() => Carousel(photos, p => p.Id, (_, _) => null!));
    }

    [AvaloniaFact]
    public void Carousel_members_are_written_and_cleared_when_left_out()
    {
        var transition = new CrossFade(TimeSpan.FromMilliseconds(50));
        var set = true;
        var host = new TestHost(() =>
        {
            var c = Carousel(TextBlock("A"), TextBlock("B"));
            return set ? c.IsSwipeEnabled().ViewportFraction(0.8).PageTransition(transition) : c;
        });
        var carousel = (AvCarousel)host.Root.Child!;
        var defaults = new AvCarousel();
        Assert.Equal((true, 0.8, (IPageTransition?)transition), (carousel.IsSwipeEnabled, carousel.ViewportFraction, carousel.PageTransition));

        set = false;
        host.Render();
        Assert.Equal((defaults.IsSwipeEnabled, defaults.ViewportFraction, defaults.PageTransition),
            (carousel.IsSwipeEnabled, carousel.ViewportFraction, carousel.PageTransition));
    }

    // ── RefreshContainer ────────────────────────────────────────────

    [AvaloniaFact]
    public void RefreshContainer_shows_its_content_and_calls_the_latest_callback_on_a_refresh()
    {
        var calls = new List<string>();
        var name = "first";
        var host = new TestHost(() =>
        {
            var current = name;
            return RefreshContainer(ScrollViewer(TextBlock("items")), () => calls.Add(current));
        });
        Show(host);
        var refresh = Assert.IsType<AvRefreshContainer>(host.Root.Child);
        Assert.IsType<ScrollViewer>(refresh.Content);

        refresh.RequestRefresh();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["first"], calls);

        name = "second";
        host.Render();
        refresh.RequestRefresh();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["first", "second"], calls);
    }

    [AvaloniaFact]
    public void A_refresh_in_a_nested_container_calls_only_its_own_callback()
    {
        var calls = new List<string>();
        var host = new TestHost(() => RefreshContainer(
            VStack(RefreshContainer(ScrollViewer(TextBlock("inner")), () => calls.Add("inner"))),
            () => calls.Add("outer")));
        Show(host);
        var containers = host.All<AvRefreshContainer>();
        Assert.Equal(2, containers.Count);
        containers.Single(c => !ReferenceEquals(c, host.Root.Child)).RequestRefresh();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["inner"], calls);
    }

    [AvaloniaFact]
    public void RefreshContainer_pull_direction_and_mouse_are_written_and_cleared_when_left_out()
    {
        var set = true;
        var host = new TestHost(() =>
        {
            var r = RefreshContainer(TextBlock("x"));
            return set ? r.PullDirection(PullDirection.BottomToTop).IsMouseEnabled() : r;
        });
        var refresh = (AvRefreshContainer)host.Root.Child!;
        Assert.Equal((PullDirection.BottomToTop, true), (refresh.PullDirection, refresh.IsMouseEnabled));

        set = false;
        host.Render();
        var defaults = new AvRefreshContainer();
        Assert.Equal((defaults.PullDirection, defaults.IsMouseEnabled), (refresh.PullDirection, refresh.IsMouseEnabled));
    }

    // ── GridView ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void GridView_is_a_list_box_whose_items_wrap_onto_rows()
    {
        var reported = new List<int>();
        var host = new TestHost(() => GridView(0, reported.Add,
            Enumerable.Range(0, 5).Select(i => TextBlock("t" + i).Width(100).Height(40)).ToArray()));
        Show(host, width: 250);
        var list = Assert.IsType<AvListBox>(host.Root.Child);
        var panel = Assert.IsType<WrapPanel>(list.ItemsPanelRoot);
        var items = Enumerable.Range(0, 5).Select(i => (ListBoxItem)list.ContainerFromIndex(i)!).ToArray();
        var origin = items.Select(c => c.Bounds.Position).ToArray(); // in the panel, the containers' parent
        Assert.Equal(origin[0].Y, origin[1].Y);
        Assert.True(origin[1].X > origin[0].X);
        Assert.True(origin[2].Y > origin[0].Y);

        // A render of the same grid keeps its panel: the template is written once.
        host.Render();
        Assert.Same(panel, list.ItemsPanelRoot);

        list.SelectedIndex = 3;
        Assert.Equal([3], reported);
    }

    [AvaloniaFact]
    public void A_list_box_without_an_items_panel_gets_Avalonias_back()
    {
        var grid = true;
        var host = new TestHost(() => grid ? GridView(TextBlock("a"), TextBlock("b")) : ListBox(TextBlock("a"), TextBlock("b")));
        Show(host);
        var list = (AvListBox)host.Root.Child!;
        Assert.IsType<WrapPanel>(list.ItemsPanelRoot);

        grid = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(list, host.Root.Child);
        Assert.IsType<VirtualizingStackPanel>(list.ItemsPanelRoot);
    }

    [AvaloniaFact]
    public void GridView_of_data_items_is_a_typed_list_box_over_a_wrap_panel()
    {
        Photo[] photos = [new("p1", "One"), new("p2", "Two")];
        var clicked = new List<string>();
        var host = new TestHost(() => GridView(photos, p => p.Id, (p, _) => TextBlock(p.Title)) with { OnItemClick = p => clicked.Add(p.Id) });
        Show(host);
        var list = Assert.IsType<AvListBox>(host.Root.Child);
        Assert.IsType<WrapPanel>(list.ItemsPanelRoot);
        var second = (ListBoxItem)list.ContainerFromIndex(1)!;
        second.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = second });
        Assert.Equal(["p2"], clicked);
    }

    [AvaloniaFact]
    public void The_guides_gallery_moves_the_carousel_and_the_grid_together()
    {
        CollectionsExamples.Photo[] photos = [new("p1", "One"), new("p2", "Two"), new("p3", "Three")];
        var reloads = 0;
        var host = new TestHost(() => Component(ctx => CollectionsExamples.Gallery(ctx, photos, () => reloads++)));
        Show(host);
        var carousel = host.All<AvCarousel>().Single();
        var grid = host.All<AvListBox>().Single();
        Assert.IsType<WrapPanel>(grid.ItemsPanelRoot);

        TestHost.Click(host.All<Button>().Single(b => Equals(b.Content, "Next")));
        host.Flush();
        Assert.Equal((1, 1), (carousel.SelectedIndex, grid.SelectedIndex));

        grid.SelectedIndex = 2;
        host.Flush();
        Assert.Equal(2, carousel.SelectedIndex);

        host.All<AvRefreshContainer>().Single().RequestRefresh();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, reloads);
    }
}

internal static class CarouselTestExtensions
{
    /// <summary>The texts of a carousel's mounted pages, in order (each page a text block).</summary>
    public static List<string?> GetLogicalTexts(this AvCarousel carousel) => carousel.Items.Cast<Control>()
        .Select(c => (c as AvTextBlock ?? c.GetLogicalDescendants().OfType<AvTextBlock>().Single()).Text).ToList();
}
