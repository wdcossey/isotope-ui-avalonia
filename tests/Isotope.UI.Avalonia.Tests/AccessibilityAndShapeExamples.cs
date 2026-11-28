using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Accessibility, shapes, the accent button and the escape hatch (#115), for docs/guide/writing-components.md
/// (DocSnippetTests); AccessibilityModifierTests and ShapeTests run them.
/// </summary>
internal static class AccessibilityAndShapeExamples
{
    #region accessibility
    public static Element SaveBar(RenderContext ctx)
    {
        var (status, setStatus) = ctx.UseState("Not saved");
        return HStack(8,
            Button("Save", () => setStatus("Saved")).AccentButton()
                .AutomationId("SaveButton")
                .HelpText("Saves the document to disk"),
            Image("save.png").Width(16).AccessibilityHidden(),
            TextBlock(status).LiveSetting())
            .LandmarkType(AutomationLandmarkType.Form);
    }
    #endregion

    #region shapes
    public static Element Legend(string label, string color) =>
        HStack(6,
            (Rectangle() with { RadiusX = 2, RadiusY = 2 }).Size(10, 10).Fill(color),
            Ellipse().Size(10, 10).Stroke(color).StrokeThickness(1.5),
            TextBlock(label).Set(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
    #endregion
}
