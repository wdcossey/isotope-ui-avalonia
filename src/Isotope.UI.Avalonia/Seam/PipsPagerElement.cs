using Avalonia.Controls;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

/// <summary>
/// A row of pips, one for each of <see cref="NumberOfPages"/> pages, as an Avalonia <see cref="Avalonia.Controls.PipsPager"/>
/// (#228). <see cref="SelectedPageIndex"/> defaults to <see cref="Optional{T}.Unset"/>, so the control owns its page
/// until one is given.
/// </summary>
[GenerateIsotopeDescriptor(typeof(PipsPager), ClearValueOnUnset = true, Exclude = new[] { "SelectedIndexChanged" })]
[WrapManual("NumberOfPages")]
[WrapManual("SelectedPageIndex")]
public partial record PipsPagerElement(int NumberOfPages) : Element
{
    /// <summary>The page shown as selected, from 0; Unset (the default) lets the control own it.</summary>
    public Optional<int> SelectedPageIndex { get; init; }

    /// <summary>Called with the new page when the user picks one (a pip, an arrow button, or a key).</summary>
    public Action<int>? OnSelectedPageIndexChanged { get; init; }

    /// <summary>The most pips shown at once (Avalonia's default, as WinUI's: 5); the row scrolls past more.</summary>
    public int MaxVisiblePips { get; init; } = 5;

    /// <summary>
    /// Whether the previous-page button shows, as Avalonia's <c>IsPreviousButtonVisible</c>; null (the default) keeps
    /// Avalonia's, which shows it. WinUI's <c>PreviousButtonVisibility</c> hid it by default.
    /// </summary>
    public bool? IsPreviousButtonVisible { get; init; }

    /// <summary>
    /// Whether the next-page button shows, as Avalonia's <c>IsNextButtonVisible</c>; null (the default) keeps Avalonia's,
    /// which shows it. WinUI's <c>NextButtonVisibility</c> hid it by default.
    /// </summary>
    public bool? IsNextButtonVisible { get; init; }

    /// <summary>Whether the pips run across (the default) or down.</summary>
    public Avalonia.Layout.Orientation? Orientation { get; init; }

    internal Action<PipsPager>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnSelectedPageIndexChanged is not null;

    // The page count is written before the page, which Avalonia keeps within it. When the count shrinks past the page the
    // control shows while the element controls the page, Avalonia would clamp the page in the write and raise
    // SelectedIndexChanged, which would reach the callback as the user's: the element's page is written first (within
    // the old count), its event dropped, and the count after it. Avalonia raises SelectedIndexChanged inside the write;
    // upstream's Controlled entry arms each value it writes and drops the event that reads it back.
    private static partial ControlDescriptor<PipsPagerElement, PipsPager> Customize(ControlDescriptor<PipsPagerElement, PipsPager> d)
        => d.Imperative(
                mount:  static (c, e) => c.NumberOfPages = e.NumberOfPages,
                update: static (c, o, n) =>
                {
                    if (c.NumberOfPages == n.NumberOfPages) return;
                    if (n.SelectedPageIndex.HasValue && n.NumberOfPages <= c.SelectedPageIndex
                        && n.SelectedPageIndex.Value is var page && page >= 0 && page < n.NumberOfPages)
                        IsotopeBinding.WriteSuppressed(c, () => c.SelectedPageIndex = page);
                    c.NumberOfPages = n.NumberOfPages;
                })
            .Controlled<int, PipsPagerSelectedIndexChangedEventArgs>(
                get:         static e => e.SelectedPageIndex,
                set:         static (c, v) => c.SelectedPageIndex = v,
                subscribe:   static (fe, h) => ((PipsPager)fe).SelectedIndexChanged += h,
                unsubscribe: static (fe, h) => { },
                callback:    static e => e.OnSelectedPageIndexChanged,
                readBack:    static c => c.SelectedPageIndex);
}
