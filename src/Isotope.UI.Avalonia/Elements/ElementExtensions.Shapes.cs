using Avalonia.Media;
using Isotope.UI.Core;

namespace Isotope.UI;

// The shapes' modifiers (#115, #227), from upstream's src/Reactor/Elements/ElementExtensions.cs: upstream's names, which
// are Avalonia's Shape properties too, with Avalonia's brushes. A colour string is parsed as Background's is. A line and a
// path also have the stroke's dashes and caps (and a path its joins and fill rule) under Avalonia's names: Reactor's
// StrokeLineJoin is StrokeJoin, and its start, end and dash caps are Avalonia's one StrokeLineCap. A dash pattern is
// copied, so a caller's array changed later doesn't change the element (whose patterns compare by their numbers).

public static partial class ElementExtensions
{
    /// <summary>The brush that paints the rectangle's inside.</summary>
    public static RectangleElement Fill(this RectangleElement el, IBrush? brush) => el with { Fill = brush };

    /// <summary>The colour that paints the rectangle's inside, as a string Avalonia parses (<c>"#FF6B6B"</c>, <c>"Coral"</c>).</summary>
    public static RectangleElement Fill(this RectangleElement el, string color) => el.Fill(Brush.Parse(color));

    /// <summary>The brush that paints the rectangle's outline.</summary>
    public static RectangleElement Stroke(this RectangleElement el, IBrush? brush) => el with { Stroke = brush };

    /// <summary>The colour that paints the rectangle's outline, as a string Avalonia parses.</summary>
    public static RectangleElement Stroke(this RectangleElement el, string color) => el.Stroke(Brush.Parse(color));

    /// <summary>The rectangle's outline width, in DIPs.</summary>
    public static RectangleElement StrokeThickness(this RectangleElement el, double thickness) => el with { StrokeThickness = thickness };

    /// <summary>The brush that paints the ellipse's inside.</summary>
    public static EllipseElement Fill(this EllipseElement el, IBrush? brush) => el with { Fill = brush };

    /// <summary>The colour that paints the ellipse's inside, as a string Avalonia parses.</summary>
    public static EllipseElement Fill(this EllipseElement el, string color) => el.Fill(Brush.Parse(color));

    /// <summary>The brush that paints the ellipse's outline.</summary>
    public static EllipseElement Stroke(this EllipseElement el, IBrush? brush) => el with { Stroke = brush };

    /// <summary>The colour that paints the ellipse's outline, as a string Avalonia parses.</summary>
    public static EllipseElement Stroke(this EllipseElement el, string color) => el.Stroke(Brush.Parse(color));

    /// <summary>The ellipse's outline width, in DIPs.</summary>
    public static EllipseElement StrokeThickness(this EllipseElement el, double thickness) => el with { StrokeThickness = thickness };

    /// <summary>The brush that paints the line.</summary>
    public static LineElement Stroke(this LineElement el, IBrush? brush) => el with { Stroke = brush };

    /// <summary>The colour that paints the line, as a string Avalonia parses.</summary>
    public static LineElement Stroke(this LineElement el, string color) => el.Stroke(Brush.Parse(color));

    /// <summary>The line's width, in DIPs.</summary>
    public static LineElement StrokeThickness(this LineElement el, double thickness) => el with { StrokeThickness = thickness };

    /// <summary>Dashes and gaps, alternately, in multiples of the line's width: <c>.StrokeDashArray(4, 2)</c>.</summary>
    public static LineElement StrokeDashArray(this LineElement el, params double[] dashes) => el with { StrokeDashArray = [.. dashes] };

    /// <summary>How far into the dash pattern the line starts, in multiples of its width.</summary>
    public static LineElement StrokeDashOffset(this LineElement el, double offset) => el with { StrokeDashOffset = offset };

    /// <summary>The shape of both ends of the line, and of every dash.</summary>
    public static LineElement StrokeLineCap(this LineElement el, PenLineCap cap) => el with { StrokeLineCap = cap };

    /// <summary>The brush that paints the path's inside.</summary>
    public static PathElement Fill(this PathElement el, IBrush? brush) => el with { Fill = brush };

    /// <summary>The colour that paints the path's inside, as a string Avalonia parses.</summary>
    public static PathElement Fill(this PathElement el, string color) => el.Fill(Brush.Parse(color));

    /// <summary>The brush that paints the path's outline.</summary>
    public static PathElement Stroke(this PathElement el, IBrush? brush) => el with { Stroke = brush };

    /// <summary>The colour that paints the path's outline, as a string Avalonia parses.</summary>
    public static PathElement Stroke(this PathElement el, string color) => el.Stroke(Brush.Parse(color));

    /// <summary>The path's outline width, in DIPs.</summary>
    public static PathElement StrokeThickness(this PathElement el, double thickness) => el with { StrokeThickness = thickness };

    /// <summary>Dashes and gaps, alternately, in multiples of the outline's width: <c>.StrokeDashArray(4, 2)</c>.</summary>
    public static PathElement StrokeDashArray(this PathElement el, params double[] dashes) => el with { StrokeDashArray = [.. dashes] };

    /// <summary>How far into the dash pattern the outline starts, in multiples of its width.</summary>
    public static PathElement StrokeDashOffset(this PathElement el, double offset) => el with { StrokeDashOffset = offset };

    /// <summary>The shape of an open outline's ends, and of every dash (Reactor's start, end and dash caps).</summary>
    public static PathElement StrokeLineCap(this PathElement el, PenLineCap cap) => el with { StrokeLineCap = cap };

    /// <summary>The shape of the outline's corners (Reactor's <c>StrokeLineJoin</c>).</summary>
    public static PathElement StrokeJoin(this PathElement el, PenLineJoin join) => el with { StrokeJoin = join };

    /// <summary>How far a miter corner may reach, in halves of the outline's width.</summary>
    public static PathElement StrokeMiterLimit(this PathElement el, double limit) => el with { StrokeMiterLimit = limit };

    /// <summary>Which areas the fill covers, for the path's markup or its <see cref="PathGeometry"/> (which isn't changed: the path draws a copy).</summary>
    public static PathElement FillRule(this PathElement el, FillRule rule) => el with { FillRule = rule };
}
