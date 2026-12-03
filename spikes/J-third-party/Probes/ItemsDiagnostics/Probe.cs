using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Isotope.UI.Core;
using Isotope.UI.Wrappers;

namespace Probes;

/// <summary>A pivot whose pages are items.</summary>
public class Pivot : SelectingItemsControl;

public sealed record PivotPage(string Header, Element Content);

// A Border isn't a ContentControl, so it can't be a page's container; and the selected index is an int.
[GenerateIsotopeDescriptor(typeof(Pivot))]
[WrapItemContainer(typeof(Border))]
public partial record PivotElement(PivotPage[] Items) : Element
{
    public string? SelectedIndex { get; init; }
}
