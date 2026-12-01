using Avalonia.Controls;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The password box, the calendars and the pips pager (#228), for docs/guide/writing-components.md (DocSnippetTests); CalendarAndPipsPagerTests runs them.</summary>
internal static class CalendarExamples
{
    #region password-calendar-pips
    public static Element Booking(RenderContext ctx)
    {
        var (password, setPassword) = ctx.UseState("");
        var (arrival, setArrival) = ctx.UseState<DateTime?>(null);
        var (nights, setNights) = ctx.UseState<IReadOnlyList<DateTime>>([]);
        var (page, setPage) = ctx.UseState(0);
        return VStack(
            PasswordBox(password, setPassword, placeholderText: "Password"),
            CalendarDatePicker(arrival, setArrival).PlaceholderText("Arrival"),
            Calendar(nights, setNights).SelectionMode(CalendarSelectionMode.SingleRange),
            PipsPager(5, page, setPage));
    }
    #endregion
}
