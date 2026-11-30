using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// The migration of Reactor's command bar (#147): CommandBar keeps its name, the AppBar items and their records take the
/// names of Avalonia's controls, IconElement is Icon, and WinUI's label position is Avalonia's. Reactor's icon, a WinUI
/// symbol name, is reported for a hand fix, since Isotope's takes IconData. CommandBarFlyout (#149) keeps its name.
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
    public void Reactor_s_icon_names_are_reported_for_a_hand_fix()
    {
        // Reactor's icon: "Add" names a WinUI symbol; Isotope's icon is IconData. Named, positional and in an initializer,
        // on a button and a toggle, each is the member's shape note.
        const string reactor = """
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
                    AppBarButton("Delete") with { Icon = "Delete" },
                    AppBarButton("Keep", add, icon: null),
                    new AppBarButtonData("Built", add, "Save"),
                ];
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("CommandBarButton(\"Add\", add, icon: \"Add\")", fixedText);
        var left = Migrate.Analyze(fixedText).Describe();
        const string Note = "Retyped: Reactor's Icon is a WinUI symbol name (\"Add\"); Isotope's is IconData, as Reactor's IconElement was. " +
            "A hand fix: PathIcon(...) for the app's own shape, or on Windows FontIcon(glyph, \"Segoe Fluent Icons\") with the symbol's code " +
            "point (\"WinUI symbols\" in docs/guide/writing-components.md) (#147).";
        Assert.Equal(
        [
            "ISOMIG007: 'AppBarButtonData.Icon' changed shape in Isotope: " + Note,
            "ISOMIG007: 'AppBarButtonData.Icon' changed shape in Isotope: " + Note,
            "ISOMIG007: 'AppBarToggleButtonData.Icon' changed shape in Isotope: " + Note,
            "ISOMIG007: 'AppBarButtonData.Icon' changed shape in Isotope: " + Note,
            "ISOMIG007: 'AppBarButtonData.Icon' changed shape in Isotope: " + Note,
        ], left);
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
