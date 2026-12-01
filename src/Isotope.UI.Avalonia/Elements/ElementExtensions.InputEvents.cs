using Avalonia.Controls;
using Avalonia.Input;
using Isotope.UI.Core;

namespace Isotope.UI;

// Our own version (tier 3) of upstream's declarative event handlers (#172; src/Reactor/Elements/ElementExtensions.cs,
// .OnPointerPressed and the rest), named after Avalonia's events (CLAUDE.md: On plus the event) and taking Avalonia's event
// args, with upstream's shape: an Action of the sender and the args. Reactor's OnLongPress, OnCharacterReceived,
// OnPointerCanceled and OnDoubleTap have no modifier of that name, and its OnAccessKeyDisplayRequested none:
// tools/naming/renames.json says what to use. Key preview and the gestures are in ElementExtensions.Gestures.cs (#180).

public static partial class ElementExtensions
{
    // Every handler: subscribed once on the element's control, and the latest render's is the one called, so it sees the
    // render's state; dropped from a later render, it is unsubscribed, and so is every handler when the control unmounts.

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerPressed</c>, when a pointer button goes down on the control
    /// or inside it, with the element's control and the event's args (<c>e.GetCurrentPoint(...)</c>, <c>e.ClickCount</c>).
    /// The latest render's handler is the one called. A control that handles its own press (a button) doesn't pass it on,
    /// as with Avalonia's event.
    /// </summary>
    /// <example><c>Border(child).Background(Brushes.Transparent).OnPointerPressed((_, e) => setPressed(true))</c></example>
    public static T OnPointerPressed<T>(this T el, Action<object, PointerPressedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerPressed = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerReleased</c>, when a pointer button goes up on the control or
    /// inside it (<c>e.InitialPressMouseButton</c> says which). The latest render's handler is the one called.
    /// </summary>
    public static T OnPointerReleased<T>(this T el, Action<object, PointerReleasedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerReleased = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerMoved</c>, when a pointer moves over the control or inside
    /// it. The latest render's handler is the one called.
    /// </summary>
    public static T OnPointerMoved<T>(this T el, Action<object, PointerEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerMoved = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerEntered</c>, when a pointer comes over the control. The
    /// latest render's handler is the one called. A panel or border with no background isn't hit by the pointer where it
    /// has no child, as in WinUI: give it <c>.Background(Brushes.Transparent)</c> to make all of it count. A shape with a
    /// pointer, tap or hold handler and no fill gets a transparent fill, as in Reactor, so all of it counts.
    /// </summary>
    /// <example><c>Border(child).Background(hovered ? hoverBrush : Brushes.Transparent).OnPointerEntered((_, _) => setHovered(true))</c></example>
    public static T OnPointerEntered<T>(this T el, Action<object, PointerEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerEntered = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerExited</c>, when a pointer leaves the control. The latest
    /// render's handler is the one called.
    /// </summary>
    public static T OnPointerExited<T>(this T el, Action<object, PointerEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerExited = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerCaptureLost</c>, when the control or one inside it loses the
    /// pointer it captured. The latest render's handler is the one called. Avalonia has no <c>PointerCanceled</c>: a
    /// cancelled touch ends here too.
    /// </summary>
    public static T OnPointerCaptureLost<T>(this T el, Action<object, PointerCaptureLostEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerCaptureLost = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>PointerWheelChanged</c>, when the wheel turns over the control or
    /// inside it (<c>e.Delta</c>). The latest render's handler is the one called. A scroll viewer inside handles the wheel
    /// itself, as with Avalonia's event.
    /// </summary>
    public static T OnPointerWheelChanged<T>(this T el, Action<object, PointerWheelEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnPointerWheelChanged = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on a left click on the control or inside it (a press and release without moving),
    /// and on a touch or pen tap (Avalonia's <c>Tapped</c>). The second click of a double-click is an
    /// <see cref="OnDoubleTapped{T}"/> instead, as in WinUI and Avalonia: a double-click is a tap and a double tap. The
    /// latest render's handler is the one called. Unlike Reactor's, it doesn't make the control a tab stop: use a button,
    /// or add a key handler, when the tap is a command.
    /// <para>This differs from Avalonia's raw <c>Tapped</c> event, which measures a second click inside the double-click
    /// time against the first: when the first click replaced the control under the pointer (a re-render into another kind
    /// of element), Avalonia raises nothing for the second. Here each click is measured against its own press: an element
    /// that saw the first press gets a double tap, and the replacing control's own element, which didn't, gets a tap. Where Avalonia raises its own <c>Tapped</c> for a click, that routed event is the
    /// one the handler gets, so a control inside that handles it stops the handler, and a handler that sets
    /// <c>e.Handled</c> stops the elements and controls around it; where Avalonia raises nothing, the click's own tap goes
    /// to the elements, the innermost first, and a handled one stops those around it. A mouse press held until it holds
    /// (where the control allows a mouse hold) ends in <see cref="OnHolding{T}"/>, not a tap.</para>
    /// </summary>
    /// <example><c>Border(TextBlock(label)).OnTapped((_, e) => select(e.KeyModifiers.HasFlag(KeyModifiers.Shift)))</c></example>
    public static T OnTapped<T>(this T el, Action<object, TappedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnTapped = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on the second left-button press of a double-click on the control or inside it, and
    /// on a touch or pen double tap (Avalonia's <c>DoubleTapped</c>). The latest render's handler is the one called.
    /// Unlike Avalonia's raw <c>DoubleTapped</c>, it is raised when the first click replaced the control under the pointer
    /// too (see <see cref="OnTapped{T}"/>), as long as both clicks are inside the element.
    /// </summary>
    public static T OnDoubleTapped<T>(this T el, Action<object, TappedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnDoubleTapped = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on every right-click on the control or inside it (a right-button press and release
    /// without moving), and at the end of a touch or pen hold, as WinUI's <c>RightTapped</c> is raised. The latest render's
    /// handler is the one called.
    /// <para>This differs from Avalonia's raw <c>RightTapped</c> event, which measures a second click inside the
    /// double-click time against the first: when the control under the pointer changed in between (the first click
    /// re-rendered it) or the pointer moved past the tap distance, Avalonia raises nothing for the second click. Here each
    /// click is measured against its own press, so a fast second right-click is reported too. A handler that sets
    /// <c>e.Handled</c> stops the <c>OnRightTapped</c> handlers of the elements around it. For a right-click, only those:
    /// a control inside that handles Avalonia's own <c>RightTapped</c> doesn't stop it, since Avalonia raises that after
    /// the click's release has gone by. At the end of a touch or pen hold, which is Avalonia's routed event, it does.</para>
    /// </summary>
    /// <example><c>Border(cell).OnRightTapped((_, e) => { toggleFlag(); e.Handled = true; })</c></example>
    public static T OnRightTapped<T>(this T el, Action<object, TappedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnRightTapped = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>Holding</c>: a touch or pen held still on the control or inside it
    /// (<c>e.HoldingState</c> is <c>Started</c>, then <c>Completed</c> on release or <c>Canceled</c> on a move). As in WinUI and
    /// Reactor's <c>OnLongPress</c> by default, a mouse doesn't hold: Avalonia raises it for a mouse only on a control whose
    /// <c>InputElement.IsHoldWithMouseEnabled</c> is set. The latest render's handler is the one called.
    /// </summary>
    /// <example><c>Border(card).OnHolding((_, e) => { if (e.HoldingState == HoldingState.Started) showMenu(); })</c></example>
    public static T OnHolding<T>(this T el, Action<object, HoldingRoutedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnHolding = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>KeyDown</c>, when a key goes down while the control or one inside it
    /// has focus (<c>e.Key</c> is Avalonia's <c>Key</c>, <c>e.KeyModifiers</c> the modifiers). Set <c>e.Handled</c> to stop it
    /// going further. The latest render's handler is the one called. A control that handles a key itself (a text box's
    /// arrows) doesn't pass it on, as with Avalonia's event.
    /// </summary>
    /// <example><c>TextBox(draft, setDraft).OnKeyDown((_, e) => { if (e.Key == Key.Enter) { submit(); e.Handled = true; } })</c></example>
    public static T OnKeyDown<T>(this T el, Action<object, KeyEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnKeyDown = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>KeyUp</c>, when a key goes up while the control or one inside it has
    /// focus. The latest render's handler is the one called.
    /// </summary>
    public static T OnKeyUp<T>(this T el, Action<object, KeyEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnKeyUp = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>TextInput</c>, when the keyboard types text while the control or one
    /// inside it has focus (<c>e.Text</c>, a string, where Reactor's <c>OnCharacterReceived</c> gave one character). The
    /// latest render's handler is the one called. Unlike Avalonia's <c>TextInput</c> event, it is called for text the
    /// element's own control handled too (itself, or a text box in its template, as a numeric box's), so it is called on a
    /// text box, which takes its own text input, as WinUI's
    /// <c>CharacterReceived</c> is (<c>e.Handled</c> is then true). The elements around get only text no control took,
    /// as with Avalonia's event, so typing in a text box doesn't reach a page's <c>OnTextInput</c> shortcuts.
    /// </summary>
    public static T OnTextInput<T>(this T el, Action<object, TextInputEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnTextInput = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>GotFocus</c>, when the control or one inside it gets focus
    /// (<c>e.NavigationMethod</c> says how). The latest render's handler is the one called.
    /// </summary>
    public static T OnGotFocus<T>(this T el, Action<object, FocusChangedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnGotFocus = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>LostFocus</c>, when the control or one inside it loses focus. The
    /// latest render's handler is the one called.
    /// </summary>
    public static T OnLostFocus<T>(this T el, Action<object, FocusChangedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnLostFocus = handler });

    /// <summary>
    /// Calls <paramref name="handler"/> on Avalonia's <c>SizeChanged</c>, when the control's laid-out size changes
    /// (<c>e.NewSize</c>, <c>e.PreviousSize</c>), the first layout included. The latest render's handler is the one called.
    /// On a panel with padding, a border or rounded corners, the size includes them, as a WinUI panel's does.
    /// </summary>
    /// <example><c>Border(chart).OnSizeChanged((_, e) => setArea(e.NewSize))</c></example>
    public static T OnSizeChanged<T>(this T el, Action<object, SizeChangedEventArgs> handler) where T : Element =>
        el.WithModifiers(m => m with { OnSizeChanged = handler });
}
