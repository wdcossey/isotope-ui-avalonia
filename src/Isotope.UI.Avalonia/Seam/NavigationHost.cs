using Avalonia.Animation;
using Avalonia.Controls;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Navigation;

namespace Isotope.UI.Core;

// Reactor's NavigationHost (#189), as our own version (tier 3) of upstream's NavigationHostElement (Core/Element.cs),
// NavigationHostHandler (V1Protocol/Handlers) and TransitionEngine (Core/Navigation): upstream's names, Avalonia's
// controls. The host is a panel that holds the current route's page (two while a transition plays); the route state,
// the lifecycle and the page cache are upstream's (Navigation/*, vendored), driven from Reconciler.Navigation.cs.

/// <summary>
/// Renders the current route of a <see cref="NavigationHandle{TRoute}"/>: made with <c>NavigationHost(nav, route =&gt;
/// element)</c> (upstream's record). When the route changes, the host mounts the new route's page (or takes it back from
/// its cache), plays <see cref="Transition"/>, runs the pages' <c>UseNavigationLifecycle</c> callbacks, and unmounts or
/// caches the page it left. While the route stays the same, its page is reconciled in place, so its components keep their
/// state. The factory provides the handle to the pages, for the parameterless <c>UseNavigation&lt;TRoute&gt;()</c>.
/// </summary>
/// <param name="NavigationHandle">The <see cref="NavigationHandle{TRoute}"/> whose route the host renders.</param>
/// <param name="RouteMap">Builds a route's page.</param>
public record NavigationHostElement(object NavigationHandle, Func<object, Element> RouteMap) : Element
{
    // Registered on first use, as a generated descriptor registers from its record's static constructor
    // (Reconciler.TryGetV1Handler runs it).
    static NavigationHostElement() =>
        ControlRegistry.Register<NavigationHostElement, NavigationHostPanel>(static () => new NavigationHostHandler());

    /// <summary>
    /// The transition a route change plays, unless the navigation gives its own (<see cref="NavigateOptions.Transition"/>).
    /// Avalonia's page transitions play them: <see cref="FadeTransition"/>, <see cref="EntranceTransition"/> (the default)
    /// and <see cref="DrillInTransition"/> as a cross-fade, <see cref="SlideTransition"/> and
    /// <see cref="SpringSlideTransition"/> as a page slide on their direction's axis (reversed on a back navigation);
    /// <see cref="ConnectedTransition"/> and <see cref="SuppressTransition"/> swap the pages at once.
    /// </summary>
    public NavigationTransition Transition { get; init; } = NavigationTransition.Default;

    /// <summary>Whether a page the host leaves is kept, with its components' state, for when its route comes back.</summary>
    public NavigationCacheMode CacheMode { get; init; } = NavigationCacheMode.Disabled;

    /// <summary>How many pages the cache keeps (least recently used first out; <see cref="NavigationCacheMode.Required"/> pages stay).</summary>
    public int CacheSize { get; init; } = 10;

    /// <summary>
    /// An Avalonia page transition that plays in place of <see cref="Transition"/> when a navigation gives none of its own
    /// (tests: one whose end they control; Avalonia's animation clock doesn't advance in a headless test).
    /// </summary>
    internal IPageTransition? PageTransition { get; init; }
}

/// <summary>The host's handler: the panel, and the pages the reconciler's navigation part swaps in it.</summary>
internal sealed class NavigationHostHandler : IElementHandler<NavigationHostElement, NavigationHostPanel>
{
    public NavigationHostPanel Mount(MountContext ctx, NavigationHostElement element)
        => ctx.Reconciler.MountNavigationHost(element, ctx.RequestRerender);

    public void Update(UpdateContext ctx, NavigationHostElement oldEl, NavigationHostElement newEl, NavigationHostPanel control)
        => ctx.Reconciler.UpdateNavigationHost(newEl, control, ctx.RequestRerender);

    // The host owns its pages (the shown ones and the cached ones): the generic walk doesn't visit the panel's children.
    public void Unmount(UnmountContext ctx, NavigationHostPanel control)
        => ctx.Reconciler.CleanupNavigationHostNode(control);
}

/// <summary>
/// What a navigation host mounts: a panel whose children overlap, as upstream's Grid, so the page leaving and the page
/// coming in share the room while a transition plays. Each page is in a <see cref="NavigationHostPage"/>.
/// </summary>
internal sealed class NavigationHostPanel : Panel
{
}

/// <summary>
/// A page's place in a <see cref="NavigationHostPanel"/>: the transitions animate it (its opacity, its offset), never the
/// page's own control, and a page put back from the cache gets a new one, so nothing a transition left behind follows it.
/// </summary>
internal sealed class NavigationHostPage : Decorator
{
}

/// <summary>Upstream's transitions as Avalonia page transitions (see <see cref="NavigationHostElement.Transition"/>).</summary>
internal static class NavigationTransitions
{
    // Durations where the transition gives none: upstream's (TransitionEngine.cs), the entrance's incoming part.
    internal static readonly TimeSpan EntranceDuration = TimeSpan.FromMilliseconds(300);
    internal static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(200);
    internal static readonly TimeSpan DrillInDuration = TimeSpan.FromMilliseconds(333);
    internal static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The page transition that plays <paramref name="transition"/> for a navigation of <paramref name="mode"/>, and
    /// whether it plays forward; null for an instant swap (<see cref="SuppressTransition"/>, <see cref="ConnectedTransition"/>,
    /// or a transition type this doesn't know).
    /// </summary>
    public static (IPageTransition? Transition, bool Forward) For(NavigationTransition transition, NavigationMode mode)
    {
        switch (transition)
        {
            case EntranceTransition:
                return (new CrossFade(EntranceDuration), true);
            case FadeTransition fade:
                return (new CrossFade(fade.Duration ?? FadeDuration), true);
            case DrillInTransition drill:
                return (new CrossFade(drill.Duration ?? DrillInDuration), true);
            case SlideTransition slide:
            {
                var page = Slide(slide.Direction, mode, slide.Duration ?? SlideDuration);
                if (slide.Easing is { } easing)
                {
                    page.Transition.SlideInEasing = easing;
                    page.Transition.SlideOutEasing = easing;
                }
                return (page.Transition, page.Forward);
            }
            case SpringSlideTransition spring:
            {
                var page = Slide(spring.Direction, mode, SlideDuration);
                return (page.Transition, page.Forward);
            }
            default:
                return (null, true);
        }
    }

    // A slide from the right or the bottom plays forward (Avalonia's PageSlide brings the new page in from there), one from
    // the left or the top backward; a back navigation reverses it, as upstream's ReverseDirection.
    private static (PageSlide Transition, bool Forward) Slide(SlideDirection direction, NavigationMode mode, TimeSpan duration)
    {
        var axis = direction is SlideDirection.FromLeft or SlideDirection.FromRight ? PageSlide.SlideAxis.Horizontal : PageSlide.SlideAxis.Vertical;
        bool forward = direction is SlideDirection.FromRight or SlideDirection.FromBottom;
        if (mode == NavigationMode.Pop) forward = !forward;
        return (new PageSlide(duration, axis), forward);
    }
}
