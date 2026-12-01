using Isotope.UI.Core;

namespace Isotope.UI;

// The calendars and the pips pager (#228), as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs,
// with Avalonia's names: Reactor's CalendarView is Avalonia's Calendar; CalendarDatePicker and PipsPager keep theirs.

public static partial class Factories
{
    /// <summary>
    /// A calendar, as an Avalonia <see cref="Avalonia.Controls.Calendar"/> (Reactor's CalendarView).
    /// <paramref name="selectedDates"/> null (the default) lets the control own its selection; given, with
    /// <paramref name="onSelectedDatesChanged"/>, the selection is the state's. The callback gets the whole selection
    /// after each change the user makes.
    /// </summary>
    public static CalendarElement Calendar(IReadOnlyList<DateTime>? selectedDates = null, Action<IReadOnlyList<DateTime>>? onSelectedDatesChanged = null)
        => new(selectedDates, onSelectedDatesChanged);

    /// <summary>
    /// A date box with a drop-down calendar, as an Avalonia <see cref="Avalonia.Controls.CalendarDatePicker"/>.
    /// <paramref name="selectedDate"/> defaults to <see cref="Optional{T}.Unset"/>: omit it to let the control own its
    /// date, or pass the state's value (null for no date) and <paramref name="onSelectedDateChanged"/> to control it.
    /// </summary>
    public static CalendarDatePickerElement CalendarDatePicker(Optional<DateTime?> selectedDate = default, Action<DateTime?>? onSelectedDateChanged = null)
        => new(selectedDate, onSelectedDateChanged);

    /// <summary>
    /// A row of <paramref name="numberOfPages"/> pips, as an Avalonia <see cref="Avalonia.Controls.PipsPager"/>.
    /// <paramref name="selectedPageIndex"/> defaults to <see cref="Optional{T}.Unset"/>: omit it to let the control own
    /// its page.
    /// </summary>
    public static PipsPagerElement PipsPager(int numberOfPages, Optional<int> selectedPageIndex = default, Action<int>? onSelectedPageIndexChanged = null)
        => new(numberOfPages) { SelectedPageIndex = selectedPageIndex, OnSelectedPageIndexChanged = onSelectedPageIndexChanged };
}
