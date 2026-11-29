using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Isotope.UI.Layout;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// #133: for a child whose content can't get narrower, the size its last measure gave answers an offer it holds for: an
/// offer at the bound it was measured at; an exact offer at its size, or up to a pixel above it (Yoga's rounding), when
/// that size stayed below the bound; an open axis when it was measured open, or when the other axis is exact and the
/// size stayed below the bound. Anything else is measured again. A wrapped row
/// used to measure each child three times a pass (unconstrained, at most the panel's width, exactly its own width), all
/// of them again on any change, and a child left measured at exactly its own width reported the same clamped size when
/// its content grew, so the panel never re-laid it out.
/// </summary>
public sealed class FlexPanelMeasureTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Host(Control content, double width = 400, double height = 400)
    {
        var w = new Window { Width = width, Height = height, Content = content, SizeToContent = SizeToContent.Manual };
        _windows.Add(w);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    /// <summary>A fixed-size control that records each constraint it is measured at.</summary>
    private sealed class Leaf : Control
    {
        public readonly List<Size> Constraints = new();
        public Size Want = new(40, 20);

        protected override Size MeasureOverride(Size availableSize)
        {
            Constraints.Add(availableSize);
            return Want;
        }
    }

    private static Leaf[] Leaves(int n) => Enumerable.Range(0, n).Select(_ => new Leaf()).ToArray();

    private static readonly Size Row400 = new(400, 400); // the window's 400 by 400, at most

    /// <summary>Takes a finite space whole and reports 0 unconstrained, as a chart or a drawing surface may.</summary>
    private sealed class Fill : Control
    {
        protected override Size MeasureOverride(Size availableSize) => new(
            double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
    }

    [AvaloniaFact]
    public void A_wrapped_row_measures_each_child_twice_and_a_change_only_that_child()
    {
        var leaves = Leaves(30);
        var panel = new FlexPanel { Wrap = FlexWrap.Wrap };
        panel.Children.AddRange(leaves);
        Host(panel);
        // Unconstrained (the probe), then at most the row (Yoga's basis); exactly its own width reuses that.
        Assert.All(leaves, l => Assert.Equal([Size.Infinity, Row400], l.Constraints));
        Assert.Equal(new Rect(0, 20, 40, 20), leaves[10].Bounds); // 10 to a row of 400

        foreach (var l in leaves) l.Constraints.Clear();
        leaves[15].Want = new Size(60, 30);
        leaves[15].InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        // Avalonia's own re-measure, at the row; its size changed, so the panel measures it unconstrained and at the row.
        Assert.Equal([Row400, Size.Infinity, Row400], leaves[15].Constraints);
        Assert.All(leaves.Where(l => l != leaves[15]), l => Assert.Empty(l.Constraints));
        Assert.Equal(new Size(60, 30), leaves[15].Bounds.Size);
        Assert.Equal(leaves[15].Bounds.Right, leaves[16].Bounds.X);
    }

    [AvaloniaFact]
    public void A_growing_text_in_a_wrapped_row_widens_its_slot_and_moves_what_follows()
    {
        var texts = Enumerable.Range(0, 5).Select(i => new TextBlock { Text = "item " + i }).ToArray();
        var panel = new FlexPanel { Wrap = FlexWrap.Wrap, ColumnGap = 4 };
        panel.Children.AddRange(texts);
        Host(panel);
        var before = texts[2].Bounds.Width;

        texts[2].Text = "item 2, now a good deal longer";
        Dispatcher.UIThread.RunJobs();
        Assert.True(texts[2].Bounds.Width > 2 * before, $"{before} -> {texts[2].Bounds.Width}");
        Assert.Equal(texts[2].DesiredSize.Width, texts[2].Bounds.Width);
        Assert.Equal(texts[2].Bounds.Right + 4, texts[3].Bounds.X);
    }

    [AvaloniaFact]
    public void A_growing_text_that_no_longer_fits_its_line_moves_to_the_next()
    {
        var texts = Enumerable.Range(0, 3).Select(i => new TextBlock { Text = "item " + i }).ToArray();
        var panel = new FlexPanel { Wrap = FlexWrap.Wrap, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.AddRange(texts);
        Host(panel);
        Assert.Equal(0, texts[2].Bounds.Y);

        texts[2].Text = "item 2, longer than the line has room for";
        Dispatcher.UIThread.RunJobs();
        Assert.True(texts[2].Bounds.Y > 0, "still on the first line");
        Assert.Equal(0, texts[2].Bounds.X);
    }

    [AvaloniaFact]
    public void A_child_given_less_than_its_size_is_measured_at_that_size()
    {
        // A basis below its width (the main axis), and a stretch to a line shorter than its height (the cross axis).
        var squeezed = new Leaf();
        FlexPanel.SetBasis(squeezed, 20);
        var row = new FlexPanel { Children = { squeezed } };
        var stretched = new Leaf();
        var line = new FlexPanel { Height = 10, AlignItems = FlexAlign.Stretch, Children = { stretched } };
        Host(new StackPanel { Children = { row, line } });
        Assert.Equal(20, squeezed.Constraints[^1].Width);
        Assert.Equal(20, squeezed.Bounds.Width);
        Assert.Equal(10, stretched.Constraints[^1].Height);
        Assert.Equal(10, stretched.Bounds.Height);
    }

    [AvaloniaFact]
    public void A_control_that_fills_what_it_is_offered_still_gets_the_space()
    {
        // It reports 0 unconstrained (the probe) and the whole offer when bounded: an unconstrained size says nothing
        // of a bounded offer, so Yoga's "at most the row" is measured, and it takes the row.
        var fill = new Fill();
        var row = new FlexPanel { Height = 100, AlignItems = FlexAlign.Center, Children = { fill } };
        Host(row);
        Assert.Equal(new Size(400, 100), fill.Bounds.Size);
        var wrapped = new Fill();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, Height = 100, AlignItems = FlexAlign.Center, Children = { wrapped } };
        Host(tiles);
        Assert.Equal(new Size(400, 100), wrapped.Bounds.Size);
    }

    /// <summary>Takes half of a bounded width, and 100 unconstrained.</summary>
    private sealed class Half : Control
    {
        protected override Size MeasureOverride(Size availableSize) =>
            new(double.IsInfinity(availableSize.Width) ? 100 : availableSize.Width / 2, 20);
    }

    [AvaloniaFact]
    public void A_control_that_grows_with_its_offer_follows_a_wider_one()
    {
        // At most 400 it takes 200: widened to 800, it takes 400, as an offer above the one measured is measured again.
        var half = new Half();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, AlignItems = FlexAlign.Center, Children = { half } };
        var window = Host(tiles);
        Assert.Equal(200, half.Bounds.Width);
        window.Width = 800;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(400, half.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_control_that_takes_a_share_of_its_offer_follows_a_narrower_one()
    {
        // At most 400 it takes 200; narrowed to 300, an offer between its size and its bound, it takes 150.
        var half = new Half();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, AlignItems = FlexAlign.Center, Children = { half } };
        var window = Host(tiles);
        Assert.Equal(200, half.Bounds.Width);
        window.Width = 300;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(150, half.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_control_that_takes_a_share_of_its_offer_follows_an_offer_equal_to_its_old_size()
    {
        // At most 400 it takes 200; with the row at 200, Yoga's "at most 200" equals its old size but isn't "exactly
        // 200": measured, it takes 100.
        var half = new Half();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, AlignItems = FlexAlign.Center, Children = { half } };
        var window = Host(tiles);
        Assert.Equal(200, half.Bounds.Width);
        window.Width = 200;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(100, half.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_control_shrunk_a_pixel_below_its_size_is_measured_at_its_slot()
    {
        // At most 400 it takes 200 beside a 200-wide leaf. The leaf grows to 201, so the row shrinks it to exactly 199:
        // within the pixel step Yoga's rounding is allowed, but below its size, so it is measured at the slot, not left
        // measured at 400 and arranged in less than it asked for.
        var half = new Half();
        var leaf = new Leaf { Want = new Size(200, 20) };
        var row = new FlexPanel { AlignItems = FlexAlign.Center, Children = { half, leaf } };
        Host(row);
        Assert.Equal(200, half.Bounds.Width);
        leaf.Want = new Size(201, 20);
        leaf.InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(199, half.Bounds.Width);
        Assert.Equal(199, LayoutInformation.GetPreviousMeasureConstraint(half)!.Value.Width);
    }

    [AvaloniaFact]
    public void A_control_that_takes_a_share_of_its_offer_follows_an_open_width()
    {
        // At most 400 it takes 200; once the row's width is left open (its grid column goes from 400 to Auto), Yoga
        // offers an open width, which a bounded measure doesn't answer: measured unconstrained, it takes 100.
        var half = new Half();
        var row = new FlexPanel { AlignItems = FlexAlign.Center, Children = { half } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("400"), HorizontalAlignment = HorizontalAlignment.Left, Children = { row } };
        Host(grid, width: 600);
        Assert.Equal(200, half.Bounds.Width);
        grid.ColumnDefinitions[0].Width = GridLength.Auto;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(100, half.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_text_wider_than_the_row_has_its_min_content_measured_again()
    {
        // Its measure at the row is clamped to the row, so it can't show the text growing: a later layout (a sibling's
        // change) measures it unconstrained again, and its slot follows the longer text.
        var text = new TextBlock { Text = new string('w', 60) };
        var sibling = new Leaf();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, Children = { text, sibling } };
        Host(tiles);
        var before = text.Bounds.Width;
        Assert.True(before > 400, before.ToString());
        text.Text = new string('w', 90);
        Dispatcher.UIThread.RunJobs();
        sibling.Want = new Size(50, 20);
        sibling.InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.True(text.Bounds.Width > before * 1.4, $"{before} -> {text.Bounds.Width}");
    }

    /// <summary>Reports 0 unconstrained and at most 300 when bounded.</summary>
    private sealed class Capped : Control
    {
        protected override Size MeasureOverride(Size availableSize) =>
            new(double.IsInfinity(availableSize.Width) ? 0 : Math.Min(availableSize.Width, 300), 20);
    }

    [AvaloniaFact]
    public void A_min_content_comes_from_an_unconstrained_measure_on_every_pass()
    {
        // Its min-content is 0 (unconstrained), so a row narrower than its bounded 300 shrinks it, on a later pass as on
        // the first: the probe doesn't take the 300 a bounded measure gave.
        var capped = new Capped();
        var row = new FlexPanel { Width = 400, HorizontalAlignment = HorizontalAlignment.Left, Children = { capped, new Leaf { Want = new Size(200, 20) } } };
        Host(row, width: 600);
        Assert.Equal(200, capped.Bounds.Width); // the leaf can't go below its 200, so the capped control takes the other 200
        row.InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(200, capped.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_control_that_filled_its_offer_follows_a_wider_one()
    {
        // Its size filled the row, so it can't answer another offer: widened, it is measured again and takes the width.
        var fill = new Fill();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, Height = 100, AlignItems = FlexAlign.Center, Children = { fill } };
        var window = Host(tiles);
        Assert.Equal(400, fill.Bounds.Width);
        window.Width = 600;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(600, fill.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_row_narrower_than_a_child_measures_it_at_the_narrower_width()
    {
        var leaf = new Leaf();
        var tiles = new FlexPanel { Wrap = FlexWrap.Wrap, Width = 400, HorizontalAlignment = HorizontalAlignment.Left, Children = { leaf } };
        Host(tiles);
        tiles.Width = 30;
        Dispatcher.UIThread.RunJobs();
        // Offered the narrower row, not answered from its 40 at 400; its min-content is 40, so it overflows at 40, as
        // CSS has it (and main's panel did).
        Assert.Contains(leaf.Constraints, c => c.Width == 30);
        Assert.Equal(40, leaf.Bounds.Width);
    }

    [AvaloniaFact]
    public void A_later_pass_reuses_what_the_final_sweep_measured()
    {
        // A basis on the main axis and a stretch on the cross axis: Yoga needs no measure, so the final sweep measures
        // the child at its slot. Laid out again, the probe and the sweep reuse that measure: no new one.
        var leaf = new Leaf();
        FlexPanel.SetBasis(leaf, 60);
        var row = new FlexPanel { Height = 50, AlignItems = FlexAlign.Stretch, Children = { leaf } };
        Host(row);
        Assert.Equal(new Size(60, 50), leaf.Bounds.Size);
        var count = leaf.Constraints.Count;
        row.InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(count, leaf.Constraints.Count);
        // Stretched shorter or taller, the slot is neither the bound it was measured at nor its size: measured again (a
        // control can take a share of what it is offered).
        row.Height = 30;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(60, 30), leaf.Bounds.Size);
        Assert.Equal(new Size(60, 30), leaf.Constraints[^1]);
        row.Height = 70;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(60, 70), leaf.Bounds.Size);
        Assert.Equal(new Size(60, 70), leaf.Constraints[^1]);
        // A slot of exactly its size, below the 60 by 70 it was measured at: the final sweep reuses that measure.
        count = leaf.Constraints.Count;
        FlexPanel.SetBasis(leaf, 40);
        row.Height = 20;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(40, 20), leaf.Bounds.Size);
        Assert.Equal(count, leaf.Constraints.Count);
    }

    [AvaloniaFact]
    public void A_nested_FlexPanel_grown_by_its_outer_grows_its_child_to_the_grown_size()
    {
        // The leaf reuses its measures inside the nested panel; grown to the column's 300, the nested panel's growing
        // leaf fills it. (The nested panel itself, whose size depends on the outer's Yoga mode,
        // #9, is measured as before: no test here tells the two apart, as the arrange lays it out again.)
        var inner = new Leaf();
        FlexPanel.SetGrow(inner, 1);
        var nested = new FlexPanel { Direction = FlexDirection.Column, Children = { inner } };
        FlexPanel.SetGrow(nested, 1);
        var column = new FlexPanel { Direction = FlexDirection.Column, Height = 300, Children = { nested } };
        Host(column);
        Assert.Equal(300, nested.Bounds.Height);
        Assert.Equal(300, inner.Bounds.Height);
    }

    [AvaloniaFact]
    public void A_child_with_a_margin_keeps_it()
    {
        var leaves = Leaves(3);
        foreach (var l in leaves) l.Margin = new Thickness(5, 3);
        var panel = new FlexPanel { Wrap = FlexWrap.Wrap, Width = 110, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.AddRange(leaves);
        Host(panel);
        Assert.All(leaves, l => Assert.Equal(2, l.Constraints.Count));
        Assert.Equal(new Rect(5, 3, 40, 20), leaves[0].Bounds);
        Assert.Equal(new Rect(55, 3, 40, 20), leaves[1].Bounds);
        Assert.Equal(new Rect(5, 29, 40, 20), leaves[2].Bounds); // 50 each: two to a line of 110
    }
}
