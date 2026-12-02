using Avalonia.Layout;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Panels and shapes (#227): a line chart on a canvas (a line, a path and a dot per value, placed by coordinates), a
/// card laid out with a relative panel, and a keypad in a uniform grid that types into the chart.
/// </summary>
public static class PanelsPage
{
    public static readonly int[] Initial = [20, 60, 40, 80];

    public static Element Render(RenderContext ctx)
    {
        var (values, setValues) = ctx.UseState(Initial);
        var (typed, setTyped) = ctx.UseState("");
        var (following, setFollowing) = ctx.UseState(false);

        void Key(string key)
        {
            if (key == "#")
            {
                // # adds the typed value (0 to 100) to the chart; * clears what was typed.
                if (int.TryParse(typed, out var v)) setValues([.. values.TakeLast(4), Math.Clamp(v, 0, 100)]);
                setTyped("");
            }
            else if (key == "*") setTyped("");
            else if (typed.Length < 3) setTyped(typed + key);
        }

        var chart = Canvas(
            Line(0, 100, 200, 100).Stroke("Gray"),
            Path2D("M " + string.Join(" L ", values.Select((v, i) => FormattableString.Invariant($"{i * 50} {100 - v}"))))
                .Stroke("DodgerBlue").StrokeThickness(2),
            Group(values.Select((v, i) =>
                (Element)Ellipse().Size(8, 8).Fill("DodgerBlue").CenterAt(i * 50, 100 - v)).ToArray()),
            TextBlock("Sales").Canvas(left: 4, top: 4))
            .Size(200, 110);

        var card = RelativePanel(
            Ellipse().Size(48, 48).Fill("SlateBlue")
                .RelativePanel("avatar", alignLeftWithPanel: true, alignVerticalCenterWithPanel: true),
            TextBlock("Ada Lovelace").SemiBold()
                .RelativePanel("name", rightOf: "avatar", alignTopWith: "avatar"),
            TextBlock(following ? "Following" : "Analyst")
                .RelativePanel("role", rightOf: "avatar", below: "name"),
            Button(following ? "Unfollow" : "Follow", () => setFollowing(!following))
                .RelativePanel("follow", alignRightWithPanel: true, alignVerticalCenterWithPanel: true))
            .Size(320, 64);

        var keypad = UniformGrid(
            "123456789*0#".Select(c => (Element)Button(c.ToString(), () => Key(c.ToString()))
                .HorizontalAlignment(HorizontalAlignment.Stretch)).ToArray())
            with { Columns = 3, RowSpacing = 4, ColumnSpacing = 4 };

        return VStack(12,
            TextBlock("Type a value from 0 to 100 on the keypad and press # to add it to the chart."),
            SampleApp.Row(chart, VStack(4, keypad.Width(150), TextBlock("Typed: " + (typed.Length == 0 ? "nothing" : typed)))),
            TextBlock("Values: " + string.Join(", ", values)),
            card)
            .Margin(12);
    }
}
