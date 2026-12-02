using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Basic animation (#235): each render declares an element's opacity, scale, rotation and translation, and a transition
/// on each animates the change from one render to the next. Nothing here runs a timer.
/// </summary>
public static class AnimationPage
{
    public static Element Render(RenderContext ctx)
    {
        var (open, setOpen) = ctx.UseState(false);
        var (degrees, setDegrees) = ctx.UseState(0.0);
        var (big, setBig) = ctx.UseState(false);
        var (right, setRight) = ctx.UseState(false);

        return VStack(16,
            TextBlock("Each button changes a value; the transition animates the change."),
            // Opacity and translation: the details fade in and slide down.
            VStack(8,
                Button(open ? "Hide details" : "Show details", () => setOpen(!open)),
                Border(TextBlock("Details: faded and 20 px up while hidden"))
                    .Padding(8)
                    .Background(Theme.CardBackground)
                    .Opacity(open ? 1 : 0)
                    .Translation(0, open ? 0 : -20)
                    .OpacityTransition()
                    .TranslationTransition(TimeSpan.FromMilliseconds(200), new CubicEaseOut())),
            // Rotation about the bottom of the needle.
            SampleApp.Row(
                Rectangle()
                    .Fill(Brushes.OrangeRed)
                    .Size(4, 60)
                    .RenderTransformOrigin(new RelativePoint(0.5, 1, RelativeUnit.Relative))
                    .Rotation(degrees)
                    .RotationTransition(TimeSpan.FromMilliseconds(400)),
                Button("-45°", () => setDegrees(degrees - 45)),
                Button("+45°", () => setDegrees(degrees + 45)),
                TextBlock($"{degrees:0}°")),
            // Scale and a sideways move together.
            SampleApp.Row(
                Border(TextBlock("Box"))
                    .Size(60, 40)
                    .Background(Brushes.SteelBlue)
                    .Scale(big ? 1.5 : 1)
                    .Translation(right ? 120 : 0, 0)
                    .ScaleTransition()
                    .TranslationTransition(TimeSpan.FromMilliseconds(300))),
            SampleApp.Row(
                Button(big ? "Shrink" : "Grow", () => setBig(!big)),
                Button(right ? "Move left" : "Move right", () => setRight(!right))))
            .Margin(12);
    }
}
