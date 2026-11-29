using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Isotope.UI.Layout;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// #133: a child whose content can't get narrower is measured once, unconstrained, and keeps that measure while Yoga
/// offers it at least its size. A wrapped row used to measure each child three times a pass (unconstrained, at most the
/// panel's width, exactly its own width), all of them again on any change, and a child left measured at exactly its own
/// width reported the same clamped size when its content grew, so the panel never re-laid it out.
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

    [AvaloniaFact]
    public void A_wrapped_row_measures_each_child_once_and_a_change_only_that_child()
    {
        var leaves = Leaves(30);
        var panel = new FlexPanel { Wrap = FlexWrap.Wrap };
        panel.Children.AddRange(leaves);
        Host(panel);
        Assert.All(leaves, l => Assert.Equal([Size.Infinity], l.Constraints));
        Assert.Equal(new Rect(0, 20, 40, 20), leaves[10].Bounds); // 10 to a row of 400

        foreach (var l in leaves) l.Constraints.Clear();
        leaves[15].Want = new Size(60, 30);
        leaves[15].InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([Size.Infinity], leaves[15].Constraints);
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
    public void A_child_Yoga_sizes_without_asking_keeps_its_unconstrained_measure()
    {
        // A basis on the main axis and a stretch on the cross axis: Yoga needs no measure, and the final sweep, which
        // measures what Yoga didn't, answers from the child's size too.
        var leaf = new Leaf();
        FlexPanel.SetBasis(leaf, 40);
        var row = new FlexPanel { Height = 50, AlignItems = FlexAlign.Stretch, Children = { leaf } };
        Host(row);
        Assert.Equal([Size.Infinity], leaf.Constraints);
        Assert.Equal(new Size(40, 50), leaf.Bounds.Size);
    }

    [AvaloniaFact]
    public void A_nested_FlexPanel_grown_by_its_outer_grows_its_child_to_the_grown_size()
    {
        // The leaf answers from its unconstrained measure inside the nested panel; grown to the column's 300, the
        // nested panel's growing leaf fills it. (The nested panel itself, whose size depends on the outer's Yoga mode,
        // #9, is measured as before: no test here tells the two apart, as the arrange lays it out again.)
        var inner = new Leaf();
        FlexPanel.SetGrow(inner, 1);
        var nested = new FlexPanel { Direction = FlexDirection.Column, Children = { inner } };
        FlexPanel.SetGrow(nested, 1);
        var column = new FlexPanel { Direction = FlexDirection.Column, Height = 300, Children = { nested } };
        Host(column);
        Assert.Equal(300, nested.Bounds.Height);
        Assert.Equal(300, inner.Bounds.Height);
        Assert.Equal([Size.Infinity], inner.Constraints);
    }

    [AvaloniaFact]
    public void A_child_with_a_margin_keeps_it()
    {
        var leaves = Leaves(3);
        foreach (var l in leaves) l.Margin = new Thickness(5, 3);
        var panel = new FlexPanel { Wrap = FlexWrap.Wrap, Width = 110, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.AddRange(leaves);
        Host(panel);
        Assert.All(leaves, l => Assert.Equal([Size.Infinity], l.Constraints));
        Assert.Equal(new Rect(5, 3, 40, 20), leaves[0].Bounds);
        Assert.Equal(new Rect(55, 3, 40, 20), leaves[1].Bounds);
        Assert.Equal(new Rect(5, 29, 40, 20), leaves[2].Bounds); // 50 each: two to a line of 110
    }
}
