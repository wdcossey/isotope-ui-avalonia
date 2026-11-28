using Isotope.UI.Core;

namespace Isotope.UI;

// The accent button (#115), from upstream's src/Reactor/Elements/ElementExtensions.NamedStyles.cs. Upstream applies
// WinUI's AccentButtonStyle; Avalonia's Fluent theme has the same look as a style class, accent.

public static partial class ElementExtensions
{
    /// <summary>
    /// The button in the accent colour, for the main action of a view: <c>Button("Save", onSave).AccentButton()</c>. It
    /// adds the Fluent theme's <c>accent</c> style class (another theme may not style it).
    /// </summary>
    public static ButtonElement AccentButton(this ButtonElement el) =>
        el.Accent ? el : el with { Accent = true };
}
