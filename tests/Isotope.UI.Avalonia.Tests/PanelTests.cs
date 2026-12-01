using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvCanvas = Avalonia.Controls.Canvas;
using AvRelativePanel = Avalonia.Controls.RelativePanel;
using AvRectangle = Avalonia.Controls.Shapes.Rectangle;
using AvUniformGrid = Avalonia.Controls.Primitives.UniformGrid;
using Point = Avalonia.Point;
using Rect = Avalonia.Rect;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Canvas, UniformGrid and RelativePanel (#227): each child's attached data (a canvas position, a relative panel's
/// placement) is written on mount, changed in place and cleared when it goes, keyed children keep their controls and
/// their data when they move, and the panels lay their children out as Avalonia's do, measured headless in a window.
/// </summary>
public sealed class PanelTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private TestHost Show(Func<Element> render)
    {
        var host = new TestHost(render);
        var window = new Window { Width = 400, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return host;
    }

    private static void Render(TestHost host)
    {
        host.Render();
        Dispatcher.UIThread.RunJobs();
    }

    // A control's box in its panel, after layout.
    private static Rect Box(Control c) => c.Bounds;

    // ── Canvas ──────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Canvas_places_each_child_at_its_left_and_top()
    {
        var host = Show(() => Canvas(
            Rectangle().Size(80, 80).Canvas(left: 10, top: 10),
            Rectangle().Size(80, 40).Canvas(60, 50),
            Rectangle().Size(20, 20)).Size(300, 200));
        var canvas = Assert.IsType<AvCanvas>(host.Root.Child);
        var rects = host.All<AvRectangle>();
        Assert.Equal([new Rect(10, 10, 80, 80), new Rect(60, 50, 80, 40), new Rect(0, 0, 20, 20)], rects.Select(Box).ToArray());
        Assert.Equal((300.0, 200.0), (canvas.Bounds.Width, canvas.Bounds.Height));
    }

    [AvaloniaFact]
    public void A_canvas_position_changes_in_place_and_goes_back_to_Avalonia_s_default_when_the_modifier_goes()
    {
        var step = 0;
        var host = Show(() => Canvas(step switch
        {
            0 => Rectangle().Size(20, 20).Canvas(10, 20),
            1 => Rectangle().Size(20, 20).Canvas(30, 40),
            _ => Rectangle().Size(20, 20),
        }).Size(200, 200));
        var rect = host.All<AvRectangle>().Single();
        Assert.Equal(new Rect(10, 20, 20, 20), Box(rect));

        step = 1;
        Render(host);
        Assert.Same(rect, host.All<AvRectangle>().Single());
        Assert.Equal(new Rect(30, 40, 20, 20), Box(rect));

        step = 2;
        Render(host);
        Assert.False(rect.IsSet(AvCanvas.LeftProperty) || rect.IsSet(AvCanvas.TopProperty));
        Assert.Equal(new Rect(0, 0, 20, 20), Box(rect));
    }

    [AvaloniaFact]
    public void CenterAt_centres_a_child_on_its_point_and_follows_its_size_until_it_has_no_anchor()
    {
        var (width, height) = (40.0, 20.0);
        var centred = true;
        var host = Show(() => Canvas(centred
            ? Rectangle().Size(width, height).CenterAt(100, 50)
            : Rectangle().Size(width, height).Canvas(5, 5)).Size(200, 200));
        var rect = host.All<AvRectangle>().Single();
        Assert.Equal(new Rect(80, 40, 40, 20), Box(rect));

        // A new size moves it with no new position: the anchor is a fraction of the size the layout gives it.
        (width, height) = (60, 30);
        Render(host);
        Assert.Equal(new Rect(70, 35, 60, 30), Box(rect));

        // With no anchor, the next size change leaves the position alone.
        centred = false;
        Render(host);
        Assert.Equal(new Rect(5, 5, 60, 30), Box(rect));
        (width, height) = (10, 10);
        Render(host);
        Assert.Equal(new Rect(5, 5, 10, 10), Box(rect));
    }

    [AvaloniaFact]
    public void An_anchor_takes_its_fractions_of_the_child_s_size_off_the_position()
    {
        var host = Show(() => Canvas(Rectangle().Size(40, 20).Canvas(100, 100, anchorX: 1, anchorY: 0.5)).Size(200, 200));
        Assert.Equal(new Rect(60, 90, 40, 20), Box(host.All<AvRectangle>().Single()));
    }

    [AvaloniaFact]
    public void Keyed_canvas_children_keep_their_controls_and_their_positions_when_they_move()
    {
        var keys = new[] { "a", "b", "c" };
        var host = Show(() => Canvas(keys.Select(k =>
            (Element)Rectangle().Size(10, 10).Canvas(k[0] - 'a' + 1.0, 0).WithKey(k)).ToArray()).Size(100, 100));
        var before = host.All<AvRectangle>();
        Assert.Equal([1.0, 2.0, 3.0], before.Select(r => r.Bounds.X).ToArray());

        keys = ["c", "a", "b"];
        Render(host);
        var after = host.All<AvRectangle>();
        Assert.Equal([before[2], before[0], before[1]], after);
        Assert.Equal([3.0, 1.0, 2.0], after.Select(r => r.Bounds.X).ToArray());
    }

    [AvaloniaFact]
    public void The_guide_s_chart_draws_its_axis_line_and_a_point_centred_on_each_value()
    {
        var host = Show(() => PanelAndShapeExamples.Chart([0, 60, 30]));
        var points = host.All<global::Avalonia.Controls.Shapes.Ellipse>();
        Assert.Equal([new Rect(-4, 96, 8, 8), new Rect(46, 36, 8, 8), new Rect(96, 66, 8, 8)], points.Select(Box).ToArray());
        var line = host.All<global::Avalonia.Controls.Shapes.Line>().Single();
        Assert.Equal((new global::Avalonia.Point(0, 100), new global::Avalonia.Point(200, 100)), (line.StartPoint, line.EndPoint));
        var path = host.All<global::Avalonia.Controls.Shapes.Path>().Single();
        Assert.Equal(new Rect(0, 40, 100, 60), path.Data!.Bounds);
        var label = Box(host.All<TextBlock>().Single());
        Assert.Equal((4.0, 4.0), (label.X, label.Y));
    }

    // ── UniformGrid ─────────────────────────────────────────────────

    [AvaloniaFact]
    public void UniformGrid_lays_its_children_in_equal_cells_and_updates_its_counts_and_spacing_in_place()
    {
        var (columns, firstColumn, spacing) = (2, 0, 0.0);
        var host = Show(() => UniformGrid(
            Rectangle(), Rectangle(), Rectangle(), Rectangle()) with
            { Columns = columns, FirstColumn = firstColumn, RowSpacing = spacing, ColumnSpacing = spacing });
        host.Root.Width = 200;
        host.Root.Height = 100;
        Dispatcher.UIThread.RunJobs();
        var grid = Assert.IsType<AvUniformGrid>(host.Root.Child);
        Assert.Equal([new Rect(0, 0, 100, 50), new Rect(100, 0, 100, 50), new Rect(0, 50, 100, 50), new Rect(100, 50, 100, 50)],
            host.All<AvRectangle>().Select(Box).ToArray());

        (columns, firstColumn, spacing) = (3, 1, 10);
        Render(host);
        Assert.Same(grid, host.Root.Child);
        Assert.Equal((0, 3, 1, 10.0, 10.0), (grid.Rows, grid.Columns, grid.FirstColumn, grid.RowSpacing, grid.ColumnSpacing));
        // Three columns of (200 - 2 * 10) / 3 = 60 and two rows of (100 - 10) / 2 = 45; the first cell is left empty.
        Assert.Equal([new Rect(70, 0, 60, 45), new Rect(140, 0, 60, 45), new Rect(0, 55, 60, 45), new Rect(70, 55, 60, 45)],
            host.All<AvRectangle>().Select(Box).ToArray());
    }

    [AvaloniaFact]
    public void Reactor_s_UniformGrid_with_an_orientation_is_one_row_or_one_column_of_equal_cells()
    {
        var orientation = Orientation.Horizontal;
        var host = Show(() => UniformGrid(orientation, Rectangle(), null, Rectangle(), Rectangle()));
        host.Root.Width = 300;
        host.Root.Height = 90;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([new Rect(0, 0, 100, 90), new Rect(100, 0, 100, 90), new Rect(200, 0, 100, 90)],
            host.All<AvRectangle>().Select(Box).ToArray());

        orientation = Orientation.Vertical;
        Render(host);
        var grid = Assert.IsType<AvUniformGrid>(host.Root.Child);
        Assert.Equal((0, 1), (grid.Rows, grid.Columns));
        Assert.Equal([new Rect(0, 0, 300, 30), new Rect(0, 30, 300, 30), new Rect(0, 60, 300, 30)],
            host.All<AvRectangle>().Select(Box).ToArray());
    }

    [AvaloniaFact]
    public void The_guide_s_keypad_has_three_columns_and_its_buttons_call_back()
    {
        var pressed = new List<string>();
        var host = Show(() => PanelAndShapeExamples.Keypad(pressed.Add));
        var grid = Assert.IsType<AvUniformGrid>(host.Root.Child);
        Assert.Equal((3, 4.0), (grid.Columns, grid.RowSpacing));
        var buttons = host.All<Button>();
        Assert.Equal(12, buttons.Count);
        TestHost.Click(buttons[10]);
        Assert.Equal(["0"], pressed);
        Assert.Equal(buttons[0].Bounds.Width, buttons[1].Bounds.Width);

        var toolbar = Show(PanelAndShapeExamples.Toolbar);
        Assert.Equal((1, 0), (Assert.IsType<AvUniformGrid>(toolbar.Root.Child).Rows, Assert.IsType<AvUniformGrid>(toolbar.Root.Child).Columns));
    }

    // ── RelativePanel ───────────────────────────────────────────────

    [AvaloniaFact]
    public void RelativePanel_places_children_beside_their_named_siblings_and_against_the_panel()
    {
        var host = Show(() => RelativePanel(
            Rectangle().Size(50, 20).RelativePanel("topLeft", alignLeftWithPanel: true, alignTopWithPanel: true),
            Rectangle().Size(30, 20).RelativePanel("right", rightOf: "topLeft"),
            Rectangle().Size(40, 10).RelativePanel("below", below: "topLeft"),
            Rectangle().Size(25, 15).RelativePanel("corner", alignRightWithPanel: true, alignBottomWithPanel: true))
            .Size(200, 100));
        Assert.Equal([new Rect(0, 0, 50, 20), new Rect(50, 0, 30, 20), new Rect(0, 20, 40, 10), new Rect(175, 85, 25, 15)],
            host.All<AvRectangle>().Select(Box).ToArray());
    }

    [AvaloniaFact]
    public void A_relative_placement_changes_in_place_and_is_cleared_when_it_goes_or_names_no_child()
    {
        var step = 0;
        var host = Show(() => RelativePanel(
            Rectangle().Size(50, 20).RelativePanel("a"),
            step switch
            {
                0 => Rectangle().Size(30, 20).RelativePanel("b", rightOf: "a", alignBottomWithPanel: true),
                1 => Rectangle().Size(30, 20).RelativePanel("b", below: "a"),
                2 => Rectangle().Size(30, 20).RelativePanel("b", rightOf: "nobody"),
                _ => Rectangle().Size(30, 20),
            }).Size(200, 100));
        var rects = host.All<AvRectangle>();
        var (a, b) = (rects[0], rects[1]);
        Assert.Same(a, AvRelativePanel.GetRightOf(b));
        Assert.True(AvRelativePanel.GetAlignBottomWithPanel(b));
        Assert.Equal(new Rect(50, 80, 30, 20), Box(b));

        step = 1;
        Render(host);
        Assert.Same(b, host.All<AvRectangle>()[1]);
        Assert.Same(a, AvRelativePanel.GetBelow(b));
        Assert.False(b.IsSet(AvRelativePanel.RightOfProperty) || b.IsSet(AvRelativePanel.AlignBottomWithPanelProperty));
        Assert.Equal(new Rect(0, 20, 30, 20), Box(b));

        // A name no child has is no reference, as upstream's.
        step = 2;
        Render(host);
        Assert.False(b.IsSet(AvRelativePanel.RightOfProperty) || b.IsSet(AvRelativePanel.BelowProperty));
        Assert.Equal(new Rect(0, 0, 30, 20), Box(b));

        step = 3;
        Render(host);
        Assert.Same(b, host.All<AvRectangle>()[1]);
        Assert.Equal(new Rect(0, 0, 30, 20), Box(b));
    }

    [AvaloniaFact]
    public void A_reference_to_a_sibling_that_leaves_goes_with_it()
    {
        // Avalonia's measure throws for a reference to a control the panel no longer holds.
        var withAnchor = true;
        var host = Show(() => RelativePanel(
            withAnchor ? Rectangle().Size(50, 20).RelativePanel("a").WithKey("a") : null,
            Rectangle().Size(30, 20).RelativePanel("b", rightOf: "a").WithKey("b")).Size(200, 100));
        var b = host.All<AvRectangle>()[1];
        Assert.Equal(new Rect(50, 0, 30, 20), Box(b));

        withAnchor = false;
        Render(host);
        Assert.Same(b, host.All<AvRectangle>().Single());
        Assert.False(b.IsSet(AvRelativePanel.RightOfProperty));
        Assert.Equal(new Rect(0, 0, 30, 20), Box(b));
    }

    [AvaloniaFact]
    public void Keyed_relative_panel_children_keep_their_controls_and_their_references_when_they_move()
    {
        var reversed = false;
        Element A() => Rectangle().Size(50, 20).RelativePanel("a").WithKey("a");
        Element B() => Rectangle().Size(30, 20).RelativePanel("b", rightOf: "a").WithKey("b");
        var host = Show(() => (reversed ? RelativePanel(B(), A()) : RelativePanel(A(), B())).Size(200, 100));
        var (a, b) = (host.All<AvRectangle>()[0], host.All<AvRectangle>()[1]);

        reversed = true;
        Render(host);
        Assert.Equal([b, a], host.All<AvRectangle>());
        Assert.Same(a, AvRelativePanel.GetRightOf(b));
        Assert.Equal((new Rect(0, 0, 50, 20), new Rect(50, 0, 30, 20)), (Box(a), Box(b)));
    }

    [AvaloniaFact]
    public void The_guide_s_profile_card_puts_the_name_and_role_beside_the_avatar()
    {
        var host = Show(() => PanelAndShapeExamples.ProfileCard("Ada", "Engineer").Width(300));
        var avatar = host.All<global::Avalonia.Controls.Shapes.Ellipse>().Single();
        var texts = host.All<TextBlock>();
        var (name, role) = (texts.Single(t => t.Text == "Ada"), texts.Single(t => t.Text == "Engineer"));
        var follow = host.All<Button>().Single();
        Assert.Equal(new Rect(0, 8, 48, 48), Box(avatar));
        Assert.Equal((48.0, 8.0), (Box(name).X, Box(name).Y));
        Assert.Equal((48.0, Box(name).Bottom), (Box(role).X, Box(role).Y));
        Assert.Equal(300.0, Box(follow).Right);
    }

    [AvaloniaFact]
    public void A_uniform_grid_and_a_relative_panel_take_padding_and_a_border_as_Reactor_s_Grid_and_RelativePanel_do()
    {
        var host = Show(() => VStack(
            UniformGrid(Orientation.Horizontal, Rectangle().Height(20), Rectangle().Height(20)).Padding(10).BorderThickness(2)
                .BorderBrush("Gray").Width(124).HorizontalAlignment(HorizontalAlignment.Left),
            RelativePanel(Rectangle().Size(20, 20).RelativePanel("a", alignRightWithPanel: true)).Padding(5).Width(100)
                .HorizontalAlignment(HorizontalAlignment.Left)));
        var rects = host.All<AvRectangle>();
        Point At(Control c) => c.TranslatePoint(default, host.Root)!.Value;
        // The grid's 100 DIPs inside its 2 DIP border and 10 DIP padding, in two cells of 50.
        Assert.Equal((new Point(12, 12), new Point(62, 12), 50.0), (At(rects[0]), At(rects[1]), rects[0].Bounds.Width));
        // The panel sits below the grid's 44 DIPs and VStack's 8 DIP spacing, its child inside its 5 DIP padding.
        Assert.Equal(new Point(100 - 5 - 20, 44 + 8 + 5), At(rects[2]));
    }

    // ── Skipping ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_panel_given_the_same_children_is_skipped_and_a_changed_one_is_not()
    {
        // No children, so a skipped panel counts once and an updated one not at all.
        Element[] children = [];
        var rows = 1;
        var host = Show(() => VStack(
            Canvas(children),
            RelativePanel(children),
            UniformGrid(children) with { Rows = rows }));
        var before = host.Reconciler.DebugElementsSkipped;
        Render(host);
        Assert.Equal(before + 3, host.Reconciler.DebugElementsSkipped);

        rows = 2;
        before = host.Reconciler.DebugElementsSkipped;
        Render(host);
        Assert.Equal(before + 2, host.Reconciler.DebugElementsSkipped);
        Assert.Equal(2, host.All<AvUniformGrid>().Single().Rows);
    }
}
