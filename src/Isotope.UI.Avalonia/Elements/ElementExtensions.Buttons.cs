using Isotope.UI.Core;

namespace Isotope.UI;

// The accent button (#115), from upstream's src/Reactor/Elements/ElementExtensions.NamedStyles.cs. Upstream applies
// WinUI's AccentButtonStyle; Avalonia's Fluent theme has the same look as a style class, accent. Or (#119) the accent
// brushes set on the button itself (AccentButtonBrushes), for any theme.

public static partial class ElementExtensions
{
    /// <summary>
    /// The button in the accent colour, for the main action of a view: <c>Button("Save", onSave).AccentButton()</c>. It
    /// has the look <see cref="ReactorApp.AccentButtonLook"/> chooses: by default the Fluent theme's <c>accent</c> style
    /// class (another theme may not style it).
    /// </summary>
    public static ButtonElement AccentButton(this ButtonElement el) => el.AccentButton(ReactorApp.AccentButtonLook);

    /// <summary>
    /// The button in the accent colour, with the <paramref name="look"/> given (#119): the theme's <c>accent</c> class, or
    /// the accent brushes set on the button itself, which show under any theme:
    /// <c>Button("Save", onSave).AccentButton(AccentButtonLook.Brushes)</c>.
    /// </summary>
    public static ButtonElement AccentButton(this ButtonElement el, AccentButtonLook look) =>
        el.Accent == look ? el : el with { Accent = look };
}
