using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// Shapes (#115): upstream's RectangleElement and EllipseElement (src/Reactor/Core/Element.cs, the members its wrapper
// includes), as Avalonia's Rectangle and Ellipse, with the same names. As the Viewbox's, the descriptor is generated, and
// a member left null gives the control its default again (Avalonia's ClearValue channel). A stroke is 1 wide unless its
// width is set, as WinUI's and upstream's LineElement's are: Avalonia's default, 0, would hide every outline Reactor code
// draws. With no stroke the width stays Avalonia's 0 unless set, since Avalonia's shapes shrink their geometry by half
// the width whether or not there is a stroke (a filled 32 by 32 rectangle 1 wide is drawn 31 by 31, measured headless).

/// <summary>
/// A rectangle, as an Avalonia <see cref="Avalonia.Controls.Shapes.Rectangle"/>: <c>Rectangle().Size(80, 56).Fill(brush)</c>.
/// It stretches to its box, so give it a size, or put it where its parent sizes it. A member left null keeps Avalonia's
/// default: no fill or stroke, square corners; a stroke is 1 wide unless set, as WinUI's.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Rectangle), ClearValueOnUnset = true)]
[WrapManual("StrokeThickness")]
public partial record RectangleElement() : Element
{
    /// <summary>The brush that paints the inside.</summary>
    public IBrush? Fill { get; init; }

    /// <summary>The brush that paints the outline.</summary>
    public IBrush? Stroke { get; init; }

    /// <summary>The outline's width, in DIPs; null is 1 with a stroke, as WinUI's, and Avalonia's 0 without.</summary>
    public double? StrokeThickness { get; init; }

    /// <summary>The corners' radius across, in DIPs (a shape has no <c>CornerRadius</c>).</summary>
    public double? RadiusX { get; init; }

    /// <summary>The corners' radius down, in DIPs.</summary>
    public double? RadiusY { get; init; }

    internal Action<Rectangle>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<RectangleElement, Rectangle> Customize(ControlDescriptor<RectangleElement, Rectangle> d)
        => d.OneWay<double>(
            get: static e => ShapeStroke.Width(e.Stroke, e.StrokeThickness),
            set: static (c, v) => c.StrokeThickness = v,
            dp:  Shape.StrokeThicknessProperty);
}

/// <summary>
/// An ellipse, as an Avalonia <see cref="Avalonia.Controls.Shapes.Ellipse"/>: <c>Ellipse().Size(72, 56).Fill(brush)</c>.
/// It stretches to its box, as <see cref="RectangleElement"/> does.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Ellipse), ClearValueOnUnset = true)]
[WrapManual("StrokeThickness")]
public partial record EllipseElement() : Element
{
    /// <summary>The brush that paints the inside.</summary>
    public IBrush? Fill { get; init; }

    /// <summary>The brush that paints the outline.</summary>
    public IBrush? Stroke { get; init; }

    /// <summary>The outline's width, in DIPs; null is 1 with a stroke, as WinUI's, and Avalonia's 0 without.</summary>
    public double? StrokeThickness { get; init; }

    internal Action<Ellipse>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<EllipseElement, Ellipse> Customize(ControlDescriptor<EllipseElement, Ellipse> d)
        => d.OneWay<double>(
            get: static e => ShapeStroke.Width(e.Stroke, e.StrokeThickness),
            set: static (c, v) => c.StrokeThickness = v,
            dp:  Shape.StrokeThicknessProperty);
}

internal static class ShapeStroke
{
    /// <summary>The stroke width a shape's control gets: the one set, else 1 with a stroke (WinUI's), else Avalonia's own.</summary>
    internal static Optional<double> Width(IBrush? stroke, double? thickness)
        => thickness is { } t ? t : stroke is not null ? 1 : Optional<double>.Unset;
}
