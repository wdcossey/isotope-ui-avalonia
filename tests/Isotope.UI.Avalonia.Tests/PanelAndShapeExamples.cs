using Avalonia.Layout;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The panels and the line and path shapes (#227), for docs/guide/writing-components.md (DocSnippetTests);
/// PanelTests and LineAndPathTests run them.
/// </summary>
internal static class PanelAndShapeExamples
{
    #region canvas
    // A line chart of values from 0 to 100, one every 50 DIPs.
    public static Element Chart(int[] values) =>
        Canvas(
            Line(0, 100, 200, 100).Stroke("Gray"),
            Path2D("M " + string.Join(" L ", values.Select((v, i) => FormattableString.Invariant($"{i * 50} {100 - v}"))))
                .Stroke("DodgerBlue").StrokeThickness(2),
            Group(values.Select((v, i) =>
                (Element)Ellipse().Size(8, 8).Fill("DodgerBlue").CenterAt(i * 50, 100 - v)).ToArray()),
            TextBlock("Sales").Canvas(left: 4, top: 4))
        .Size(200, 110);
    #endregion

    #region relative-panel
    public static Element ProfileCard(string name, string role) =>
        RelativePanel(
            Ellipse().Size(48, 48).Fill("SlateBlue")
                .RelativePanel("avatar", alignLeftWithPanel: true, alignVerticalCenterWithPanel: true),
            TextBlock(name).SemiBold()
                .RelativePanel("name", rightOf: "avatar", alignTopWith: "avatar"),
            TextBlock(role)
                .RelativePanel("role", rightOf: "avatar", below: "name"),
            Button("Follow")
                .RelativePanel("follow", alignRightWithPanel: true, alignVerticalCenterWithPanel: true))
        .Height(64);
    #endregion

    #region uniform-grid
    public static Element Keypad(Action<string> onKey) =>
        UniformGrid(
            "123456789*0#".Select(c => (Element)Button(c.ToString(), () => onKey(c.ToString()))).ToArray())
        with { Columns = 3, RowSpacing = 4, ColumnSpacing = 4 };

    public static Element Toolbar() =>
        UniformGrid(Orientation.Horizontal, Button("Cut"), Button("Copy"), Button("Paste"));
    #endregion
}
