using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Isotope.UI.Core.V1Protocol;

namespace Isotope.UI.Core;

// Reactor's ContentDialog (#144), as Isotope's own control: Avalonia's core has no dialog. As upstream's, the element
// mounts a placeholder in the tree (an empty control that takes no room), and the dialog's body is a subtree owned off to
// the side, reconciled on every update while the dialog is open and unmounted with its owner (Reconciler.ContentDialog.cs).
// Unlike upstream's, which shows WinUI's ContentDialog in a popup of its own, the dialog is drawn inside the window, on
// Avalonia's overlay layer: a dimmed layer over the page that takes the pointer, and a card in the middle in WinUI's look
// (the title, the body, the buttons on the right, the default one in the accent), drawn in theme tokens. So it works on
// the single-view platforms too, and two can be open at once: the later one is on top, modal over the ones below.

/// <summary>A dialog's button, for <see cref="ContentDialogElement.DefaultButton"/> (WinUI's ContentDialogButton).</summary>
public enum ContentDialogButton
{
    /// <summary>No default button: Enter presses none.</summary>
    None = 0,

    /// <summary>The primary button.</summary>
    Primary = 1,

    /// <summary>The secondary button.</summary>
    Secondary = 2,

    /// <summary>The close button.</summary>
    Close = 3,
}

/// <summary>How a dialog was closed, for <see cref="ContentDialogElement.OnClosed"/> (WinUI's ContentDialogResult).</summary>
public enum ContentDialogResult
{
    /// <summary>Not by the primary or secondary button: the close button, Esc, or <c>IsOpen</c> set to false.</summary>
    None = 0,

    /// <summary>The primary button.</summary>
    Primary = 1,

    /// <summary>The secondary button.</summary>
    Secondary = 2,
}

/// <summary>
/// A modal dialog, made with <c>ContentDialog(title, content, primaryButtonText)</c> (upstream's record): set
/// <see cref="IsOpen"/> to true to show it, false to close it. It is drawn inside the window, over the page, which takes no
/// pointer or keyboard input while it is open. The content is reconciled in place while the dialog is open, so a component
/// inside keeps its state.
/// <para>
/// A button closes the dialog and reports itself to <see cref="OnClosed"/>, as do Esc (<see cref="ContentDialogResult.None"/>)
/// and Enter (the <see cref="DefaultButton"/>'s). <see cref="IsOpen"/> stays the app's: a dialog a button closed opens again
/// only when <see cref="IsOpen"/> goes false and then true, so set it false in <see cref="OnClosed"/>. A declared
/// <c>IsOpen = false</c> reports <see cref="ContentDialogResult.None"/>. <see cref="OnClosed"/> isn't raised when the dialog
/// goes because its owner was unmounted or its host disposed: state to reset then belongs in an effect's cleanup.
/// </para>
/// </summary>
/// <param name="Title">The title, above the content; an empty one shows none.</param>
/// <param name="Content">The dialog's body.</param>
/// <param name="PrimaryButtonText">The primary button's text; an empty one shows no primary button.</param>
public record ContentDialogElement(string Title, Element Content, string PrimaryButtonText = "OK") : Element
{
    // No Setters, unlike upstream's: there is no Avalonia ContentDialog for them to run on. Registered on first use, as a
    // generated descriptor registers from its record's static constructor (Reconciler.TryGetV1Handler runs it).
    static ContentDialogElement() =>
        ControlRegistry.Register<ContentDialogElement, ContentDialogPlaceholder>(static () => new ContentDialogHandler());

    /// <summary>Whether the dialog is shown: true opens it, false closes it.</summary>
    public bool IsOpen { get; init; }

    /// <summary>The secondary button's text; null or empty shows no secondary button.</summary>
    public string? SecondaryButtonText { get; init; }

    /// <summary>The close button's text; null or empty shows no close button. It closes with <see cref="ContentDialogResult.None"/>.</summary>
    public string? CloseButtonText { get; init; }

    /// <summary>The button Enter presses, drawn in the accent; <see cref="ContentDialogButton.Primary"/> by default.</summary>
    public ContentDialogButton DefaultButton { get; init; } = ContentDialogButton.Primary;

    /// <summary>Raised when the dialog closes, with how (see the remarks on the record).</summary>
    public Action<ContentDialogResult>? OnClosed { get; init; }

    /// <summary>Enables the primary button while the dialog is open. Defaults to <c>true</c>.</summary>
    public bool IsPrimaryButtonEnabled { get; init; } = true;

    /// <summary>Enables the secondary button while the dialog is open. Defaults to <c>true</c>.</summary>
    public bool IsSecondaryButtonEnabled { get; init; } = true;

    /// <summary>Raised once the dialog is shown and its focus has moved into it.</summary>
    public Action? OnOpened { get; init; }

    protected internal override bool HasCallbacks => OnClosed is not null || OnOpened is not null;
}

/// <summary>The dialog's handler: the placeholder in the tree, and the dialog it opens, updates and closes.</summary>
internal sealed class ContentDialogHandler : IElementHandler<ContentDialogElement, ContentDialogPlaceholder>
{
    public ContentDialogPlaceholder Mount(MountContext ctx, ContentDialogElement element)
        => ctx.Reconciler.MountContentDialog(element, ctx.RequestRerender);

    public void Update(UpdateContext ctx, ContentDialogElement oldEl, ContentDialogElement newEl, ContentDialogPlaceholder control)
        => ctx.Reconciler.UpdateContentDialog(oldEl, newEl, control, ctx.RequestRerender);

    public void Unmount(UnmountContext ctx, ContentDialogPlaceholder control)
        => ctx.Reconciler.UnmountContentDialog(control);
}

/// <summary>
/// What a dialog element mounts in the tree: a control that is never shown, so it takes no room (and no spacing in a
/// stack), and the dialog it has open.
/// </summary>
internal sealed class ContentDialogPlaceholder : Control
{
    public ContentDialogPlaceholder() => IsVisible = false;

    /// <summary>The element of the last render, whose callbacks a button calls; null once the placeholder is unmounted.</summary>
    internal ContentDialogElement? Current;

    /// <summary>The dialog open for it, or null.</summary>
    internal ContentDialogSurface? Live;
}

/// <summary>
/// The dialog on the overlay layer: it fills the layer, so its dimmed panel takes the pointer over the whole page, and
/// follows its placeholder's theme variant. The resolution of theme tokens on it goes on from the placeholder
/// (<see cref="ThemeRef.ColorValuesSource"/>), as it isn't inside the host.
/// </summary>
internal sealed class ContentDialogOverlay : ThemeVariantScope
{
    private static long s_opened;

    public ContentDialogOverlay(ContentDialogPlaceholder placeholder) => Placeholder = placeholder;

    /// <summary>When the dialog opened, among all dialogs: a later one is above an earlier one on the layer.</summary>
    internal long Order { get; } = Interlocked.Increment(ref s_opened);

    /// <summary>The placeholder of the element that opened it.</summary>
    internal ContentDialogPlaceholder Placeholder { get; }

    // The overlay layer measures each child with its own size and places it at its desired size: take all of it.
    protected override Size MeasureOverride(Size availableSize)
    {
        var desired = base.MeasureOverride(availableSize);
        return new Size(double.IsInfinity(availableSize.Width) ? desired.Width : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? desired.Height : availableSize.Height);
    }
}

/// <summary>The dialog's card: a border whose foreground, WinUI's text colour, reaches the text inside it.</summary>
internal sealed class ContentDialogCard : Border
{
    /// <summary>The text colour of what is inside (inherited, as a text element's).</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<ContentDialogCard>();

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }
}

/// <summary>
/// One open dialog: its overlay, card, title, body and buttons, its body's control (the subtree the reconciler owns for
/// it), and the element that had the focus before it opened.
/// </summary>
internal sealed class ContentDialogSurface
{
    // WinUI's ContentDialog resources, as theme tokens (ThemeTokens.cs resolves them under any theme): the smoke over the
    // page, the card's base and border, its top section's overlay and the line under it, and the text colour.
    private static readonly Dictionary<string, ThemeRef> s_smoke = new(StringComparer.Ordinal) { ["Background"] = new("SmokeFillColorDefaultBrush") };
    private static readonly Dictionary<string, ThemeRef> s_card = new(StringComparer.Ordinal)
    {
        ["Background"] = new("SolidBackgroundFillColorBaseBrush"),
        ["BorderBrush"] = new("SurfaceStrokeColorDefaultBrush"),
        ["Foreground"] = new("TextFillColorPrimaryBrush"),
    };
    private static readonly Dictionary<string, ThemeRef> s_top = new(StringComparer.Ordinal)
    {
        ["Background"] = new("LayerFillColorAltBrush"),
        ["BorderBrush"] = new("CardStrokeColorDefaultBrush"),
    };

    private readonly Reconciler _reconciler;
    private readonly Panel _smoke;
    private readonly Border _top;
    private readonly TextBlock _title;
    private readonly Button _primary, _secondary, _close;
    private ContentDialogButton _default = ContentDialogButton.None;
    private IInputElement? _focusBefore;
    private TopLevel? _topLevel;
    private bool _attachPending, _closed, _opened;

    public ContentDialogSurface(Reconciler reconciler, ContentDialogPlaceholder placeholder)
    {
        _reconciler = reconciler;
        Placeholder = placeholder;
        _title = new TextBlock { FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        BodyHost = new Border();
        var scroll = new ScrollViewer
        {
            Content = BodyHost,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var topGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(scroll, 1);
        topGrid.Children.Add(_title);
        topGrid.Children.Add(scroll);
        _top = new Border { Padding = new Thickness(24), BorderThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(7, 7, 0, 0), Child = topGrid };
        _primary = NewButton(ContentDialogResult.Primary);
        _secondary = NewButton(ContentDialogResult.Secondary);
        _close = NewButton(ContentDialogResult.None);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24),
            Children = { _primary, _secondary, _close },
        };
        var cardGrid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        Grid.SetRow(buttons, 1);
        cardGrid.Children.Add(_top);
        cardGrid.Children.Add(buttons);
        // WinUI's ContentDialog sizes: 320 to 548 wide, 184 to 756 high, with rounded corners (its overlay radius).
        Card = new ContentDialogCard
        {
            MinWidth = 320, MaxWidth = 548, MinHeight = 184, MaxHeight = 756, Margin = new Thickness(24),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = cardGrid,
        };
        // Tab stays inside the dialog, as WinUI's focus trap does.
        KeyboardNavigation.SetTabNavigation(Card, KeyboardNavigationMode.Cycle);
        _smoke = new Panel { Children = { Card } };
        // The overlay takes the focus only when nothing in the card can (FocusFirst); it isn't a Tab stop.
        Overlay = new ContentDialogOverlay(placeholder) { Child = _smoke, Focusable = true };
        KeyboardNavigation.SetIsTabStop(Overlay, false);
        Overlay.AddHandler(InputElement.KeyDownEvent, OnKeyDown);
        Reconciler.ApplyThemeBindings(_smoke, s_smoke);
        Reconciler.ApplyThemeBindings(Card, s_card);
        Reconciler.ApplyThemeBindings(_top, s_top);
    }

    internal ContentDialogPlaceholder Placeholder { get; }

    internal ContentDialogOverlay Overlay { get; }

    internal ContentDialogCard Card { get; }

    /// <summary>Where the body's control goes.</summary>
    internal Border BodyHost { get; }

    /// <summary>The body's control, which the reconciler owns; null for an empty body.</summary>
    internal Control? Body { get; set; }

    /// <summary>Whether the overlay is on the overlay layer.</summary>
    internal bool IsShown => Overlay.Parent is not null;

    internal Button PrimaryButton => _primary;
    internal Button SecondaryButton => _secondary;
    internal Button CloseButton => _close;
    internal TextBlock TitleBlock => _title;

    private Button NewButton(ContentDialogResult result)
    {
        var button = new Button { MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, e) =>
        {
            e.Handled = true;
            _reconciler.CloseContentDialog(this, result, ContentDialogCloseReason.User);
        };
        return button;
    }

    /// <summary>Writes the element's title and buttons: what differs from the last render's.</summary>
    internal void Apply(ContentDialogElement element)
    {
        if (_title.Text != element.Title) _title.Text = element.Title;
        _title.IsVisible = !string.IsNullOrEmpty(element.Title);
        AutomationProperties.SetName(Card, element.Title);
        WriteButton(_primary, element.PrimaryButtonText, element.IsPrimaryButtonEnabled);
        WriteButton(_secondary, element.SecondaryButtonText, element.IsSecondaryButtonEnabled);
        WriteButton(_close, element.CloseButtonText, true);
        _default = element.DefaultButton;
        var look = IsotopeApp.AccentButtonLook;
        foreach (var (button, kind) in new[] { (_primary, ContentDialogButton.Primary), (_secondary, ContentDialogButton.Secondary), (_close, ContentDialogButton.Close) })
        {
            var accent = kind == _default;
            button.Classes.Set(ButtonElement.AccentClass, accent && look == AccentButtonLook.ThemeClass);
            ButtonLookBrushes.Accent.Set(button, accent && look == AccentButtonLook.Brushes);
            ButtonLookBrushes.Accent.Refresh(button);
        }
        // A resource-refresh pass (Theme.NotifyResourcesChanged()) resolves the tokens again.
        Reconciler.ApplyThemeBindings(_smoke, s_smoke);
        Reconciler.ApplyThemeBindings(Card, s_card);
        Reconciler.ApplyThemeBindings(_top, s_top);
    }

    private static void WriteButton(Button button, string? text, bool enabled)
    {
        if (!Equals(button.Content, text)) button.Content = text;
        button.IsVisible = !string.IsNullOrEmpty(text);
        if (button.IsEnabled != enabled) button.IsEnabled = enabled;
    }

    private Button? ButtonFor(ContentDialogButton kind) => kind switch
    {
        ContentDialogButton.Primary => _primary,
        ContentDialogButton.Secondary => _secondary,
        ContentDialogButton.Close => _close,
        _ => null,
    };

    private static ContentDialogResult ResultOf(ContentDialogButton kind) => kind switch
    {
        ContentDialogButton.Primary => ContentDialogResult.Primary,
        ContentDialogButton.Secondary => ContentDialogResult.Secondary,
        _ => ContentDialogResult.None,
    };

    // Esc closes the dialog (WinUI's None) and Enter presses the default button, when nothing inside took the key (a
    // focused button takes Enter itself, a multi-line text box its new line). A shortcut of a control inside the dialog
    // runs first, as WinUI's (#254). Every other key that reaches the overlay
    // stops there, so the window's shortcuts behind it don't run, except Tab, which the window's keyboard navigation
    // moves the focus with (inside the card, where it cycles). With the focus on the overlay itself (a click on the
    // card's title or the dimmed page, or nothing in the card to focus), Tab moves it into the card, or stays: the
    // window's navigation would move it to the page.
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        if (_topLevel is { } top && AcceleratorScope.TryRun(top, e, within: Overlay)) return;
        if (e.Key == Key.Tab)
        {
            if (!ReferenceEquals(e.Source, Overlay)) return;
            e.Handled = true;
            var stops = Card.GetVisualDescendants().OfType<InputElement>().Where(IsTabStop).ToList();
            if (stops.Count > 0) ((e.KeyModifiers & KeyModifiers.Shift) != 0 ? stops[^1] : stops[0]).Focus(NavigationMethod.Tab);
            return;
        }
        // The arrow keys go on to the window's directional navigation (the focus trap keeps it in the dialog).
        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right) return;
        e.Handled = true;
        if (e.Key == Key.Escape) PressEscape();
        else if (e.Key == Key.Enter) PressEnter(focusedButton: null);
    }

    private void PressEscape() => _reconciler.CloseContentDialog(this, ContentDialogResult.None, ContentDialogCloseReason.User);

    // Enter: the focused button when there is one (a key binding took the key before it could), else the default button.
    private void PressEnter(Button? focusedButton)
    {
        if (focusedButton is not null)
        {
            if (ReferenceEquals(focusedButton, _primary)) _reconciler.CloseContentDialog(this, ContentDialogResult.Primary, ContentDialogCloseReason.User);
            else if (ReferenceEquals(focusedButton, _secondary)) _reconciler.CloseContentDialog(this, ContentDialogResult.Secondary, ContentDialogCloseReason.User);
            else if (ReferenceEquals(focusedButton, _close)) _reconciler.CloseContentDialog(this, ContentDialogResult.None, ContentDialogCloseReason.User);
            else switch (Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(focusedButton))
            {
                case Avalonia.Automation.Provider.IInvokeProvider invoke: invoke.Invoke(); break;
                case Avalonia.Automation.Provider.IToggleProvider toggle: toggle.Toggle(); break; // a check box, a toggle button
            }
            return;
        }
        if (ButtonFor(_default) is { IsVisible: true, IsEffectivelyEnabled: true })
            _reconciler.CloseContentDialog(this, ResultOf(_default), ContentDialogCloseReason.User);
    }

    // ── Showing and hiding ──

    /// <summary>Shows the dialog now if its placeholder is in a window, else once it is.</summary>
    internal void ShowWhenAttached()
    {
        if (Placeholder.IsAttachedToVisualTree())
        {
            Show();
            return;
        }
        WaitForAttach();
    }

    private void WaitForAttach()
    {
        if (_attachPending) return;
        _attachPending = true;
        Placeholder.AttachedToVisualTree += OnPlaceholderAttached;
    }

    // Shown after the attach, not inside it: the tree is still attaching (a dialog opened in another dialog's body is
    // attached while that one is added to the overlay layer).
    private void OnPlaceholderAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        StopWaiting();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!_closed) ShowWhenAttached();
        });
    }

    private void StopWaiting()
    {
        if (!_attachPending) return;
        _attachPending = false;
        Placeholder.AttachedToVisualTree -= OnPlaceholderAttached;
    }

    private void Show()
    {
        if (_closed || IsShown) return;
        if (OverlayLayer.GetOverlayLayer(Placeholder) is not { } layer)
        {
            // Shown when the placeholder is next in a window that has one.
            _reconciler.LogNoOverlayLayer();
            WaitForAttach();
            return;
        }
        _topLevel = TopLevel.GetTopLevel(Placeholder);
        _focusBefore = _topLevel?.FocusManager?.GetFocusedElement();
        FollowTheme();
        Placeholder.ActualThemeVariantChanged += OnPlaceholderThemeChanged;
        Placeholder.DetachedFromVisualTree += OnPlaceholderDetached;
        _topLevel?.AddHandler(InputElement.GotFocusEvent, OnFocusMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        // In the order the dialogs opened, so one shown again (its placeholder back in a window) keeps its place.
        var at = layer.Children.Count;
        while (at > 0 && layer.Children[at - 1] is ContentDialogOverlay above && above.Order > Overlay.Order) at--;
        layer.Children.Insert(at, Overlay);
        ShadowKeyBindings();
        // Once it is laid out: the focus moves into it, then OnOpened (once, however often it is shown).
        Avalonia.Threading.Dispatcher.UIThread.Post(Opened, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    // The placeholder left the window without being unmounted (its host moved, or was taken out of the window to be put
    // back later): the dialog goes with it, and comes back when the placeholder is in a window again.
    private void OnPlaceholderDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_closed) return;
        TakeOffLayer();
        WaitForAttach();
    }

    // Takes the overlay off the layer, giving the focus back where it was if it was inside.
    private void TakeOffLayer()
    {
        Placeholder.ActualThemeVariantChanged -= OnPlaceholderThemeChanged;
        Placeholder.DetachedFromVisualTree -= OnPlaceholderDetached;
        var top = _topLevel;
        top?.RemoveHandler(InputElement.GotFocusEvent, OnFocusMoved);
        _topLevel = null;
        if (Overlay.Parent is not Panel layer) return;
        var focused = top?.FocusManager?.GetFocusedElement();
        var wasInside = focused is null || (focused is Visual v && (ReferenceEquals(v, Overlay) || Overlay.IsVisualAncestorOf(v)));
        layer.Children.Remove(Overlay);
        if (wasInside && _focusBefore is InputElement before && before.IsAttachedToVisualTree() && CanFocus(before))
            before.Focus(NavigationMethod.Tab);
    }

    // The page takes no focus while the dialog is the top one: a focus that lands on it (from code, or the window's menu
    // opened with Alt) comes back into the dialog, and a menu it opened closes. Focus on the overlay layer (a dialog above
    // this one, a popup hosted there) is left alone.
    private void OnFocusMoved(object? sender, FocusChangedEventArgs e)
    {
        if (_closed || !IsShown || e.Source is not Visual target) return;
        if (target.FindAncestorOfType<OverlayLayer>(includeSelf: true) is not null) return;
        if (Overlay.Parent is Panel layer && !ReferenceEquals(layer.Children.OfType<ContentDialogOverlay>().LastOrDefault(), Overlay)) return;
        foreach (var menu in target.GetSelfAndVisualAncestors().OfType<MenuBase>()) menu.Close();
        FocusFirst();
    }

    // Avalonia runs the key bindings of the focused control and of each control above it (a window's, its hotkeys) before
    // the key goes to the controls, whether or not they take it. A dialog's focus is inside it, and the window is above
    // it, so each gesture bound above the dialog when it opens is bound on the dialog too, to nothing: the dialog's binding
    // comes first and takes the key, and the page's shortcuts don't run while it is open. A bare Esc or Enter bound there
    // does what it does in the dialog instead (Enter then presses the focused button, as it would have). Isotope's own
    // shortcuts aren't key bindings (AcceleratorScope): OnKeyDown runs the dialog's and stops the page's.
    private void ShadowKeyBindings()
    {
        Overlay.KeyBindings.Clear();
        var seen = new HashSet<KeyGesture>();
        for (var v = Overlay.GetVisualParent(); v is not null; v = v.GetVisualParent())
        {
            if (v is not InputElement input) continue;
            foreach (var binding in input.KeyBindings)
                if (binding.Gesture is { } gesture && seen.Add(gesture))
                    Overlay.KeyBindings.Add(new KeyBinding { Gesture = gesture, Command = new DialogKey(this, gesture) });
        }
    }

    private sealed class DialogKey(ContentDialogSurface surface, KeyGesture gesture) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            // A shortcut inside the dialog on the same gesture runs instead (AcceleratorScope, #254).
            if (surface._topLevel is { } top && AcceleratorScope.TryRun(top, gesture.Equals, surface.Overlay)) return;
            if (gesture.KeyModifiers != KeyModifiers.None) return;
            if (gesture.Key == Key.Escape) surface.PressEscape();
            else if (gesture.Key == Key.Enter)
                surface.PressEnter(surface._topLevel?.FocusManager?.GetFocusedElement() is Button b && surface.Overlay.IsVisualAncestorOf(b) ? b : null);
        }
    }

    private void Opened()
    {
        if (_closed || !IsShown) return;
        FocusFirst();
        if (_opened) return;
        _opened = true;
        Placeholder.Current?.OnOpened?.Invoke();
    }

    // As WinUI's: the first control in the body that takes the focus, else the default button, else the first button, else
    // the overlay itself, so the keys come to the dialog, not to the page.
    private void FocusFirst()
    {
        var target = Body is { } body ? FirstFocusable(body) : null;
        target ??= ButtonFor(_default) is { } d && CanFocus(d) ? d : null;
        target ??= new[] { _primary, _secondary, _close }.FirstOrDefault(CanFocus);
        (target ?? Overlay).Focus(NavigationMethod.Tab);
    }

    private static InputElement? FirstFocusable(Visual root) => root.GetSelfAndVisualDescendants().OfType<InputElement>().FirstOrDefault(IsTabStop);

    private static bool IsTabStop(InputElement e) => CanFocus(e) && KeyboardNavigation.GetIsTabStop(e);

    private static bool CanFocus(InputElement e) => e.Focusable && e.IsEffectivelyEnabled && e.IsEffectivelyVisible;

    // The overlay is outside the host: the placeholder's theme variant and flow direction reach it from here.
    private void FollowTheme()
    {
        Overlay.RequestedThemeVariant = Placeholder.ActualThemeVariant;
        Overlay.FlowDirection = Placeholder.FlowDirection;
    }

    private void OnPlaceholderThemeChanged(object? sender, EventArgs e) => FollowTheme();

    /// <summary>Takes the dialog off the overlay layer for good, giving the focus back where it was if it was inside.</summary>
    internal void Hide()
    {
        _closed = true;
        StopWaiting();
        TakeOffLayer();
    }
}

/// <summary>Why a dialog closes: whether, and when, <see cref="ContentDialogElement.OnClosed"/> is raised.</summary>
internal enum ContentDialogCloseReason
{
    /// <summary>A button, Esc or Enter: raised then.</summary>
    User,

    /// <summary>The app's <c>IsOpen = false</c>, during a render: raised after it, with <see cref="ContentDialogResult.None"/>.</summary>
    Declared,

    /// <summary>The owner was unmounted or the host disposed: not raised.</summary>
    Teardown,
}
