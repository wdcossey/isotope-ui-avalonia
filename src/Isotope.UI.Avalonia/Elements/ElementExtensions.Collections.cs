using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Isotope.UI.Core;

namespace Isotope.UI;

// The modifiers of the carousel, the refresh container and a list box's items panel (#229), from upstream's
// src/Reactor/Elements/ElementExtensions.cs where it has one (PullDirection), with the names of the Avalonia properties
// they set (tools/naming/renames.json maps Reactor's).

public static partial class ElementExtensions
{
    /// <summary>Whether a swipe moves between pages (<see cref="CarouselElement.IsSwipeEnabled"/>): <c>Carousel(...).IsSwipeEnabled()</c>.</summary>
    public static T IsSwipeEnabled<T>(this T el, bool isSwipeEnabled = true) where T : CarouselElement =>
        el with { IsSwipeEnabled = isSwipeEnabled };

    /// <summary>The transition between pages (<see cref="CarouselElement.PageTransition"/>): <c>.PageTransition(new CrossFade(TimeSpan.FromMilliseconds(200)))</c>.</summary>
    public static T PageTransition<T>(this T el, IPageTransition? pageTransition) where T : CarouselElement =>
        el with { PageTransition = pageTransition };

    /// <summary>The part of the carousel each page fills (<see cref="CarouselElement.ViewportFraction"/>): below 1 shows the next pages' edges.</summary>
    public static T ViewportFraction<T>(this T el, double viewportFraction) where T : CarouselElement =>
        el with { ViewportFraction = viewportFraction };

    /// <summary>The direction the user pulls in to refresh (<see cref="RefreshContainerElement.PullDirection"/>; upstream's parameter name).</summary>
    public static RefreshContainerElement PullDirection(this RefreshContainerElement el, PullDirection direction) =>
        el with { PullDirection = direction };

    /// <summary>Whether a mouse drag pulls to refresh too (<see cref="RefreshContainerElement.IsMouseEnabled"/>).</summary>
    public static RefreshContainerElement IsMouseEnabled(this RefreshContainerElement el, bool isMouseEnabled = true) =>
        el with { IsMouseEnabled = isMouseEnabled };

    /// <summary>
    /// The panel that lays a list box's items out (<see cref="ListBoxElement.ItemsPanel"/>), compared by reference: keep
    /// the template in a static field. <c>GridView(...)</c> sets a <c>WrapPanel</c>.
    /// </summary>
    public static T ItemsPanel<T>(this T el, ITemplate<Panel?>? itemsPanel) where T : ListBoxElement =>
        el with { ItemsPanel = itemsPanel };
}
