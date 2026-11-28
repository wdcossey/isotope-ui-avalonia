using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// Shapes (#115): upstream's RectangleElement and EllipseElement (src/Reactor/Core/Element.cs, the members its wrapper
// includes), as Avalonia's Rectangle and Ellipse, with the same names. As the Viewbox's, the descriptor is generated, and
// a member left null gives the control its default again (Avalonia's ClearValue channel). The stroke is 1 wide unless
// set, as WinUI's and upstream's LineElement's are: Avalonia's default, 0, would hide every outline Reactor code draws.

/// <summary>
/// A rectangle, as an Avalonia <see cref="Avalonia.Controls.Shapes.Rectangle"/>: <c>Rectangle().Size(80, 56).Fill(brush)</c>.
/// It stretches to its box, so give it a size, or put it where its parent sizes it. A member left null keeps Avalonia's
/// default: no fill or stroke, square corners; the stroke is 1 wide unless set, as WinUI's.
/// </summary>
[GenerateReactorDescriptor(typeof(Rectangle), ClearValueOnUnset = true)]
public partial record RectangleElement() : Element
{
    /// <summary>The brush that paints the inside.</summary>
    public IBrush? Fill { get; init; }

    /// <summary>The brush that paints the outline.</summary>
    public IBrush? Stroke { get; init; }

    /// <summary>The outline's width, in DIPs: 1 unless set, as WinUI's (Avalonia's own default is 0).</summary>
    public double StrokeThickness { get; init; } = 1;

    /// <summary>The corners' radius across, in DIPs (a shape has no <c>CornerRadius</c>).</summary>
    public double? RadiusX { get; init; }

    /// <summary>The corners' radius down, in DIPs.</summary>
    public double? RadiusY { get; init; }

    internal Action<Rectangle>[] Setters { get; init; } = [];
}

/// <summary>
/// An ellipse, as an Avalonia <see cref="Avalonia.Controls.Shapes.Ellipse"/>: <c>Ellipse().Size(72, 56).Fill(brush)</c>.
/// It stretches to its box, as <see cref="RectangleElement"/> does.
/// </summary>
[GenerateReactorDescriptor(typeof(Ellipse), ClearValueOnUnset = true)]
public partial record EllipseElement() : Element
{
    /// <summary>The brush that paints the inside.</summary>
    public IBrush? Fill { get; init; }

    /// <summary>The brush that paints the outline.</summary>
    public IBrush? Stroke { get; init; }

    /// <summary>The outline's width, in DIPs: 1 unless set, as WinUI's (Avalonia's own default is 0).</summary>
    public double StrokeThickness { get; init; } = 1;

    internal Action<Ellipse>[] Setters { get; init; } = [];
}
