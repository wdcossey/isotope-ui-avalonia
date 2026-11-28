using Isotope.UI.Core;

namespace Isotope.UI;

// The shape factories (#115), as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs: upstream's
// names, which are Avalonia's too.

public static partial class Factories
{
    /// <summary>A rectangle, as an Avalonia <see cref="Avalonia.Controls.Shapes.Rectangle"/>: <c>Rectangle().Size(80, 56).Fill(brush)</c>.</summary>
    public static RectangleElement Rectangle() => new();

    /// <summary>An ellipse, as an Avalonia <see cref="Avalonia.Controls.Shapes.Ellipse"/>: <c>Ellipse().Size(72, 56).Fill(brush)</c>.</summary>
    public static EllipseElement Ellipse() => new();
}
