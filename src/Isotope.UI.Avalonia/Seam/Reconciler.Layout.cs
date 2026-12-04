using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Isotope.UI.Core;

// Layout modifiers (#49), written where Avalonia has the property, as upstream writes them where WinUI has it.
public sealed partial class Reconciler
{
    // A stack, grid, uniform grid, relative or wrap panel whose modifiers ask for padding, a border width or rounded
    // corners is mounted inside a PanelChrome border (#227: WinUI's RelativePanel has them, and Reactor's UniformGrid is a
    // Grid). A flex panel isn't, as upstream's FlexPanel ignores them (its padding is FlexPadding), nor a canvas, as
    // WinUI's Canvas has none. A border
    // brush alone (a brush modifier or token) draws nothing with no width, so it doesn't ask for one: a brush that comes
    // and goes, as a selection highlight's does, doesn't mount the panel again.
    // Which elements' controls lack the four properties is known from the element type, so the choice can be made from
    // the elements alone (CanUpdate): a change in it mounts the element afresh, as a change of control type does.
    internal static bool NeedsPanelChrome(Element element, ElementModifiers? modifiers) =>
        modifiers is { HasPanelChrome: true } && element is StackPanelElement or GridElement or WrapPanelElement
            or UniformGridElement or RelativePanelElement;

    // The control a handler mounted for the element in this slot: the panel inside a chrome border, or the control.
    private static UIElement HandlerControl(UIElement control) => control is PanelChrome { Child: { } panel } ? panel : control;

    private static PanelChrome WrapInPanelChrome(UIElement panel) => new() { Child = panel };

    // The element a slot's control represents is recorded on the control, and on the panel inside a chrome border too:
    // the handler tags its panel when it mounts or updates it, and a skip, which doesn't reach the handler, refreshes both.
    private static void SetMountedElement(UIElement control, Element element)
    {
        GetOrCreateReactorState(control).Element = element;
        if (control is PanelChrome { Child: { } panel }) GetOrCreateReactorState(panel).Element = element;
    }

    private static void ApplyLayoutModifiers(ref SourceTable table, UIElement control, Element? oldEl, ElementModifiers? oldM,
        Element newEl, ElementModifiers? newM)
    {
        // A Border element's own Padding, BorderBrush, BorderThickness and CornerRadius and the modifiers of the same
        // name are written as one value each (#305), as Background is.
        var border = newEl as BorderElement;
        if (oldM is null && newM is null && oldEl is not BorderElement && border is null) return;
        table.Write(Layoutable.MinWidthProperty, newM?.MinWidth);
        table.Write(Layoutable.MinHeightProperty, newM?.MinHeight);
        table.Write(Layoutable.MaxWidthProperty, newM?.MaxWidth);
        table.Write(Layoutable.MaxHeightProperty, newM?.MaxHeight);
        table.Write(Visual.IsVisibleProperty, newM?.IsVisible);
        // Content alignment, on the controls that declare it (ContentControl's property, which TextBox, ComboBox,
        // NumericUpDown, … add as owners), as upstream writes it on a WinUI Control.
        if ((oldM?.HorizontalContentAlignment ?? newM?.HorizontalContentAlignment) is not null
            && AvaloniaPropertyRegistry.Instance.IsRegistered(control, ContentControl.HorizontalContentAlignmentProperty))
            table.Write(ContentControl.HorizontalContentAlignmentProperty, newM?.HorizontalContentAlignment);
        if ((oldM?.VerticalContentAlignment ?? newM?.VerticalContentAlignment) is not null
            && AvaloniaPropertyRegistry.Instance.IsRegistered(control, ContentControl.VerticalContentAlignmentProperty))
            table.Write(ContentControl.VerticalContentAlignmentProperty, newM?.VerticalContentAlignment);
        switch (control)
        {
            // A Border element, a panel's chrome border, or a component's wrapper.
            case Border:
                table.Write(Decorator.PaddingProperty, Ranked(border?.Padding, newM?.Padding));
                table.WriteRef(Border.BorderBrushProperty, RankedRef(border?.BorderBrush, newM?.BorderBrush));
                table.Write(Border.BorderThicknessProperty, Ranked(Uniform(border?.BorderThickness), newM?.BorderThickness));
                table.Write(Border.CornerRadiusProperty, Ranked(Corners(border?.CornerRadius), newM?.CornerRadius));
                break;
            case TemplatedControl:
                table.Write(TemplatedControl.PaddingProperty, newM?.Padding);
                table.WriteRef(TemplatedControl.BorderBrushProperty, newM?.BorderBrush);
                table.Write(TemplatedControl.BorderThicknessProperty, newM?.BorderThickness);
                table.Write(TemplatedControl.CornerRadiusProperty, newM?.CornerRadius);
                break;
            // A text block has padding, and no border (as WinUI's).
            case TextBlock:
                table.Write(TextBlock.PaddingProperty, newM?.Padding);
                break;
        }
    }

    private static Thickness? Uniform(double? width) => width is { } w ? new Thickness(w) : null;

    private static CornerRadius? Corners(double? radius) => radius is { } r ? new CornerRadius(r) : null;
}
