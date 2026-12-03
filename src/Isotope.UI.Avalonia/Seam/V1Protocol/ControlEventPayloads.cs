namespace Isotope.UI.Core.V1Protocol;

/// <summary>
/// The per-control event payload of a <see cref="Avalonia.Controls.TextBox"/> (upstream's
/// <c>Core/V1Protocol/ControlEventPayloads.cs</c> is tier 3: its payloads hold WinUI delegate types). The slot holds
/// the trampoline subscribed to <c>TextChanged</c> for the control's lifetime, and (#195) the one subscribed to
/// <c>PropertyChanged</c> for the selection, with the selection last reported or written, which the posted report
/// compares against.
/// </summary>
internal sealed class TextBoxEventPayload
{
    public EventHandler<Avalonia.Controls.TextChangedEventArgs>? TextChangedTrampoline;
    public EventHandler<Avalonia.AvaloniaPropertyChangedEventArgs>? SelectionChangedTrampoline;

    /// <summary>A report of the selection is posted and hasn't run yet.</summary>
    public bool SelectionReportPosted;

    /// <summary>The selection last reported, or last written by the engine, as its first index and its length.</summary>
    public (int Start, int Length) Selection;
}

/// <summary>
/// The per-control event payload of a <see cref="Avalonia.Controls.ListBox"/> (#19): the trampoline subscribed to
/// <c>SelectionChanged</c>, which reports both the selected index and the multiple-selection snapshot, and the tap and
/// key trampolines of its item click (#94), in one payload because a control holds one.
/// </summary>
internal sealed class ListBoxEventPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectionChangedTrampoline;
    public EventHandler<Avalonia.Input.TappedEventArgs>? TappedTrampoline;
    public EventHandler<Avalonia.Input.TappedEventArgs>? DoubleTappedTrampoline;
    public EventHandler<Avalonia.Input.KeyEventArgs>? KeyDownTrampoline;

    /// <summary>A keyed move left the selection at new indexes, for the render to report once the items are in place.</summary>
    public bool SelectionMovePending;
}

/// <summary>
/// The per-control event payload of a <see cref="Avalonia.Controls.ComboBox"/> (#19): its selection and its two drop-down
/// events, in one payload because a control holds one (<c>Reconciler.GetOrCreateControlEventPayload</c>).
/// </summary>
internal sealed class ComboBoxEventPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectionChangedTrampoline;
    public EventHandler? DropDownOpenedTrampoline;
    public EventHandler? DropDownClosedTrampoline;
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.NumericUpDown"/> (#26): its value change.</summary>
internal sealed class NumericUpDownEventPayload
{
    public EventHandler<Avalonia.Controls.NumericUpDownValueChangedEventArgs>? ValueChangedTrampoline;
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.SplitView"/> (#26): its pane opening and closing.</summary>
internal sealed class SplitViewEventPayload
{
    public EventHandler<Avalonia.Interactivity.CancelRoutedEventArgs>? PaneOpeningTrampoline;
    public EventHandler<Avalonia.Interactivity.CancelRoutedEventArgs>? PaneClosingTrampoline;
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.TabControl"/> (#26): its selection, and the tab selected before the items host edits the tabs (#280).</summary>
internal sealed class TabControlEventPayload : ISelectionEditPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectionChangedTrampoline;

    public bool EditPending { get; set; }

    public int IndexBeforeEdit { get; set; } = -1;

    public object? ItemBeforeEdit { get; set; }
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.Carousel"/> (#229): its selection, and the page shown before the items host edits the pages.</summary>
internal sealed class CarouselEventPayload : ISelectionEditPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectionChangedTrampoline;

    public bool EditPending { get; set; }

    public int IndexBeforeEdit { get; set; } = -1;

    public object? ItemBeforeEdit { get; set; }
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.RefreshContainer"/> (#229): its refresh request.</summary>
internal sealed class RefreshContainerEventPayload
{
    public EventHandler<Avalonia.Controls.RefreshRequestedEventArgs>? RefreshRequestedTrampoline;
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.Primitives.ToggleButton"/> (#26): its click.</summary>
internal sealed class ToggleButtonEventPayload
{
    public EventHandler<Avalonia.Interactivity.RoutedEventArgs>? ClickTrampoline;
}

/// <summary>The per-control event payload of a <see cref="Avalonia.Controls.CommandBar"/> (#149): its overflow menu's opening and closing.</summary>
internal sealed class CommandBarEventPayload
{
    public EventHandler<Avalonia.Interactivity.RoutedEventArgs>? OpenedTrampoline;
    public EventHandler<Avalonia.Interactivity.RoutedEventArgs>? ClosedTrampoline;
}

/// <summary>
/// The per-control event payload of a <see cref="Avalonia.Controls.Calendar"/> (#228): the trampoline subscribed to
/// <c>SelectedDatesChanged</c>, and the dates last reported or written, which the posted report compares against.
/// </summary>
internal sealed class CalendarEventPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectedDatesChangedTrampoline;

    /// <summary>A report of the selection is posted and hasn't run yet.</summary>
    public bool ReportPosted;

    /// <summary>The selection last reported, or last written by the engine.</summary>
    public IReadOnlyList<DateTime> Dates = [];
}

/// <summary>
/// The per-control event payload of a <see cref="Avalonia.Controls.CalendarDatePicker"/> (#228): the trampoline
/// subscribed to <c>SelectedDateChanged</c>, and the date last reported or written, which an event must differ from.
/// </summary>
internal sealed class CalendarDatePickerEventPayload
{
    public EventHandler<Avalonia.Controls.SelectionChangedEventArgs>? SelectedDateChangedTrampoline;

    /// <summary>The date last reported, or last written by the engine.</summary>
    public DateTime? Date;
}
