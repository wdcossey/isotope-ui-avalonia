using System.Globalization;
using Avalonia.Controls;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Text and date inputs (#141, #190, #228): a text box whose selection is state, a password box, an auto-complete box,
/// the date and time pickers, a calendar that picks a range, and a pips pager. Each one is controlled: its value is
/// state, and the line under it reads the state back.
/// </summary>
public static class InputsPage
{
    public static readonly string[] Fruit = ["Apple", "Apricot", "Banana", "Blueberry", "Cherry", "Grape", "Mango"];

    public static Element Render(RenderContext ctx)
    {
        var (text, setText) = ctx.UseState("Hello, Isotope");
        var (selection, setSelection) = ctx.UseState((Start: 0, End: 0));
        var (password, setPassword) = ctx.UseState("");
        var (query, setQuery) = ctx.UseState("");
        var (fruit, setFruit) = ctx.UseState("");
        var (date, setDate) = ctx.UseState(new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero));
        var (time, setTime) = ctx.UseState(new TimeSpan(9, 30, 0));
        var (arrival, setArrival) = ctx.UseState<DateTime?>(null);
        var (nights, setNights) = ctx.UseState<IReadOnlyList<DateTime>>([]);
        var (page, setPage) = ctx.UseState(0);
        var matches = query.Length == 0 ? [] : Fruit.Where(f => f.StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToArray();

        var left = VStack(8,
            TextBox(text, setText) with
            {
                SelectionStart = selection.Start,
                SelectionEnd = selection.End,
                OnSelectionChanged = (_, start, end) => setSelection((start, end)),
            },
            HStack(8,
                Button("Select all", () => setSelection((0, text.Length))),
                Button("Select none", () => setSelection((0, 0)))),
            TextBlock($"Selected {selection.Start}–{selection.End}: \"{Selected(text, selection.Start, selection.End)}\""),
            PasswordBox(password, setPassword, placeholderText: "Password"),
            TextBlock($"The password has {password.Length} characters"),
            AutoCompleteBox(onTextChanged: setQuery, onQuerySubmitted: setFruit).SuggestionChosen(setFruit)
                with { ItemsSource = matches, PlaceholderText = "A fruit" },
            TextBlock("Chosen: " + (fruit.Length == 0 ? "nothing" : fruit)),
            DatePicker(date, setDate),
            TimePicker(time, setTime),
            TextBlock(string.Create(CultureInfo.InvariantCulture, $"Date {date:yyyy-MM-dd}, time {time:hh\\:mm}")),
            PipsPager(5, page, setPage),
            TextBlock($"Page {page + 1} of 5"));

        var right = VStack(8,
            CalendarDatePicker(arrival, setArrival).PlaceholderText("Arrival"),
            TextBlock("Arrival: " + (arrival?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "none")),
            Calendar(nights, setNights).SelectionMode(CalendarSelectionMode.SingleRange),
            TextBlock(nights.Count == 0 ? "No nights chosen" : string.Create(CultureInfo.InvariantCulture, $"{nights.Count} nights from {nights.Min():yyyy-MM-dd}")));

        return ScrollViewer(
            (FlexRow(left.Width(300), right) with { ColumnGap = 24 }).Margin(12));
    }

    private static string Selected(string text, int start, int end)
    {
        var (from, to) = (Math.Clamp(Math.Min(start, end), 0, text.Length), Math.Clamp(Math.Max(start, end), 0, text.Length));
        return text[from..to];
    }
}
