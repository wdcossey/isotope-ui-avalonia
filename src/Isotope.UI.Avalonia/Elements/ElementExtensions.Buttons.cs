using Isotope.UI.Core;

namespace Isotope.UI;

// The accent button (#115) and the subtle button (#223), from upstream's
// src/Reactor/Elements/ElementExtensions.NamedStyles.cs. Upstream applies WinUI's AccentButtonStyle; Avalonia's Fluent
// theme has an accent button as a style class, accent, in its own shade of the accent. Or (#119) the accent brushes set
// on the button itself (ButtonLookBrushes), for any theme: WinUI's accent fill, Reactor's look. Upstream's SubtleButton
// applies WinUI's SubtleButtonStyle, which the Fluent theme has no class for: its brushes are set on the button.
// A button has one look: the one named last wins, as upstream's style does.

public static partial class ElementExtensions
{
    /// <summary>
    /// The button in the accent colour, for the main action of a view: <c>Button("Save", onSave).AccentButton()</c>. It
    /// has the look <see cref="IsotopeApp.AccentButtonLook"/> chooses (unless one was named before): by default the Fluent
    /// theme's <c>accent</c> style class (another theme may not style it).
    /// </summary>
    public static ButtonElement AccentButton(this ButtonElement el) =>
        el.Accent is not null ? el : el.AccentButton(IsotopeApp.AccentButtonLook); // a look already named stays

    /// <summary>
    /// The button in the accent colour, with the <paramref name="look"/> given (#119): the theme's <c>accent</c> class, or
    /// the accent brushes set on the button itself, which show under any theme:
    /// <c>Button("Save", onSave).AccentButton(AccentButtonLook.Brushes)</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="look"/> isn't one of the looks.</exception>
    public static ButtonElement AccentButton(this ButtonElement el, AccentButtonLook look)
    {
        if (!Enum.IsDefined(look)) throw new ArgumentOutOfRangeException(nameof(look), look, "Not an AccentButtonLook.");
        return el.Accent == look && !el.Subtle ? el : el with { Accent = look, Subtle = false };
    }

    /// <summary>
    /// The subtle button, for a secondary action that shouldn't stand out (WinUI's SubtleButtonStyle, #223):
    /// <c>Button("Cancel", onCancel).SubtleButton()</c>. It has no fill or border until the pointer is over it, then the
    /// theme's subtle fills, from brushes set on the button itself (Avalonia's Fluent theme has no subtle class), which
    /// follow the theme variant, the app's resources and the contrast preference. As the accent brushes do, they cover a
    /// background or foreground the element sets itself, in every state. It replaces an accent look named before.
    /// </summary>
    public static ButtonElement SubtleButton(this ButtonElement el) =>
        el.Subtle && el.Accent is null ? el : el with { Subtle = true, Accent = null };
}
