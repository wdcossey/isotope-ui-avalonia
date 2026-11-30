using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// The migration of Reactor's command bar (#147): CommandBar keeps its name, the AppBar items and their records take the
/// names of Avalonia's controls, IconElement is Icon, and WinUI's label position is Avalonia's. Reactor's icon, a WinUI
/// symbol name, becomes a FontIcon of the symbol's glyph when it is a string literal naming a known symbol (#150), a
/// FontIcon of itself when it is a glyph already (#158), and is reported for a hand fix otherwise, since Isotope's takes
/// IconData. CommandBarFlyout (#149) keeps its name.
/// </summary>
public class CommandBarMigrationTests
{
    [Fact]
    public void A_Reactor_command_bar_migrates_to_Avalonia_s_names_and_builds()
    {
        const string reactor = """
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using Microsoft.UI.Xaml.Controls;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                public static Element Bar(Action<string> setLast, bool isBold, Action<bool> setIsBold, Command cut) =>
                    CommandBar(
                        primaryCommands: new AppBarItemBase[]
                        {
                            AppBarButton("Copy", () => setLast("Copy")),
                            AppBarSeparator(),
                            AppBarToggleButton("Bold", isBold, b => setIsBold(b)) with { IconElement = FontIcon("B") },
                            AppBarButton(cut),
                            AppBarButton("Save") with { IconElement = PathIcon("M 0,0 L 1,1 Z"), Description = "Save the file" },
                        },
                        secondaryCommands: [AppBarButton("Settings", () => setLast("Settings"))]) with
                    {
                        DefaultLabelPosition = CommandBarDefaultLabelPosition.Right,
                        IsOpen = false,
                        Content = TextBlock("notes.txt"),
                    };

                static AppBarButtonData One() => AppBarButton("Help");
                static object Native() => new Microsoft.UI.Xaml.Controls.AppBarSeparator();
            }
            """;
        var before = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG009: Factory 'AppBarButton' is 'CommandBarButton' in Isotope", before);
        Assert.Contains("ISOMIG009: Factory 'AppBarToggleButton' is 'CommandBarToggleButton' in Isotope", before);
        Assert.Contains("ISOMIG009: Factory 'AppBarSeparator' is 'CommandBarSeparator' in Isotope", before);
        Assert.Contains("ISOMIG009: Type 'AppBarItemBase' is 'CommandBarItemBase' in Isotope", before);
        Assert.Contains("ISOMIG009: Type 'AppBarButtonData' is 'CommandBarButtonData' in Isotope", before);
        Assert.DoesNotContain(before, d => d.StartsWith("ISOMIG011", StringComparison.Ordinal) || d.StartsWith("ISOMIG005", StringComparison.Ordinal));

        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("primaryCommands: new CommandBarItemBase[]", fixedText);
        Assert.Contains("CommandBarButton(\"Copy\", () => setLast(\"Copy\"))", fixedText);
        Assert.Contains("CommandBarSeparator(),", fixedText);
        Assert.Contains("CommandBarToggleButton(\"Bold\", isBold, b => setIsBold(b)) with { Icon = FontIcon(\"B\") }", fixedText);
        Assert.Contains("CommandBarButton(cut),", fixedText);
        Assert.Contains("CommandBarButton(\"Save\") with { Icon = PathIcon(\"M 0,0 L 1,1 Z\"), Description = \"Save the file\" }", fixedText);
        Assert.Contains("DefaultLabelPosition = CommandBarDefaultLabelPosition.Right,", fixedText);
        Assert.Contains("static CommandBarButtonData One() => CommandBarButton(\"Help\");", fixedText);
        Assert.Contains("new Avalonia.Controls.CommandBarSeparator()", fixedText);
        Assert.DoesNotContain("AppBar", fixedText);
        Assert.DoesNotContain("Microsoft.UI", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void A_Reactor_command_bar_flyout_keeps_its_names_and_builds()
    {
        // #149: CommandBarFlyout is no longer WinUI-only; its items migrate as the bar's do, WinUI's placement is
        // Avalonia's, and WinUI's CommandBarFlyout type (a setter's) is Avalonia's Flyout.
        const string reactor = """
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                public static Element Edit(Action<string> setLast, bool open) =>
                    CommandBarFlyout(
                        Button("Show Commands"),
                        primaryCommands: new AppBarItemBase[] { AppBarButton("Cut", () => setLast("Cut")) },
                        secondaryCommands: new AppBarItemBase[] { AppBarButton("Print", () => setLast("Print")) }) with
                    {
                        IsOpen = open,
                        Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom,
                    };

                static void Configure(Microsoft.UI.Xaml.Controls.CommandBarFlyout flyout) { }
            }
            """;
        var before = Migrate.Analyze(reactor).Describe();
        Assert.DoesNotContain(before, d => d.StartsWith("ISOMIG011", StringComparison.Ordinal));
        Assert.Contains("ISOMIG009: Factory 'AppBarButton' is 'CommandBarButton' in Isotope", before);

        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("CommandBarFlyout(", fixedText);
        Assert.Contains("primaryCommands: new CommandBarItemBase[] { CommandBarButton(\"Cut\", () => setLast(\"Cut\")) }", fixedText);
        Assert.Contains("Placement = Avalonia.Controls.PlacementMode.Bottom,", fixedText);
        Assert.Contains("static void Configure(Avalonia.Controls.Flyout flyout)", fixedText);
        Assert.DoesNotContain("Microsoft.UI", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void Reactor_s_symbol_names_become_the_glyphs_WinUI_draws()
    {
        // #150: Reactor's icon: "Add" names a WinUI symbol; Isotope's icon is IconData. A string literal naming a known
        // symbol becomes a FontIcon of the glyph WinUI's SymbolIcon draws on Windows App SDK 1.5 and later (Add is U+E710,
        // though its enum value is 57609, U+E109), in the factory's default font, WinUI's own. Named, positional, in an
        // initializer and in a record's constructor, on a button and a toggle, in a bar and a flyout, in any case, with
        // white space around it and in any kind of string literal, as upstream's Enum.TryParse(..., ignoreCase: true) reads it.
        const string reactor = """"
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                public static AppBarItemBase[] Items(Action add, bool bold, Action<bool> setBold) =>
                [
                    AppBarButton("Add", add, icon: "Add"),
                    AppBarButton("Edit", add, "Edit"),
                    AppBarToggleButton("Bold", bold, setBold, icon: "Bold"),
                    AppBarToggleButton("Italic", bold, setBold, "italic"),
                    AppBarButton("Delete") with { Icon = "Delete" },
                    AppBarButton("Keep", add, icon: null),
                    new AppBarButtonData("Built", add, "Save"),
                    new AppBarToggleButtonData("Pin", Icon: @"Pin"),
                    AppBarButton("Raw", add, icon: """Setting"""),
                    AppBarButton("Spaced", add, icon: " Add "),
                ];

                public static Element Flyout(Action cut) =>
                    CommandBarFlyout(Button("Edit"), primaryCommands: new AppBarItemBase[] { AppBarButton("Cut", cut, icon: "Cut") });
            }
            """";
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("CommandBarButton(\"Add\", add, icon: FontIcon(\"\\uE710\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Edit\", add, FontIcon(\"\\uE70F\"))", fixedText);
        Assert.Contains("CommandBarToggleButton(\"Bold\", bold, setBold, icon: FontIcon(\"\\uE8DD\"))", fixedText);
        Assert.Contains("CommandBarToggleButton(\"Italic\", bold, setBold, FontIcon(\"\\uE8DB\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Delete\") with { Icon = FontIcon(\"\\uE74D\") }", fixedText);
        Assert.Contains("CommandBarButton(\"Keep\", add, icon: null)", fixedText);
        Assert.Contains("new CommandBarButtonData(\"Built\", add, FontIcon(\"\\uE74E\"))", fixedText);
        Assert.Contains("new CommandBarToggleButtonData(\"Pin\", Icon: FontIcon(\"\\uE718\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Raw\", add, icon: FontIcon(\"\\uE713\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Spaced\", add, icon: FontIcon(\"\\uE710\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Cut\", cut, icon: FontIcon(\"\\uE8C6\"))", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void Reactor_s_glyph_strings_become_FontIcons_of_themselves()
    {
        // #158: upstream draws an icon string that isn't a symbol's name as a glyph in WinUI's symbol fonts, so one of
        // private-use characters, escaped or raw, in either case, one glyph or more, is FontIcon of it, always written as
        // escapes. Named, positional, in an initializer and in a record's constructor.
        var reactor = """
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                public static AppBarItemBase[] Items(Action add, bool bold, Action<bool> setBold) =>
                [
                    AppBarButton("Escaped", add, icon: "\uE710"),
                    AppBarButton("Lower", add, "\ue70f"),
                    AppBarToggleButton("Raw", bold, setBold, icon: "RAW"),
                    AppBarButton("Two") with { Icon = "\uE710\uE711" },
                    new AppBarButtonData("Verbatim", add, @"RAW"),
                    AppBarButton("Plane", add, icon: "\U000F0001"),
                    AppBarButton("RawPlane", add, icon: "PLANE"),
                ];
            }
            """.Replace("RAW", "\uE8DD").Replace("PLANE", "\U000F0002");
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("CommandBarButton(\"Escaped\", add, icon: FontIcon(\"\\uE710\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Lower\", add, FontIcon(\"\\uE70F\"))", fixedText);
        Assert.Contains("CommandBarToggleButton(\"Raw\", bold, setBold, icon: FontIcon(\"\\uE8DD\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Two\") with { Icon = FontIcon(\"\\uE710\\uE711\") }", fixedText);
        Assert.Contains("new CommandBarButtonData(\"Verbatim\", add, FontIcon(\"\\uE8DD\"))", fixedText);
        Assert.Contains("CommandBarButton(\"Plane\", add, icon: FontIcon(\"\\U000F0001\"))", fixedText);
        Assert.Contains("CommandBarButton(\"RawPlane\", add, icon: FontIcon(\"\\U000F0002\"))", fixedText);
        Assert.DoesNotContain("\uE8DD", fixedText);
        Assert.DoesNotContain("\U000F0002", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void A_SymbolIcon_given_to_an_item_s_icon_is_reported_once()
    {
        // #158: the SymbolIcon call is ISOMIG017's rewrite, so the retyped member it is given to isn't reported as a hand fix.
        const string source = """
            using System;
            using Isotope.UI;
            using Isotope.UI.Core;
            using static Isotope.UI.Factories;

            static class C
            {
                public static CommandBarButtonData Cut(Action cut) => CommandBarButton("Cut", cut) with { Icon = SymbolIcon("Cut") };
                public static CommandBarButtonData Copy() => new CommandBarButtonData("Copy") { Icon = Factories.SymbolIcon("Copy") };
            }
            """;
        Assert.Equal(["ISOMIG017", "ISOMIG017"], Migrate.Analyze(source).Select(d => d.Id));
    }

    [Fact]
    public void A_glyph_rewrite_says_what_it_writes_with_the_glyph_escaped()
    {
        const string source = """
            using System;
            using Isotope.UI;
            using Isotope.UI.Core;
            using static Isotope.UI.Factories;

            static class C
            {
                public static CommandBarButtonData Add(Action add) => CommandBarButton("Add", add, icon: "GLYPH");
            }
            """;
        Assert.Equal(
            ["ISOMIG017: Icon \"\\uE710\" is a glyph of Windows' Segoe icon fonts: it is FontIcon(\"\\uE710\") in Isotope"],
            Migrate.Analyze(source.Replace("GLYPH", "\uE710")).Describe());
    }

    [Fact]
    public void A_symbol_rewrite_says_what_it_writes()
    {
        const string source = """
            using System;
            using Isotope.UI;
            using Isotope.UI.Core;
            using static Isotope.UI.Factories;

            static class C
            {
                public static CommandBarButtonData Add(Action add) => CommandBarButton("Add", add, icon: "add");
            }
            """;
        Assert.Equal(
            ["ISOMIG017: Icon \"add\" names WinUI's Add symbol, a glyph of Windows' Segoe icon fonts: it is FontIcon(\"\\uE710\") in Isotope"],
            Migrate.Analyze(source).Describe());
    }

    [Fact]
    public void Without_the_factories_imported_the_glyph_is_written_with_the_factory_s_full_name()
    {
        // No `using static Isotope.UI.Factories;`, or a FontIcon of the app's own in scope: FontIcon alone wouldn't be
        // Isotope's factory.
        const string source = """
            using System;
            using Isotope.UI;
            using Isotope.UI.Core;

            static class C
            {
                public static CommandBarButtonData Add(Action add) => Factories.CommandBarButton("Add", add, "Add");
            }

            static class D
            {
                static string FontIcon(string glyph) => glyph;
                public static CommandBarButtonData Save(Action save) => Factories.CommandBarButton("Save", save, icon: "Save");
            }
            """;
        var fixedText = Migrate.Fix(source);
        Assert.Contains("Factories.CommandBarButton(\"Add\", add, global::Isotope.UI.Factories.FontIcon(\"\\uE710\"))", fixedText);
        Assert.Contains("Factories.CommandBarButton(\"Save\", save, icon: global::Isotope.UI.Factories.FontIcon(\"\\uE74E\"))", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void Reactor_s_other_icon_strings_are_reported_for_a_hand_fix()
    {
        // Only a string literal naming a known symbol or holding a glyph is rewritten: an unknown name, a number (which
        // upstream's Enum.TryParse would read as a value), other text, an empty string (no icon upstream), a glyph with
        // white space, a variable, a constant, an interpolated string or a choice of two stay the member's shape note.
        const string reactor = """
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                const string Plus = "Add";

                public static AppBarItemBase[] Items(Action add, string name, bool on) =>
                [
                    AppBarButton("Unknown", add, icon: "NotASymbol"),
                    AppBarButton("Constant", add, icon: Plus),
                    AppBarButton("Number", add, icon: "57609"),
                    AppBarButton("Letter", add, icon: "B"),
                    AppBarButton("Empty", add, icon: ""),
                    AppBarButton("Spaced", add, icon: " \uE710"),
                    AppBarButton("Variable", add, icon: name),
                    AppBarButton("Interpolated", add, icon: $"{name}"),
                    AppBarButton("Choice") with { Icon = on ? "Add" : "Remove" },
                ];
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("CommandBarButton(\"Unknown\", add, icon: \"NotASymbol\")", fixedText);
        Assert.Contains("CommandBarButton(\"Choice\") with { Icon = on ? \"Add\" : \"Remove\" }", fixedText);
        Assert.DoesNotContain("FontIcon", fixedText);
        var left = Migrate.Analyze(fixedText).Describe();
        const string Note = "Retyped: Reactor's Icon is a WinUI symbol name (\"Add\"); Isotope's is IconData, as Reactor's IconElement was. " +
            "A string literal naming a known symbol becomes FontIcon(\"\\uE710\"), the symbol's glyph (#150), and one that is a glyph already " +
            "(\"\\uE710\") becomes FontIcon of it (#158); any other value is a hand fix: " +
            "PathIcon(...) for the app's own shape, or on Windows FontIcon(glyph, \"Segoe Fluent Icons\") with the symbol's code " +
            "point (\"WinUI symbols\" in docs/guide/writing-components.md) (#147).";
        Assert.Equal(Enumerable.Repeat("ISOMIG007: 'AppBarButtonData.Icon' changed shape in Isotope: " + Note, 9), left);
    }

    [Fact]
    public void A_symbol_name_beside_an_icon_element_is_left_with_it_for_a_hand_fix()
    {
        // Upstream draws IconElement when both are set; both are Icon in Isotope, so neither is chosen for the user.
        const string reactor = """
            using System;
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using static Microsoft.UI.Reactor.Factories;

            static class C
            {
                public static AppBarButtonData Save() => AppBarButton("Save") with { IconElement = PathIcon("M 0,0 L 1,1 Z"), Icon = "Save" };
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("CommandBarButton(\"Save\") with { IconElement = PathIcon(\"M 0,0 L 1,1 Z\"), Icon = \"Save\" }", fixedText);
        Assert.Equal(["ISOMIG007", "ISOMIG007"], Migrate.Analyze(fixedText).Select(d => d.Id));
    }

    [Fact]
    public void Only_the_members_the_symbol_table_names_take_a_symbol_name()
    {
        // The table's members say which retyped members took a symbol name: with none, icon: "Add" is the member's hand fix.
        const string source = """
            using System;
            using Isotope.UI;
            using Isotope.UI.Core;
            using static Isotope.UI.Factories;

            static class C
            {
                public static CommandBarButtonData Add(Action add) => CommandBarButton("Add", add, icon: "Add");
            }
            """;
        var symbols = SymbolTable.Parse(MigrationTables.Resource("winui-symbols.json"));
        symbols.Members.Clear();
        var tables = new MigrationTables(MigrationTables.Default.Renames, MigrationTables.Default.WinUI, MigrationTables.Default.Controls, symbols);
        Assert.Equal(["ISOMIG007"], Migrate.Analyze(source, tables).Select(d => d.Id));
        Assert.Equal(["ISOMIG017"], Migrate.Analyze(source).Select(d => d.Id));
    }

    [Fact]
    public void A_call_that_fails_for_another_reason_is_not_reported_as_a_retyped_member()
    {
        // The check judges only values of a known type, and only a parameter of the member's own type: an icon built from a
        // name not migrated yet isn't reported as AppBarButtonData.Icon changing shape (the compiler reports the name), nor
        // an Action<bool?> for CheckBox's Action<bool> parameter (the record's member is the Action<bool?>), or a lambda
        // naming something not migrated yet, as CheckBoxElement.OnIsCheckedChanged changing shape.
        const string source = """
            using System;
            using Isotope.UI;
            using Isotope.UI.Core;
            using static Isotope.UI.Factories;

            static class C
            {
                public static Element Render(bool on) => CheckBox(on, v => { NotMigrated.Flag = v; }, content: "Highlight");
            public static Element Typed(bool on, Action<bool?> changed) => CheckBox(on, changed, content: "Typed");
            public static CommandBarButtonData Unknown(Action add) => CommandBarButton("Add", add, NotMigrated.SymbolIcon("Add"));
            }
            """;
        Assert.DoesNotContain(Migrate.Analyze(source).Describe(), d => d.StartsWith("ISOMIG007", StringComparison.Ordinal));
    }
}
