using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Isotope.UI.Core.Diagnostics;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;
using Path = Avalonia.Controls.Shapes.Path; // not System.IO.Path, which implicit usings import

namespace Isotope.UI.Core;

// Shapes (#115): upstream's RectangleElement and EllipseElement (src/Reactor/Core/Element.cs, the members its wrapper
// includes), as Avalonia's Rectangle and Ellipse, with the same names. As the Viewbox's, the descriptor is generated, and
// a member left null gives the control its default again (Avalonia's ClearValue channel). A stroke is 1 wide unless its
// width is set, as WinUI's and upstream's LineElement's are: Avalonia's default, 0, would hide every outline Reactor code
// draws. With no stroke the width stays Avalonia's 0 unless set, since Avalonia's shapes shrink their geometry by half
// the width whether or not there is a stroke (a filled 32 by 32 rectangle 1 wide is drawn 31 by 31, measured headless).
// Line and Path (#227) follow upstream's LineElement and PathElement with Avalonia's members: a line's two points, and
// the stroke's dashes, caps and joins under Avalonia's Shape names.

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

/// <summary>
/// A straight line, as an Avalonia <see cref="Avalonia.Controls.Shapes.Line"/>: <c>Line(10, 10, 100, 70).Stroke(brush)</c>.
/// Mirrors upstream's <c>LineElement</c>, with Avalonia's two points for Reactor's <c>X1</c>, <c>Y1</c>, <c>X2</c> and
/// <c>Y2</c>. Its stroke is 1 wide unless set (Avalonia's Line default, and WinUI's); a member left null keeps Avalonia's
/// default.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Line), ClearValueOnUnset = true)]
[WrapManual("StrokeDashArray")]
public partial record LineElement() : Element
{
    /// <summary>Where the line starts, in the line's own DIPs.</summary>
    public Point StartPoint { get; init; }

    /// <summary>Where the line ends, in the line's own DIPs.</summary>
    public Point EndPoint { get; init; }

    /// <summary>The brush that paints the line.</summary>
    public IBrush? Stroke { get; init; }

    /// <summary>The line's width, in DIPs; null is Avalonia's 1.</summary>
    public double? StrokeThickness { get; init; }

    /// <summary>Dashes and gaps, alternately, in multiples of the stroke's width; null draws a solid line.</summary>
    public IReadOnlyList<double>? StrokeDashArray { get; init; }

    /// <summary>How far into the dash pattern the line starts, in multiples of the stroke's width.</summary>
    public double? StrokeDashOffset { get; init; }

    /// <summary>The shape of both ends (and of every dash's); null is Avalonia's flat.</summary>
    public PenLineCap? StrokeLineCap { get; init; }

    internal Action<Line>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<LineElement, Line> Customize(ControlDescriptor<LineElement, Line> d)
        => d.OneWay(
            get: static e => ShapeStroke.Dashes(e.StrokeDashArray),
            set: static (c, v) => c.StrokeDashArray = new AvaloniaList<double>(v),
            dp:  Shape.StrokeDashArrayProperty,
            comparer: ShapeStroke.DashesComparer.Instance);
}

/// <summary>
/// A shape of any geometry, as an Avalonia <see cref="Avalonia.Controls.Shapes.Path"/>: <c>Path2D("M 0 0 L 40 0 L 20 30 Z").Fill(brush)</c>.
/// Mirrors upstream's <c>PathElement</c>: its geometry is <see cref="Data"/>, or <see cref="PathDataString"/>, path markup
/// parsed only when it changes. The factory keeps Reactor's name, <c>Path2D</c>: a <c>Path</c> factory would make
/// <c>Path.Combine(...)</c> fail to compile in every file that imports the factories, as <c>System.IO</c> is imported by
/// default. A stroke is 1 wide unless set, as the other shapes'; a member left null keeps Avalonia's default.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Path), ClearValueOnUnset = true)]
[WrapManual("Data")]
[WrapManual("PathDataString")]
[WrapManual("FillRule")]
[WrapManual("StrokeThickness")]
[WrapManual("StrokeDashArray")]
public partial record PathElement() : Element
{
    /// <summary>The geometry, used when <see cref="PathDataString"/> is null or Avalonia's parser rejects it.</summary>
    public Geometry? Data { get; init; }

    /// <summary>
    /// The geometry as path markup (<c>"M 0 0 L 10 10 Z"</c>, as XAML's <c>Data</c> and SVG's <c>d</c> take it), parsed
    /// with Avalonia's parser when the path mounts and when the string changes. Markup it rejects draws
    /// <see cref="Data"/> instead, or nothing, and logs a warning, as upstream's.
    /// </summary>
    public string? PathDataString { get; init; }

    /// <summary>The brush that paints the inside.</summary>
    public IBrush? Fill { get; init; }

    /// <summary>The brush that paints the outline.</summary>
    public IBrush? Stroke { get; init; }

    /// <summary>The outline's width, in DIPs; null is 1 with a stroke, as WinUI's, and Avalonia's 0 without.</summary>
    public double? StrokeThickness { get; init; }

    /// <summary>Dashes and gaps, alternately, in multiples of the stroke's width; null draws a solid outline.</summary>
    public IReadOnlyList<double>? StrokeDashArray { get; init; }

    /// <summary>How far into the dash pattern the outline starts, in multiples of the stroke's width.</summary>
    public double? StrokeDashOffset { get; init; }

    /// <summary>The shape of an open outline's ends (and of every dash's); null is Avalonia's flat.</summary>
    public PenLineCap? StrokeLineCap { get; init; }

    /// <summary>The shape of the outline's corners; null is Avalonia's miter.</summary>
    public PenLineJoin? StrokeJoin { get; init; }

    /// <summary>How far a miter corner may reach, in halves of the stroke's width; null is Avalonia's 10.</summary>
    public double? StrokeMiterLimit { get; init; }

    /// <summary>
    /// Which areas the fill covers (Avalonia's <c>Path</c> has no fill rule: it is the geometry's), for the markup or for
    /// a <see cref="PathGeometry"/> <see cref="Data"/>, which isn't changed: the path draws a copy of it with this rule.
    /// Null keeps the geometry's own, even-odd unless the markup starts with <c>F1</c>.
    /// </summary>
    public FillRule? FillRule { get; init; }

    /// <summary>
    /// A transform of the drawn path, around its centre: Avalonia's <c>RenderTransformOrigin</c> is the middle of the
    /// box, where WinUI's is its top left corner (set <c>RenderTransformOrigin</c> with <c>.Set</c> for that).
    /// </summary>
    public ITransform? RenderTransform { get; init; }

    internal Action<Path>[] Setters { get; init; } = [];

    // As upstream's: the geometry has two sources and a fallback between them, so it is written by hand, and only when
    // the markup, the Data instance or the fill rule changes (so a render doesn't parse the markup again).
    private static partial ControlDescriptor<PathElement, Path> Customize(ControlDescriptor<PathElement, Path> d)
        => d.Imperative(
                mount: static (c, e) => WriteData(c, e),
                update: static (c, o, n) =>
                {
                    if (!string.Equals(o.PathDataString, n.PathDataString, StringComparison.Ordinal)
                        || !ReferenceEquals(o.Data, n.Data) || o.FillRule != n.FillRule)
                        WriteData(c, n);
                })
            .OneWay<double>(
                get: static e => ShapeStroke.Width(e.Stroke, e.StrokeThickness),
                set: static (c, v) => c.StrokeThickness = v,
                dp:  Shape.StrokeThicknessProperty)
            .OneWay(
                get: static e => ShapeStroke.Dashes(e.StrokeDashArray),
                set: static (c, v) => c.StrokeDashArray = new AvaloniaList<double>(v),
                dp:  Shape.StrokeDashArrayProperty,
                comparer: ShapeStroke.DashesComparer.Instance);

    // Unlike upstream's, the fill rule never changes the caller's Data: a geometry is often shared, and Avalonia doesn't
    // draw a PathGeometry again when only its fill rule changes. Markup is parsed afresh, and a Data of another rule is
    // drawn through a PathGeometry of its own over the same figures.
    private static void WriteData(Path c, PathElement e)
    {
        Geometry? geometry = Parse(e.PathDataString);
        if (geometry is PathGeometry parsed)
        {
            if (e.FillRule is { } rule) parsed.FillRule = rule;
        }
        else
        {
            geometry = e.Data;
            if (e.FillRule is { } rule && geometry is PathGeometry pg && pg.FillRule != rule)
                geometry = WithFillRule(pg, rule);
        }
        if (!ReferenceEquals(c.Data, geometry)) c.Data = geometry;
    }

    // Avalonia's PathGeometry.Parse, so the fill rule can be written onto the result (Geometry.Parse gives a
    // StreamGeometry, which has none to write). Any error of the parser's is a rejection (it throws several kinds), and so
    // is markup with a coordinate that isn't finite, which Avalonia's parser reads where WinUI's rejects it: its bounds
    // would fail the path's measure. That is the usual cause upstream names, chart data with NaN in it.
    private static PathGeometry? Parse(string? markup)
    {
        if (string.IsNullOrWhiteSpace(markup)) return null;
        Exception? error = null;
        try
        {
            var geometry = PathGeometry.Parse(markup);
            var b = geometry.Bounds;
            if (double.IsFinite(b.X) && double.IsFinite(b.Y) && double.IsFinite(b.Width) && double.IsFinite(b.Height))
                return geometry;
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or StackOverflowException))
        {
            error = ex;
        }
        // The markup itself is app data, so it stays out of the message.
        if (DiagnosticLog.IsWarningEnabled)
            DiagnosticLog.Warning(LogCategory.Reactor, "Path",
                $"Path markup was rejected ({error?.GetType().Name ?? "a coordinate isn't finite"}); the path draws its Data instead, or nothing. "
                + "Non-finite coordinates (NaN, Infinity) are the usual cause: filter them out.");
        return null;
    }

    // The copy of a PathGeometry Data drawn with another fill rule, one for each rule, kept as long as the Data: a copy
    // shares the Data's figures, and watches them for changes, so a copy made for each render would pile up on them.
    private static readonly ConditionalWeakTable<PathGeometry, PathGeometry?[]> RuleCopies = new();

    private static PathGeometry WithFillRule(PathGeometry data, FillRule rule)
    {
        var copies = RuleCopies.GetValue(data, static _ => new PathGeometry?[2]);
        var at = rule == Avalonia.Media.FillRule.NonZero ? 1 : 0;
        var copy = copies[at];
        if (copy is null || !ReferenceEquals(copy.Figures, data.Figures) || !Equals(copy.Transform, data.Transform))
            copies[at] = copy = new PathGeometry { Figures = data.Figures, FillRule = rule, Transform = data.Transform };
        return copy;
    }
}

internal static class ShapeStroke
{
    /// <summary>The stroke width a shape's control gets: the one set, else 1 with a stroke (WinUI's), else Avalonia's own.</summary>
    internal static Optional<double> Width(IBrush? stroke, double? thickness)
        => thickness is { } t ? t : stroke is not null ? 1 : Optional<double>.Unset;

    /// <summary>A dash pattern, or none (Avalonia's default, a solid stroke).</summary>
    internal static Optional<IReadOnlyList<double>> Dashes(IReadOnlyList<double>? dashes)
        => dashes is null ? Optional<IReadOnlyList<double>>.Unset : Optional<IReadOnlyList<double>>.Of(dashes);

    /// <summary>Two dash patterns are the same when they hold the same numbers, so a pattern built each render isn't written each time.</summary>
    internal sealed class DashesComparer : IEqualityComparer<IReadOnlyList<double>>
    {
        public static readonly DashesComparer Instance = new();
        public bool Equals(IReadOnlyList<double>? x, IReadOnlyList<double>? y) => SameDashes(x, y);
        public int GetHashCode(IReadOnlyList<double> obj) => obj.Count;
    }

    internal static bool SameDashes(IReadOnlyList<double>? x, IReadOnlyList<double>? y)
        => ReferenceEquals(x, y) || (x is not null && y is not null && x.SequenceEqual(y));
}
