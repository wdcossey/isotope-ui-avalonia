using Isotope.UI.Core;

namespace Isotope.UI;

// The escape hatch (#115), from upstream's Set overloads in src/Reactor/Elements/ElementExtensions.cs: one per record,
// on its Avalonia control. Each action runs after every mount and update of the control, inside the echo-suppression
// scope (Reconciler.ApplySetters), so a value it writes doesn't come back through the element's own callback. It has the
// last word (#304): it runs after the record's members, its children, its modifiers, flyouts and enabled state, where
// upstream runs it before the children and modifiers. A record's element can't be skipped while its actions are new
// instances. Icons and item data have none.

public static partial class ElementExtensions
{
    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.TextBlock"/> after every mount and update.</summary>
    public static TextBlockElement Set(this TextBlockElement el, Action<global::Avalonia.Controls.TextBlock> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.SelectableTextBlock"/> after every mount and update.</summary>
    public static SelectableTextBlockElement Set(this SelectableTextBlockElement el, Action<global::Avalonia.Controls.SelectableTextBlock> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Button"/> after every mount and update.</summary>
    public static ButtonElement Set(this ButtonElement el, Action<global::Avalonia.Controls.Button> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Primitives.ToggleButton"/> after every mount and update.</summary>
    public static ToggleButtonElement Set(this ToggleButtonElement el, Action<global::Avalonia.Controls.Primitives.ToggleButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.RepeatButton"/> after every mount and update.</summary>
    public static RepeatButtonElement Set(this RepeatButtonElement el, Action<global::Avalonia.Controls.RepeatButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.HyperlinkButton"/> after every mount and update.</summary>
    public static HyperlinkButtonElement Set(this HyperlinkButtonElement el, Action<global::Avalonia.Controls.HyperlinkButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.DropDownButton"/> after every mount and update.</summary>
    public static DropDownButtonElement Set(this DropDownButtonElement el, Action<global::Avalonia.Controls.DropDownButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.SplitButton"/> after every mount and update.</summary>
    public static SplitButtonElement Set(this SplitButtonElement el, Action<global::Avalonia.Controls.SplitButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.ToggleSplitButton"/> after every mount and update.</summary>
    public static ToggleSplitButtonElement Set(this ToggleSplitButtonElement el, Action<global::Avalonia.Controls.ToggleSplitButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.TextBox"/> after every mount and update.</summary>
    public static TextBoxElement Set(this TextBoxElement el, Action<global::Avalonia.Controls.TextBox> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.AutoCompleteBox"/> after every mount and update.</summary>
    public static AutoCompleteBoxElement Set(this AutoCompleteBoxElement el, Action<global::Avalonia.Controls.AutoCompleteBox> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.NumericUpDown"/> after every mount and update.</summary>
    public static NumericUpDownElement Set(this NumericUpDownElement el, Action<global::Avalonia.Controls.NumericUpDown> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Slider"/> after every mount and update.</summary>
    public static SliderElement Set(this SliderElement el, Action<global::Avalonia.Controls.Slider> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.CheckBox"/> after every mount and update.</summary>
    public static CheckBoxElement Set(this CheckBoxElement el, Action<global::Avalonia.Controls.CheckBox> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.ToggleSwitch"/> after every mount and update.</summary>
    public static ToggleSwitchElement Set(this ToggleSwitchElement el, Action<global::Avalonia.Controls.ToggleSwitch> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.RadioButton"/> after every mount and update.</summary>
    public static RadioButtonElement Set(this RadioButtonElement el, Action<global::Avalonia.Controls.RadioButton> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.ComboBox"/> after every mount and update.</summary>
    public static ComboBoxElement Set(this ComboBoxElement el, Action<global::Avalonia.Controls.ComboBox> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.DatePicker"/> after every mount and update.</summary>
    public static DatePickerElement Set(this DatePickerElement el, Action<global::Avalonia.Controls.DatePicker> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.TimePicker"/> after every mount and update.</summary>
    public static TimePickerElement Set(this TimePickerElement el, Action<global::Avalonia.Controls.TimePicker> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Calendar"/> after every mount and update.</summary>
    public static CalendarElement Set(this CalendarElement el, Action<global::Avalonia.Controls.Calendar> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.CalendarDatePicker"/> after every mount and update.</summary>
    public static CalendarDatePickerElement Set(this CalendarDatePickerElement el, Action<global::Avalonia.Controls.CalendarDatePicker> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.PipsPager"/> after every mount and update.</summary>
    public static PipsPagerElement Set(this PipsPagerElement el, Action<global::Avalonia.Controls.PipsPager> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.ProgressBar"/> after every mount and update.</summary>
    public static ProgressBarElement Set(this ProgressBarElement el, Action<global::Avalonia.Controls.ProgressBar> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Image"/> after every mount and update.</summary>
    public static ImageElement Set(this ImageElement el, Action<global::Avalonia.Controls.Image> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Separator"/> after every mount and update.</summary>
    public static SeparatorElement Set(this SeparatorElement el, Action<global::Avalonia.Controls.Separator> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.StackPanel"/> after every mount and update.</summary>
    public static StackPanelElement Set(this StackPanelElement el, Action<global::Avalonia.Controls.StackPanel> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.WrapPanel"/> after every mount and update.</summary>
    public static WrapPanelElement Set(this WrapPanelElement el, Action<global::Avalonia.Controls.WrapPanel> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Grid"/> after every mount and update.</summary>
    public static GridElement Set(this GridElement el, Action<global::Avalonia.Controls.Grid> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Canvas"/> after every mount and update.</summary>
    public static CanvasElement Set(this CanvasElement el, Action<global::Avalonia.Controls.Canvas> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Primitives.UniformGrid"/> after every mount and update.</summary>
    public static UniformGridElement Set(this UniformGridElement el, Action<global::Avalonia.Controls.Primitives.UniformGrid> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.RelativePanel"/> after every mount and update.</summary>
    public static RelativePanelElement Set(this RelativePanelElement el, Action<global::Avalonia.Controls.RelativePanel> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Isotope.UI.Layout.FlexPanel"/> after every mount and update.</summary>
    public static FlexElement Set(this FlexElement el, Action<global::Isotope.UI.Layout.FlexPanel> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Border"/> after every mount and update.</summary>
    public static BorderElement Set(this BorderElement el, Action<global::Avalonia.Controls.Border> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.ScrollViewer"/> after every mount and update.</summary>
    public static ScrollViewerElement Set(this ScrollViewerElement el, Action<global::Avalonia.Controls.ScrollViewer> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Expander"/> after every mount and update.</summary>
    public static ExpanderElement Set(this ExpanderElement el, Action<global::Avalonia.Controls.Expander> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Viewbox"/> after every mount and update.</summary>
    public static ViewboxElement Set(this ViewboxElement el, Action<global::Avalonia.Controls.Viewbox> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.SplitView"/> after every mount and update.</summary>
    public static SplitViewElement Set(this SplitViewElement el, Action<global::Avalonia.Controls.SplitView> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Carousel"/> after every mount and update.</summary>
    public static T Set<T>(this T el, Action<global::Avalonia.Controls.Carousel> configure) where T : CarouselElement =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.RefreshContainer"/> after every mount and update.</summary>
    public static RefreshContainerElement Set(this RefreshContainerElement el, Action<global::Avalonia.Controls.RefreshContainer> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.TabControl"/> after every mount and update.</summary>
    public static TabControlElement Set(this TabControlElement el, Action<global::Avalonia.Controls.TabControl> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Menu"/> after every mount and update.</summary>
    public static MenuElement Set(this MenuElement el, Action<global::Avalonia.Controls.Menu> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>
    /// Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.CommandBar"/> after every mount and
    /// update: Avalonia's members the record hasn't, such as <c>IsSticky</c>, <c>IsDynamicOverflowEnabled</c> and
    /// <c>OverflowButtonVisibility</c>.
    /// </summary>
    public static CommandBarElement Set(this CommandBarElement el, Action<global::Avalonia.Controls.CommandBar> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>
    /// Runs <paramref name="configure"/> on the command bar flyout's <see cref="global::Avalonia.Controls.Flyout"/> after every
    /// mount and update (#149): Avalonia's members the record hasn't, such as <c>ShowMode</c> and the offsets. Its
    /// <c>Content</c> is the flyout's <see cref="global::Avalonia.Controls.CommandBar"/>.
    /// </summary>
    public static CommandBarFlyoutElement Set(this CommandBarFlyoutElement el, Action<global::Avalonia.Controls.Flyout> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>
    /// Runs <paramref name="configure"/> on the flyout's <see cref="global::Avalonia.Controls.Flyout"/> after every mount and
    /// update (#225): Avalonia's members the record hasn't, such as the offsets and <c>OverlayDismissEventPassThrough</c>.
    /// </summary>
    public static FlyoutElement Set(this FlyoutElement el, Action<global::Avalonia.Controls.Flyout> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>
    /// Runs <paramref name="configure"/> on the menu flyout's <see cref="global::Avalonia.Controls.MenuFlyout"/> after every
    /// mount and update (#225): Avalonia's members the record hasn't, such as <c>Placement</c>.
    /// </summary>
    public static MenuFlyoutElement Set(this MenuFlyoutElement el, Action<global::Avalonia.Controls.MenuFlyout> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>
    /// Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Primitives.Popup"/> after every mount
    /// and update (#225): Avalonia's members the record hasn't, such as <c>Placement</c> and <c>PlacementTarget</c>.
    /// </summary>
    public static PopupElement Set(this PopupElement el, Action<global::Avalonia.Controls.Primitives.Popup> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.TreeView"/> after every mount and update.</summary>
    public static TreeViewElement Set(this TreeViewElement el, Action<global::Avalonia.Controls.TreeView> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Shapes.Rectangle"/> after every mount and update.</summary>
    public static RectangleElement Set(this RectangleElement el, Action<global::Avalonia.Controls.Shapes.Rectangle> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Shapes.Ellipse"/> after every mount and update.</summary>
    public static EllipseElement Set(this EllipseElement el, Action<global::Avalonia.Controls.Shapes.Ellipse> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Shapes.Line"/> after every mount and update.</summary>
    public static LineElement Set(this LineElement el, Action<global::Avalonia.Controls.Shapes.Line> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.Shapes.Path"/> after every mount and update.</summary>
    public static PathElement Set(this PathElement el, Action<global::Avalonia.Controls.Shapes.Path> configure) =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>
    /// Runs <paramref name="configure"/> on a lazy stack's or virtual list's <see cref="global::Avalonia.Controls.ItemsControl"/>
    /// after every mount and update.
    /// </summary>
    public static T Set<T>(this T el, Action<global::Avalonia.Controls.ItemsControl> configure) where T : LazyStackElementBase =>
        el with { Setters = [.. el.Setters, configure] };

    /// <summary>Runs <paramref name="configure"/> on the <see cref="global::Avalonia.Controls.ListBox"/> after every mount and update.</summary>
    public static T Set<T>(this T el, Action<global::Avalonia.Controls.ListBox> configure) where T : ListBoxElement =>
        el with { Setters = [.. el.Setters, configure] };
}
