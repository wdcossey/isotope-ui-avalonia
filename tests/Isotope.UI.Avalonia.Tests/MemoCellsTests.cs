using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// UseMemoCells, UseMemoCellsByKey and UseMemoCellsByIndex (#233) on Avalonia panels, headless: the hooks are upstream's,
/// vendored (their own tests are upstream's UseMemoCellsTests); these check what reaches the controls. A reused cell keeps
/// its control and only changed cells are built; keyed cells move their controls; the cells at the changed indices
/// UseMemoCellsByIndex is given are built and shown (which cells the panel visits is pinned by upstream's
/// ChildReconcilerStructuralSkipTests); a class component gets the hooks on <c>this</c>.
/// </summary>
public class MemoCellsTests
{
    [AvaloniaFact]
    public void UseMemoCells_builds_only_a_changed_item_and_the_other_cells_keep_their_controls()
    {
        string[] items = ["a", "b", "c", "d"];
        var built = new List<string>();
        var host = new TestHost(() => Component(ctx =>
            VStack(ctx.UseMemoCells(items, (item, i) => { built.Add(item); return TextBlock($"{i}:{item}"); }))));
        Assert.Equal(["a", "b", "c", "d"], built);
        var before = host.All<TextBlock>();

        built.Clear();
        items = ["a", "b", "C", "d"];
        host.Render();

        Assert.Equal(["C"], built);
        Assert.Equal(["0:a", "1:b", "2:C", "3:d"], host.Texts());
        Assert.Equal(before, host.All<TextBlock>());
    }

    [AvaloniaFact]
    public void UseMemoCells_builds_every_cell_again_when_a_dependency_changes()
    {
        string[] items = ["a", "b", "c"];
        var suffix = "!";
        var builds = 0;
        var host = new TestHost(() => Component(ctx =>
            VStack(ctx.UseMemoCells(items, (item, _) => { builds++; return TextBlock(item + suffix); }, suffix))));

        host.Render();
        Assert.Equal(3, builds);

        suffix = "?";
        host.Render();
        Assert.Equal(6, builds);
        Assert.Equal(["a?", "b?", "c?"], host.Texts());
    }

    [AvaloniaFact]
    public void UseMemoCellsByKey_builds_only_an_inserted_item_and_keyed_cells_move_their_controls()
    {
        string[] items = ["a", "b", "c"];
        var built = new List<string>();
        var host = new TestHost(() => Component(ctx =>
            VStack(ctx.UseMemoCellsByKey(items, item => item,
                (item, _) => { built.Add(item); return TextBlock(item).WithKey(item); }))));
        var before = host.All<TextBlock>();

        built.Clear();
        items = ["z", "c", "a", "b"];
        host.Render();

        Assert.Equal(["z"], built);
        Assert.Equal(["z", "c", "a", "b"], host.Texts());
        var after = host.All<TextBlock>();
        Assert.Same(before[0], after[2]);
        Assert.Same(before[1], after[3]);
        Assert.Same(before[2], after[1]);
    }

    [AvaloniaFact]
    public void UseMemoCellsByIndex_builds_only_the_changed_cells_and_the_panel_shows_them()
    {
        int[] prices = [10, 20, 30, 40, 50];
        int[] changed = [];
        var built = new List<int>();
        var host = new TestHost(() => Component(ctx =>
            VStack(ctx.UseMemoCellsByIndex(prices, changed,
                (price, i) => { built.Add(i); return TextBlock($"{i}={price}"); }))));
        var before = host.All<TextBlock>();

        // A tick: the caller knows rows 1 and 3 changed.
        built.Clear();
        prices = [10, 21, 30, 41, 50];
        changed = [1, 3];
        host.Render();

        Assert.Equal([1, 3], built);
        Assert.Equal(["0=10", "1=21", "2=30", "3=41", "4=50"], host.Texts());
        Assert.Equal(before, host.All<TextBlock>());

        // Another tick on a different row, from the cells the last one left.
        built.Clear();
        prices = [12, 21, 30, 41, 50];
        changed = [0];
        host.Render();

        Assert.Equal([0], built);
        Assert.Equal(["0=12", "1=21", "2=30", "3=41", "4=50"], host.Texts());
    }

    [AvaloniaFact]
    public void UseMemoCellsByIndex_follows_a_change_of_count()
    {
        int[] prices = [10, 20];
        int[] changed = [];
        var host = new TestHost(() => Component(ctx =>
            VStack(ctx.UseMemoCellsByIndex(prices, changed, (price, i) => TextBlock($"{i}={price}")))));

        prices = [10, 20, 30];
        changed = [2];
        host.Render();
        Assert.Equal(["0=10", "1=20", "2=30"], host.Texts());

        prices = [11];
        changed = [0];
        host.Render();
        Assert.Equal(["0=11"], host.Texts());
    }

    private sealed record RowsProps(string[] Items);

    private sealed class Rows : Component<RowsProps>
    {
        public static int Builds;

        public override Element Render() =>
            VStack(this.UseMemoCells(Props.Items, (item, _) => { Builds++; return TextBlock(item); }));
    }

    [AvaloniaFact]
    public void A_class_component_memoizes_its_cells_with_this_UseMemoCells()
    {
        string[] items = ["a", "b"];
        Rows.Builds = 0;
        var host = new TestHost(() => VStack(new ComponentElement<RowsProps>(typeof(Rows), new RowsProps(items))));
        Assert.Equal(2, Rows.Builds);

        items = ["a", "B"];
        host.Render();
        Assert.Equal(3, Rows.Builds);
        Assert.Equal(["a", "B"], host.Texts());
    }
}
