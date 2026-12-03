using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI;
using Isotope.UI.Core;
using Vendor.Controls.Isotope;
using Xunit;
using static Isotope.UI.Factories;
using static Vendor.Controls.Isotope.VendorFactories;
using PivotControl = Vendor.Controls.Pivot;

namespace Vendor.Controls.Tests;

/// <summary>
/// The vendor's pivot (#281): an items control whose record declares only its members, with the containers and the
/// selection generated through Isotope's items helper, as Isotope's TabControl has them.
/// </summary>
public sealed class PivotTests
{
    private static PivotPage[] Pages(params string[] headers) => [.. headers.Select(h => new PivotPage(h, TextBlock(h)))];

    [AvaloniaFact]
    public void Pages_update_in_place_and_a_component_in_one_keeps_its_state()
    {
        Action? bump = null;
        var cleanups = 0;
        var counter = Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = () => setN(n + 1);
            ctx.UseEffect(() => () => cleanups++, Array.Empty<object>());
            return TextBlock("count " + n);
        });
        Action<string>? rename = null;
        using var m = new Mounted(ctx =>
        {
            var (header, setHeader) = ctx.UseState("First");
            rename = setHeader;
            return Pivot([new(header, counter), new("Second", TextBlock("two"))]);
        });
        var pivot = m.One<PivotControl>();
        var items = pivot.Items.Cast<PivotItem>().ToList();

        bump!();
        Mounted.Pump();
        rename!("One");
        Mounted.Pump();
        Assert.Equal(items, pivot.Items.Cast<PivotItem>());
        Assert.Equal("One", items[0].Header);
        Assert.Contains(m.All<TextBlock>(), t => t.Text == "count 1");
        Assert.Equal(0, cleanups);
    }

    [AvaloniaFact]
    public void The_users_page_is_reported_once_and_the_states_isnt_reported()
    {
        var reported = new List<int>();
        Action<int>? select = null;
        using var m = new Mounted(ctx =>
        {
            var (index, setIndex) = ctx.UseState(1);
            select = setIndex;
            return Pivot(Pages("A", "B", "C"), index, i => { reported.Add(i); setIndex(i); });
        });
        var pivot = m.One<PivotControl>();
        Assert.Equal(1, pivot.SelectedIndex);

        select!(2); // the state's
        Mounted.Pump();
        Assert.Equal(2, pivot.SelectedIndex);
        Assert.Empty(reported);

        pivot.SelectedIndex = 0; // the user's
        Mounted.Pump();
        Assert.Equal([0], reported);
        Assert.Equal(0, pivot.SelectedIndex);
    }

    [AvaloniaFact]
    public void Closing_a_page_keeps_the_selection_near_it()
    {
        // The pages match by position, so closing one while the last is selected takes the selected container: the
        // pivot, always selected, would select the first page.
        var reported = new List<int>();
        Action<string[]>? setHeaders = null;
        using var m = new Mounted(ctx =>
        {
            var (headers, set) = ctx.UseState<string[]>(["A", "B", "C"]);
            setHeaders = set;
            return Pivot(Pages(headers), onSelectedIndexChanged: reported.Add);
        });
        var pivot = m.One<PivotControl>();
        pivot.SelectedIndex = 2;
        reported.Clear();

        setHeaders!(["B", "C"]);
        Mounted.Pump();
        Assert.Equal(1, pivot.SelectedIndex);
        Assert.Equal("C", (pivot.SelectedItem as PivotItem)?.Header);
        Assert.Equal("C", (pivot.SelectedContent as TextBlock)?.Text);
        Assert.Equal([1], reported);
    }
}
