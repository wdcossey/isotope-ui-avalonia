using Avalonia.Controls;
using Isotope.UI.Core;

namespace Isotope.UI;

// The modifiers of the calendars and the pips pager (#228), from upstream's src/Reactor/Elements/ElementExtensions.cs,
// with the names of the Avalonia properties they set (tools/naming/renames.json maps Reactor's).

public static partial class ElementExtensions
{
    /// <summary>The selected dates, controlled (<see cref="CalendarElement.SelectedDates"/>): <c>Calendar().SelectedDates([day])</c>.</summary>
    public static CalendarElement SelectedDates(this CalendarElement el, IReadOnlyList<DateTime>? dates) =>
        el with { SelectedDates = dates };

    /// <summary>How many dates the user can select (<see cref="CalendarElement.SelectionMode"/>).</summary>
    public static CalendarElement SelectionMode(this CalendarElement el, CalendarSelectionMode mode) =>
        el with { SelectionMode = mode };

    /// <summary>The view shown first: Month, Year or Decade (<see cref="CalendarElement.DisplayMode"/>).</summary>
    public static CalendarElement DisplayMode(this CalendarElement el, CalendarMode mode) =>
        el with { DisplayMode = mode };

    /// <summary>The first date shown (Reactor's <c>MinDate</c>).</summary>
    public static CalendarElement DisplayDateStart(this CalendarElement el, DateTime date) =>
        el with { DisplayDateStart = date };

    /// <summary>The last date shown (Reactor's <c>MaxDate</c>).</summary>
    public static CalendarElement DisplayDateEnd(this CalendarElement el, DateTime date) =>
        el with { DisplayDateEnd = date };

    /// <summary>The day that starts each week.</summary>
    public static CalendarElement FirstDayOfWeek(this CalendarElement el, DayOfWeek day) =>
        el with { FirstDayOfWeek = day };

    /// <summary>Whether today's date is highlighted.</summary>
    public static CalendarElement IsTodayHighlighted(this CalendarElement el, bool highlighted = true) =>
        el with { IsTodayHighlighted = highlighted };

    /// <summary>The faint text shown while no date is selected.</summary>
    public static CalendarDatePickerElement PlaceholderText(this CalendarDatePickerElement el, string text) =>
        el with { PlaceholderText = text };

    /// <summary>The first date the calendar shows (Reactor's <c>MinDate</c>).</summary>
    public static CalendarDatePickerElement DisplayDateStart(this CalendarDatePickerElement el, DateTime date) =>
        el with { DisplayDateStart = date };

    /// <summary>The last date the calendar shows (Reactor's <c>MaxDate</c>).</summary>
    public static CalendarDatePickerElement DisplayDateEnd(this CalendarDatePickerElement el, DateTime date) =>
        el with { DisplayDateEnd = date };

    /// <summary>
    /// The format of the date shown in the box, a .NET date format string: <c>.CustomDateFormatString("yyyy-MM-dd")</c>
    /// (<see cref="CalendarDatePickerElement.CustomDateFormatString"/>).
    /// </summary>
    public static CalendarDatePickerElement CustomDateFormatString(this CalendarDatePickerElement el, string format) =>
        el with { CustomDateFormatString = format };

    /// <summary>The day that starts each week in the calendar.</summary>
    public static CalendarDatePickerElement FirstDayOfWeek(this CalendarDatePickerElement el, DayOfWeek day) =>
        el with { FirstDayOfWeek = day };

    /// <summary>Whether today's date is highlighted in the calendar.</summary>
    public static CalendarDatePickerElement IsTodayHighlighted(this CalendarDatePickerElement el, bool highlighted = true) =>
        el with { IsTodayHighlighted = highlighted };

    /// <summary>Opens or closes the calendar when the value changes (Reactor's <c>IsCalendarOpen</c>).</summary>
    public static CalendarDatePickerElement IsDropDownOpen(this CalendarDatePickerElement el, bool open = true) =>
        el with { IsDropDownOpen = open };

    /// <summary>The most pips shown at once.</summary>
    public static PipsPagerElement MaxVisiblePips(this PipsPagerElement el, int max) =>
        el with { MaxVisiblePips = max };

    /// <summary>Whether the previous-page button shows (Reactor's <c>PreviousButtonVisibility</c>).</summary>
    public static PipsPagerElement IsPreviousButtonVisible(this PipsPagerElement el, bool visible = true) =>
        el with { IsPreviousButtonVisible = visible };

    /// <summary>Whether the next-page button shows (Reactor's <c>NextButtonVisibility</c>).</summary>
    public static PipsPagerElement IsNextButtonVisible(this PipsPagerElement el, bool visible = true) =>
        el with { IsNextButtonVisible = visible };
}
