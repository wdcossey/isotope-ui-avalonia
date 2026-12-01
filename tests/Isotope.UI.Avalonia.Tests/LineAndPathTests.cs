using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvLine = Avalonia.Controls.Shapes.Line;
using AvPath = Avalonia.Controls.Shapes.Path;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Line and Path (#227), as Avalonia's: a line's two points and a path's geometry, from a Geometry or from path markup
/// parsed only when it changes, with their brushes and stroke members; members mount, update in place and go back to
/// Avalonia's defaults, and an equal shape is skipped.
/// </summary>
public sealed class LineAndPathTests
{
    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    [AvaloniaFact]
    public void Line_mounts_its_points_and_stroke_updates_them_in_place_and_clears_them()
    {
        var step = 0;
        var host = new TestHost(() => step switch
        {
            0 => Line(10, 10, 100, 70).Stroke("SteelBlue").StrokeThickness(4).StrokeDashArray(4, 2).StrokeDashOffset(1)
                .StrokeLineCap(PenLineCap.Round),
            1 => Line(new Point(1, 2), new Point(3, 4)).Stroke(Brushes.Red).StrokeDashArray(1, 1),
            _ => Line(0, 0, 5, 5),
        });
        var line = Assert.IsType<AvLine>(host.Root.Child);
        Assert.Equal((new Point(10, 10), new Point(100, 70), Colors.SteelBlue, 4.0, PenLineCap.Round, 1.0),
            (line.StartPoint, line.EndPoint, ColorOf(line.Stroke), line.StrokeThickness, line.StrokeLineCap, line.StrokeDashOffset));
        Assert.Equal([4.0, 2.0], line.StrokeDashArray!);

        step = 1;
        host.Render();
        Assert.Same(line, host.Root.Child);
        var defaults = new AvLine();
        Assert.Equal((new Point(1, 2), new Point(3, 4), Colors.Red, defaults.StrokeThickness, defaults.StrokeLineCap, defaults.StrokeDashOffset),
            (line.StartPoint, line.EndPoint, ColorOf(line.Stroke), line.StrokeThickness, line.StrokeLineCap, line.StrokeDashOffset));
        Assert.Equal([1.0, 1.0], line.StrokeDashArray!);
        Assert.Equal(1.0, line.StrokeThickness); // Avalonia's Line draws 1 wide by default, as WinUI's

        step = 2;
        host.Render();
        Assert.Equal((defaults.Stroke, defaults.StrokeDashArray), (line.Stroke, line.StrokeDashArray));
    }

    [AvaloniaFact]
    public void A_dash_pattern_built_again_with_the_same_numbers_is_not_written_again()
    {
        var host = new TestHost(() => Line(0, 0, 10, 0).Stroke("Black").StrokeDashArray(4, 2) with { StrokeLineCap = PenLineCap.Square });
        var line = Assert.IsType<AvLine>(host.Root.Child);
        var dashes = line.StrokeDashArray;
        var before = host.Reconciler.DebugElementsSkipped;
        host.Render();
        Assert.Same(dashes, line.StrokeDashArray);
        Assert.Equal(before + 1, host.Reconciler.DebugElementsSkipped);
    }

    [AvaloniaFact]
    public void Path2D_parses_its_markup_once_and_again_only_when_it_changes()
    {
        var markup = "M 0 0 L 40 0 L 20 30 Z";
        var fill = "OrangeRed";
        var host = new TestHost(() => Path2D(markup).Fill(fill));
        var path = Assert.IsType<AvPath>(host.Root.Child);
        var geometry = Assert.IsType<PathGeometry>(path.Data);
        Assert.Equal((new Rect(0, 0, 40, 30), Colors.OrangeRed), (geometry.Bounds, ColorOf(path.Fill)));

        // The same markup, with another fill: the geometry stays.
        fill = "Teal";
        host.Render();
        Assert.Same(geometry, path.Data);
        Assert.Equal(Colors.Teal, ColorOf(path.Fill));

        markup = "M 0 0 L 10 10";
        host.Render();
        Assert.NotSame(geometry, path.Data);
        Assert.Equal(new Rect(0, 0, 10, 10), path.Data!.Bounds);
    }

    [AvaloniaFact]
    public void A_dash_pattern_is_copied_so_the_caller_s_array_changed_later_is_drawn_when_given_again()
    {
        var dashes = new double[] { 4, 2 };
        var host = new TestHost(() => Line(0, 0, 10, 0).Stroke("Black").StrokeDashArray(dashes));
        var line = Assert.IsType<AvLine>(host.Root.Child);
        dashes[0] = 8;
        host.Render();
        Assert.Equal([8.0, 2.0], line.StrokeDashArray!);
    }

    [AvaloniaFact]
    public void A_path_draws_its_Data_and_falls_back_to_it_when_its_markup_is_rejected()
    {
        var data = new EllipseGeometry(new Rect(0, 0, 20, 10));
        string? markup = null;
        var host = new TestHost(() => Path2D(data) with { PathDataString = markup });
        var path = Assert.IsType<AvPath>(host.Root.Child);
        Assert.Same(data, path.Data);

        markup = "M 0 0 L 5 5";
        host.Render();
        Assert.Equal(new Rect(0, 0, 5, 5), path.Data!.Bounds);

        // Markup Avalonia's parser rejects draws the Data instead (upstream logs it, and so do we).
        markup = "M 0 0 L nope";
        host.Render();
        Assert.Same(data, path.Data);

        var bad = new TestHost(() => Path2D("M 0 0 Q"));
        Assert.Null(Assert.IsType<AvPath>(bad.Root.Child).Data);

        // Avalonia's parser reads NaN, where WinUI's rejects it, and NaN bounds would fail the path's measure.
        markup = "M 0 0 L NaN 10";
        host.Render();
        Assert.Same(data, path.Data);
        path.Measure(Size.Infinity);
        Assert.Equal(new Size(20, 10), path.DesiredSize);
    }

    [AvaloniaFact]
    public void A_path_s_fill_rule_is_written_onto_its_geometry_and_its_markup_s_own_comes_back_when_it_goes()
    {
        FillRule? rule = FillRule.NonZero;
        var host = new TestHost(() => Path2D("M 0 0 L 10 0 L 10 10 Z") with { FillRule = rule });
        var path = Assert.IsType<AvPath>(host.Root.Child);
        Assert.Equal(FillRule.NonZero, Assert.IsType<PathGeometry>(path.Data).FillRule);

        rule = null;
        host.Render();
        Assert.Equal(FillRule.EvenOdd, Assert.IsType<PathGeometry>(path.Data).FillRule);

        var own = new TestHost(() => Path2D("F1 M 0 0 L 10 0 L 10 10 Z"));
        Assert.Equal(FillRule.NonZero, Assert.IsType<PathGeometry>(Assert.IsType<AvPath>(own.Root.Child).Data).FillRule);
    }

    [AvaloniaFact]
    public void A_fill_rule_draws_a_copy_of_a_shared_Data_and_never_changes_it()
    {
        // Avalonia doesn't draw a PathGeometry again when only its fill rule changes, and a geometry is often shared.
        var shared = PathGeometry.Parse("M 0 0 L 10 0 L 10 10 Z");
        FillRule? rule = FillRule.NonZero;
        var host = new TestHost(() => Path2D(shared) with { FillRule = rule });
        var path = Assert.IsType<AvPath>(host.Root.Child);
        var drawn = Assert.IsType<PathGeometry>(path.Data);
        Assert.NotSame(shared, drawn);
        Assert.Equal((FillRule.NonZero, FillRule.EvenOdd, new Rect(0, 0, 10, 10)), (drawn.FillRule, shared.FillRule, drawn.Bounds));

        rule = FillRule.EvenOdd; // the shared geometry's own
        host.Render();
        Assert.Same(shared, path.Data);

        // The copy for a rule is made once for the geometry, not at every change, as it watches the shared figures.
        rule = FillRule.NonZero;
        host.Render();
        Assert.Same(drawn, path.Data);

        rule = null;
        host.Render();
        Assert.Same(shared, path.Data);
        Assert.Equal(FillRule.EvenOdd, shared.FillRule);
    }

    [AvaloniaFact]
    public void A_path_s_stroke_members_mount_update_and_go_back_to_Avalonia_s_defaults()
    {
        var step = 0;
        var host = new TestHost(() => step switch
        {
            0 => Path2D("M 0 0 L 10 10 L 20 0").Stroke("Navy").StrokeDashArray(3, 1).StrokeDashOffset(2)
                .StrokeLineCap(PenLineCap.Round).StrokeJoin(PenLineJoin.Bevel).StrokeMiterLimit(4)
                with { RenderTransform = new RotateTransform(45) },
            1 => Path2D("M 0 0 L 10 10 L 20 0").Stroke("Navy").StrokeThickness(3),
            _ => Path2D("M 0 0 L 10 10 L 20 0"),
        });
        var path = Assert.IsType<AvPath>(host.Root.Child);
        // A stroke with no width is 1 wide, as WinUI's and the other shapes'.
        Assert.Equal((Colors.Navy, 1.0, 2.0, PenLineCap.Round, PenLineJoin.Bevel, 4.0),
            (ColorOf(path.Stroke), path.StrokeThickness, path.StrokeDashOffset, path.StrokeLineCap, path.StrokeJoin, path.StrokeMiterLimit));
        Assert.Equal([3.0, 1.0], path.StrokeDashArray!);
        Assert.Equal(45, Assert.IsType<RotateTransform>(path.RenderTransform).Angle);

        step = 1;
        host.Render();
        Assert.Same(path, host.Root.Child);
        var defaults = new AvPath();
        Assert.Equal((3.0, defaults.StrokeDashOffset, defaults.StrokeLineCap, defaults.StrokeJoin, defaults.StrokeMiterLimit, defaults.RenderTransform),
            (path.StrokeThickness, path.StrokeDashOffset, path.StrokeLineCap, path.StrokeJoin, path.StrokeMiterLimit, path.RenderTransform));
        Assert.Null(path.StrokeDashArray);

        step = 2;
        host.Render();
        Assert.Equal((defaults.Stroke, defaults.StrokeThickness), (path.Stroke, path.StrokeThickness));
    }

    [AvaloniaFact]
    public void An_equal_line_or_path_is_skipped_and_a_changed_one_is_not()
    {
        var color = "#FF0000";
        var host = new TestHost(() => VStack(
            Line(0, 0, 10, 10).Stroke(color),
            Path2D("M 0 0 L 10 10").Stroke(color).StrokeDashArray(2, 2)));
        var before = host.Reconciler.DebugElementsSkipped;
        host.Render();
        Assert.Equal(before + 2, host.Reconciler.DebugElementsSkipped);

        color = "#00FF00";
        before = host.Reconciler.DebugElementsSkipped;
        host.Render();
        Assert.Equal(before, host.Reconciler.DebugElementsSkipped);
        Assert.All(host.All<global::Avalonia.Controls.Shapes.Shape>(), s => Assert.Equal(Color.Parse("#00FF00"), ColorOf(s.Stroke)));
    }
}
