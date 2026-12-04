using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Isotope.UI.Core;

// Text styling (#42): the element-wide Foreground, FontSize, FontWeight and FontFamily modifiers, written where Avalonia
// has the property, as upstream writes them on a WinUI Control or TextBlock: on a TextBlock, or a TemplatedControl (a
// button, a text box, a check box, …). Elsewhere (a panel, a border) they do nothing, as upstream's.
public sealed partial class Reconciler
{
    // On a text block, FontSize, FontWeight and FontFamily have a second source, the element's own member: written as one
    // value each (#305), the modifier's first (#306), as Background is on a Border; a font icon's size and font have a
    // default under both.
    private static void ApplyTextModifiers(UIElement control, ref SourceTable table, ElementModifiers? oldM, Element newEl,
        ElementModifiers? newM)
    {
        switch (control)
        {
            case TextBlock:
                var text = FontMembers(newEl);
                var fallback = FontDefaults(newEl);
                table.WriteRef(TextBlock.ForegroundProperty, newM?.Foreground);
                table.Write(TextBlock.FontSizeProperty, Ranked(text.Size, newM?.FontSize) ?? fallback.Size);
                table.Write(TextBlock.FontWeightProperty, Ranked(text.Weight, newM?.FontWeight));
                table.WriteRef(TextBlock.FontFamilyProperty, RankedRef(text.Family, newM?.FontFamily) ?? fallback.Family);
                break;
            case TemplatedControl when oldM is not null || newM is not null:
                table.WriteRef(TemplatedControl.ForegroundProperty, newM?.Foreground);
                table.Write(TemplatedControl.FontSizeProperty, newM?.FontSize);
                table.Write(TemplatedControl.FontWeightProperty, newM?.FontWeight);
                table.WriteRef(TemplatedControl.FontFamilyProperty, newM?.FontFamily);
                break;
        }
    }

    // The font members of a text block's element: a text block's, or a selectable text block's (#65).
    private static (double? Size, Avalonia.Media.FontWeight? Weight, Avalonia.Media.FontFamily? Family) FontMembers(Element? element)
        => element switch
        {
            TextBlockElement t => (t.FontSize, t.FontWeight, t.FontFamily),
            SelectableTextBlockElement s => (s.FontSize, s.FontWeight, s.FontFamily),
            // #91: a font icon's glyph is a text block in the icon's font.
            IconElement { Data: FontIconData f } => (f.FontSize, null, f.FontFamily),
            _ => default,
        };

    // A font icon's size and font when neither it nor a modifier gives one: WinUI's FontIcon's, 20 and the Segoe icon
    // fonts (#91).
    private static (double? Size, Avalonia.Media.FontFamily? Family) FontDefaults(Element? element)
        => element is IconElement { Data: FontIconData } ? ((double?)IconElement.FontIconSize, IconElement.SymbolFontFamily) : default;
}
