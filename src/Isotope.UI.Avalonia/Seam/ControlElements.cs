using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The element records for the first Avalonia controls (#12). Hand-written for now; their descriptors are generated
// by upstream's wrappers generator, built for Avalonia (src/Isotope.UI.Avalonia.Generators), from
// [GenerateIsotopeDescriptor]: each member maps to the Avalonia control's property of the same name, and [WrapManual]
// members are written in Customize. These records mirror upstream's, with Avalonia's member names (#31: a property or
// event of the control, On{Event} or On{Property}Changed; tools/naming/renames.json maps Reactor's) and value types.

/// <summary>Text, as an Avalonia <see cref="Avalonia.Controls.TextBlock"/>.</summary>
[GenerateIsotopeDescriptor(typeof(TextBlock), ClearValueOnUnset = true)]
public partial record TextBlockElement(string Text) : Element
{
    internal Action<TextBlock>[] Setters { get; init; } = [];
}

/// <summary>
/// A push button, as an Avalonia <see cref="Avalonia.Controls.Button"/>. Its <see cref="Content"/> is a string or any
/// element (#26), as Avalonia's <c>Content</c>.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Button))]
[WrapManual("Content")]
[WrapManual("IsEnabled")]
[WrapManual("Command")]
public partial record ButtonElement(object? Content, Action? OnClick = null) : Element
{
    public bool IsEnabled { get; init; } = true;

    /// <summary>
    /// The command the button runs (upstream's member, #29), from <c>Button(command)</c>, <c>.Command(command)</c> or an
    /// initializer: it disables the button while <see cref="Core.Command.IsEnabled"/> is false, and a click runs it,
    /// unless <see cref="OnClick"/> is set, which wins. Mapped to Avalonia's <c>Button.Command</c>.
    /// </summary>
    public Command? Command { get; init; }

    internal Action<Button>[] Setters { get; init; } = [];

    /// <summary>
    /// The button's accent look (upstream's <c>AccentButton()</c>, #115), or null for none: the Fluent theme's
    /// <c>accent</c> class, which it styles in the accent colour as WinUI's AccentButtonStyle, or the accent brushes set on
    /// the button itself, for any theme (#119).
    /// </summary>
    internal AccentButtonLook? Accent { get; init; }

    /// <summary>
    /// Whether the button has the subtle look (upstream's <c>SubtleButton()</c>, #223): WinUI's SubtleButtonStyle, no fill
    /// or border until the pointer is over it, as brushes set on the button itself, since the Fluent theme has no class for it.
    /// </summary>
    internal bool Subtle { get; init; }

    /// <summary>The Fluent theme's style class for an accent button.</summary>
    internal const string AccentClass = "accent";

    protected internal override bool HasCallbacks => CommandBindings.EffectiveCallback(OnClick, Command) is not null;

    // IsEnabled has a second source, the IsEnabled modifier: the reconciler writes the two as one value
    // (Reconciler.ApplyEnabled), so neither overwrites the other, and the descriptor leaves it alone. As upstream's,
    // element content is a child subtree, and any other content is written as it is (WithContent, #26).
    private static partial ControlDescriptor<ButtonElement, Button> Customize(ControlDescriptor<ButtonElement, Button> d)
        => d.WithContent(static e => e.Content)
            .OneWayCommand(static e => e.Command, static e => e.OnClick is not null)
            // #115: upstream's AccentButton, as the Fluent theme's accent class, or (#119) the accent brushes set on the button.
            .OneWay<bool>(get: static e => e.Accent == AccentButtonLook.ThemeClass, set: static (c, on) => c.Classes.Set(AccentClass, on))
            .OneWay<bool>(get: static e => e.Accent == AccentButtonLook.Brushes, set: static (c, on) => ButtonLookBrushes.Accent.Set(c, on))
            // #223: upstream's SubtleButton, as the subtle brushes set on the button.
            .OneWay<bool>(get: static e => e.Subtle, set: static (c, on) => ButtonLookBrushes.Subtle.Set(c, on))
            .Imperative(mount: static (_, _) => { }, update: static (c, _, _) =>
            {
                ButtonLookBrushes.Accent.Refresh(c);
                ButtonLookBrushes.Subtle.Refresh(c);
            });
}

/// <summary>Children stacked in one direction, as an Avalonia <see cref="Avalonia.Controls.StackPanel"/>.</summary>
[GenerateIsotopeDescriptor(typeof(StackPanel))]
public partial record StackPanelElement(Orientation Orientation, Element[] Children) : Element
{
    private readonly Element[] _children = Reconciler.Flatten(Children);

    /// <summary>
    /// The children, with any <see cref="GroupElement"/> flattened into them, as upstream's container factories
    /// flatten them (the panel strategy mounts what it is given).
    /// </summary>
    public Element[] Children
    {
        get => _children;
        init => _children = Reconciler.Flatten(value);
    }

    /// <summary>Spacing between children, in DIPs (upstream's default: 8).</summary>
    public double Spacing { get; init; } = 8;

    internal Action<StackPanel>[] Setters { get; init; } = [];
}

/// <summary>
/// A text box, as an Avalonia <see cref="Avalonia.Controls.TextBox"/>. <see cref="Text"/> defaults to
/// <see cref="Optional{T}.Unset"/>, so the text the user types is kept unless a value is given.
/// </summary>
[GenerateIsotopeDescriptor(typeof(TextBox), ClearValueOnUnset = true, Exclude = new[] { "TextChanged" })]
[WrapManual("Text")]
[WrapManual("AcceptsReturn")]
[WrapManual("TextWrapping")]
[WrapManual("SelectionStart")]
[WrapManual("SelectionEnd")]
[WrapManual("OnSelectionChanged")]
public partial record TextBoxElement(
    Optional<string> Text = default,
    Action<string>? OnTextChanged = null,
    string? PlaceholderText = null) : Element
{
    public bool? IsReadOnly { get; init; }
    public bool? AcceptsReturn { get; init; }
    public TextWrapping? TextWrapping { get; init; }

    /// <summary>The most characters allowed; 0 (the default) means no limit.</summary>
    public int MaxLength { get; init; }

    /// <summary>
    /// The character shown for each character typed, as Avalonia's <c>PasswordChar</c>, which makes the box a password box
    /// (#228): Avalonia has no PasswordBox, and <c>PasswordBox(...)</c> is a text box with <c>'\u25CF'</c> here. Null (the
    /// default) shows the text. Avalonia's password box doesn't copy or cut its text.
    /// </summary>
    public char? PasswordChar { get; init; }

    /// <summary>
    /// Whether a password box shows its text instead of <see cref="PasswordChar"/>, as Avalonia's <c>RevealPassword</c>
    /// (#228); null (the default) leaves it to the control. Reactor's <c>PasswordRevealMode.Visible</c> is <c>true</c>.
    /// </summary>
    public bool? RevealPassword { get; init; }

    /// <summary>
    /// Where the selection starts, as Avalonia's <c>SelectionStart</c>, or null (the default) to leave the selection to
    /// the user (#195). Alone, it puts the caret there; with <see cref="SelectionEnd"/>, it selects the text between them.
    /// The selection is written after the text, and only when it differs from the last render's, so a selection the user
    /// makes stays until the value changes; nor when the box holds the same text selected already, in either direction.
    /// </summary>
    public int? SelectionStart { get; init; }

    /// <summary>
    /// Where the selection ends, as Avalonia's <c>SelectionEnd</c> (the caret's end: before <see cref="SelectionStart"/>
    /// for a backward selection), or null (#195). Alone, it puts the caret there. Reactor's <c>SelectionLength</c> is
    /// <c>SelectionEnd = SelectionStart + length</c>.
    /// </summary>
    public int? SelectionEnd { get; init; }

    /// <summary>
    /// Called when the selection or the caret changes, with Reactor's arguments: the selected text, the selection's first
    /// index and its length (0 for a caret) (#195). Avalonia's TextBox has no SelectionChanged event, so this is one call
    /// for each change of its <c>SelectionStart</c> or <c>SelectionEnd</c>, after the change (a gesture that moves both is
    /// one call). The selection the engine writes for <see cref="SelectionStart"/> and <see cref="SelectionEnd"/> isn't
    /// reported; other changes the app didn't ask for are: writing a shorter <see cref="Text"/> moves the caret, and,
    /// unlike WinUI's, Avalonia's TextBox clears its selection when it loses focus
    /// (<c>.Set(tb => tb.ClearSelectionOnLostFocus = false)</c> keeps it).
    /// </summary>
    public Action<string, int, int>? OnSelectionChanged { get; init; }

    internal Action<TextBox>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnTextChanged is not null || OnSelectionChanged is not null;

    // Reports user edits, as upstream's does: the echo of each write of the engine's own (the controlled Text) carries
    // a suppression token, which the trampoline consumes. Avalonia posts TextChanged, so the event arrives after the
    // write, and every write of a new text posts one.
    private static readonly EventHandler<TextChangedEventArgs> __TextChangedTrampoline = (s, _) =>
    {
        var tb = (TextBox)s!;
        if (!Reconciler.TryGetReactorState(tb, out var state)) return;
        if (ChangeEchoSuppressor.ShouldSuppress(state)) return;
        (state.Element as TextBoxElement)?.OnTextChanged?.Invoke(tb.Text ?? string.Empty);
    };

    // As upstream's: AcceptsReturn and TextWrapping are written before the text (a single-line box strips line
    // breaks from the text it's given), and Text is a controlled value whose update writes carry a suppression token
    // (HandCodedControlled). Unlike upstream's:
    // - the mount write carries a token too (the entry just before HandCodedControlled), because Avalonia raises
    //   TextChanged for it even before the box is in a window, after the trampoline is wired;
    // - the nullable members go through the ClearValue channel (ClearValueOnUnset, OneWay with a property), so setting
    //   one back to null gives the control its default again instead of leaving the old value.
    private static partial ControlDescriptor<TextBoxElement, TextBox> Customize(ControlDescriptor<TextBoxElement, TextBox> d)
        => d.OneWay<bool>(
                get:  static e => e.AcceptsReturn.HasValue ? e.AcceptsReturn.Value : Optional<bool>.Unset,
                set:  static (c, v) => c.AcceptsReturn = v,
                dp:   TextBox.AcceptsReturnProperty)
            .OneWay<TextWrapping>(
                get:  static e => e.TextWrapping.HasValue ? e.TextWrapping.Value : Optional<TextWrapping>.Unset,
                set:  static (c, v) => c.TextWrapping = v,
                dp:   TextBox.TextWrappingProperty)
            .ImperativeBridged(
                mount:       static (ctx, c, e) =>
                {
                    if (e.Text.HasValue && (c.Text ?? string.Empty) != e.Text.Value)
                        IsotopeBinding.WriteSuppressed(c, () => c.Text = e.Text.Value);
                },
                update:      static (ctx, c, o, n) => { })
            .HandCodedControlled<TextBoxEventPayload, string, EventHandler<TextChangedEventArgs>>(
                get:         static e => e.Text,
                set:         static (c, v) => c.Text = v,
                readBack:    static c => c.Text ?? string.Empty,
                subscribe:   static (c, h) => c.TextChanged += h,
                callback:    static e => e.OnTextChanged,
                trampoline:  __TextChangedTrampoline,
                slotIsNull:  static p => p.TextChangedTrampoline is null,
                setSlot:     static (p, h) => p.TextChangedTrampoline = h)
            // #195: the selection, after the text (Avalonia clamps a selection to the text it has), and its callback.
            .Imperative(
                mount:       static (c, e) => WriteSelection(c, null, e),
                update:      static (c, o, n) => WriteSelection(c, o, n))
            .HandCodedEvent<TextBoxEventPayload, EventHandler<Avalonia.AvaloniaPropertyChangedEventArgs>>(
                subscribe:       static (c, h) =>
                {
                    ModifierEvents.GetOrCreateControlEventPayload<TextBoxEventPayload>(c).Selection = SelectionOf(c);
                    c.PropertyChanged += h;
                },
                callbackPresent: static e => e.OnSelectionChanged,
                trampoline:      __SelectionChangedTrampoline,
                slotIsNull:      static p => p.SelectionChangedTrampoline is null,
                setSlot:         static (p, h) => p.SelectionChangedTrampoline = h)
            // A box removed while focused loses focus, and Avalonia clears its selection: unsubscribe, and drop a report
            // already posted, so the removed element's callback isn't called.
            .WithUnmount(static (in UnmountContext _, TextBox c) =>
            {
                if (Reconciler.TryGetControlEventPayload<TextBoxEventPayload>(c) is not { SelectionChangedTrampoline: { } h } payload) return;
                c.PropertyChanged -= h;
                payload.SelectionChangedTrampoline = null;
            });

    // The selection as Reactor reports it: its first index and its length. Avalonia's SelectionStart is where the
    // selection began, so it is after SelectionEnd in a backward selection.
    private static (int Start, int Length) SelectionOf(TextBox c) =>
        (Math.Min(c.SelectionStart, c.SelectionEnd), Math.Abs(c.SelectionEnd - c.SelectionStart));

    // Upstream's rule for a controlled value: written when it differs from the last render's (or at the mount), and then
    // only when the box doesn't hold that selection already, compared as Reactor reports it, so a backward selection
    // the user made and the state echoes back keeps its direction. A missing end is the other one: a caret. The
    // selection asked for becomes the one last reported, written or already there (a text write may have moved the
    // caret to it), so the report a write posts finds no change (the echo is dropped), but a change the user makes
    // after it is reported.
    private static void WriteSelection(TextBox c, TextBoxElement? o, TextBoxElement n)
    {
        if (n.SelectionStart is null && n.SelectionEnd is null) return;
        if (o is not null && o.SelectionStart == n.SelectionStart && o.SelectionEnd == n.SelectionEnd) return;
        var start = n.SelectionStart ?? n.SelectionEnd!.Value;
        var end = n.SelectionEnd ?? start;
        if (SelectionOf(c) != (Math.Min(start, end), Math.Abs(end - start)))
        {
            c.SelectionStart = start;
            c.SelectionEnd = end;
        }
        if (Reconciler.TryGetControlEventPayload<TextBoxEventPayload>(c) is { } payload)
            payload.Selection = SelectionOf(c);
    }

    // Subscribed to PropertyChanged, which every property change of the box raises: the filter is two reference
    // compares, and a box pays it only when it has a selection callback. Avalonia changes SelectionStart and
    // SelectionEnd one at a time (a click or a typed character moves both), so the first change posts one report, which reads the selection once they have both moved and calls back if it differs
    // from the one last reported or written.
    private static readonly EventHandler<Avalonia.AvaloniaPropertyChangedEventArgs> __SelectionChangedTrampoline = (s, e) =>
    {
        if (e.Property != TextBox.SelectionStartProperty && e.Property != TextBox.SelectionEndProperty) return;
        var tb = (TextBox)s!;
        if (Reconciler.TryGetControlEventPayload<TextBoxEventPayload>(tb) is not { SelectionReportPosted: false } payload) return;
        payload.SelectionReportPosted = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            payload.SelectionReportPosted = false;
            if (payload.SelectionChangedTrampoline is null) return; // unmounted since
            var selection = SelectionOf(tb);
            if (selection == payload.Selection) return;
            payload.Selection = selection;
            if (!Reconciler.TryGetReactorState(tb, out var state)) return;
            (state.Element as TextBoxElement)?.OnSelectionChanged?.Invoke(tb.SelectedText ?? string.Empty, selection.Start, selection.Length);
        });
    };
}

/// <summary>
/// A slider, as an Avalonia <see cref="Avalonia.Controls.Slider"/>. <see cref="Value"/> defaults to
/// <see cref="Optional{T}.Unset"/>, so the control owns its value until one is given.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Slider))]
[WrapManual("Minimum")]
[WrapManual("Maximum")]
[WrapManual("TickFrequency")]
[WrapManual("StepFrequency")]
[WrapManual("Header")]
public partial record SliderElement(
    Optional<double> Value = default,
    double Minimum = 0,
    double Maximum = 100,
    Action<double>? OnValueChanged = null) : Element
{
    public Orientation Orientation { get; init; } = Orientation.Horizontal;

    /// <summary>
    /// Interval between tick marks; 0 (the default) shows none, or marks the steps when there is a
    /// <see cref="StepFrequency"/>. The marks show where <see cref="TickPlacement"/> puts them.
    /// </summary>
    public double TickFrequency { get; init; }

    public TickPlacement TickPlacement { get; init; } = TickPlacement.None;

    /// <summary>
    /// The step the value moves in (upstream's member, #223): above 0, a drag or a click on the track lands on a whole
    /// number of steps from <see cref="Minimum"/>, and an arrow key moves one step. 0 (the default), or a step that isn't a
    /// finite number, moves freely, as Avalonia's slider does; upstream's default is 1. Avalonia's slider has no step of its own: it snaps to its ticks
    /// (IsSnapToTickEnabled), so the step is its TickFrequency and its SmallChange. A <see cref="TickFrequency"/> set too
    /// wins: the value then lands on the ticks, and an arrow key moves to the next tick.
    /// </summary>
    public double StepFrequency { get; init; }

    /// <summary>
    /// Text shown above the slider (upstream's member, #223), as WinUI's header: Avalonia's slider has none, so its
    /// template is shown under a text block. Null (the default) shows none.
    /// </summary>
    public string? Header { get; init; }

    internal Action<Slider>[] Setters { get; init; } = [];

    /// <summary>The space between a header and the slider, WinUI's SliderTopHeaderMargin.</summary>
    internal static readonly Thickness HeaderMargin = new(0, 0, 0, 4);

    protected internal override bool HasCallbacks => OnValueChanged is not null;

    // As upstream's: Minimum and Maximum are written before Value (Customize's entries come first), so the first value
    // lands in the right range, and a bound that coerces the value drops the change event the coercion raises.
    // #223: the step is Avalonia's snapping to ticks (TickFrequency, the step unless the element sets one, and
    // IsSnapToTickEnabled) and its SmallChange, which go back to Avalonia's defaults with no step; the header wraps the
    // slider's template (ControlHeader).
    private static partial ControlDescriptor<SliderElement, Slider> Customize(ControlDescriptor<SliderElement, Slider> d)
        => d.CoercingOneWay(
                get:               static e => e.Minimum,
                set:               static (c, v) => c.Minimum = v,
                coercesController: static (c, newMin) => c.Value < newMin)
            .CoercingOneWay(
                get:               static e => e.Maximum,
                set:               static (c, v) => c.Maximum = v,
                coercesController: static (c, newMax) => c.Value > newMax)
            .OneWay<double>(
                get:  static e => e.TickFrequency > 0 || !e.HasStep ? e.TickFrequency : e.StepFrequency,
                set:  static (c, v) => c.TickFrequency = v)
            .OneWay<bool>(
                get:  static e => e.HasStep ? true : Optional<bool>.Unset,
                set:  static (c, v) => c.IsSnapToTickEnabled = v,
                dp:   Slider.IsSnapToTickEnabledProperty)
            .OneWay<double>(
                get:  static e => e.HasStep ? e.StepFrequency : Optional<double>.Unset,
                set:  static (c, v) => c.SmallChange = v,
                dp:   RangeBase.SmallChangeProperty)
            .OneWay<string?>(
                get:  static e => e.Header,
                set:  static (c, v) => ControlHeader.Set(c, v, HeaderMargin))
            .Imperative(mount: static (_, _) => { }, update: static (c, _, _) => ControlHeader.Refresh(c));

    // A step that isn't a positive, finite number is none (an infinite one would make Avalonia's snapping NaN).
    private bool HasStep => StepFrequency > 0 && double.IsFinite(StepFrequency);
}
