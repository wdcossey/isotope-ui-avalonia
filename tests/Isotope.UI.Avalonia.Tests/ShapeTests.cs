using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvEllipse = Avalonia.Controls.Shapes.Ellipse;
using AvRectangle = Avalonia.Controls.Shapes.Rectangle;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Shapes (#115): Rectangle and Ellipse as Avalonia's, with their fill, stroke, stroke width and (a rectangle's) corner
/// radii; members mount, update in place and go back to Avalonia's defaults, and an equal shape is skipped.
/// </summary>
public sealed class ShapeTests
{
    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    [AvaloniaFact]
    public void Rectangle_mounts_its_members_updates_them_in_place_and_clears_them()
    {
        var step = 0;
        var host = new TestHost(() => step switch
        {
            0 => Rectangle().Size(80, 56).Fill("#FF6B6B").Stroke(Brushes.Black).StrokeThickness(2) with { RadiusX = 4, RadiusY = 6 },
            1 => Rectangle().Size(80, 56).Fill(Brushes.Teal).Stroke("Navy").StrokeThickness(3) with { RadiusX = 8 },
            _ => Rectangle().Size(80, 56),
        });
        var rect = Assert.IsType<AvRectangle>(host.Root.Child);
        Assert.Equal((Color.Parse("#FF6B6B"), Colors.Black, 2.0, 4.0, 6.0, 80.0, 56.0),
            (ColorOf(rect.Fill), ColorOf(rect.Stroke), rect.StrokeThickness, rect.RadiusX, rect.RadiusY, rect.Width, rect.Height));

        step = 1;
        host.Render();
        Assert.Same(rect, host.Root.Child);
        Assert.Equal((Colors.Teal, Colors.Navy, 3.0, 8.0), (ColorOf(rect.Fill), ColorOf(rect.Stroke), rect.StrokeThickness, rect.RadiusX));

        // Left null: Avalonia's defaults again.
        step = 2;
        host.Render();
        var defaults = new AvRectangle();
        Assert.Equal((defaults.Fill, defaults.Stroke, defaults.StrokeThickness, defaults.RadiusX, defaults.RadiusY),
            (rect.Fill, rect.Stroke, rect.StrokeThickness, rect.RadiusX, rect.RadiusY));
    }

    [AvaloniaFact]
    public void Ellipse_mounts_its_members_updates_them_in_place_and_clears_them()
    {
        var step = 0;
        var host = new TestHost(() => step switch
        {
            0 => Ellipse().Size(72, 56).Fill("Coral").Stroke("#112233").StrokeThickness(2),
            1 => Ellipse().Size(72, 56).Fill(Brushes.Gold),
            _ => Ellipse(),
        });
        var ellipse = Assert.IsType<AvEllipse>(host.Root.Child);
        Assert.Equal((Colors.Coral, Color.Parse("#112233"), 2.0), (ColorOf(ellipse.Fill), ColorOf(ellipse.Stroke), ellipse.StrokeThickness));

        step = 1;
        host.Render();
        Assert.Same(ellipse, host.Root.Child);
        var defaults = new AvEllipse();
        Assert.Equal((Colors.Gold, defaults.Stroke, defaults.StrokeThickness), (ColorOf(ellipse.Fill), ellipse.Stroke, ellipse.StrokeThickness));

        step = 2;
        host.Render();
        Assert.Null(ellipse.Fill);
    }

    [AvaloniaFact]
    public void The_guide_s_legend_draws_a_rounded_swatch_a_ring_and_a_trimmed_label()
    {
        var host = new TestHost(() => AccessibilityAndShapeExamples.Legend("Rain", "#4285F4"));
        var swatch = host.All<AvRectangle>().Single();
        var ring = host.All<AvEllipse>().Single();
        Assert.Equal((2.0, 2.0, 10.0, Color.Parse("#4285F4")), (swatch.RadiusX, swatch.RadiusY, swatch.Width, ColorOf(swatch.Fill)));
        Assert.Equal((Color.Parse("#4285F4"), 1.5), (ColorOf(ring.Stroke), ring.StrokeThickness));
        Assert.Null(ring.Fill);
        Assert.Equal(TextTrimming.CharacterEllipsis, host.All<global::Avalonia.Controls.TextBlock>().Single().TextTrimming);
    }

    [AvaloniaFact]
    public void A_stroke_with_no_width_is_drawn_1_wide_as_WinUI_s_and_a_fill_alone_keeps_its_whole_box()
    {
        // Avalonia's shapes default to a stroke 0 wide, which draws nothing; Reactor code sets only the brush.
        Assert.Equal(0, new AvEllipse().StrokeThickness);
        var stroke = true;
        var host = new TestHost(() => stroke
            ? HStack(Rectangle().Stroke("Red"), Ellipse().Stroke("Red"))
            : HStack(Rectangle().Size(32, 32).Fill("Red"), Ellipse().Fill("Red")));
        Assert.Equal(1.0, host.All<AvRectangle>().Single().StrokeThickness);
        Assert.Equal(1.0, host.All<AvEllipse>().Single().StrokeThickness);

        // With no stroke the width goes back to Avalonia's 0: a shape shrinks its geometry by half the width, stroke or
        // not, so a fill alone would miss half a pixel of its box on every side.
        stroke = false;
        host.Render();
        var rect = host.All<AvRectangle>().Single();
        Assert.Equal((0.0, 0.0), (rect.StrokeThickness, host.All<AvEllipse>().Single().StrokeThickness));
        rect.Measure(global::Avalonia.Size.Infinity);
        rect.Arrange(new global::Avalonia.Rect(0, 0, 32, 32));
        Assert.Equal(new global::Avalonia.Rect(0, 0, 32, 32), rect.RenderedGeometry?.Bounds);
    }

    [AvaloniaFact]
    public void An_equal_shape_is_skipped_and_a_changed_one_is_not()
    {
        var fill = "#FF0000";
        var host = new TestHost(() => VStack(Rectangle().Fill(fill), Ellipse().Fill(fill).StrokeThickness(1)));
        var before = host.Reconciler.DebugElementsSkipped;
        host.Render();
        Assert.Equal(before + 2, host.Reconciler.DebugElementsSkipped);

        fill = "#00FF00";
        before = host.Reconciler.DebugElementsSkipped;
        host.Render();
        Assert.Equal(before, host.Reconciler.DebugElementsSkipped);
        Assert.All(host.All<global::Avalonia.Controls.Shapes.Shape>(), s => Assert.Equal(Color.Parse("#00FF00"), ColorOf(s.Fill)));
    }
}
