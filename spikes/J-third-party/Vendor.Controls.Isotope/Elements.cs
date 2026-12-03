using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;
using Vendor.Controls;

namespace Vendor.Controls.Isotope;

// The element records, as Isotope's own are written (src/Isotope.UI.Avalonia/Seam): partial records with
// [GenerateIsotopeDescriptor], members named after the control's (tools/naming/README.md), and the generator writing
// each descriptor and registering it. The #region blocks are the C# blocks of docs/guide/writing-controls.md
// (DocSnippetTests): change both together.

#region controls-rating-record
/// <summary>
/// A <see cref="RatingBar"/>. <see cref="Value"/> is controlled: Unset (the default) leaves the control's own value, and a
/// value is written whenever the control drifts from it; <see cref="OnValueChanged"/> reports the user's changes.
/// </summary>
[GenerateIsotopeDescriptor(typeof(RatingBar))]
[WrapEvent("Cleared", Arg = "OldValue")]
[WrapManual("IsReadOnly")]
public partial record RatingBarElement(
    Optional<int> Value = default,
    int Maximum = 5,
    Action<int>? OnValueChanged = null) : Element
{
    /// <summary>The fill of the chosen squares; null leaves the control's (or a theme token's, <c>.Fill(Theme.Accent)</c>).</summary>
    public IBrush? Fill { get; init; }

    public double ItemSize { get; init; } = 16;

    /// <summary>Called after <c>RatingBar.Clear()</c> with the value it cleared: a plain .NET event, so [WrapEvent].</summary>
    public Action<int>? OnCleared { get; init; }

    /// <summary>
    /// A rating the pointer can't change. The control has no such property, so Customize writes it: hit testing off, which
    /// also keeps a tooltip from showing.
    /// </summary>
    public bool IsReadOnly { get; init; }

    internal Action<RatingBar>[] Setters { get; init; } = [];

    // A [WrapManual] member is written here; the descriptor adds these entries before the generated ones.
    private static partial ControlDescriptor<RatingBarElement, RatingBar> Customize(ControlDescriptor<RatingBarElement, RatingBar> d)
        => d.OneWay(get: static e => e.IsReadOnly, set: static (c, v) => c.IsHitTestVisible = !v);
}
#endregion

#region controls-panel-record
/// <summary>A <see cref="SpreadPanel"/>: child elements side by side, matched by key across renders.</summary>
[GenerateIsotopeDescriptor(typeof(SpreadPanel))]
public partial record SpreadPanelElement(Element[] Children) : Element
{
    public double Spacing { get; init; }

    internal Action<SpreadPanel>[] Setters { get; init; } = [];
}
#endregion

#region controls-card-record
/// <summary>
/// A <see cref="CalloutCard"/>: a header, one child element in its content slot (reconciled in place across renders,
/// so a component there keeps its state) and an accent stripe. A member set back to null clears the control's value
/// (<c>ClearValueOnUnset</c>, as Isotope's Border has it); without it the generator leaves the last value written.
/// </summary>
[GenerateIsotopeDescriptor(typeof(CalloutCard), ClearValueOnUnset = true)]
public partial record CalloutCardElement(string? Header, Element Content) : Element
{
    /// <summary>The stripe's brush; null leaves the control's (or a theme token's, <c>.Accent(Theme.Accent)</c>).</summary>
    public IBrush? Accent { get; init; }

    /// <summary>Called when the card's close button is pressed (a routed event: wired with no attribute).</summary>
    public Action? OnDismissed { get; init; }

    internal Action<CalloutCard>[] Setters { get; init; } = [];
}
#endregion

#region controls-pivot-record
/// <summary>A page of a <see cref="Pivot"/>: the header its <see cref="PivotItem"/> shows, and the page's content.</summary>
public sealed record PivotPage(string Header, Element Content);

/// <summary>
/// A <see cref="Pivot"/>. Its pages are data: the descriptor makes a <see cref="PivotItem"/> for each, writes its
/// <c>Header</c>, and mounts the page's content in it, reconciled in place. <see cref="SelectedIndex"/> is controlled:
/// Unset (the default) leaves the selection to the pivot, and <see cref="OnSelectedIndexChanged"/> reports the user's.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Pivot))]
[WrapItemContainer(typeof(PivotItem))]
public partial record PivotElement(PivotPage[] Items) : Element
{
    public Optional<int> SelectedIndex { get; init; }

    public Action<int>? OnSelectedIndexChanged { get; init; }

    internal Action<Pivot>[] Setters { get; init; } = [];
}
#endregion
