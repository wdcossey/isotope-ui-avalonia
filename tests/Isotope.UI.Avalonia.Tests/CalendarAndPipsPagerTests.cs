using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvCalendar = Avalonia.Controls.Calendar;
using AvCalendarDatePicker = Avalonia.Controls.CalendarDatePicker;
using AvPipsPager = Avalonia.Controls.PipsPager;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The controls of #228: a password box is a TextBox with its PasswordChar; Calendar (Reactor's CalendarView) and
/// CalendarDatePicker on Avalonia's, with controlled selections whose engine writes don't echo; and PipsPager on
/// Avalonia's, with a controlled page written after the page count.
/// </summary>
public sealed class CalendarAndPipsPagerTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // Templated controls: Avalonia's CalendarDatePicker raises SelectedDateChanged from its template's calendar, posted.
    private void Show(TestHost host)
    {
        var window = new Window { Width = 600, Height = 400, Content = host.Root };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Pump(TestHost host)
    {
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }
    private static readonly DateTime Day1 = new(2026, 3, 10);
    private static readonly DateTime Day2 = new(2026, 3, 12);
    private static readonly DateTime Day3 = new(2026, 3, 20);

    // ── PasswordBox ─────────────────────────────────────────────────

    [AvaloniaFact]
    public void PasswordBox_is_a_text_box_that_masks_its_text()
    {
        var host = new TestHost(() => PasswordBox("secret", placeholderText: "Password"));
        var box = Assert.IsType<AvTextBox>(host.Root.Child);
        Assert.Equal(("secret", '●', "Password", false), (box.Text, box.PasswordChar, box.PlaceholderText, box.RevealPassword));
    }

    [AvaloniaFact]
    public void PasswordChar_and_RevealPassword_are_written_when_they_change_and_cleared_when_left_out()
    {
        char? passwordChar = '*';
        var reveal = false;
        var host = new TestHost(() =>
        {
            var box = TextBox("secret");
            if (passwordChar is { } c) box = box.PasswordChar(c);
            return reveal ? box.RevealPassword() : box;
        });
        var control = Assert.IsType<AvTextBox>(host.Root.Child);
        Assert.Equal(('*', false), (control.PasswordChar, control.RevealPassword));

        reveal = true;
        host.Render();
        Assert.True(control.RevealPassword);

        passwordChar = '#';
        host.Render();
        Assert.Equal('#', control.PasswordChar);

        passwordChar = null;
        reveal = false;
        host.Render();
        Assert.Same(control, host.Root.Child);
        Assert.Equal((default(char), false), (control.PasswordChar, control.RevealPassword)); // a plain text box again
    }

    [AvaloniaFact]
    public void A_controlled_PasswordBox_reports_what_the_user_types_and_its_writes_do_not_echo()
    {
        var reported = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            var (password, setPassword) = ctx.UseState("");
            return PasswordBox(password, v => { reported.Add(v); setPassword(v); });
        }));
        var box = host.All<AvTextBox>()[0];

        box.Text = "abc"; // as typing does
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["abc"], reported);
        Assert.Equal('●', box.PasswordChar);
    }

    // ── Calendar ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Calendar_writes_its_controlled_dates_without_reporting_them()
    {
        var reported = new List<IReadOnlyList<DateTime>>();
        IReadOnlyList<DateTime> dates = [Day1];
        var host = new TestHost(() => Calendar(dates, reported.Add));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);
        Assert.Equal(Day1, calendar.SelectedDate);

        dates = [Day2];
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Day2, calendar.SelectedDate);
        Assert.Equal([Day2], calendar.SelectedDates);
        Assert.Empty(reported);

        dates = [];
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(calendar.SelectedDate);
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void Calendar_reports_the_whole_selection_once_after_the_user_changes_it()
    {
        var reported = new List<DateTime[]>();
        var host = new TestHost(() => Component(ctx =>
        {
            var (dates, setDates) = ctx.UseState<IReadOnlyList<DateTime>>([Day1]);
            return Calendar(dates, v => { reported.Add([.. v]); setDates(v); }).SelectionMode(CalendarSelectionMode.MultipleRange);
        }));
        var calendar = host.All<AvCalendar>()[0];
        Show(host); // the template's calendar takes the dates written at the mount: not reported
        Assert.Empty(reported);

        calendar.SelectedDates.Add(Day2); // one gesture, two changes (Avalonia raises an event for each): one report
        calendar.SelectedDates.Add(Day3);
        Pump(host);
        Assert.Equal([[Day1, Day2, Day3]], reported);

        calendar.SelectedDates.AddRange(Day3.AddDays(1), Day3.AddDays(2)); // a range the user drags
        Pump(host);
        Assert.Equal([Day1, Day2, Day3, Day3.AddDays(1), Day3.AddDays(2)], reported[^1]);
        Assert.Equal(2, reported.Count);
        Assert.Equal(5, calendar.SelectedDates.Count); // the state's re-render wrote nothing back
    }

    [AvaloniaFact]
    public void A_selection_the_state_ignores_is_put_back_when_the_dates_change_and_not_before()
    {
        // As upstream's controlled value: equal dates (a new list holding the same) aren't written again, so the user's
        // selection stays until the element's dates change.
        var reported = new List<DateTime[]>();
        var dates = new[] { Day1 };
        var host = new TestHost(() => Calendar([.. dates], v => reported.Add([.. v])));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);

        calendar.SelectedDate = Day3; // the user picks a day; the app ignores it
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([[Day3]], reported);
        host.Render();
        Assert.Equal(Day3, calendar.SelectedDate);

        dates = [Day2];
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Day2, calendar.SelectedDate);
        Assert.Single(reported);
    }

    [AvaloniaFact]
    public void A_calendar_given_no_dates_owns_its_selection()
    {
        var mode = CalendarMode.Month;
        var host = new TestHost(() => Calendar().DisplayMode(mode));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);
        calendar.SelectedDate = Day3;
        mode = CalendarMode.Year;
        host.Render();
        Assert.Equal((Day3, CalendarMode.Year), (calendar.SelectedDate, calendar.DisplayMode));
    }

    [AvaloniaFact]
    public void The_selection_mode_is_written_before_the_dates_and_a_new_mode_writes_them_again()
    {
        var mode = CalendarSelectionMode.MultipleRange;
        var host = new TestHost(() => Calendar([Day1, Day3]).SelectionMode(mode));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);
        Assert.Equal([Day1, Day3], calendar.SelectedDates);

        mode = CalendarSelectionMode.SingleDate; // Avalonia clears the selection when the mode changes
        host.Render();
        Assert.Equal([Day1], calendar.SelectedDates); // one date: the first

        mode = CalendarSelectionMode.MultipleRange;
        host.Render();
        Assert.Equal([Day1, Day3], calendar.SelectedDates);

        mode = CalendarSelectionMode.SingleRange; // one range, from the first date to the last
        host.Render();
        Assert.Equal(Enumerable.Range(0, 11).Select(i => Day1.AddDays(i)), calendar.SelectedDates);
    }

    [AvaloniaFact]
    public void Dates_with_a_time_of_day_select_whole_days()
    {
        var host = new TestHost(() => Calendar([Day1.AddHours(14.5), Day2.AddHours(9)]).SelectionMode(CalendarSelectionMode.SingleRange));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);
        Assert.Equal([Day1, Day1.AddDays(1), Day2], calendar.SelectedDates); // the range's last day too
    }

    [AvaloniaFact]
    public void A_range_and_dates_moved_together_keep_the_range_asked_for()
    {
        // Avalonia moves a bound written past the selection back to it: the range goes after the dates.
        var month = 1;
        var host = new TestHost(() => Calendar([new DateTime(2026, month, 15)])
            .DisplayDateStart(new DateTime(2026, month, 1)).DisplayDateEnd(new DateTime(2026, month, 28)));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);

        month = 2;
        host.Render();
        Assert.Equal((new DateTime(2026, 2, 1), new DateTime(2026, 2, 28)), (calendar.DisplayDateStart!.Value, calendar.DisplayDateEnd!.Value));
        Assert.Equal(new DateTime(2026, 2, 15), calendar.SelectedDate);

        var pickerHost = new TestHost(() => CalendarDatePicker(new DateTime(2026, month, 15))
            .DisplayDateStart(new DateTime(2026, month, 1)).DisplayDateEnd(new DateTime(2026, month, 28)));
        var picker = Assert.IsType<AvCalendarDatePicker>(pickerHost.Root.Child);
        Show(pickerHost);
        month = 3;
        pickerHost.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((new DateTime(2026, 3, 1), new DateTime(2026, 3, 28), new DateTime(2026, 3, 15)),
            (picker.DisplayDateStart!.Value, picker.DisplayDateEnd!.Value, picker.SelectedDate!.Value));
    }

    [AvaloniaFact]
    public void Calendar_range_and_first_day_are_written_and_cleared_when_left_out()
    {
        var set = true;
        var host = new TestHost(() => set
            ? Calendar().DisplayDateStart(Day1).DisplayDateEnd(Day3).FirstDayOfWeek(DayOfWeek.Monday)
            : Calendar());
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);
        Assert.Equal((Day1, Day3, DayOfWeek.Monday), (calendar.DisplayDateStart, calendar.DisplayDateEnd, calendar.FirstDayOfWeek));

        set = false;
        host.Render();
        Assert.Equal((null, null), (calendar.DisplayDateStart, calendar.DisplayDateEnd));
        Assert.Equal(new AvCalendar().FirstDayOfWeek, calendar.FirstDayOfWeek);
    }

    [AvaloniaFact]
    public void A_bound_Avalonia_moved_to_the_selection_is_not_written_again_on_every_render()
    {
        var highlight = true;
        var host = new TestHost(() => Calendar([Day1]).DisplayDateStart(Day2).IsTodayHighlighted(highlight));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);
        var writes = 0;
        calendar.PropertyChanged += (_, e) => { if (e.Property == AvCalendar.DisplayDateStartProperty) writes++; };

        highlight = false; // a render that changes neither the range nor the dates
        host.Render();
        Assert.Equal(0, writes);
    }

    [AvaloniaFact]
    public void A_range_moved_past_its_old_end_is_written()
    {
        var start = Day1;
        var end = Day2;
        var host = new TestHost(() => Calendar().DisplayDateStart(start).DisplayDateEnd(end));
        var calendar = Assert.IsType<AvCalendar>(host.Root.Child);

        start = new DateTime(2027, 1, 1);
        end = new DateTime(2027, 2, 1);
        host.Render();
        Assert.Equal((start, end), (calendar.DisplayDateStart!.Value, calendar.DisplayDateEnd!.Value));
    }

    // ── CalendarDatePicker ──────────────────────────────────────────

    [AvaloniaFact]
    public void CalendarDatePicker_user_change_reaches_the_state_and_an_engine_write_does_not_echo()
    {
        var reported = new List<DateTime?>();
        Action<DateTime?>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (date, setDate) = ctx.UseState<DateTime?>(Day1);
            set = setDate;
            return CalendarDatePicker(date, v => { reported.Add(v); setDate(v); }).PlaceholderText("Pick a day");
        }));
        var picker = host.All<AvCalendarDatePicker>()[0];
        Show(host); // the template's calendar takes the date written at the mount: not reported
        Assert.Equal((Day1, "Pick a day"), (picker.SelectedDate, picker.PlaceholderText));
        Assert.Empty(reported);

        picker.SelectedDate = Day2; // as the calendar's click does
        Pump(host);
        Assert.Equal(Day2, picker.SelectedDate);
        Assert.Equal([Day2], reported);

        set!(Day3);
        Pump(host);
        Assert.Equal(Day3, picker.SelectedDate);
        set!(null); // a given null clears the date
        Pump(host);
        Assert.Null(picker.SelectedDate);
        Assert.Equal([Day2], reported);

        picker.SelectedDate = Day1; // a write left nothing armed
        Pump(host);
        Assert.Equal([Day2, Day1], reported);
    }

    [AvaloniaFact]
    public void CalendarDatePicker_writes_its_display_range_and_its_date()
    {
        var start = new DateTime(2030, 1, 1);
        var date = new DateTime(2030, 6, 1);
        var host = new TestHost(() => CalendarDatePicker(date).DisplayDateStart(start).DisplayDateEnd(new DateTime(2030, 12, 31)));
        var picker = Assert.IsType<AvCalendarDatePicker>(host.Root.Child);
        Assert.Equal((date, start), (picker.SelectedDate, picker.DisplayDateStart));
    }

    [AvaloniaFact]
    public void CalendarDatePicker_custom_format_sets_the_custom_mode_and_null_restores_the_short_date()
    {
        string? format = "yyyy-MM-dd";
        var host = new TestHost(() => format is { } f ? CalendarDatePicker(Day1).CustomDateFormatString(f) : CalendarDatePicker(Day1));
        var picker = Assert.IsType<AvCalendarDatePicker>(host.Root.Child);
        Assert.Equal((CalendarDatePickerFormat.Custom, "yyyy-MM-dd"), (picker.SelectedDateFormat, picker.CustomDateFormatString));

        format = null;
        host.Render();
        Assert.Equal(CalendarDatePickerFormat.Short, picker.SelectedDateFormat);
    }

    [AvaloniaFact]
    public void CalendarDatePicker_empty_format_is_no_format()
    {
        var format = "D";
        var host = new TestHost(() => CalendarDatePicker(Day1).CustomDateFormatString(format));
        var picker = Assert.IsType<AvCalendarDatePicker>(host.Root.Child);
        format = " "; // Avalonia rejects an empty format string
        host.Render();
        Assert.Equal(CalendarDatePickerFormat.Short, picker.SelectedDateFormat);
    }

    [AvaloniaFact]
    public void CalendarDatePicker_first_day_left_out_again_is_the_culture_s()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE"); // weeks start on Monday
        try
        {
            DayOfWeek? day = DayOfWeek.Friday;
            var host = new TestHost(() => CalendarDatePicker() with { FirstDayOfWeek = day });
            var picker = Assert.IsType<AvCalendarDatePicker>(host.Root.Child);
            Assert.Equal(DayOfWeek.Friday, picker.FirstDayOfWeek);

            day = null;
            host.Render();
            Assert.Equal(new AvCalendarDatePicker().FirstDayOfWeek, picker.FirstDayOfWeek);
            Assert.Equal(DayOfWeek.Monday, picker.FirstDayOfWeek);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [AvaloniaFact]
    public void CalendarDatePicker_unset_date_is_the_control_s_and_highlight_null_keeps_Avalonia_s()
    {
        bool? highlight = true;
        var host = new TestHost(() => CalendarDatePicker() with { IsTodayHighlighted = highlight });
        var picker = Assert.IsType<AvCalendarDatePicker>(host.Root.Child);
        Assert.True(picker.IsTodayHighlighted);
        picker.SelectedDate = Day2;

        highlight = null;
        host.Render();
        Assert.Equal((Day2, false), (picker.SelectedDate, picker.IsTodayHighlighted));
    }

    // ── PipsPager ───────────────────────────────────────────────────

    [AvaloniaFact]
    public void PipsPager_writes_its_page_count_before_its_page()
    {
        var host = new TestHost(() => PipsPager(10, 7));
        var pager = Assert.IsType<AvPipsPager>(host.Root.Child);
        Assert.Equal((10, 7), (pager.NumberOfPages, pager.SelectedPageIndex));
    }

    [AvaloniaFact]
    public void PipsPager_user_change_reaches_the_state_and_an_engine_write_does_not_echo()
    {
        var reported = new List<int>();
        Action<int>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (page, setPage) = ctx.UseState(1);
            set = setPage;
            return PipsPager(5, page, v => { reported.Add(v); setPage(v); });
        }));
        var pager = host.All<AvPipsPager>()[0];
        Show(host);
        Assert.Equal(1, pager.SelectedPageIndex);
        Assert.Empty(reported);

        pager.SelectedPageIndex = 3; // as a pip's click does
        host.Flush();
        Assert.Equal([3], reported);

        set!(0);
        host.Flush();
        Assert.Equal(0, pager.SelectedPageIndex);
        Assert.Equal([3], reported);
    }

    [AvaloniaFact]
    public void A_page_count_shrinking_past_the_page_does_not_report_the_clamp()
    {
        // The state moves from page 7 of 10 to page 1 of 3 in one render: Avalonia would clamp page 7 when the count is
        // written first, and the clamp would reach the callback as the user's.
        var reported = new List<int>();
        var (pages, page) = (10, 7);
        var host = new TestHost(() => PipsPager(pages, page, reported.Add));
        var pager = Assert.IsType<AvPipsPager>(host.Root.Child);
        Show(host);

        (pages, page) = (3, 1);
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((3, 1), (pager.NumberOfPages, pager.SelectedPageIndex));
        Assert.Empty(reported);

        (pages, page) = (12, 9); // growing: the count first, so the page fits
        host.Render();
        Assert.Equal((12, 9), (pager.NumberOfPages, pager.SelectedPageIndex));
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_page_count_shrinking_past_a_page_the_state_ignored_does_not_report_the_clamp()
    {
        // The user picks page 4 and the app keeps page 2; the count then shrinks to 3: page 2 is put back first.
        var reported = new List<int>();
        var pages = 5;
        var host = new TestHost(() => PipsPager(pages, 2, reported.Add));
        var pager = Assert.IsType<AvPipsPager>(host.Root.Child);
        Show(host);
        pager.SelectedPageIndex = 4;
        Assert.Equal([4], reported);

        pages = 3;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((3, 2), (pager.NumberOfPages, pager.SelectedPageIndex));
        Assert.Equal([4], reported);

        pager.SelectedPageIndex = 0; // the dropped event left nothing behind
        Assert.Equal([4, 0], reported);
    }

    [AvaloniaFact]
    public void PipsPager_buttons_and_orientation_left_out_keep_Avalonia_s()
    {
        var hide = true;
        var host = new TestHost(() => hide
            ? PipsPager(5).IsPreviousButtonVisible(false).IsNextButtonVisible(false).MaxVisiblePips(3) with { Orientation = Orientation.Vertical }
            : PipsPager(5));
        var pager = Assert.IsType<AvPipsPager>(host.Root.Child);
        Assert.Equal((false, false, 3, Orientation.Vertical), (pager.IsPreviousButtonVisible, pager.IsNextButtonVisible, pager.MaxVisiblePips, pager.Orientation));

        hide = false;
        host.Render();
        Assert.Equal((true, true, 5, Orientation.Horizontal), (pager.IsPreviousButtonVisible, pager.IsNextButtonVisible, pager.MaxVisiblePips, pager.Orientation));
    }

    [AvaloniaFact]
    public void The_guide_s_booking_example_mounts_each_control()
    {
        var host = new TestHost(() => Component(CalendarExamples.Booking));
        Show(host);
        Assert.Equal('\u25CF', host.All<AvTextBox>()[0].PasswordChar);
        Assert.Equal("Arrival", host.All<AvCalendarDatePicker>()[0].PlaceholderText);
        Assert.Equal(CalendarSelectionMode.SingleRange, host.All<AvCalendar>()[0].SelectionMode);
        Assert.Equal(5, host.All<AvPipsPager>()[0].NumberOfPages);
    }
}
