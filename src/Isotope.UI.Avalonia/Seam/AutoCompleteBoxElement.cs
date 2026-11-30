using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The auto-complete box (#29): upstream's AutoSuggestBoxElement, as an Avalonia AutoCompleteBox (AutoCompleteBoxElement, #46). The record mirrors
// upstream's, with Avalonia's member names (#31) and value types; members with no Avalonia counterpart (Header,
// QueryIcon) aren't on it, and OnQuerySubmitted and OnSuggestionChosen keep Reactor's names (no Avalonia event matches
// them). FilterMode is Avalonia's member, and defaults to none: as on WinUI, the app's suggestions are shown as given, so
// a function of the typed text decides them.
//
// What the AutoCompleteBox does, measured in a headless window (#29): a Text write raises TextChanged inside the write
// when the box is templated, and none outside a window; attaching a box with text to a window raises one TextChanged
// with the text it already has; arrow keys in the open list set SelectedItem and the text (TextChanged, then
// SelectionChanged); typing a suggestion's exact text selects it too; a Return reaches a handled-too KeyDown handler
// (handled when the list was open); suggestions set after a keystroke don't open the list by themselves.

/// <summary>
/// A text box that suggests completions, as an Avalonia <see cref="Avalonia.Controls.AutoCompleteBox"/> (upstream's name:
/// AutoSuggestBox). <see cref="Text"/> defaults to <see cref="Optional{T}.Unset"/>, so the text the user types is kept
/// unless a value is given.
/// </summary>
/// <remarks>
/// As upstream's, <see cref="OnTextChanged"/> reports what the user types; a suggestion the user picks (arrow keys or a
/// click), which puts its text in the box, reaches <see cref="OnSuggestionChosen"/> instead, and
/// <see cref="OnQuerySubmitted"/> runs on Enter with the box's text. Unlike WinUI's, a click on a suggestion doesn't
/// submit the query.
/// </remarks>
[GenerateIsotopeDescriptor(typeof(AutoCompleteBox), ClearValueOnUnset = true, Exclude = new[] { "TextChanged", "SelectionChanged" })]
[WrapManual("Text")]
[WrapManual("ItemsSource")]
[WrapManual("FilterMode")]
[WrapManual("OnQuerySubmitted")] // wired in Customize: no Avalonia event matches (ISOTOPEGEN1002)
[WrapManual("OnSuggestionChosen")]
public partial record AutoCompleteBoxElement(
    Optional<string> Text = default,
    Action<string>? OnTextChanged = null,
    Action<string>? OnQuerySubmitted = null,
    Action<string>? OnSuggestionChosen = null) : Element
{
    /// <summary>The suggestions the list shows, in order (Reactor's <c>Suggestions</c>).</summary>
    public string[] ItemsSource { get; init; } = [];

    public string? PlaceholderText { get; init; }

    /// <summary>Opens or closes the suggestion list (Reactor's <c>IsSuggestionListOpen</c>). Defaults to false.</summary>
    public bool IsDropDownOpen { get; init; }

    /// <summary>
    /// How Avalonia filters <see cref="ItemsSource"/> by the typed text (Avalonia's member). Defaults to
    /// <see cref="AutoCompleteFilterMode.None"/>: every suggestion is shown, as on WinUI.
    /// </summary>
    public AutoCompleteFilterMode FilterMode { get; init; } = AutoCompleteFilterMode.None;

    internal Action<AutoCompleteBox>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnTextChanged is not null || OnQuerySubmitted is not null || OnSuggestionChosen is not null;

    // Dropped: the controlled text's echo (the value-diff arm, as upstream's), a change that leaves the text as it was
    // (the echo Avalonia raises when it fills a template's text box, which the mount write's lack of an arm would let
    // through), and a pick's text, which OnSuggestionChosen reports (upstream reports only the user's typing). A text
    // that equals the selected suggestion's is a pick's: a pick puts its text in the box after it is selected, while
    // the box selects a suggestion the user types out, or the engine writes, only after the text is in place.
    private static readonly EventHandler<TextChangedEventArgs> __TextChangedTrampoline = (s, _) =>
    {
        var box = (AutoCompleteBox)s!;
        if (!Reconciler.TryGetReactorState(box, out var state)) return;
        var text = box.Text ?? string.Empty;
        var payload = Reconciler.GetOrCreateControlEventPayload<AutoCompleteBoxEventPayload>(box);
        var changed = !string.Equals(payload.LastText, text, StringComparison.Ordinal);
        payload.LastText = text;
        var picked = box.SelectedItem is { } selected && string.Equals(selected.ToString(), text, StringComparison.Ordinal);
        payload.PickedText = picked ? text : null;
        if (ChangeEchoSuppressor.ShouldSuppressEcho(state, text)) return;
        if (!changed || picked) return;
        (state.Element as AutoCompleteBoxElement)?.OnTextChanged?.Invoke(text);
    };

    // A pick raises SelectionChanged right after the text change that put its text in the box. A selection with no
    // such change is Avalonia matching the text in the box (typed out, or the engine's write), not a pick, as on WinUI.
    private static readonly EventHandler<SelectionChangedEventArgs> __SelectionChangedTrampoline = (s, args) =>
    {
        var box = (AutoCompleteBox)s!;
        if (!ReferenceEquals(args.Source, box) || box.SelectedItem is not { } selected) return;
        var payload = Reconciler.GetOrCreateControlEventPayload<AutoCompleteBoxEventPayload>(box);
        var text = selected.ToString() ?? string.Empty;
        if (!string.Equals(payload.PickedText, text, StringComparison.Ordinal)) return;
        payload.PickedText = null;
        (Reconciler.GetElementTag(box) as AutoCompleteBoxElement)?.OnSuggestionChosen?.Invoke(text);
    };

    private static readonly EventHandler<KeyEventArgs> __KeyDownTrampoline = (s, args) =>
    {
        if (args.Key != Avalonia.Input.Key.Enter) return;
        var box = (AutoCompleteBox)s!;
        (Reconciler.GetElementTag(box) as AutoCompleteBoxElement)?.OnQuerySubmitted?.Invoke(box.Text ?? string.Empty);
    };

    // As upstream's: the suggestions are written before the text, so a first text lands with its list in place; the text
    // is controlled on the value-diff channel (an echo comes inside the write in a window and not at all outside one, so
    // a counter token could be left for the user's next keystroke). FilterMode comes first of all, so the first
    // suggestions are filtered as declared. Suggestions compare by content: a list rebuilt each render with the same
    // strings isn't rewritten, which would reset the open list. New suggestions while the user types re-populate the
    // list, as WinUI's does when its items change (Avalonia's doesn't).
    private static partial ControlDescriptor<AutoCompleteBoxElement, AutoCompleteBox> Customize(ControlDescriptor<AutoCompleteBoxElement, AutoCompleteBox> d)
        => d.OneWay(
                get: static e => e.FilterMode,
                set: static (c, v) => c.FilterMode = v)
            .OneWay(
                get: static e => e.ItemsSource,
                set: static (c, v) =>
                {
                    c.ItemsSource = v.Length > 0 ? v : null;
                    if (c.IsKeyboardFocusWithin) c.PopulateComplete();
                },
                comparer: SameStrings.Instance)
            .HandCodedControlled<AutoCompleteBoxEventPayload, string, EventHandler<TextChangedEventArgs>>(
                get:         static e => e.Text,
                set:         static (c, v) => c.Text = v,
                readBack:    static c => c.Text ?? string.Empty,
                subscribe:   static (c, h) =>
                {
                    Reconciler.GetOrCreateControlEventPayload<AutoCompleteBoxEventPayload>(c).LastText = c.Text ?? string.Empty;
                    c.TextChanged += h;
                },
                callback:    static e => e.OnTextChanged,
                trampoline:  __TextChangedTrampoline,
                slotIsNull:  static p => p.TextChangedTrampoline is null,
                setSlot:     static (p, h) => p.TextChangedTrampoline = h,
                valueDiffEcho: true)
            .HandCodedEvent<AutoCompleteBoxEventPayload, EventHandler<SelectionChangedEventArgs>>(
                subscribe:       static (c, h) => c.SelectionChanged += h,
                callbackPresent: static e => e.OnSuggestionChosen,
                trampoline:      __SelectionChangedTrampoline,
                slotIsNull:      static p => p.SelectionChangedTrampoline is null,
                setSlot:         static (p, h) => p.SelectionChangedTrampoline = h)
            .HandCodedEvent<AutoCompleteBoxEventPayload, EventHandler<KeyEventArgs>>(
                subscribe:       static (c, h) => c.AddHandler(InputElement.KeyDownEvent, h, RoutingStrategies.Bubble, handledEventsToo: true),
                callbackPresent: static e => e.OnQuerySubmitted,
                trampoline:      __KeyDownTrampoline,
                slotIsNull:      static p => p.KeyDownTrampoline is null,
                setSlot:         static (p, h) => p.KeyDownTrampoline = h);

    private sealed class SameStrings : IEqualityComparer<string[]>
    {
        internal static readonly SameStrings Instance = new();
        public bool Equals(string[]? a, string[]? b) => ReferenceEquals(a, b) || (a is not null && b is not null && a.AsSpan().SequenceEqual(b));
        public int GetHashCode(string[] v) => v.Length;
    }
}
