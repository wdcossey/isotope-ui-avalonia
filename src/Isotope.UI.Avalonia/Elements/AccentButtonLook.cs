namespace Isotope.UI;

/// <summary>How <c>.AccentButton()</c> gives a button the accent look (#119).</summary>
public enum AccentButtonLook
{
    /// <summary>
    /// The theme's <c>accent</c> style class: Avalonia's Fluent theme styles it in its own shade of the accent colour,
    /// in both theme variants (not WinUI's accent fill, which <see cref="Brushes"/> uses); another theme may not style
    /// it, and the button looks plain. The default.
    /// </summary>
    ThemeClass,

    /// <summary>
    /// The accent brushes set on the button itself, for its normal, pointer-over, pressed and disabled states, from the
    /// theme tokens (<c>Theme.Accent</c>, <c>Theme.AccentSecondary</c>…), so it has the accent look under any theme.
    /// They follow the theme variant, the app's resources and the contrast preference, and, as the Fluent class does,
    /// cover a background, foreground or border the element sets itself. The border is clear.
    /// </summary>
    Brushes,
}
