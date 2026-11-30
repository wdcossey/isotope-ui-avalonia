using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// The migration of Reactor's icons (#91): Icon and its path, font, bitmap and image data keep Reactor's names and build
/// as they are. WinUI's symbols aren't in Isotope: Symbol (ISOMIG005) and SymbolIcon (ISOMIG011) are reported with what
/// to use instead, except where the glyph is exact: SymbolIcon of a known symbol's name, of Symbol's member or of a glyph
/// becomes a FontIcon of the glyph WinUI draws (ISOMIG017, #158).
/// </summary>
public class IconMigrationTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    [Fact]
    public void Reactor_s_icons_keep_their_names_and_build()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element[] Render(Action save, bool copied) =>
                [
                    Icon(PathIcon("M 0,0 L 24,0 L 12,20 Z")),
                    Icon(FontIcon("\uE790")),
                    Button(Icon(FontIcon(copied ? "\uE790" : "B", fontSize: 16)), save),
                    Icon(new FontIconData("A", "Consolas", 12)),
                    Icon(BitmapIcon(new Uri("avares://App/Assets/logo.png"), showAsMonochrome: false)),
                    Icon(ImageIcon(new Uri("avares://App/Assets/photo.png"))),
                    new IconElement(new PathIconData("M 0,0 L 1,1 Z")),
                ];

                public static IconData Pick(bool path) => path ? PathIcon("M 0,0 L 1,1 Z") : new ImageIconData(new Uri("avares://App/a.png"));
            }
            """;
        Assert.Empty(Migrate.Analyze(reactor));
        Assert.Empty(Migrate.Errors(reactor));
    }

    [Fact]
    public void Symbol_and_SymbolIcon_are_reported_with_what_to_use_instead()
    {
        const string reactor = Usings + """
            using Microsoft.UI.Xaml.Controls;

            static class C
            {
                public static Element Render() => Icon(Symbol.Home);

                public static IconData Add(string name) => SymbolIcon(name);

                public static object Native() => new Microsoft.UI.Xaml.Controls.SymbolIcon();

                public static Element ByName() => Icon("Home");
            }
            """;
        var left = Migrate.Analyze(Migrate.Fix(reactor)).Describe();
        // One note for the three that build no icon data: the Segoe glyph on Windows, or the app's own shape, and the guide's
        // section. SymbolIcon's says what the migration rewrites, and gives IconData, as SymbolIcon did.
        const string Note = "WinUI's symbols are glyphs of Windows' Segoe fonts, which Isotope doesn't ship: on Windows use " +
            "Icon(FontIcon(glyph, \"Segoe Fluent Icons\")) with the symbol's code point, elsewhere the app's own Icon(PathIcon(...)) " +
            "(\"WinUI symbols\" in docs/guide/writing-components.md).";
        Assert.Contains("ISOMIG005: 'Microsoft.UI.Xaml.Controls.Symbol' has no Avalonia counterpart: " + Note, left);
        Assert.Contains("ISOMIG011: 'SymbolIcon' is a WinUI control with no Isotope counterpart: WinUI's symbols are glyphs of " +
            "Windows' Segoe fonts, which Isotope doesn't ship: a string literal naming a symbol, or a glyph, is rewritten as " +
            "FontIcon(glyph) (ISOMIG017); otherwise use FontIcon(glyph) with the symbol's code point, whose default font is " +
            "WinUI's (Windows only), or the app's own PathIcon(...) (\"WinUI symbols\" in docs/guide/writing-components.md).", left);
        Assert.Contains("ISOMIG005: 'Microsoft.UI.Xaml.Controls.SymbolIcon' has no Avalonia counterpart: " + Note, left);
        Assert.Contains("ISOMIG010: Factory 'Icon(string symbol)' is gone in Isotope: " + Note, left);
        Assert.DoesNotContain(left, d => d.StartsWith("ISOMIG012", StringComparison.Ordinal) || d.StartsWith("ISOMIG016", StringComparison.Ordinal));
    }

    [Fact]
    public void SymbolIcon_of_a_symbol_or_a_glyph_becomes_the_glyph_WinUI_draws()
    {
        // #158: Reactor's SymbolIcon(symbol) is IconData that upstream draws as an item's icon string: a known symbol's name
        // (matched as Enum.TryParse(..., ignoreCase: true) reads it) is the glyph WinUI's SymbolIcon draws, and any other
        // string is drawn as a glyph in the same fonts. Where it is given as IconData: a command's icon, Icon(...), a
        // record's member, a return; named, with Symbol's member (plain or in full), a glyph escaped or raw, and through
        // Factories. The rewrite comes once Reactor's types are Isotope's, so the factory's short name binds.
        var reactor = """
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using Microsoft.UI.Xaml.Controls;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                public static Command Save(Action save) => new Command { Label = "Save", Execute = save, Icon = SymbolIcon("Save") };
                public static Element Home() => Icon(SymbolIcon("home"));
                public static IconData Named() => SymbolIcon(symbol: " Add ");
                public static IconData Enum() => SymbolIcon(Symbol.Delete);
                public static IconData Qualified() => SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Edit);
                public static IconData Escaped() => SymbolIcon("\uE8C6");
                public static IconData Raw() => SymbolIcon("RAW");
                public static IconData Receiver() => Factories.SymbolIcon(@"Pin");
                public static AppBarButtonData Bar(Action cut) => AppBarButton("Cut", cut) with { IconElement = SymbolIcon("Cut") };
            }
            """.Replace("RAW", "\uE8DD");
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Icon = FontIcon(\"\\uE74E\") };", fixedText);
        Assert.Contains("Icon(FontIcon(\"\\uE80F\"))", fixedText);
        Assert.Contains("Named() => FontIcon(\"\\uE710\")", fixedText);
        Assert.Contains("Enum() => FontIcon(\"\\uE74D\")", fixedText);
        Assert.Contains("Qualified() => FontIcon(\"\\uE70F\")", fixedText);
        Assert.Contains("Escaped() => FontIcon(\"\\uE8C6\")", fixedText);
        Assert.Contains("Raw() => FontIcon(\"\\uE8DD\")", fixedText);
        Assert.Contains("Receiver() => Factories.FontIcon(\"\\uE718\")", fixedText);
        Assert.Contains("CommandBarButton(\"Cut\", cut) with { Icon = FontIcon(\"\\uE8C6\") }", fixedText);
        Assert.DoesNotContain("\uE8DD", fixedText);
        Assert.DoesNotContain("Symbol", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void A_SymbolIcon_rewrite_says_what_it_writes()
    {
        const string source = Usings + """
            static class C
            {
                public static IconData Add() => SymbolIcon("Add");
                public static IconData Glyph() => Factories.SymbolIcon("GLYPH");
            }
            """;
        Assert.Equal(
            [
                "ISOMIG017: Icon SymbolIcon(\"Add\") names WinUI's Add symbol, a glyph of Windows' Segoe icon fonts: it is FontIcon(\"\\uE710\") in Isotope",
                "ISOMIG017: Icon Factories.SymbolIcon(\"\\uE710\") is a glyph of Windows' Segoe icon fonts: it is FontIcon(\"\\uE710\") in Isotope",
            ],
            Migrate.Analyze(source.Replace("GLYPH", "\uE710")).Describe());
    }

    [Fact]
    public void Without_the_factories_imported_SymbolIcon_is_written_with_FontIcon_s_full_name()
    {
        // Isotope's factories imported but a FontIcon of the class's own in scope: FontIcon alone wouldn't be the factory.
        const string source = Usings + """
            static class C
            {
                static string FontIcon(string glyph) => glyph;
                public static IconData Add() => SymbolIcon("Add");
            }
            """;
        var fixedText = Migrate.Fix(source);
        Assert.Contains("Add() => global::Isotope.UI.Factories.FontIcon(\"\\uE710\");", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
    }

    [Fact]
    public void Other_SymbolIcon_calls_stay_a_hand_fix()
    {
        // Only a literal whose glyph is exact, or Symbol's member in its own case, is rewritten: an unknown name, a number,
        // other text, an empty string, a glyph with white space, a variable, a constant, a choice of two, a member in the
        // wrong case, of another type or of the app's own Symbol, and a call with two arguments stay ISOMIG011's.
        const string source = Usings + """
            enum Mine { Add }

            static class C
            {
                const string Plus = "Add";

                public static IconData Unknown() => SymbolIcon("NotASymbol");
                public static IconData Number() => SymbolIcon("57609");
                public static IconData Letter() => SymbolIcon("B");
                public static IconData Empty() => SymbolIcon("");
                public static IconData Spaced() => SymbolIcon(" \uE710");
                public static IconData Variable(string name) => SymbolIcon(name);
                public static IconData Constant() => SymbolIcon(Plus);
                public static IconData Choice(bool on) => SymbolIcon(on ? "Add" : "Remove");
                public static IconData Case() => SymbolIcon(Symbol.add);
                public static IconData Other() => SymbolIcon(Mine.Add);
                public static IconData Two() => SymbolIcon("Add", "Segoe");
                public static IconData Parameter() => SymbolIcon(glyph: "Add");
            }

            static class D
            {
                enum Symbol { Add }

                public static IconData Own() => SymbolIcon(Symbol.Add);
            }
            """;
        var found = Migrate.Analyze(source).Select(d => d.Id).Where(id => id is "ISOMIG011" or "ISOMIG017").ToList();
        Assert.Equal(Enumerable.Repeat("ISOMIG011", 13), found);
        Assert.Equal(source, Migrate.Fix(source));
    }

    [Fact]
    public void SymbolIcon_is_rewritten_only_where_it_is_given_as_IconData()
    {
        // Reactor's SymbolIcon gives SymbolIconData, so a FontIcon fits only where the code says IconData goes: an assigned
        // member, field or local, an argument (where every overload takes IconData), a declared variable or property, a
        // method's, local function's, property's or indexer's return. Anywhere else it could be used as SymbolIconData (its
        // Symbol read or set, its type named, a var local, a lambda, a choice, a collection, a pattern, an overload taking
        // another type), or it isn't a value at all (a setter's body), so it stays ISOMIG011's.
        const string source = Usings + """
            sealed class Holder
            {
                public IconData? Icon { get; set; }
                public IconData? Field;
                public IconData this[int i] => SymbolIcon("Add");
            }

            static class C
            {
                public static IconData Arrow() => SymbolIcon("Add");
                public static IconData? Nullable() { return SymbolIcon("Add"); }
                public static IconData Getter { get => SymbolIcon("Add"); }
                public static IconData Body { get { return SymbolIcon("Add"); } }
                public static IconData Initialized { get; } = SymbolIcon("Add");
                public static Element Argument() => Icon(data: SymbolIcon("Add"));
                public static Holder Member() => new Holder { Icon = SymbolIcon("Add") };

                public static IconData Locals(Holder holder)
                {
                    IconData declared = SymbolIcon("Add");
                    holder.Field = SymbolIcon("Add");
                    declared = SymbolIcon("Add");
                    IconData Local() => SymbolIcon("Add");
                    return Local();
                }

                public static string Read() => SymbolIcon("Pin").Symbol;
                public static string? Conditional() => SymbolIcon("Pin")?.Symbol;
                public static object With() => (SymbolIcon("Pin")) with { Symbol = "Save" };
                public static SymbolIconData Typed() => SymbolIcon("Pin");
                public static object Cast() => (SymbolIconData)SymbolIcon("Pin");
                public static object? As() => SymbolIcon("Pin") as SymbolIconData;
                public static bool Pattern() => SymbolIcon("Pin") is { Symbol: "Pin" };
                public static Func<IconData> Lambda() => () => SymbolIcon("Pin");
                public static IconData Choice(bool on) => on ? SymbolIcon("Pin") : PathIcon("M 0,0 Z");
                public static IconData[] Collection() => [SymbolIcon("Pin")];
                public static IconData? Setter { get => null; set => SymbolIcon("Pin"); }
                static void M(object value) { }
                static void M(IconData value) { }
                public static void Overloads() => M(SymbolIcon("Pin"));

                public static IconData Var()
                {
                    var icon = SymbolIcon("Pin");
                    return icon;
                }

                public static IconData BlockLambda()
                {
                    Func<SymbolIconData> make = () => { return SymbolIcon("Pin"); };
                    return PathIcon("M 0,0 Z");
                }
            }
            """;
        var found = Migrate.Analyze(source).Where(d => d.Id is "ISOMIG011" or "ISOMIG017")
            .Select(d => d.Id + " " + d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan)).ToList();
        Assert.Equal([.. Enumerable.Repeat("ISOMIG017 SymbolIcon(\"Add\")", 12), .. Enumerable.Repeat("ISOMIG011 SymbolIcon", 14)], found);
        var fixedText = Migrate.Fix(source);
        Assert.Equal(12, fixedText.Split("FontIcon(\"\\uE710\")").Length - 1);
        Assert.DoesNotContain("SymbolIcon(\"Add\")", fixedText);
    }

    [Fact]
    public void Reactor_s_factories_imported_only_in_generated_code_get_FontIcon_s_full_name()
    {
        // A csproj's <Using Include="Microsoft.UI.Reactor.Factories" Static="true" /> is a generated file, which the
        // migration doesn't fix (ISOMIG001 skips generated code), so FontIcon alone wouldn't bind after the fixes.
        const string generated = """
            // <auto-generated/>
            global using static Microsoft.UI.Reactor.Factories;
            """;
        const string source = """
            using Isotope.UI.Core;

            static class C
            {
                public static IconData Add() => SymbolIcon("Add");
            }
            """;
        var fixedText = Migrate.Fix([source, generated])[0];
        Assert.Contains("Add() => global::Isotope.UI.Factories.FontIcon(\"\\uE710\");", fixedText);
    }
}
