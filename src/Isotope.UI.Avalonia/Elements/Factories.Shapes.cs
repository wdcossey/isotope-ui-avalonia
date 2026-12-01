using Avalonia;
using Avalonia.Media;
using Isotope.UI.Core;

namespace Isotope.UI;

// The shape factories (#115, #227), as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs:
// upstream's names, which are Avalonia's too, but for Path2D (see PathElement).

public static partial class Factories
{
    /// <summary>A rectangle, as an Avalonia <see cref="Avalonia.Controls.Shapes.Rectangle"/>: <c>Rectangle().Size(80, 56).Fill(brush)</c>.</summary>
    public static RectangleElement Rectangle() => new();

    /// <summary>An ellipse, as an Avalonia <see cref="Avalonia.Controls.Shapes.Ellipse"/>: <c>Ellipse().Size(72, 56).Fill(brush)</c>.</summary>
    public static EllipseElement Ellipse() => new();

    /// <summary>
    /// A line from (<paramref name="startX"/>, <paramref name="startY"/>) to (<paramref name="endX"/>,
    /// <paramref name="endY"/>), in DIPs, as an Avalonia <see cref="Avalonia.Controls.Shapes.Line"/>:
    /// <c>Line(10, 10, 100, 70).Stroke(brush)</c>. Reactor's <c>Line(x1, y1, x2, y2)</c>.
    /// </summary>
    public static LineElement Line(double startX, double startY, double endX, double endY)
        => new() { StartPoint = new Point(startX, startY), EndPoint = new Point(endX, endY) };

    /// <summary>A line from <paramref name="startPoint"/> to <paramref name="endPoint"/>, as an Avalonia <see cref="Avalonia.Controls.Shapes.Line"/>.</summary>
    public static LineElement Line(Point startPoint, Point endPoint) => new() { StartPoint = startPoint, EndPoint = endPoint };

    /// <summary>
    /// A path with no geometry yet, as an Avalonia <see cref="Avalonia.Controls.Shapes.Path"/>: give it one with
    /// <c>with { Data = geometry }</c>, or use <see cref="Path2D(string)"/>. Reactor's name: a <c>Path</c> factory would
    /// hide <c>System.IO.Path</c>, which C# projects import by default, in every file that imports the factories.
    /// </summary>
    public static PathElement Path2D() => new();

    /// <summary>A path drawing <paramref name="data"/>, as an Avalonia <see cref="Avalonia.Controls.Shapes.Path"/>.</summary>
    public static PathElement Path2D(Geometry data) => new() { Data = data };

    /// <summary>
    /// A path drawing the path markup <paramref name="data"/> (<c>"M 0 0 L 40 0 L 20 30 Z"</c>, as XAML's <c>Data</c>
    /// takes it), as an Avalonia <see cref="Avalonia.Controls.Shapes.Path"/>: <c>Path2D("M 0 0 L 40 0 L 20 30 Z").Fill(brush)</c>.
    /// The markup is parsed when the path mounts and when it changes (<see cref="PathElement.PathDataString"/>).
    /// </summary>
    public static PathElement Path2D(string data) => new() { PathDataString = data };
}
