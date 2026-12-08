using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;

namespace Isotope.UI.Core;

/// <summary>
/// The base of every element: an immutable description of one piece of UI. The engine-facing members keep
/// upstream's names (<c>Key</c>, <c>Modifiers</c>, <c>CallSite</c>, <c>ContextValues</c>, <c>CanSkipUpdate</c>, …);
/// their value types are Avalonia's.
/// </summary>
public abstract record Element
{
    /// <summary>Stable identity across re-renders. When set, children are matched by key.</summary>
    public string? Key { get; init; }

    /// <summary>Layout and visual modifiers applied to this element's control.</summary>
    public ElementModifiers? Modifiers { get; init; }

    // The members below this one that an element rarely has (#160; measured: 6.2% of the elements recorded on the sample
    // app's mounted controls have any of them, none of a 1,101-element list's), as upstream's ElementExtras: one reference
    // on every element instead of 64 B inline. Null while they are all null, so an element with none of them equals one
    // that had one set to null. A build that stamps call sites (Debug with the devtools, #155) gives every element a
    // bucket; each member set makes a new one, so an initializer that sets three makes three (FINDINGS).
    private ElementExtras? _extras;

    /// <summary>The source location that created this element, or <c>null</c> when nothing stamped it.
    /// Diagnostic only: it takes no part in <see cref="ShallowEquals"/>.</summary>
    public SourceLocation? CallSite
    {
        get => _extras?.CallSite;
        init => _extras = value is null && _extras is null ? null : ElementExtras.Normalize((_extras ?? ElementExtras.Empty) with { CallSite = value });
    }

    /// <summary>Enter and exit transitions (tier 3: not played on Avalonia yet).</summary>
    public Isotope.UI.Animation.ElementTransition? ElementTransition
    {
        get => _extras?.ElementTransition;
        init => _extras = value is null && _extras is null ? null : ElementExtras.Normalize((_extras ?? ElementExtras.Empty) with { ElementTransition = value });
    }

    /// <summary>
    /// Resource overrides for this element's control and the controls inside it (upstream's member, set by
    /// <c>.Resources(r =&gt; r.Set(key, value))</c>): written into the control's <c>Resources</c> on every render (#200).
    /// </summary>
    public Isotope.UI.Elements.ResourceOverrides? ResourceOverrides
    {
        get => _extras?.ResourceOverrides;
        init => _extras = value is null && _extras is null ? null : ElementExtras.Normalize((_extras ?? ElementExtras.Empty) with { ResourceOverrides = value });
    }

    /// <summary>
    /// Brush properties of this element's control bound to theme tokens, by property name (upstream's member, set by
    /// <c>.Background(Theme.CardBackground)</c> and the other <see cref="ThemeRef"/> modifiers). They follow the
    /// control's theme with no re-render (#41).
    /// </summary>
    public IReadOnlyDictionary<string, ThemeRef>? ThemeBindings
    {
        get => _extras?.ThemeBindings;
        init => _extras = value is null && _extras is null ? null : ElementExtras.Normalize((_extras ?? ElementExtras.Empty) with { ThemeBindings = value });
    }

    /// <summary>Context values provided to this element's subtree (see <c>ElementExtensions.Provide</c>).</summary>
    public IReadOnlyDictionary<ContextBase, object?>? ContextValues
    {
        get => _extras?.ContextValues;
        init => _extras = value is null && _extras is null ? null : ElementExtras.Normalize((_extras ?? ElementExtras.Empty) with { ContextValues = value });
    }

    /// <summary>Attached layout data (grid row, canvas position, …), by type.</summary>
    public IReadOnlyDictionary<Type, object>? Attached
    {
        get => _extras?.Attached;
        init => _extras = value is null && _extras is null ? null : ElementExtras.Normalize((_extras ?? ElementExtras.Empty) with { Attached = value });
    }

    /// <summary>Whether this element has any of the rarely set members (<see cref="CallSite"/> and those after it).</summary>
    internal bool HasExtras => _extras is not null;

    /// <summary>Gets the attached data of type <typeparamref name="T"/>, or <c>null</c>.</summary>
    internal T? GetAttached<T>() where T : class =>
        Attached is not null && Attached.TryGetValue(typeof(T), out var val) ? (T)val : null;

    /// <summary>A copy of this element with <paramref name="data"/> attached under its type.</summary>
    internal Element SetAttached(object data)
    {
        var dict = Attached is null ? new Dictionary<Type, object>(1) : new Dictionary<Type, object>(Attached);
        dict[data.GetType()] = data;
        return this with { Attached = dict };
    }

    /// <summary>A string is a text block: <c>Stack(Orientation.Vertical, "a", "b")</c>.</summary>
    public static implicit operator Element(string text) => new TextBlockElement(text);

    /// <summary>
    /// True when the element carries an event-handler delegate. A skipped update still refreshes the
    /// control's mounted element so its handlers dispatch to the current render's closures, and a change
    /// in callback presence declines the skip. Protected (#77) so a library's record can say so: the wrappers generator
    /// writes it for a <c>[GenerateIsotopeDescriptor]</c> record outside this library.
    /// </summary>
    protected internal virtual bool HasCallbacks => false;

    /// <summary>
    /// Whether this element and <paramref name="other"/>, an element of the same type, are identical for rendering in
    /// the members this type declares, so an update can be skipped (#77). <see cref="ShallowEquals"/> calls it for a type
    /// it has no arm for, after the shared checks (type, key, modifiers, transition, resource overrides, theme bindings,
    /// context values, attached data). False by default: such an element is updated on every render.
    /// <para>The rule is the built-in records': compare callbacks by presence (and say whether any is present in
    /// <see cref="HasCallbacks"/>), child elements, arrays and collections by reference, other values by value. The
    /// wrappers generator writes it for a <c>[GenerateIsotopeDescriptor]</c> record outside this library, over every member
    /// the record declares, unless the record declares it itself.</para>
    /// </summary>
    protected virtual bool ShallowEqualsCore(Element other) => false;

    /// <summary>
    /// True when the child can be skipped entirely: structurally identical, not theme-sensitive, and with
    /// the same callback presence. Shared by the positional and keyed arms of the child diff.
    /// </summary>
    internal static bool CanSkipUpdate(Element oldEl, Element newEl)
        => ShallowEquals(oldEl, newEl)
            && !ChildDiffHints.IsThemeSensitive(newEl)
            && oldEl.HasCallbacks == newEl.HasCallbacks;

    /// <summary>
    /// True only when the two elements are provably identical for rendering. Delegates are ignored (the
    /// skip path refreshes them); children arrays compare by reference; component wrappers and unknown
    /// element types never compare equal unless they are the same instance.
    /// </summary>
    internal static bool ShallowEquals(Element a, Element b)
    {
        // A content (Avalonia's object Content) that holds an element always updates: its child is reconciled.
        static bool SameTextContent(object? x, object? y) => x is not Element && y is not Element && Equals(x, y);

        if (ReferenceEquals(a, b)) return true;
        if (a.GetType() != b.GetType()) return false;
        if (!string.Equals(a.Key, b.Key, StringComparison.Ordinal)) return false;
        if (!ModifiersEqual(a.Modifiers, b.Modifiers)) return false;
        // The rarely set members (#160): none on either side, the common case, is equal with no more reads.
        if (!ReferenceEquals(a._extras, b._extras))
        {
            // Read from the buckets once (a stamped element always has one: CallSite takes no part here).
            var ax = a._extras ?? ElementExtras.Empty;
            var bx = b._extras ?? ElementExtras.Empty;
            if (!ReferenceEquals(ax.ElementTransition, bx.ElementTransition) && !Equals(ax.ElementTransition, bx.ElementTransition)) return false;
            if (!ReferenceEquals(ax.ResourceOverrides, bx.ResourceOverrides) && !Equals(ax.ResourceOverrides, bx.ResourceOverrides)) return false;
            if (!DictionariesEqual(ax.ThemeBindings, bx.ThemeBindings)) return false;
            if (!ContextValuesEqual(ax.ContextValues, bx.ContextValues)) return false;
            if (!DictionariesEqual(ax.Attached, bx.Attached)) return false;
        }
        return (a, b) switch
        {
            (EmptyElement, EmptyElement) => true,
            (TextBlockElement x, TextBlockElement y) => x.Text == y.Text && TextBlockElement.TextStylingEquals(x, y)
                && ReferenceEquals(x.Inlines, y.Inlines) && ReferenceEquals(x.Setters, y.Setters),
            // #29: with a command, HasCallbacks is true with or without the button's own callback, which is subscribed
            // when it first appears: its coming declines the skip, as ComboBox's callbacks do.
            (ButtonElement x, ButtonElement y) => SameTextContent(x.Content, y.Content) && x.IsEnabled == y.IsEnabled
                && x.Accent == y.Accent && x.Subtle == y.Subtle && ReferenceEquals(x.Setters, y.Setters)
                && CommandBindings.CommandsEqual(x.Command, y.Command) && (x.OnClick is null) == (y.OnClick is null),
            (StackPanelElement x, StackPanelElement y) => x.Orientation == y.Orientation && x.Spacing == y.Spacing
                && ReferenceEquals(x.Children, y.Children) && ReferenceEquals(x.Setters, y.Setters),
            (FlexElement x, FlexElement y) => x.Direction == y.Direction && x.JustifyContent == y.JustifyContent
                && x.AlignItems == y.AlignItems && x.AlignContent == y.AlignContent && x.Wrap == y.Wrap
                && x.ColumnGap == y.ColumnGap && x.RowGap == y.RowGap && x.FlexPadding == y.FlexPadding
                && ReferenceEquals(x.Children, y.Children) && ReferenceEquals(x.Setters, y.Setters),
            (TextBoxElement x, TextBoxElement y) => x.Text.Equals(y.Text) && x.PlaceholderText == y.PlaceholderText
                && x.IsReadOnly == y.IsReadOnly && x.AcceptsReturn == y.AcceptsReturn && x.TextWrapping == y.TextWrapping
                && x.MaxLength == y.MaxLength && x.PasswordChar == y.PasswordChar && x.RevealPassword == y.RevealPassword
                && ReferenceEquals(x.Setters, y.Setters)
                // #195: the selection, and the two callbacks, each subscribed when it first appears (as ComboBox's).
                && x.SelectionStart == y.SelectionStart && x.SelectionEnd == y.SelectionEnd
                && (x.OnTextChanged is null) == (y.OnTextChanged is null)
                && (x.OnSelectionChanged is null) == (y.OnSelectionChanged is null),
            (SliderElement x, SliderElement y) => x.Value.Equals(y.Value) && x.Minimum == y.Minimum && x.Maximum == y.Maximum
                && x.Orientation == y.Orientation && x.TickFrequency == y.TickFrequency && x.TickPlacement == y.TickPlacement
                && x.StepFrequency == y.StepFrequency && x.Header == y.Header && ReferenceEquals(x.Setters, y.Setters),
            // #19: the records upstream has arms for, over their members here. ListBox, Expander, the pickers and the
            // WrapPanel have none upstream either: they always update.
            (CheckBoxElement x, CheckBoxElement y) => x.IsChecked.Equals(y.IsChecked) && x.Content == y.Content
                && x.IsThreeState == y.IsThreeState && ReferenceEquals(x.Setters, y.Setters),
            (ToggleSwitchElement x, ToggleSwitchElement y) => x.IsChecked.Equals(y.IsChecked) && x.OnContent == y.OnContent
                && x.OffContent == y.OffContent && x.Content == y.Content && ReferenceEquals(x.Setters, y.Setters),
            (RadioButtonElement x, RadioButtonElement y) => x.Content == y.Content && x.IsChecked.Equals(y.IsChecked)
                && x.GroupName == y.GroupName && ReferenceEquals(x.Setters, y.Setters),
            // ComboBox's three callbacks are subscribed separately, each when it first appears, so a change in which of
            // them are present declines the skip (HasCallbacks alone only says whether any is).
            (ComboBoxElement x, ComboBoxElement y) => ReferenceEquals(x.Items, y.Items) && x.SelectedIndex.Equals(y.SelectedIndex)
                && x.PlaceholderText == y.PlaceholderText && x.IsEditable == y.IsEditable && x.Header == y.Header
                && x.MaxDropDownHeight.Equals(y.MaxDropDownHeight) && ReferenceEquals(x.Setters, y.Setters)
                && (x.OnSelectedIndexChanged is null) == (y.OnSelectedIndexChanged is null)
                && (x.OnDropDownOpened is null) == (y.OnDropDownOpened is null)
                && (x.OnDropDownClosed is null) == (y.OnDropDownClosed is null),
            (ProgressBarElement x, ProgressBarElement y) => x.Value == y.Value && x.Minimum == y.Minimum && x.Maximum == y.Maximum
                && ReferenceEquals(x.Setters, y.Setters),
            (ImageElement x, ImageElement y) => x.Source == y.Source && x.Stretch == y.Stretch && ReferenceEquals(x.Setters, y.Setters),
            // #115: shapes, as upstream's arms (which compare only the setters: the rest is generated there), over their members.
            (RectangleElement x, RectangleElement y) => Equals(x.Fill, y.Fill) && Equals(x.Stroke, y.Stroke)
                && x.StrokeThickness == y.StrokeThickness && x.RadiusX == y.RadiusX && x.RadiusY == y.RadiusY
                && ReferenceEquals(x.Setters, y.Setters),
            (EllipseElement x, EllipseElement y) => Equals(x.Fill, y.Fill) && Equals(x.Stroke, y.Stroke)
                && x.StrokeThickness == y.StrokeThickness && ReferenceEquals(x.Setters, y.Setters),
            // #227: as upstream's arms for its chart primitives, over the members here. A path's geometry compares by its
            // markup and its Data instance, as upstream's; dash patterns by their numbers, so one built each render can
            // still be skipped.
            (LineElement x, LineElement y) => x.StartPoint == y.StartPoint && x.EndPoint == y.EndPoint && Equals(x.Stroke, y.Stroke)
                && x.StrokeThickness == y.StrokeThickness && ShapeStroke.SameDashes(x.StrokeDashArray, y.StrokeDashArray)
                && x.StrokeDashOffset == y.StrokeDashOffset && x.StrokeLineCap == y.StrokeLineCap && ReferenceEquals(x.Setters, y.Setters),
            (PathElement x, PathElement y) => string.Equals(x.PathDataString, y.PathDataString, StringComparison.Ordinal)
                && ReferenceEquals(x.Data, y.Data) && Equals(x.Fill, y.Fill) && Equals(x.Stroke, y.Stroke)
                && x.StrokeThickness == y.StrokeThickness && ShapeStroke.SameDashes(x.StrokeDashArray, y.StrokeDashArray)
                && x.StrokeDashOffset == y.StrokeDashOffset && x.StrokeLineCap == y.StrokeLineCap && x.StrokeJoin == y.StrokeJoin
                && x.StrokeMiterLimit == y.StrokeMiterLimit && x.FillRule == y.FillRule
                && ReferenceEquals(x.RenderTransform, y.RenderTransform) && ReferenceEquals(x.Setters, y.Setters),
            // #91: an icon's data is a value (a record of strings, a URI as written, a font family and numbers).
            (IconElement x, IconElement y) => IconElement.SameData(x.Data, y.Data),
            (BorderElement x, BorderElement y) => Equals(x.Background, y.Background) && Equals(x.BorderBrush, y.BorderBrush)
                && x.CornerRadius == y.CornerRadius && x.BorderThickness == y.BorderThickness && x.Padding == y.Padding
                && ReferenceEquals(x.Child, y.Child) && ReferenceEquals(x.Setters, y.Setters),
            (GridElement x, GridElement y) => x.RowSpacing == y.RowSpacing && x.ColumnSpacing == y.ColumnSpacing
                && GridElement.TracksEqual(x.ColumnDefinitions, y.ColumnDefinitions)
                && GridElement.TracksEqual(x.RowDefinitions, y.RowDefinitions) && ReferenceEquals(x.Children, y.Children)
                && ReferenceEquals(x.Setters, y.Setters),
            // #227: the panels, as upstream's Canvas and RelativePanel arms; the children's positions are their attached data,
            // which the shared checks compare.
            (CanvasElement x, CanvasElement y) => ReferenceEquals(x.Children, y.Children) && ReferenceEquals(x.Setters, y.Setters),
            (UniformGridElement x, UniformGridElement y) => x.Rows == y.Rows && x.Columns == y.Columns && x.FirstColumn == y.FirstColumn
                && x.RowSpacing == y.RowSpacing && x.ColumnSpacing == y.ColumnSpacing && ReferenceEquals(x.Children, y.Children)
                && ReferenceEquals(x.Setters, y.Setters),
            (RelativePanelElement x, RelativePanelElement y) => ReferenceEquals(x.Children, y.Children) && ReferenceEquals(x.Setters, y.Setters),
            (ScrollViewerElement x, ScrollViewerElement y) => x.HorizontalScrollBarVisibility == y.HorizontalScrollBarVisibility
                && x.VerticalScrollBarVisibility == y.VerticalScrollBarVisibility && x.HorizontalScrollMode == y.HorizontalScrollMode
                && x.VerticalScrollMode == y.VerticalScrollMode && ReferenceEquals(x.Content, y.Content)
                && ReferenceEquals(x.Setters, y.Setters),
            // #26: as upstream's arms, a declared element content always updates (its child is reconciled). Unlike
            // upstream's, ToggleButton's compares the three-state members too, so a changed three-state value is written.
            (ToggleButtonElement x, ToggleButtonElement y) => SameTextContent(x.Content, y.Content) && x.IsChecked == y.IsChecked
                && x.IsThreeState == y.IsThreeState && ReferenceEquals(x.Setters, y.Setters)
                && CommandBindings.CommandsEqual(x.Command, y.Command)
                && (x.OnIsCheckedChanged is null) == (y.OnIsCheckedChanged is null),
            (RepeatButtonElement x, RepeatButtonElement y) => SameTextContent(x.Content, y.Content) && x.Delay == y.Delay && x.Interval == y.Interval
                && ReferenceEquals(x.Setters, y.Setters)
                && CommandBindings.CommandsEqual(x.Command, y.Command) && (x.OnClick is null) == (y.OnClick is null),
            (HyperlinkButtonElement x, HyperlinkButtonElement y) => SameTextContent(x.Content, y.Content) && x.NavigateUri == y.NavigateUri
                && ReferenceEquals(x.Setters, y.Setters)
                && CommandBindings.CommandsEqual(x.Command, y.Command) && (x.OnClick is null) == (y.OnClick is null),
            // #226: as upstream's arms for the split buttons (it has none for DropDownButton, which always updates): the flyout
            // (a menu, a ContentFlyout or any element, #256) compares by reference, as upstream's does, so a new one is synced.
            (SplitButtonElement x, SplitButtonElement y) => SameTextContent(x.Content, y.Content) && ReferenceEquals(x.Flyout, y.Flyout)
                && ReferenceEquals(x.Setters, y.Setters)
                && CommandBindings.CommandsEqual(x.Command, y.Command) && (x.OnClick is null) == (y.OnClick is null),
            (ToggleSplitButtonElement x, ToggleSplitButtonElement y) => SameTextContent(x.Content, y.Content) && x.IsChecked.Equals(y.IsChecked)
                && ReferenceEquals(x.Flyout, y.Flyout) && ReferenceEquals(x.Setters, y.Setters)
                && CommandBindings.CommandsEqual(x.Command, y.Command)
                && (x.OnIsCheckedChanged is null) == (y.OnIsCheckedChanged is null),
            (NumericUpDownElement x, NumericUpDownElement y) => x.Value.Equals(y.Value) && x.Minimum == y.Minimum && x.Maximum == y.Maximum
                && x.Increment == y.Increment && x.PlaceholderText == y.PlaceholderText && x.FormatString == y.FormatString
                && x.ShowButtonSpinner == y.ShowButtonSpinner && ReferenceEquals(x.Setters, y.Setters),
            // #77: a type with no arm here (a library's own record) decides for itself; false unless it overrides.
            _ => a.ShallowEqualsCore(b),
        };
    }

    /// <summary>
    /// Value equality of two modifier records (null equals an empty record). An element tooltip
    /// (<see cref="ElementModifiers.RichToolTip"/>, #29) compares as an element; unlike upstream's, which never lets one
    /// compare equal, an equal one may be skipped, because the skip path's checks for state and context changes see into
    /// it (the dirty path and the context check go through its owner).
    /// </summary>
    internal static bool ModifiersEqual(ElementModifiers? a, ElementModifiers? b)
        => ReferenceEquals(a, b) || (a ?? ElementModifiers.Empty).Equals(b ?? ElementModifiers.Empty);

    /// <summary>Whether two sets of provided context values are equal.</summary>
    internal static bool ContextValuesEqual(IReadOnlyDictionary<ContextBase, object?>? a, IReadOnlyDictionary<ContextBase, object?>? b)
        => DictionariesEqual(a, b);

    private static bool DictionariesEqual<TKey, TValue>(IReadOnlyDictionary<TKey, TValue>? a, IReadOnlyDictionary<TKey, TValue>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
        if (a is null || b is null) return true; // both empty
        foreach (var (k, v) in a)
            if (!b.TryGetValue(k, out var other) || !Equals(v, other)) return false;
        return true;
    }
}

/// <summary>Renders nothing. Filtered out of child lists.</summary>
public record EmptyElement : Element
{
    public static readonly EmptyElement Instance = new();
}

/// <summary>A transparent grouping element (like React's Fragment), flattened into its container's children.</summary>
public record GroupElement(Element[] Children) : Element;

/// <summary>A class component (<see cref="Component"/>) in the element tree.</summary>
public record ComponentElement(
    [param: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    [property: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    Type ComponentType,
    object? Props = null) : Element
{
    // Creates the instance without reflection. Note: record equality compares fields too, so two elements
    // with different factories are unequal; the reconciler matches components by ComponentType (CanUpdate)
    // and props (ShouldUpdate), never by element equality.
    internal Func<Component>? _factory;

    internal Component CreateInstance() =>
        _factory is not null ? _factory() : (Component)Activator.CreateInstance(ComponentType)!;
}

/// <summary>A <see cref="ComponentElement"/> with typed props.</summary>
public record ComponentElement<TProps> : ComponentElement
{
    public ComponentElement(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type ComponentType,
        TProps Props) : base(ComponentType, Props) { }

    public new TProps Props
    {
        get => (TProps)base.Props!;
        init => base.Props = value;
    }
}

/// <summary>A function component: a render function that receives a <see cref="RenderContext"/> for hooks.</summary>
public record FuncElement(Func<RenderContext, Element> RenderFunc) : Element;

/// <summary>
/// A memoized function component: re-renders from its parent only when <see cref="Dependencies"/> change.
/// <c>null</c> dependencies render once, then only on the component's own state changes.
/// </summary>
public record MemoElement(Func<RenderContext, Element> RenderFunc, object?[]? Dependencies = null) : Element;

/// <summary>
/// Modifiers applied to an element's control, with Avalonia value types: layout, text, tooltips, context menus,
/// accessibility (#115), refs and lifecycle callbacks (#157), input events (#172), gestures (#180), drag and drop (#188)
/// and basic animation (#235: the render transform channels and their transitions) so far; the rest of upstream's set
/// comes with the element vocabulary.
/// </summary>
public partial record ElementModifiers
{
    internal static readonly ElementModifiers Empty = new();

    public Thickness? Margin { get; init; }
    public double? Width { get; init; }
    public double? Height { get; init; }
    public HorizontalAlignment? HorizontalAlignment { get; init; }
    public VerticalAlignment? VerticalAlignment { get; init; }
    public double? Opacity { get; init; }
    public bool? IsEnabled { get; init; }
    public IBrush? Background { get; init; }

    /// <summary>
    /// The border's width per side (#41, #49: <c>.WithBorder(...)</c>, <c>.BorderThickness(...)</c>), where
    /// <see cref="BorderBrush"/> is written; it wins over a Border element's own width (#306).
    /// </summary>
    public Thickness? BorderThickness { get; init; }

    public string? AutomationName { get; init; }

    /// <summary>The text of the control's tooltip (Avalonia's <c>ToolTip.Tip</c>, #26).</summary>
    public string? ToolTip { get; init; }

    /// <summary>
    /// An element as the control's tooltip (upstream's member, #29), mounted as a child subtree on Avalonia's
    /// <c>ToolTip.Tip</c>; it takes precedence over <see cref="ToolTip"/>.
    /// </summary>
    public Element? RichToolTip { get; init; }

    /// <summary>Which side of the control its tooltip opens on (Avalonia's <c>ToolTip.Placement</c>).</summary>
    public Avalonia.Controls.PlacementMode? ToolTipPlacement { get; init; }

    /// <summary>
    /// The flyout the control opens on a right-click or the menu key (Avalonia's <c>ContextFlyout</c>): a menu
    /// (<see cref="MenuFlyoutContentElement"/>, #26) or a flyout of elements (<see cref="ContentFlyoutElement"/>, #225); any
    /// other element is a flyout's content, as upstream's.
    /// </summary>
    public Element? ContextFlyout { get; init; }

    /// <summary>
    /// The control's flyout (Reactor's <c>.WithFlyout(...)</c>, #250): a button's own <c>Flyout</c>, which a click opens, else
    /// Avalonia's <c>FlyoutBase.AttachedFlyout</c>, which <c>FlyoutBase.ShowAttachedFlyout</c> opens. A menu
    /// (<see cref="MenuFlyoutContentElement"/>) or a flyout of elements (<see cref="ContentFlyoutElement"/>); any other element
    /// is a flyout's content, as upstream's. A <see cref="FlyoutElement"/>, <see cref="MenuFlyoutElement"/> or command bar
    /// flyout around the element writes the same slot and wins.
    /// </summary>
    public Element? AttachedFlyout { get; init; }

    /// <summary>
    /// The command bar flyout a <see cref="CommandBarFlyoutElement"/> around the element gives its control (#149): not a
    /// modifier of its own, but carried with them, so it is written, compared and taken off as they are.
    /// </summary>
    internal CommandBarFlyoutElement? CommandBarFlyout { get; init; }

    /// <summary>
    /// The flyout a <see cref="FlyoutElement"/> or <see cref="MenuFlyoutElement"/> around the element gives its control
    /// (#225), carried with the modifiers as <see cref="CommandBarFlyout"/> is.
    /// </summary>
    internal Element? DecoratorFlyout { get; init; }

    /// <summary>These modifiers, with <paramref name="other"/>'s set values taking precedence.</summary>
    public ElementModifiers Merge(ElementModifiers other) => new()
    {
        Margin = other.Margin ?? Margin,
        Width = other.Width ?? Width,
        Height = other.Height ?? Height,
        HorizontalAlignment = other.HorizontalAlignment ?? HorizontalAlignment,
        VerticalAlignment = other.VerticalAlignment ?? VerticalAlignment,
        Opacity = other.Opacity ?? Opacity,
        IsEnabled = other.IsEnabled ?? IsEnabled,
        Background = other.Background ?? Background,
        BorderThickness = other.BorderThickness ?? BorderThickness,
        AutomationName = other.AutomationName ?? AutomationName,
        ToolTip = other.ToolTip ?? ToolTip,
        RichToolTip = other.RichToolTip ?? RichToolTip,
        ToolTipPlacement = other.ToolTipPlacement ?? ToolTipPlacement,
        ContextFlyout = other.ContextFlyout ?? ContextFlyout,
        AttachedFlyout = other.AttachedFlyout ?? AttachedFlyout,
        CommandBarFlyout = other.CommandBarFlyout ?? CommandBarFlyout,
        DecoratorFlyout = other.DecoratorFlyout ?? DecoratorFlyout,
        Foreground = other.Foreground ?? Foreground,
        FontSize = other.FontSize ?? FontSize,
        FontWeight = other.FontWeight ?? FontWeight,
        FontFamily = other.FontFamily ?? FontFamily,
        Padding = other.Padding ?? Padding,
        BorderBrush = other.BorderBrush ?? BorderBrush,
        CornerRadius = other.CornerRadius ?? CornerRadius,
        MinWidth = other.MinWidth ?? MinWidth,
        MinHeight = other.MinHeight ?? MinHeight,
        MaxWidth = other.MaxWidth ?? MaxWidth,
        MaxHeight = other.MaxHeight ?? MaxHeight,
        HorizontalContentAlignment = other.HorizontalContentAlignment ?? HorizontalContentAlignment,
        VerticalContentAlignment = other.VerticalContentAlignment ?? VerticalContentAlignment,
        IsVisible = other.IsVisible ?? IsVisible,
        AutomationId = other.AutomationId ?? AutomationId,
        HelpText = other.HelpText ?? HelpText,
        LandmarkType = other.LandmarkType ?? LandmarkType,
        LiveSetting = other.LiveSetting ?? LiveSetting,
        AccessibilityView = other.AccessibilityView ?? AccessibilityView,
        Ref = other.Ref ?? Ref,
        OnMountAction = other.OnMountAction ?? OnMountAction,
        OnUnmountAction = other.OnUnmountAction ?? OnUnmountAction,
        OnPointerPressed = other.OnPointerPressed ?? OnPointerPressed,
        OnPointerReleased = other.OnPointerReleased ?? OnPointerReleased,
        OnPointerMoved = other.OnPointerMoved ?? OnPointerMoved,
        OnPointerEntered = other.OnPointerEntered ?? OnPointerEntered,
        OnPointerExited = other.OnPointerExited ?? OnPointerExited,
        OnPointerCaptureLost = other.OnPointerCaptureLost ?? OnPointerCaptureLost,
        OnPointerWheelChanged = other.OnPointerWheelChanged ?? OnPointerWheelChanged,
        OnTapped = other.OnTapped ?? OnTapped,
        OnDoubleTapped = other.OnDoubleTapped ?? OnDoubleTapped,
        OnRightTapped = other.OnRightTapped ?? OnRightTapped,
        OnHolding = other.OnHolding ?? OnHolding,
        OnKeyDown = other.OnKeyDown ?? OnKeyDown,
        OnKeyUp = other.OnKeyUp ?? OnKeyUp,
        OnTextInput = other.OnTextInput ?? OnTextInput,
        OnGotFocus = other.OnGotFocus ?? OnGotFocus,
        OnLostFocus = other.OnLostFocus ?? OnLostFocus,
        OnSizeChanged = other.OnSizeChanged ?? OnSizeChanged,
        OnPreviewKeyDown = other.OnPreviewKeyDown ?? OnPreviewKeyDown,
        OnPreviewKeyUp = other.OnPreviewKeyUp ?? OnPreviewKeyUp,
        Pan = other.Pan ?? Pan,
        Pinch = other.Pinch ?? Pinch,
        Rotate = other.Rotate ?? Rotate,
        IsHoldWithMouseEnabled = other.IsHoldWithMouseEnabled ?? IsHoldWithMouseEnabled,
        DragSource = other.DragSource ?? DragSource,
        DropTarget = other.DropTarget ?? DropTarget,
        RequestedThemeVariant = other.RequestedThemeVariant ?? RequestedThemeVariant,
        Scale = other.Scale ?? Scale,
        Rotation = other.Rotation ?? Rotation,
        Translation = other.Translation ?? Translation,
        RenderTransformOrigin = other.RenderTransformOrigin ?? RenderTransformOrigin,
        // Per channel: an outer .ScaleTransition() and an inner .OpacityTransition() both hold.
        Transitions = VisualTransitions.Merge(Transitions, other.Transitions),
    };
}

/// <summary>Fluent helpers on elements.</summary>
public static class ElementExtensions
{
    /// <summary>Provides <paramref name="value"/> for <paramref name="context"/> to this element's subtree.</summary>
    public static TElement Provide<TElement, T>(this TElement element, Context<T> context, T value) where TElement : Element
    {
        var dict = element.ContextValues is null
            ? new Dictionary<ContextBase, object?>(1)
            : new Dictionary<ContextBase, object?>(element.ContextValues);
        dict[context] = value;
        return element with { ContextValues = dict };
    }

    /// <summary>This element with modifiers changed by <paramref name="change"/>.</summary>
    public static TElement WithModifiers<TElement>(this TElement element, Func<ElementModifiers, ElementModifiers> change) where TElement : Element
        => element with { Modifiers = change(element.Modifiers ?? ElementModifiers.Empty) };
}

/// <summary>
/// The members of <see cref="Element"/> that an element rarely has (#160), as upstream's <c>ElementExtras</c>: a record,
/// so two elements' members compare as they did inline (the record's equality compares each member as the element's did).
/// </summary>
internal sealed record ElementExtras
{
    internal static readonly ElementExtras Empty = new();

    public SourceLocation? CallSite { get; init; }
    public Isotope.UI.Animation.ElementTransition? ElementTransition { get; init; }
    public Isotope.UI.Elements.ResourceOverrides? ResourceOverrides { get; init; }
    public IReadOnlyDictionary<string, ThemeRef>? ThemeBindings { get; init; }
    public IReadOnlyDictionary<ContextBase, object?>? ContextValues { get; init; }
    public IReadOnlyDictionary<Type, object>? Attached { get; init; }

    /// <summary>Null when every member is: the element then has no bucket, as one that never had any.</summary>
    internal static ElementExtras? Normalize(ElementExtras extras)
        => extras.CallSite is null && extras.ElementTransition is null && extras.ResourceOverrides is null
            && extras.ThemeBindings is null && extras.ContextValues is null && extras.Attached is null
            ? null : extras;
}
