using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// A fluent chain past a modifier Isotope lacks (#173): nothing after it binds, so the compiler and the bound rules see
/// only the first. Later links are found by name: Reactor's modifiers for the element (Tables/reactor-modifiers.json) that
/// nothing in scope answers.
/// </summary>
public class ChainMigrationTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    static string Message(string member, bool byName) =>
        $"ISOMIG013: 'BorderElement' has no member '{member}' in Isotope" + (byName ? Rules.FoundByName : "");

    [Fact]
    public void Each_missing_modifier_of_a_chain_is_reported()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).Stagger(2).TabIndex(1).Padding(4);
            }
            """;
        // The first by binding, as before; the two after it by name. Padding is Isotope's: nothing for it.
        Assert.Equal([Message("CenterPoint", byName: false), Message("Stagger", byName: true), Message("TabIndex", byName: true)],
            Migrate.Analyze(reactor).Describe());
        // The compiler still sees only the first.
        Assert.Single(Migrate.Errors(reactor));
    }

    [Fact]
    public void A_link_that_is_the_app_s_own_method_or_no_Reactor_modifier_is_not_reported()
    {
        const string reactor = Usings + """
            static class Mine
            {
                public static T Tilt<T>(this T el, double angle) where T : Element => el;
                public static BorderElement Stagger(this BorderElement el, double by) => el;
            }
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).NoSuchThing().PaneTitle("x").Stagger(2).Tilt(3).TabIndex(1);
            }
            """;
        // NoSuchThing is nobody's modifier (it may be an app's method not written yet) and PaneTitle is Reactor's for a
        // NavigationView, not a Border: both the compiler's, once CenterPoint is fixed. Stagger is the app's own (and Reactor's
        // name): in scope, so it isn't reported, and the chain binds again past it (the compiler takes its return type),
        // so TabIndex, Reactor's and nobody's here, is reported as a bound member. Tilt, the app's own too, binds.
        Assert.Equal([Message("CenterPoint", byName: false), Message("TabIndex", byName: false)], Migrate.Analyze(reactor).Describe());
    }

    [Fact]
    public void The_walk_goes_past_what_doesn_t_bind_and_stops_where_Reactor_s_method_gives_another_record()
    {
        // Margin and Padding, Isotope's, don't bind past CenterPoint (several overloads), and nothing reports them: in scope.
        const string past = Usings + """
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).Margin(4).Stagger(2).Padding(2).TabIndex(1);
            }
            """;
        Assert.Equal([Message("CenterPoint", byName: false), Message("Stagger", byName: true), Message("TabIndex", byName: true)],
            Migrate.Analyze(past).Describe());
        // A single generic method (the app's Tilt<T>) binds there, with its constraint as its T: the chain binds again
        // from it, as an Element, and the bound rule reports what follows, once.
        const string binds = Usings + """
            static class Mine
            {
                public static T Tilt<T>(this T el, double angle) where T : Element => el;
            }
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).Tilt(3).Stagger(2);
            }
            """;
        Assert.Equal([Message("CenterPoint", byName: false), "ISOMIG013: 'Element' has no member 'Stagger' in Isotope"], Migrate.Analyze(binds).Describe());
        // The app's own AsCard, overloaded and giving another type than it is called on, binds there too: the chain binds
        // again from it, as what it gives, so nothing after it is reported on the Border.
        const string other = Usings + """
            static class Mine
            {
                public static Element AsCard<T>(this T el, double depth) where T : Element => el;
                public static Element AsCard<T>(this T el, Avalonia.Thickness inset) where T : Element => el;
            }
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).AsCard(2).TabIndex(1);
            }
            """;
        Assert.Equal([Message("CenterPoint", byName: false), "ISOMIG013: 'Element' has no member 'TabIndex' in Isotope"], Migrate.Analyze(other).Describe());
        // Reactor's Semantics gives a SemanticElement, so what follows it isn't on the Border: left to the compiler.
        const string stop = Usings + """
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).Semantics("button").Stagger(2);
            }
            """;
        Assert.Equal([Message("CenterPoint", byName: false), Message("Semantics", byName: true)], Migrate.Analyze(stop).Describe());
    }

    [Fact]
    public void A_record_property_of_a_Reactor_modifier_s_name_does_not_take_the_call()
    {
        // Isotope's TextBoxElement has MaxLength as a property, set in a with expression, not a modifier.
        const string reactor = Usings + """
            static class C
            {
                public static Element Box() => TextBox("x").CenterPoint(45).MaxLength(10);
            }
            """;
        Assert.Equal([
            "ISOMIG013: 'TextBoxElement' has no member 'CenterPoint' in Isotope",
            "ISOMIG013: 'TextBoxElement' has no member 'MaxLength' in Isotope" + Rules.FoundByName,
        ], Migrate.Analyze(reactor).Describe());
    }

    [Fact]
    public void A_renamed_modifier_past_a_missing_one_keeps_its_rename()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Cell() => Border(TextBlock("x")).CenterPoint(45).HAlign(Avalonia.Layout.HorizontalAlignment.Center).Stagger(2);
            }
            """;
        Assert.Equal([
            Message("CenterPoint", byName: false),
            "ISOMIG009: Modifier 'HAlign' is 'HorizontalAlignment' in Isotope",
            Message("Stagger", byName: true),
        ], Migrate.Analyze(reactor).Describe());
        Assert.Contains(".CenterPoint(45).HorizontalAlignment(Avalonia.Layout.HorizontalAlignment.Center).Stagger(2)", Migrate.Fix(reactor));
    }

    [Fact]
    public void A_chain_that_binds_is_unchanged()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Cell(Action tap) => Border(TextBlock("x")).Padding(4).Margin(2).OnTapped((_, _) => tap()).Opacity(0.5);
            }
            """;
        Assert.Empty(Migrate.Analyze(reactor));
        Assert.Empty(Migrate.Errors(reactor));
    }

    [Fact]
    public void The_table_lists_Reactor_s_modifiers()
    {
        var targets = MigrationTables.Default.ReactorModifiers.Targets;
        Assert.Equal(["Element"], targets["OnPointerPressed"]);
        Assert.Contains("NavigationViewElement", targets["PaneTitle"]);
        Assert.Contains("Semantics", MigrationTables.Default.ReactorModifiers.NotChained);
        Assert.DoesNotContain("Padding", MigrationTables.Default.ReactorModifiers.NotChained);
        Assert.DoesNotContain("NoSuchThing", targets.Keys);
    }
}
