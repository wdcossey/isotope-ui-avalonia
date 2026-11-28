using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// The migration of #115's batch: Reactor's FullDescription, Landmark and LiveRegion are renamed to Avalonia's HelpText,
/// LandmarkType and LiveSetting, with WinUI's automation enums moved to Avalonia's; AutomationId, AccessibilityHidden,
/// Set, AccentButton, PlaceholderText and the Rectangle and Ellipse shapes keep their names and build.
/// </summary>
public class AccessibilityAndShapeMigrationTests
{
    [Fact]
    public void Reactor_s_accessibility_modifiers_are_renamed_and_build()
    {
        // Reactor's namespaces already moved (ISOMIG001), so the modifiers' receivers bind; WinUI's automation namespace not.
        const string reactor = """
            using Isotope.UI;
            using Isotope.UI.Core;
            using Microsoft.UI.Xaml.Automation.Peers;
            using static Isotope.UI.Factories;
            static class C
            {
                public static Element[] Render(string status) =>
                [
                    VStack(TextBlock("Revenue")).FullDescription("Bar chart of revenue by region").Landmark(AutomationLandmarkType.Main),
                    TextBlock(status).LiveRegion(AutomationLiveSetting.Assertive).AutomationId("Status"),
                    TextBlock(status).LiveRegion(),
                    VStack().Landmark(Microsoft.UI.Xaml.Automation.Peers.AutomationLandmarkType.Navigation),
                    Image("logo.png").AccessibilityHidden(),
                    TextBox("", _ => { }).HelpText("Your work email"),
                ];
            }
            """;
        // The short enum names move with the using (ISOMIG003 imports Avalonia's two namespaces); a full name is rewritten.
        Assert.Equal([
            "ISOMIG003: 'Microsoft.UI.Xaml.Automation.Peers' is a WinUI namespace: replace it with Avalonia's Avalonia.Automation, Avalonia.Automation.Peers",
            "ISOMIG009: Modifier 'FullDescription' is 'HelpText' in Isotope",
            "ISOMIG009: Modifier 'Landmark' is 'LandmarkType' in Isotope",
            "ISOMIG009: Modifier 'LiveRegion' is 'LiveSetting' in Isotope",
            "ISOMIG009: Modifier 'LiveRegion' is 'LiveSetting' in Isotope",
            "ISOMIG009: Modifier 'Landmark' is 'LandmarkType' in Isotope",
            "ISOMIG004: 'Microsoft.UI.Xaml.Automation.Peers.AutomationLandmarkType' is 'Avalonia.Automation.Peers.AutomationLandmarkType' on Avalonia",
        ], Migrate.Analyze(reactor).Describe());
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains(".HelpText(\"Bar chart of revenue by region\").LandmarkType(", fixedText);
        Assert.Contains(".LiveSetting(", fixedText);
        Assert.Empty(Migrate.Analyze(fixedText));
        Assert.Empty(Migrate.Errors(fixedText));
    }

    [Fact]
    public void A_WinUI_landmark_with_no_Avalonia_counterpart_is_reported_with_what_to_use()
    {
        const string reactor = """
            using Isotope.UI;
            using Isotope.UI.Core;
            using static Isotope.UI.Factories;
            static class C
            {
                public static Element Render() => VStack().LandmarkType(Microsoft.UI.Xaml.Automation.Peers.AutomationLandmarkType.Custom);
            }
            """;
        var left = Migrate.Analyze(Migrate.Fix(reactor)).Describe();
        Assert.Contains(left, d => d.StartsWith("ISOMIG005: 'Microsoft.UI.Xaml.Automation.Peers.AutomationLandmarkType.Custom' has no Avalonia counterpart", StringComparison.Ordinal)
            && d.Contains("Region", StringComparison.Ordinal));
    }

    [Fact]
    public void Shapes_the_escape_hatch_the_accent_button_and_placeholders_keep_their_names_and_build()
    {
        const string reactor = """
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using Microsoft.UI.Xaml;
            using Microsoft.UI.Xaml.Media;
            using static Microsoft.UI.Reactor.Factories;
            static class C
            {
                public static Element[] Render(Brush coral) =>
                [
                    Rectangle().Size(80, 80).Fill(coral),
                    Rectangle().Width(10).Height(10).Fill(new SolidColorBrush(Microsoft.UI.Colors.Teal)).Set(r => { r.RadiusX = 2; r.RadiusY = 2; }),
                    Ellipse().Width(72).Height(56).Fill(coral),
                    Button("Save", () => { }).AccentButton(),
                    TextBox("", _ => { }).PlaceholderText("Ask the assistant..."),
                    TextBlock("a").Set(tb => tb.TextWrapping = TextWrapping.Wrap),
                    ScrollViewer(TextBlock("b")).Set(sv => sv.HorizontalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled),
                ];
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Empty(Migrate.Analyze(fixedText));
        Assert.Empty(Migrate.Errors(fixedText));
    }
}
