using System.Reflection;
using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// Reactor's hooks and types that Isotope lacks (#191, #194), from the Reactor API table (Tables/reactor-api.json): an
/// unbound hook call is ISOMIG013 with the table's note, an unbound type name ISOMIG018, and Reactor's new SymbolIconData("X")
/// is rewritten as SymbolIcon("X") is (ISOMIG017). Also two rename-table entries: TabItemData.IsClosable (#197) and
/// TextBox's header (#202), reported as ISOMIG010 with their notes.
/// </summary>
public class ReactorApiMigrationTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    static readonly Assembly Library = typeof(Isotope.UI.Factories).Assembly;

    /// <summary>Isotope's hooks: RenderContext's public Use* methods, Component's public or protected ones, and public
    /// extension methods on RenderContext.</summary>
    static HashSet<string> IsotopeHooks()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        var hooks = typeof(Isotope.UI.Core.RenderContext).GetMethods(all).Where(m => m.IsPublic).Select(m => m.Name)
            .Concat(typeof(Isotope.UI.Core.Component).GetMethods(all).Where(m => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly).Select(m => m.Name))
            .Concat(Library.GetExportedTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false)
                    && m.GetParameters().FirstOrDefault()?.ParameterType == typeof(Isotope.UI.Core.RenderContext)).Select(m => m.Name));
        return hooks.Where(n => n.StartsWith("Use", StringComparison.Ordinal)).ToHashSet();
    }

    [Fact]
    public void Every_Reactor_hook_Isotope_lacks_has_a_note_and_every_note_is_for_one_it_lacks()
    {
        var api = MigrationTables.Default.ReactorApi;
        var isotope = IsotopeHooks();
        var lacking = api.Hooks.Where(h => !isotope.Contains(h)).Order(StringComparer.Ordinal).ToList();
        Assert.True(lacking.SequenceEqual(api.HookNotes.Keys.Order(StringComparer.Ordinal)), "lacking: " + string.Join(", ", lacking));
    }

    [Fact]
    public void Every_type_note_is_for_a_Reactor_type_Isotope_lacks()
    {
        var api = MigrationTables.Default.ReactorApi;
        var isotope = Library.GetExportedTypes().Select(t => t.Name.Split('`')[0]).ToHashSet();
        Assert.DoesNotContain(api.TypeNotes.Keys, isotope.Contains);
        // A type the rename or WinUI table answers is that table's: a note here would never be shown.
        Assert.DoesNotContain(api.TypeNotes.Keys, n => MigrationTables.Default.Renames.Types.Any(t => t.Reactor == n) || MigrationTables.Default.WinUI.ByName.ContainsKey(n));
        Assert.Contains("StandardCommand", api.TypeNotes.Keys);
        Assert.Contains("SymbolIconData", api.TypeNotes.Keys);
    }

    [Fact]
    public void A_Reactor_hook_Isotope_lacks_is_reported_with_its_note()
    {
        const string reactor = Usings + """
            static class Pages
            {
                public static Element Back(RenderContext ctx) => TextBlock(ctx.UseSystemBackButton() ? "back" : "page");
                // One of the app's own: it binds, so it isn't Reactor's.
                public static bool UseMine(this RenderContext ctx) => true;
                public static Element Mine(RenderContext ctx) => TextBlock(ctx.UseMine().ToString());
                // Unbound outside a component: not a hook called on a component, so the compiler's to report.
                public static object Loose() => UseTrayIcon();
            }

            sealed class Greeting : Component
            {
                public override Element Render()
                {
                    var intl = UseIntl();
                    UseNotAHook();
                    return TextBlock("Hello");
                }
                // A static member can't call a component's hook.
                static object Helper() => UseSystemBackButton();
            }
            """;
        var described = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG013: 'RenderContext' has no member 'UseSystemBackButton' in Isotope: not in Isotope yet: Avalonia has TopLevel.BackRequested, on the window UseWindow() gives (docs/guide/platform-hooks.md).", described);
        Assert.Contains(described, d => d.StartsWith("ISOMIG013: 'Component' has no member 'UseIntl' in Isotope: upstream's IntlAccessor isn't in Isotope", StringComparison.Ordinal));
        // Neither the app's own hook nor a name that isn't one of Reactor's.
        Assert.DoesNotContain(described, d => d.Contains("UseMine", StringComparison.Ordinal) || d.Contains("UseNotAHook", StringComparison.Ordinal)
            || d.Contains("UseTrayIcon", StringComparison.Ordinal) || d.Contains("'Component' has no member 'UseSystemBackButton'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_Reactor_type_Isotope_lacks_is_reported_with_its_note()
    {
        const string reactor = Usings + """
            static class Commands
            {
                public static object Copy() => StandardCommand.Copy;
                public static object Icon()
                {
                    var icon = new SymbolIconData("Delete"); // not given as IconData: left to the hand fix
                    return icon;
                }
                public static object Bar() => typeof(InfoBarElement);
                // Generic, and after the namespace the migration rewrote.
                public static object Repeater(ItemsRepeaterElement<int> r) => r;
                public static object Paste() => Isotope.UI.Core.StandardCommand.Paste;
            }
            """;
        var described = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG018: 'StandardCommand' is a Reactor type Isotope doesn't have: isn't in Isotope yet (#193): give each command its own Command (UseCommand), with the label, shortcut and icon the standard one had.", described);
        Assert.Contains(described, d => d.StartsWith("ISOMIG018: 'SymbolIconData' is a Reactor type Isotope doesn't have: WinUI's symbols are glyphs", StringComparison.Ordinal));
        // A type with no note says only what it is.
        Assert.Contains("ISOMIG018: 'InfoBarElement' is a Reactor type Isotope doesn't have", described);
        Assert.Contains("ISOMIG018: 'ItemsRepeaterElement' is a Reactor type Isotope doesn't have", described);
        Assert.Equal(2, described.Count(d => d.StartsWith("ISOMIG018: 'StandardCommand'", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_Reactor_attribute_is_found_without_its_suffix()
    {
        const string reactor = Usings + """
            sealed class Settings
            {
                [PropertyHidden] public string Secret { get; set; } = "";
            }
            """;
        Assert.Contains("ISOMIG018: 'PropertyHiddenAttribute' is a Reactor type Isotope doesn't have", Migrate.Analyze(reactor).Describe());
    }

    [Fact]
    public void A_hook_Isotope_has_out_of_scope_is_not_called_missing()
    {
        // Isotope's UseElementFocus is in Isotope.UI.Hooks, which this file doesn't import: it misses a using, not the hook.
        const string reactor = Usings + """
            static class Pages
            {
                public static Element P(RenderContext ctx)
                {
                    var focus = ctx.UseElementFocus();
                    return TextBlock("x");
                }
            }
            """;
        Assert.DoesNotContain(Migrate.Analyze(reactor).Describe(), d => d.Contains("UseElementFocus' in Isotope:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_Reactor_type_Isotope_has_or_another_rule_takes_is_not_reported_as_missing()
    {
        const string reactor = """
            static class C
            {
                // Isotope has an Element type: an unbound Element only misses its using.
                public static object E(Element e) => e;
                // Renamed (ISOMIG009) and hosting (ISOMIG014) types are their rules'.
                public static object A() => typeof(ReactorApp);
                public static object W() => WindowIcon.FromPath("a.ico");
                // Avalonia's, as UseWindowState returns it: it only misses its using.
                public static object S() => WindowState.Maximized;
            }
            """;
        Assert.DoesNotContain(Migrate.Analyze(reactor), d => d.Id == "ISOMIG018");
    }

    [Fact]
    public void New_SymbolIconData_given_as_icon_data_becomes_a_font_icon()
    {
        const string reactor = Usings + """
            static class Icons
            {
                public static IconData Delete() => new SymbolIconData("Delete");
                public static IconData Named() => new SymbolIconData(Symbol: "Add");
                public static IconData Glyph() => new SymbolIconData("\uE710");
                public static Element Bar() => CommandBar([CommandBarButton("Delete", () => { }, new SymbolIconData("Delete"))]);
            }
            """;
        var described = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG017: Icon new SymbolIconData(\"Delete\") names WinUI's Delete symbol, a glyph of Windows' Segoe icon fonts: it is FontIcon(\"\\uE74D\") in Isotope", described);
        Assert.DoesNotContain(described, d => d.StartsWith("ISOMIG018", StringComparison.Ordinal));
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("public static IconData Delete() => FontIcon(\"\\uE74D\");", fixedText);
        Assert.Contains("public static IconData Named() => FontIcon(\"\\uE710\");", fixedText);
        Assert.Contains("public static IconData Glyph() => FontIcon(\"\\uE710\");", fixedText);
        Assert.Contains("CommandBarButton(\"Delete\", () => { }, FontIcon(\"\\uE74D\"))", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
    }

    [Fact]
    public void A_tab_s_IsClosable_is_reported_with_what_to_do()
    {
        const string reactor = Usings + """
            static class Tabs
            {
                public static Element T() => TabControl(TabItem("Home", TextBlock("home")) with { IsClosable = false });
            }
            """;
        Assert.Contains(Migrate.Analyze(reactor).Describe(), d => d.StartsWith(
            "ISOMIG010: Member 'TabViewItemData.IsClosable' is gone in Isotope: Avalonia's TabItem has no close button: drop IsClosable = false", StringComparison.Ordinal));
    }

    [Fact]
    public void A_text_box_s_header_is_reported_named_or_positional()
    {
        // #202: Reactor's TextBox(value, onChanged, placeholderText, header) left CS1739 only.
        const string reactor = Usings + """
            static class Form
            {
                public static Element A(string v) => TextBox(v, _ => { }, placeholderText: "Jane", header: "First name");
                public static Element B(string v) => TextBox(v, _ => { }, "Jane", "First name");
                public static Element C(string v) => TextBox(v, _ => { }, "Jane");
            }
            """;
        var described = Migrate.Analyze(reactor).Describe();
        Assert.Equal(2, described.Count(d => d.StartsWith("ISOMIG010: Parameter 'TextBox(header: …)' is gone in Isotope: Avalonia's TextBox has no header", StringComparison.Ordinal)));
    }
}
