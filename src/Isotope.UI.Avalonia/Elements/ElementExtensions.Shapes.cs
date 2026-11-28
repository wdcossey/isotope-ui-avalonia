using Avalonia.Media;
using Isotope.UI.Core;

namespace Isotope.UI;

// The shapes' modifiers (#115), from upstream's src/Reactor/Elements/ElementExtensions.cs: upstream's names, which are
// Avalonia's Shape properties too, with Avalonia's brushes. A colour string is parsed as Background's is.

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
}
