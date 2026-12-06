using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// WinUI's PointerPoint and PointerPointProperties are classes, Avalonia's structs: Reactor code that checks one for null
/// is a compile error after the migration, so ISOMIG019 says why (#218).
/// </summary>
public class StructNullCheckMigrationTests
{
    const string Usings = """
        using System;
        using Avalonia.Controls;
        using Avalonia.Input;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    static string[] Analyze(string source) => Migrate.Analyze(source).Describe();

    [Fact]
    public void A_conditional_with_a_null_branch_for_a_pointer_point_is_reported()
    {
        // As upstream's minesweeper sample: the conditional is the error (CS0173); the "is null" after it is on a value
        // of no type, so it isn't reported again.
        const string reactor = Usings + """
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).OnPointerPressed((sender, e) =>
                {
                    var fe = sender as Control;
                    var pp = fe is null ? null : e.GetCurrentPoint(fe);
                    if (pp is null) return;
                });
            }
            """;
        var described = Analyze(reactor);
        var d = Assert.Single(described, d => d.StartsWith("ISOMIG019", StringComparison.Ordinal));
        Assert.Equal("ISOMIG019: 'fe is null ? null : e.GetCurrentPoint(fe)' checks for null, but its value is a struct in "
            + "Avalonia ('Avalonia.Input.PointerPoint'), never null: a conditional with a null branch can't hold it (CS0173), "
            + "so the branch and the null check after it can go", d);
    }

    [Fact]
    public void Each_kind_of_null_check_on_a_pointer_point_or_its_properties_is_reported()
    {
        const string reactor = Usings + """
            static class C
            {
                static void Checks(PointerPoint p, PointerPoint q, PointerPointProperties props)
                {
                    if (p is null) return;
                    if (p is not null) { }
                    if (p == null || null != q) return;
                    var left = p?.Properties.IsLeftButtonPressed;
                    var either = p ?? q;
                    if ((props) == null) return;
                }
            }
            """;
        var described = Analyze(reactor).Where(d => d.StartsWith("ISOMIG019", StringComparison.Ordinal)).ToArray();
        Assert.Equal(
        [
            "ISOMIG019: 'p is null' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPoint'), never null: the check can go",
            "ISOMIG019: 'p is not null' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPoint'), never null: the check can go",
            "ISOMIG019: 'p == null' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPoint'), never null: the check can go",
            "ISOMIG019: 'null != q' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPoint'), never null: the check can go",
            "ISOMIG019: 'p?.Properties.IsLeftButtonPressed' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPoint'), never null: '?.' is '.'",
            "ISOMIG019: 'p ?? q' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPoint'), never null: '??' never takes its right side, so it can go",
            "ISOMIG019: '(props) == null' checks for null, but its value is a struct in Avalonia ('Avalonia.Input.PointerPointProperties'), never null: the check can go",
        ], described.Select(d => d.Split(" @ ")[0]).ToArray());
    }

    [Fact]
    public void Null_checks_on_other_values_are_left_alone()
    {
        const string reactor = Usings + """
            static class C
            {
                static void Checks(object o, Control? c, PointerPoint p, int? n, PointerPoint? np)
                {
                    if (o is null || c == null) return;
                    var name = c?.Name ?? "none";
                    var x = n ?? 0;
                    if (np is null || np == null) return;   // a nullable pointer point can be null
                    var pos = p.Position;          // a pointer point used as one
                    var other = c is null ? null : c.Name;
                    PointerPoint? maybe = c is null ? null : p; // target-typed to the nullable struct: it compiles
                }
            }
            """;
        Assert.DoesNotContain(Analyze(reactor), d => d.StartsWith("ISOMIG019", StringComparison.Ordinal));
    }
}
