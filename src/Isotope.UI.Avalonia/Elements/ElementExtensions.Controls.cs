using Isotope.UI.Core;

namespace Isotope.UI;

// Our own version (tier 3) of more of upstream's src/Reactor/Elements/ElementExtensions.cs (#26): upstream's names,
// Avalonia's value types.

public static partial class ElementExtensions
{
    /// <summary>A text tooltip, shown when the pointer rests on the control: <c>Button("Save", onSave).ToolTip("Save (Ctrl+S)")</c>.</summary>
    public static T ToolTip<T>(this T el, string tip) where T : Element =>
        el.WithModifiers(m => m with { ToolTip = tip });

    /// <summary>A text tooltip that opens on the given side of the control.</summary>
    public static T ToolTip<T>(this T el, string tip, Avalonia.Controls.PlacementMode placement) where T : Element =>
        el.WithModifiers(m => m with { ToolTip = tip, ToolTipPlacement = placement });

    /// <summary>Which side of the control its tooltip opens on.</summary>
    public static T ToolTipPlacement<T>(this T el, Avalonia.Controls.PlacementMode placement) where T : Element =>
        el.WithModifiers(m => m with { ToolTipPlacement = placement });

    /// <summary>
    /// A context menu: <c>TextBlock(name).ContextFlyout(MenuItems(MenuItem("Rename", rename), MenuItem("Delete", delete)))</c>,
    /// opened by a right-click or the menu key, as an Avalonia <see cref="Avalonia.Controls.MenuFlyout"/> on the
    /// control's <c>ContextFlyout</c>.
    /// </summary>
    public static T ContextFlyout<T>(this T el, MenuFlyoutContentElement contextFlyout) where T : Element =>
        el.WithModifiers(m => m with { ContextFlyout = contextFlyout });

    /// <summary>An element as the expander's header, in place of its string header (Reactor's <c>HeaderContent</c>).</summary>
    public static ExpanderElement Header(this ExpanderElement el, Element header) =>
        el with { Header = header };

    /// <summary>
    /// Whether the user can scroll horizontally (<see cref="ScrollViewerElement.HorizontalScrollMode"/>):
    /// <c>ScrollViewer(content).HorizontalScrollMode(ScrollMode.Disabled)</c> turns horizontal scrolling off.
    /// </summary>
    public static ScrollViewerElement HorizontalScrollMode(this ScrollViewerElement el, ScrollMode mode) =>
        el with { HorizontalScrollMode = mode };

    /// <summary>
    /// Whether the user can scroll vertically (<see cref="ScrollViewerElement.VerticalScrollMode"/>):
    /// <c>ScrollViewer(content).VerticalScrollMode(ScrollMode.Disabled)</c> turns vertical scrolling off.
    /// </summary>
    public static ScrollViewerElement VerticalScrollMode(this ScrollViewerElement el, ScrollMode mode) =>
        el with { VerticalScrollMode = mode };
}
