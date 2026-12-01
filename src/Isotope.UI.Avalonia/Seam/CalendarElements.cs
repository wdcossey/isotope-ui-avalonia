using Avalonia.Controls;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The calendars (#228): Reactor's CalendarView is Avalonia's Calendar, and its CalendarDatePicker Avalonia's. The records
// mirror upstream's, with Avalonia's member names (#31) and value types: Avalonia's calendars take DateTime, where WinUI's
// took DateTimeOffset, and Calendar's SelectionMode, DisplayMode and FirstDayOfWeek are Avalonia's enums.

/// <summary>
/// A calendar, as an Avalonia <see cref="Avalonia.Controls.Calendar"/> (Reactor's CalendarView). <see cref="SelectedDates"/>
/// null (the default) lets the control own its selection; given, it is controlled.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Calendar), ClearValueOnUnset = true, Exclude = new[] { "SelectedDatesChanged" })]
[WrapManual("SelectedDates")]
[WrapManual("OnSelectedDatesChanged")]
[WrapManual("SelectionMode")]
[WrapManual("DisplayDateStart")]
[WrapManual("DisplayDateEnd")]
public partial record CalendarElement(
    IReadOnlyList<DateTime>? SelectedDates = null,
    Action<IReadOnlyList<DateTime>>? OnSelectedDatesChanged = null) : Element
{
    /// <summary>
    /// How many dates the user can select, as Avalonia's <c>SelectionMode</c>: one (<see cref="CalendarSelectionMode.SingleDate"/>,
    /// the default), one range, several ranges, or none. Reactor's <c>Single</c> is <c>SingleDate</c>, its <c>Multiple</c>
    /// <c>MultipleRange</c>.
    /// </summary>
    public CalendarSelectionMode SelectionMode { get; init; } = CalendarSelectionMode.SingleDate;

    /// <summary>The view shown first (Month, Year or Decade), as Avalonia's <c>DisplayMode</c>; the user can change it.</summary>
    public CalendarMode DisplayMode { get; init; } = CalendarMode.Month;

    /// <summary>The first date shown, as Avalonia's <c>DisplayDateStart</c> (Reactor's <c>MinDate</c>); null shows every date.</summary>
    public DateTime? DisplayDateStart { get; init; }

    /// <summary>The last date shown, as Avalonia's <c>DisplayDateEnd</c> (Reactor's <c>MaxDate</c>); null shows every date.</summary>
    public DateTime? DisplayDateEnd { get; init; }

    /// <summary>The day that starts each week; null keeps Avalonia's, the current culture's.</summary>
    public DayOfWeek? FirstDayOfWeek { get; init; }

    /// <summary>Whether today's date is highlighted (Avalonia's default: true).</summary>
    public bool IsTodayHighlighted { get; init; } = true;

    internal Action<Calendar>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnSelectedDatesChanged is not null;

    // Avalonia clears the selection when the mode changes, and keeps only one date in SingleDate mode: the mode is
    // written before the dates. The display range goes after them, when it or the selection changed, compared with the
    // control's: Avalonia moves a bound to take in a selected date (a date selected outside the range widens it, and a
    // bound written past the selection is moved back to it), so a range written before the dates, or skipped while the
    // dates change, could keep a bound the app didn't ask for. A null bound is cleared. A calendar that owns its
    // selection loses it when the mode changes, and its callback is told (the selection is the control's).
    private static partial ControlDescriptor<CalendarElement, Calendar> Customize(ControlDescriptor<CalendarElement, Calendar> d)
        => d.OneWay<CalendarSelectionMode>(
                get: static e => e.SelectionMode,
                set: static (c, v) => c.SelectionMode = v)
            .Imperative(
                mount:  static (c, e) => WriteDates(c, null, e),
                update: static (c, o, n) => WriteDates(c, o, n))
            .Imperative(
                mount:  static (c, e) => WriteRange(c, e),
                update: static (c, o, n) =>
                {
                    if (o.DisplayDateStart != n.DisplayDateStart || o.DisplayDateEnd != n.DisplayDateEnd || !SameSelection(o, n))
                        WriteRange(c, n);
                })
            .HandCodedEvent<CalendarEventPayload, EventHandler<SelectionChangedEventArgs>>(
                subscribe:       static (c, h) =>
                {
                    ModifierEvents.GetOrCreateControlEventPayload<CalendarEventPayload>(c).Dates = [.. c.SelectedDates];
                    c.SelectedDatesChanged += h;
                },
                callbackPresent: static e => e.OnSelectedDatesChanged,
                trampoline:      __SelectedDatesChangedTrampoline,
                slotIsNull:      static p => p.SelectedDatesChangedTrampoline is null,
                setSlot:         static (p, h) => p.SelectedDatesChangedTrampoline = h)
            // A calendar removed with a report posted: unsubscribe and drop it, so the removed element's callback isn't called.
            .WithUnmount(static (in UnmountContext _, Calendar c) =>
            {
                if (Reconciler.TryGetControlEventPayload<CalendarEventPayload>(c) is not { SelectedDatesChangedTrampoline: { } h } payload) return;
                c.SelectedDatesChanged -= h;
                payload.SelectedDatesChangedTrampoline = null;
            });

    private static void WriteRange(Calendar c, CalendarElement n)
    {
        WriteBound(c, Calendar.DisplayDateStartProperty, n.DisplayDateStart);
        WriteBound(c, Calendar.DisplayDateEndProperty, n.DisplayDateEnd);
    }

    private static void WriteBound(Calendar c, Avalonia.StyledProperty<DateTime?> property, DateTime? value)
    {
        if (c.GetValue(property) == value) return;
        if (value is null) c.ClearValue(property);
        else c.SetValue(property, value);
    }

    // Upstream's rule for a controlled value: written when it differs from the last render's (compared by the dates, so a
    // list built each render is skipped when it holds the same), or when the mode changed, which clears the selection;
    // and then only when the calendar doesn't hold those dates already. The dates written become the ones last reported,
    // so the report the write posts finds no change (the echo is dropped), and a change the user makes after it is reported.
    private static void WriteDates(Calendar c, CalendarElement? o, CalendarElement n)
    {
        if (n.SelectedDates is not { } dates) return;
        if (o is not null && o.SelectionMode == n.SelectionMode && o.SelectedDates is { } old && SameDates(old, dates)) return;
        // A calendar that selects nothing has no selection to write (Avalonia throws).
        if (n.SelectionMode != CalendarSelectionMode.None && !SameDates(c.SelectedDates, dates))
        {
            // Days, without their time: Avalonia keeps a date as given, and steps a range a day at a time from its start.
            if (n.SelectionMode == CalendarSelectionMode.SingleDate || dates.Count == 0)
                c.SelectedDate = dates.Count == 0 ? null : dates[0].Date;
            else
            {
                c.SelectedDates.Clear();
                if (n.SelectionMode == CalendarSelectionMode.SingleRange)
                    c.SelectedDates.AddRange(dates.Min().Date, dates.Max().Date); // one range: each single add would start a new one
                else
                    foreach (var date in dates) c.SelectedDates.Add(date.Date);
            }
        }
        if (Reconciler.TryGetControlEventPayload<CalendarEventPayload>(c) is { } payload)
            payload.Dates = [.. c.SelectedDates];
    }

    private static bool SameSelection(CalendarElement o, CalendarElement n) =>
        o.SelectionMode == n.SelectionMode
        && (ReferenceEquals(o.SelectedDates, n.SelectedDates)
            || (o.SelectedDates is { } a && n.SelectedDates is { } b && SameDates(a, b)));

    // By day, in order: the dates written are days, and the ones the user picks too.
    private static bool SameDates(IReadOnlyList<DateTime> a, IReadOnlyList<DateTime> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i].Date != b[i].Date) return false;
        return true;
    }

    // Avalonia raises SelectedDatesChanged for each date added or removed (a range is several), so the first change posts
    // one report, which reads the selection once the gesture is done and calls back if it differs from the one last
    // reported or written.
    private static readonly EventHandler<SelectionChangedEventArgs> __SelectedDatesChangedTrampoline = (s, _) =>
    {
        var calendar = (Calendar)s!;
        if (Reconciler.TryGetControlEventPayload<CalendarEventPayload>(calendar) is not { ReportPosted: false } payload) return;
        payload.ReportPosted = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            payload.ReportPosted = false;
            if (payload.SelectedDatesChangedTrampoline is null) return; // unmounted since
            DateTime[] dates = [.. calendar.SelectedDates];
            if (SameDates(dates, payload.Dates)) return;
            payload.Dates = dates;
            if (!Reconciler.TryGetReactorState(calendar, out var state)) return;
            (state.Element as CalendarElement)?.OnSelectedDatesChanged?.Invoke(dates);
        });
    };
}

/// <summary>
/// A date picker with a drop-down calendar, as an Avalonia <see cref="Avalonia.Controls.CalendarDatePicker"/>.
/// <see cref="SelectedDate"/> defaults to <see cref="Optional{T}.Unset"/>, so the control owns its date until one is
/// given; a given null clears it.
/// </summary>
[GenerateIsotopeDescriptor(typeof(CalendarDatePicker), ClearValueOnUnset = true, Exclude = new[] { "SelectedDateChanged" })]
[WrapManual("SelectedDate")]
[WrapManual("DisplayDateStart")]
[WrapManual("DisplayDateEnd")]
[WrapManual("CustomDateFormatString")]
[WrapManual("FirstDayOfWeek")]
public partial record CalendarDatePickerElement(
    Optional<DateTime?> SelectedDate = default,
    Action<DateTime?>? OnSelectedDateChanged = null) : Element
{
    /// <summary>The faint text shown while no date is selected.</summary>
    public string? PlaceholderText { get; init; }

    /// <summary>The first date the calendar shows, as Avalonia's <c>DisplayDateStart</c> (Reactor's <c>MinDate</c>); null shows every date.</summary>
    public DateTime? DisplayDateStart { get; init; }

    /// <summary>The last date the calendar shows, as Avalonia's <c>DisplayDateEnd</c> (Reactor's <c>MaxDate</c>); null shows every date.</summary>
    public DateTime? DisplayDateEnd { get; init; }

    /// <summary>
    /// The format of the date shown in the box, a .NET date format string (<c>"yyyy-MM-dd"</c>, <c>"D"</c>), as
    /// Avalonia's <c>CustomDateFormatString</c> with its <c>SelectedDateFormat</c> Custom; null (the default) keeps
    /// Avalonia's short date. Reactor's <c>DateFormat</c> took WinUI's format template (<c>"{month.full} {day.integer}"</c>).
    /// </summary>
    public string? CustomDateFormatString { get; init; }

    /// <summary>
    /// The day that starts each week in the calendar; null keeps Avalonia's, the current culture's (which a picker sets
    /// when it is made: going back to null writes it again, since clearing the property would give Sunday).
    /// </summary>
    public DayOfWeek? FirstDayOfWeek { get; init; }

    /// <summary>
    /// Whether today's date is highlighted in the calendar; null (the default) keeps Avalonia's, which doesn't (Reactor's
    /// did).
    /// </summary>
    public bool? IsTodayHighlighted { get; init; }

    /// <summary>
    /// Whether the calendar is open, as Avalonia's <c>IsDropDownOpen</c> (Reactor's <c>IsCalendarOpen</c>): written when
    /// it changes, so the user can still open and close it in between.
    /// </summary>
    public bool IsDropDownOpen { get; init; }

    internal Action<CalendarDatePicker>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnSelectedDateChanged is not null;

    // The range is written after the date, as Calendar's, and the format with its mode.
    // Avalonia raises SelectedDateChanged from its template's calendar, posted (inside the write when the date is
    // cleared), and also for the date it is given before its template is applied, when it is: so, rather than upstream's armed echo (one write, one event), the date last
    // written or reported is kept, and an event that reads it back is dropped.
    private static partial ControlDescriptor<CalendarDatePickerElement, CalendarDatePicker> Customize(ControlDescriptor<CalendarDatePickerElement, CalendarDatePicker> d)
        => d.Imperative(
                mount:  static (c, e) => WriteFormat(c, null, e),
                update: static (c, o, n) => WriteFormat(c, o, n))
            .Imperative(
                mount:  static (c, e) => { if (e.FirstDayOfWeek is { } day) c.FirstDayOfWeek = day; },
                update: static (c, o, n) =>
                {
                    if (o.FirstDayOfWeek != n.FirstDayOfWeek)
                        c.FirstDayOfWeek = n.FirstDayOfWeek ?? System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
                })
            .Imperative(
                mount:  static (c, e) => WriteDate(c, null, e),
                update: static (c, o, n) => WriteDate(c, o, n))
            .Imperative(
                mount:  static (c, e) => WriteRange(c, e),
                update: static (c, o, n) => WriteRange(c, n))
            .HandCodedEvent<CalendarDatePickerEventPayload, EventHandler<SelectionChangedEventArgs>>(
                subscribe:       static (c, h) =>
                {
                    ModifierEvents.GetOrCreateControlEventPayload<CalendarDatePickerEventPayload>(c).Date = c.SelectedDate;
                    c.SelectedDateChanged += h;
                },
                callbackPresent: static e => e.OnSelectedDateChanged,
                trampoline:      __SelectedDateChangedTrampoline,
                slotIsNull:      static p => p.SelectedDateChangedTrampoline is null,
                setSlot:         static (p, h) => p.SelectedDateChangedTrampoline = h)
            .WithUnmount(static (in UnmountContext _, CalendarDatePicker c) =>
            {
                if (Reconciler.TryGetControlEventPayload<CalendarDatePickerEventPayload>(c) is not { SelectedDateChangedTrampoline: { } h } payload) return;
                c.SelectedDateChanged -= h;
                payload.SelectedDateChangedTrampoline = null;
            });

    // Upstream's rule for a controlled value: written when it differs from the last render's (or at the mount), and then
    // only when the picker doesn't hold it already.
    private static void WriteDate(CalendarDatePicker c, CalendarDatePickerElement? o, CalendarDatePickerElement n)
    {
        if (!n.SelectedDate.HasValue) return;
        if (o is not null && o.SelectedDate.HasValue && o.SelectedDate.Value == n.SelectedDate.Value) return;
        // Kept before the write too: Avalonia raises the event inside it when the date is cleared, posted otherwise.
        var payload = Reconciler.TryGetControlEventPayload<CalendarDatePickerEventPayload>(c);
        if (payload is not null) payload.Date = n.SelectedDate.Value;
        if (c.SelectedDate != n.SelectedDate.Value) c.SelectedDate = n.SelectedDate.Value;
        if (payload is not null) payload.Date = c.SelectedDate;
    }

    private static readonly EventHandler<SelectionChangedEventArgs> __SelectedDateChangedTrampoline = (s, _) =>
    {
        var picker = (CalendarDatePicker)s!;
        if (Reconciler.TryGetControlEventPayload<CalendarDatePickerEventPayload>(picker) is not { SelectedDateChangedTrampoline: not null } payload) return;
        var date = picker.SelectedDate;
        if (date == payload.Date) return;
        payload.Date = date;
        if (!Reconciler.TryGetReactorState(picker, out var state)) return;
        (state.Element as CalendarDatePickerElement)?.OnSelectedDateChanged?.Invoke(date);
    };

    private static void WriteRange(CalendarDatePicker c, CalendarDatePickerElement n)
    {
        WriteBound(c, CalendarDatePicker.DisplayDateStartProperty, n.DisplayDateStart);
        WriteBound(c, CalendarDatePicker.DisplayDateEndProperty, n.DisplayDateEnd);
    }

    private static void WriteBound(CalendarDatePicker c, Avalonia.StyledProperty<DateTime?> property, DateTime? value)
    {
        if (c.GetValue(property) == value) return;
        if (value is null) c.ClearValue(property);
        else c.SetValue(property, value);
    }

    private static void WriteFormat(CalendarDatePicker c, CalendarDatePickerElement? o, CalendarDatePickerElement n)
    {
        if (o is not null && o.CustomDateFormatString == n.CustomDateFormatString) return;
        if (!string.IsNullOrWhiteSpace(n.CustomDateFormatString) && n.CustomDateFormatString is { } format) // Avalonia rejects an empty one
        {
            c.CustomDateFormatString = format;
            c.SelectedDateFormat = CalendarDatePickerFormat.Custom;
        }
        else
        {
            c.ClearValue(CalendarDatePicker.SelectedDateFormatProperty);
            c.ClearValue(CalendarDatePicker.CustomDateFormatStringProperty);
        }
    }
}
