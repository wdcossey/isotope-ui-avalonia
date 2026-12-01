using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Reactor's ContentDialog (#144), headless: drawn inside the window on the overlay layer, opened and closed by IsOpen as
/// upstream's, each button, Esc and Enter closing it with their results, the focus moving in and back, the page behind
/// taking no input, two dialogs stacking, the body reconciled in place while open, a teardown that raises no OnClosed,
/// and the card in theme tokens.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class ContentDialogTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly List<IsotopeHostControl> _hosts = new();
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;

    public void Dispose()
    {
        foreach (var h in _hosts) h.Dispose();
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
        IsotopeApp.UIDispatcher = _previousDispatcher;
    }

    private Window Show(TestHost host)
    {
        var window = new Window { Width = 800, Height = 600, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Settle(host);
        return window;
    }

    // The posted work (a dialog shown after its placeholder is attached, its focus and OnOpened, a declared close's
    // OnClosed) and the root passes the state changes asked for, until neither is left.
    private static void Settle(TestHost host)
    {
        for (int i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (!host.RerenderRequested) return;
            host.Flush();
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static IReadOnlyList<ContentDialogOverlay> Dialogs(Visual inWindow) => Reconciler.OpenDialogs(inWindow);

    private static ContentDialogSurface Only(Visual inWindow) => Assert.Single(Dialogs(inWindow)).Placeholder.Live!;

    private static List<string?> Texts(Visual root) =>
        root.GetSelfAndVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    private static Button Labelled(Visual root, string label) =>
        root.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
    }

    // A real headless click at the control's centre.
    private static void MouseClick(Window window, Control control)
    {
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("the control isn't shown");
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
    }

    private static IInputElement? Focused(Window window) => window.FocusManager!.GetFocusedElement();

    // A page with a button that opens a dialog, and the dialog: its results are logged, and OnClosed sets IsOpen false.
    private sealed class Page
    {
        public readonly List<string> Log = new();
        public Action<bool>? SetOpen;
        public Func<ContentDialogElement, ContentDialogElement> Shape = d => d;
        public Element Body = TextBlock("Are you sure?");
        // More of the page, after the dialog.
        public Element? Extra;
        // What the page is put in (a command host, #205).
        public Func<Element, Element> Around = e => e;

        public Element Render(RenderContext ctx)
        {
            var (open, setOpen) = ctx.UseState(false);
            SetOpen = setOpen;
            var dialog = Shape(ContentDialog("Delete the file?", Body, "Delete") with
            {
                IsOpen = open,
                OnClosed = r =>
                {
                    Log.Add("closed " + r);
                    setOpen(false);
                },
                OnOpened = () => Log.Add("opened"),
            });
            return Around(Extra is null
                ? VStack(Button("Open", () => setOpen(true)), TextBlock(open ? "open" : "closed"), dialog)
                : VStack(Button("Open", () => setOpen(true)), TextBlock(open ? "open" : "closed"), dialog, Extra));
        }
    }

    private (TestHost Host, Window Window, Page Page) Mount(Page? page = null)
    {
        page ??= new Page();
        var host = new TestHost(() => Component(page.Render));
        return (host, Show(host), page);
    }

    private static void Open(TestHost host, Page page)
    {
        page.SetOpen!(true);
        Settle(host);
    }

    // ── Opening and closing ──

    [AvaloniaFact]
    public void IsOpen_shows_the_dialog_over_the_page_with_its_title_body_and_buttons()
    {
        var (host, window, page) = Mount(new Page { Shape = d => d with { SecondaryButtonText = "Cancel" } });
        Assert.Empty(Dialogs(window));
        var placeholder = Assert.Single(host.All<ContentDialogPlaceholder>());
        Assert.False(placeholder.IsVisible);

        Open(host, page);
        var dialog = Only(window);
        Assert.Equal(["Delete the file?", "Are you sure?", "Delete", "Cancel"], Texts(dialog.Overlay));
        Assert.True(dialog.PrimaryButton.IsVisible);
        Assert.True(dialog.SecondaryButton.IsVisible);
        Assert.False(dialog.CloseButton.IsVisible);
        Assert.Equal(["opened"], page.Log);
        // The overlay covers the window, the card is in its middle.
        Assert.Equal(window.ClientSize, dialog.Overlay.Bounds.Size);
        var card = dialog.Card.TranslatePoint(new Point(dialog.Card.Bounds.Width / 2, dialog.Card.Bounds.Height / 2), window)!.Value;
        Assert.Equal(new Point(400, 300), new Point(Math.Round(card.X), Math.Round(card.Y)));
        // The page is still there behind it.
        Assert.Contains("open", host.Texts());
    }

    [AvaloniaFact]
    public void A_declared_IsOpen_false_closes_the_dialog_and_reports_None()
    {
        var page = new Page();
        page.Shape = d => d with { OnClosed = r => page.Log.Add("closed " + r) };
        var (host, window, _) = Mount(page);
        Open(host, page);
        Assert.Single(Dialogs(window));

        page.SetOpen!(false);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(["opened", "closed None"], page.Log);
        Assert.Contains("closed", host.Texts());
    }

    [AvaloniaFact]
    public void A_dialog_open_at_its_first_render_shows_once_its_window_has_it()
    {
        var opened = 0;
        var host = new TestHost(() => VStack(ContentDialog("Hello", TextBlock("Welcome")) with { IsOpen = true, OnOpened = () => opened++ }));
        var window = Show(host);
        Assert.Equal(["Hello", "Welcome", "OK"], Texts(Only(window).Overlay));
        Assert.Equal(1, opened);
    }

    [AvaloniaTheory]
    [InlineData("Delete", "closed Primary")]
    [InlineData("Keep", "closed Secondary")]
    [InlineData("Cancel", "closed None")]
    public void Each_button_closes_the_dialog_with_its_result(string button, string logged)
    {
        var (host, window, page) = Mount(new Page { Shape = d => d with { SecondaryButtonText = "Keep", CloseButtonText = "Cancel" } });
        Open(host, page);
        MouseClick(window, Labelled(Only(window).Overlay, button));
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(["opened", logged], page.Log);
        Assert.Contains("closed", host.Texts());
    }

    [AvaloniaFact]
    public void A_dialog_a_button_closed_stays_closed_while_IsOpen_stays_true_until_it_goes_false_and_true_again()
    {
        // As upstream's: IsOpen is the app's, and only its rising edge opens the dialog.
        var log = new List<string>();
        var page = new Page();
        page.Shape = d => d with { OnClosed = r => log.Add("closed " + r) }; // doesn't set IsOpen false
        var (host, window, _) = Mount(page);
        Open(host, page);
        Labelled(Only(window).Overlay, "Delete").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(["closed Primary"], log);

        host.Render(); // IsOpen is still true
        Settle(host);
        Assert.Empty(Dialogs(window));

        page.SetOpen!(false);
        Settle(host);
        Assert.Equal(["closed Primary"], log); // no dialog was open: nothing to report
        Open(host, page);
        Assert.Single(Dialogs(window));
    }

    // ── Keys ──

    [AvaloniaFact]
    public void Esc_closes_the_dialog_with_None()
    {
        var (host, window, page) = Mount();
        Open(host, page);
        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(["opened", "closed None"], page.Log);
    }

    [AvaloniaTheory]
    [InlineData(ContentDialogButton.Primary, "closed Primary")]
    [InlineData(ContentDialogButton.Secondary, "closed Secondary")]
    [InlineData(ContentDialogButton.Close, "closed None")]
    public void Enter_presses_the_default_button(ContentDialogButton defaultButton, string logged)
    {
        // The body has nothing to focus: the focus is on the default button, which takes Enter itself, as a focused
        // button does. A text box in the body has the focus in the next test.
        var (host, window, page) = Mount(new Page
        {
            Shape = d => d with { SecondaryButtonText = "Keep", CloseButtonText = "Cancel", DefaultButton = defaultButton },
        });
        Open(host, page);
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(["opened", logged], page.Log);
    }

    [AvaloniaFact]
    public void Enter_in_the_body_presses_the_default_button_and_none_presses_nothing()
    {
        var defaultButton = ContentDialogButton.Secondary;
        var (host, window, page) = Mount(new Page
        {
            Body = TextBox("", _ => { }),
            Shape = d => d with { SecondaryButtonText = "Keep", DefaultButton = defaultButton },
        });
        Open(host, page);
        Assert.IsType<TextBox>(Focused(window));
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.Equal(["opened", "closed Secondary"], page.Log);

        defaultButton = ContentDialogButton.None;
        Open(host, page);
        Assert.IsType<TextBox>(Focused(window));
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.Single(Dialogs(window));
        Assert.Equal(["opened", "closed Secondary", "opened"], page.Log);
    }

    // ── Buttons ──

    [AvaloniaFact]
    public void A_disabled_button_is_drawn_disabled_takes_no_Enter_and_follows_the_state_while_open()
    {
        Action<bool>? setAgreed = null;
        var page = new Page();
        page.Body = Component(ctx =>
        {
            var (agreed, set) = ctx.UseState(false);
            setAgreed = set;
            return CheckBox(agreed, set, "I agree");
        });
        var agreedNow = false;
        page.Shape = d => d with { IsPrimaryButtonEnabled = agreedNow, SecondaryButtonText = "Keep", IsSecondaryButtonEnabled = false };
        var (host, window, _) = Mount(page);
        Open(host, page);
        var dialog = Only(window);
        Assert.False(dialog.PrimaryButton.IsEnabled);
        Assert.False(dialog.SecondaryButton.IsEnabled);
        MouseClick(window, dialog.PrimaryButton);
        dialog.Overlay.Focus();
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.Same(dialog, Only(window).Placeholder.Live);
        Assert.Equal(["opened"], page.Log);

        agreedNow = true; // the page re-renders the dialog with the primary button enabled
        host.Render();
        Settle(host);
        Assert.True(dialog.PrimaryButton.IsEnabled);
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.Equal(["opened", "closed Primary"], page.Log);
    }

    [AvaloniaFact]
    public void Its_texts_follow_the_element_while_open_and_an_empty_one_hides_its_button()
    {
        var secondary = "Keep";
        var title = "First";
        var page = new Page();
        page.Shape = d => d with { Title = title, SecondaryButtonText = secondary, CloseButtonText = "" };
        var (host, window, _) = Mount(page);
        Open(host, page);
        var dialog = Only(window);
        Assert.True(dialog.SecondaryButton.IsVisible);
        Assert.False(dialog.CloseButton.IsVisible);

        (secondary, title) = (null!, "");
        host.Render();
        Settle(host);
        Assert.Same(dialog, Only(window));
        Assert.False(dialog.SecondaryButton.IsVisible);
        Assert.False(dialog.TitleBlock.IsVisible);
    }

    // ── Focus ──

    [AvaloniaFact]
    public void The_focus_moves_into_the_dialog_when_it_opens_and_back_when_it_closes()
    {
        var (host, window, page) = Mount(new Page { Body = VStack(TextBlock("Name"), TextBox("", _ => { }), TextBox("", _ => { })) });
        var open = Labelled(host.Root, "Open");
        open.Focus();
        Assert.Same(open, Focused(window));

        MouseClick(window, open);
        Settle(host);
        var dialog = Only(window);
        var boxes = dialog.Body!.GetVisualDescendants().OfType<TextBox>().ToList();
        Assert.Same(boxes[0], Focused(window));

        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Same(open, Focused(window));
    }

    [AvaloniaFact]
    public void A_body_with_nothing_to_focus_puts_the_focus_on_the_default_button()
    {
        var (host, window, page) = Mount(new Page { Shape = d => d with { SecondaryButtonText = "Keep", DefaultButton = ContentDialogButton.Secondary } });
        Open(host, page);
        Assert.Same(Only(window).SecondaryButton, Focused(window));
    }

    [AvaloniaFact]
    public void A_dialog_with_nothing_to_focus_takes_the_keys_itself()
    {
        var closed = new List<ContentDialogResult>();
        var host = new TestHost(() => VStack(Button("Page", () => { }),
            ContentDialog("Busy", TextBlock("Working..."), "") with { IsOpen = true, OnClosed = closed.Add }));
        var window = Show(host);
        var dialog = Only(window);
        Assert.False(dialog.PrimaryButton.IsVisible);
        Assert.Same(dialog.Overlay, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.True(Focused(window) is Visual v && (ReferenceEquals(v, dialog.Overlay) || dialog.Overlay.IsVisualAncestorOf(v)),
            $"Tab left the dialog: {Focused(window)}");
        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal([ContentDialogResult.None], closed);
    }

    // ── The page behind ──

    [AvaloniaFact]
    public void The_page_behind_takes_no_pointer_input()
    {
        var clicks = 0;
        var page = new Page();
        var host = new TestHost(() => VStack(Button("Behind", () => clicks++), Component(page.Render)));
        var window = Show(host);
        var behind = Labelled(host.Root, "Behind");
        MouseClick(window, behind);
        Assert.Equal(1, clicks);

        Open(host, page);
        MouseClick(window, behind);
        Settle(host);
        Assert.Equal(1, clicks);
        Assert.Single(Dialogs(window)); // a click on the dimmed page doesn't close it either
    }

    [AvaloniaFact]
    public void The_page_behind_takes_no_keyboard_input_and_Tab_stays_inside_the_dialog()
    {
        var shortcuts = 0;
        var (host, window, page) = Mount(new Page { Body = VStack(TextBox("", _ => { }), CheckBox(false, _ => { }, "Remember")) });
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control), Command = new Relay(() => shortcuts++) });
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, shortcuts);

        Open(host, page);
        var dialog = Only(window);
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, shortcuts);
        for (int i = 0; i < 6; i++)
        {
            Press(window, PhysicalKey.Tab);
            Assert.True(Focused(window) is Visual v && dialog.Card.IsVisualAncestorOf(v), $"Tab {i + 1} left the dialog: {Focused(window)}");
        }
        Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.True(Focused(window) is Visual back && dialog.Card.IsVisualAncestorOf(back));
    }

    private sealed class Relay(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }

    [AvaloniaFact]
    public void While_the_focus_is_in_the_dialog_only_its_own_shortcuts_run()
    {
        // Isotope's shortcuts aren't the window's key bindings (#254): the dialog runs its own and stops the page's.
        var log = new List<string>();
        Command Shortcut(string name, Key key) => new() { Label = name, Execute = () => log.Add(name), Accelerator = new(key, KeyModifiers.Control) };
        var (host, window, page) = Mount(new Page
        {
            Body = VStack(TextBox("", _ => { }), Button(Shortcut("refresh", Key.R))),
            Extra = Button(Shortcut("save", Key.S)),
        });
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["save"], log);

        Open(host, page);
        var dialog = Only(window);
        Assert.True(Focused(window) is TextBox box && dialog.Card.IsVisualAncestorOf(box));
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Press(window, PhysicalKey.R, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["save", "refresh"], log);
    }

    [AvaloniaFact]
    public void A_page_shortcut_on_a_key_the_dialog_passes_on_doesn_t_run_behind_it()
    {
        // The dialog lets the arrow keys and Tab go on to the window's navigation; the page's shortcuts on them don't run.
        var log = new List<string>();
        var (host, window, page) = Mount(new Page
        {
            Body = TextBox("", _ => { }),
            Extra = VStack(
                Button(new Command { Label = "Up", Execute = () => log.Add("up"), Accelerator = new(Key.Up, KeyModifiers.Control) }),
                Button(new Command { Label = "Next", Execute = () => log.Add("next"), Accelerator = new(Key.Tab, KeyModifiers.Control) })),
        });
        // From the top control, where the window's directional navigation has nowhere to go and lets the key go on.
        Labelled(window, "Open").Focus();
        Press(window, PhysicalKey.ArrowUp, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["up"], log);

        Open(host, page);
        Press(window, PhysicalKey.ArrowUp, RawInputModifiers.Control);
        Press(window, PhysicalKey.Tab, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["up"], log);
    }

    [AvaloniaFact]
    public void A_dialog_s_shortcut_runs_on_a_gesture_the_window_also_binds()
    {
        // The window's binding is shadowed on the dialog; the dialog's own shortcut on that gesture runs instead.
        var log = new List<string>();
        var (host, window, page) = Mount(new Page
        {
            Body = VStack(TextBox("", _ => { }), Button(new Command { Label = "Save", Execute = () => log.Add("dialog save"), Accelerator = new(Key.S, KeyModifiers.Control) })),
        });
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control), Command = new Relay(() => log.Add("window save")) });
        Open(host, page);
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["dialog save"], log);
    }

    [AvaloniaFact]
    public void A_command_host_around_the_page_and_its_dialog_doesn_t_run_its_shortcut_while_the_dialog_is_open()
    {
        // #205: the dialog's card is on the overlay layer, not inside the host that declares it, so the focus in the
        // dialog isn't inside the host, and the page's shortcuts don't run behind the dialog.
        var log = new List<string>();
        var (host, window, page) = Mount(new Page
        {
            Body = TextBox("", _ => { }),
            Around = e => CommandHost([new Command { Label = "Save", Execute = () => log.Add("save"), Accelerator = new(Key.S, KeyModifiers.Control) }], e),
        });
        Labelled(window, "Open").Focus();
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["save"], log);

        Open(host, page);
        Assert.True(Focused(window) is TextBox box && Only(window).Card.IsVisualAncestorOf(box));
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["save"], log);
    }

    [AvaloniaFact]
    public void A_command_host_inside_the_dialog_runs_its_shortcut_over_the_page_s_and_the_dialog_s_own_keys()
    {
        // #205: a host in the dialog's body runs its shortcut while the focus is inside it, before a button's in the
        // dialog on the same key, and a host's Esc goes before the dialog's close, as a shortcut inside the dialog does.
        var log = new List<string>();
        var (host, window, page) = Mount(new Page
        {
            Body = VStack(
                CommandHost(
                    [
                        new Command { Label = "Save", Execute = () => log.Add("hosted save"), Accelerator = new(Key.S, KeyModifiers.Control) },
                        new Command { Label = "Cancel edit", Execute = () => log.Add("hosted escape"), Accelerator = new(Key.Escape, KeyModifiers.None) },
                    ],
                    TextBox("", _ => { })),
                Button(new Command { Label = "Save", Execute = () => log.Add("dialog save"), Accelerator = new(Key.S, KeyModifiers.Control) })),
            Extra = Button(new Command { Label = "Page save", Execute = () => log.Add("page save"), Accelerator = new(Key.S, KeyModifiers.Control) }),
        });
        Open(host, page);
        var dialog = Only(window);
        Assert.True(Focused(window) is TextBox box && dialog.Card.IsVisualAncestorOf(box));

        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Equal(["hosted save", "hosted escape"], log);
        Assert.Single(Dialogs(window));

        Labelled(dialog.Card, "Save").Focus();
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(["hosted save", "hosted escape", "dialog save"], log);
    }

    [AvaloniaFact]
    public void After_a_click_on_the_card_or_the_dimmed_page_Tab_goes_back_into_the_dialog()
    {
        var (host, window, page) = Mount(new Page { Body = VStack(TextBox("", _ => { }), CheckBox(false, _ => { }, "Remember")) });
        Open(host, page);
        var dialog = Only(window);
        var box = dialog.Body!.GetVisualDescendants().OfType<TextBox>().Single();
        foreach (Control clicked in new Control[] { dialog.TitleBlock, (Panel)dialog.Overlay.Child! })
        {
            if (ReferenceEquals(clicked, dialog.Overlay.Child)) window.MouseDown(new Point(5, 5), MouseButton.Left);
            else MouseClick(window, clicked);
            window.MouseUp(new Point(5, 5), MouseButton.Left);
            Assert.True(Focused(window) is Visual f && (ReferenceEquals(f, dialog.Overlay) || dialog.Overlay.IsVisualAncestorOf(f)));
            Press(window, PhysicalKey.Tab);
            Assert.True(Focused(window) is Visual v && dialog.Card.IsVisualAncestorOf(v), $"after a click on {clicked.GetType().Name}, Tab went to {Focused(window)}");
            dialog.Overlay.Focus();
        }
        Press(window, PhysicalKey.Tab);
        Assert.Same(box, Focused(window));
    }

    [AvaloniaFact]
    public void A_window_that_binds_Esc_and_Enter_doesnt_take_them_from_the_dialog()
    {
        var windowKeys = 0;
        var (host, window, page) = Mount(new Page { Body = TextBox("", _ => { }), Shape = d => d with { SecondaryButtonText = "Keep" } });
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new Relay(() => windowKeys++) });
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Enter), Command = new Relay(() => windowKeys++) });

        Open(host, page);
        Press(window, PhysicalKey.Escape);
        Settle(host);
        Open(host, page); // Enter in the body presses the default button
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Open(host, page); // Enter on a button presses that one
        Only(window).SecondaryButton.Focus();
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.Equal(["opened", "closed None", "opened", "closed Primary", "opened", "closed Secondary"], page.Log);
        Assert.Equal(0, windowKeys);
    }

    [AvaloniaFact]
    public void The_pages_menu_doesnt_open_with_Alt_and_a_focus_moved_to_the_page_comes_back()
    {
        var page = new Page { Body = TextBox("", _ => { }) };
        var host = new TestHost(() => VStack(MenuBar(Menu("File", MenuItem("Open", () => { }))), Button("Behind", () => { }), Component(page.Render)));
        var window = Show(host);
        Open(host, page);
        var dialog = Only(window);
        var menu = host.All<global::Avalonia.Controls.Menu>().Single();

        Press(window, PhysicalKey.AltLeft);
        Dispatcher.UIThread.RunJobs();
        Assert.False(menu.IsOpen);
        Assert.True(Focused(window) is Visual v && dialog.Overlay.IsVisualAncestorOf(v), $"the focus is on {Focused(window)}");

        Labelled(host.Root, "Behind").Focus();
        Assert.True(Focused(window) is Visual w && dialog.Overlay.IsVisualAncestorOf(w), $"the focus is on {Focused(window)}");
    }

    [AvaloniaFact]
    public void A_dialog_whose_placeholder_leaves_the_window_goes_with_it_and_comes_back_with_it()
    {
        var (host, window, page) = Mount();
        Open(host, page);
        var dialog = Only(window);

        window.Content = new TextBlock { Text = "elsewhere" };
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Dialogs(window));

        window.Content = host.Root;
        Settle(host);
        Assert.Same(dialog.Overlay, Assert.Single(Dialogs(window)));
        Assert.Equal(["opened"], page.Log); // OnOpened once
    }

    [AvaloniaFact]
    public void A_window_that_binds_Enter_doesnt_stop_it_toggling_a_focused_check_box()
    {
        var (host, window, page) = Mount(new Page
        {
            Body = Component(ctx =>
            {
                var (on, setOn) = ctx.UseState(false);
                return CheckBox(on, setOn, on ? "on" : "off");
            }),
        });
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Enter), Command = new Relay(() => { }) });
        Open(host, page);
        var box = Only(window).Body!.GetSelfAndVisualDescendants().OfType<CheckBox>().Single();
        Assert.Same(box, Focused(window));
        Press(window, PhysicalKey.Enter);
        Settle(host);
        Assert.True(box.IsChecked);
        Assert.Single(Dialogs(window));
    }

    [AvaloniaFact]
    public void The_arrow_keys_go_on_to_the_windows_navigation_and_other_keys_stop_at_the_dialog()
    {
        var (host, window, page) = Mount(new Page { Body = CheckBox(false, _ => { }, "Remember") });
        Open(host, page);
        var box = Only(window).Body!.GetSelfAndVisualDescendants().OfType<CheckBox>().Single();
        KeyEventArgs Raise(Key key)
        {
            var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key };
            box.RaiseEvent(args);
            return args;
        }
        Assert.False(Raise(Key.Down).Handled);
        Assert.False(Raise(Key.Right).Handled);
        Assert.True(Raise(Key.F5).Handled);
    }

    [AvaloniaFact]
    public void A_dialog_whose_owner_takes_it_out_gives_the_focus_back()
    {
        Action<bool>? setShown = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (shown, set) = ctx.UseState(false);
            setShown = set;
            return VStack(Button("Page", () => { }),
                shown ? ContentDialog("Gone soon", TextBox("", _ => { })) with { IsOpen = true } : TextBlock("(none)"));
        }));
        var window = Show(host);
        var button = Labelled(host.Root, "Page");
        button.Focus();
        setShown!(true);
        Settle(host);
        Assert.IsType<TextBox>(Focused(window));

        setShown(false);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Same(button, Focused(window));
    }

    [AvaloniaFact]
    public void The_dialog_follows_its_placeholders_flow_direction()
    {
        var host = new TestHost(() => VStack(ContentDialog("Hello", TextBlock("Welcome")) with { IsOpen = true }));
        host.Root.FlowDirection = FlowDirection.RightToLeft;
        var window = Show(host);
        Assert.Equal(FlowDirection.RightToLeft, Only(window).Overlay.FlowDirection);
    }

    [AvaloniaFact]
    public void A_dialog_opened_in_a_render_that_fails_keeps_its_body()
    {
        // #28's rollback tears down what a failed pass mounted that isn't attached under the host: the body is on the
        // overlay layer, but it is where its placeholder is.
        var cleanups = 0;
        Action<bool>? setOpen = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (open, set) = ctx.UseState(false);
            setOpen = set;
            return VStack(
                ContentDialog("Opened", Component(c =>
                {
                    c.UseEffect(() => () => cleanups++, Array.Empty<object>());
                    return TextBlock("body");
                })) with { IsOpen = open },
                // A control whose mount throws (not a render: that gives the component's fallback, #28), after the dialog.
                open ? Border(TextBlock("x").Set(_ => throw new InvalidOperationException("fails as it opens"))) : TextBlock("fine"));
        }));
        var window = Show(host);
        setOpen!(true);
        Assert.Equal("fails as it opens", Assert.Throws<InvalidOperationException>(() => host.Flush()).Message);
        Assert.Equal(0, cleanups);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(Only(window).Body);
    }

    // ── Two at once ──

    [AvaloniaFact]
    public void A_dialog_opened_from_another_is_on_top_and_modal_and_closing_it_gives_input_back()
    {
        var log = new List<string>();
        var host = new TestHost(() => Component(ctx =>
        {
            var (outer, setOuter) = ctx.UseState(true);
            return VStack(ContentDialog("Settings", Component(c =>
            {
                var (inner, setInner) = c.UseState(false);
                return VStack(
                    Button("More", () => setInner(true)),
                    ContentDialog("Advanced", TextBlock("Careful")) with
                    {
                        IsOpen = inner,
                        OnClosed = r => { log.Add("inner " + r); setInner(false); },
                    });
            })) with
            {
                IsOpen = outer,
                OnClosed = r => { log.Add("outer " + r); setOuter(false); },
            });
        }));
        var window = Show(host);
        var outerDialog = Only(window);
        var more = Labelled(outerDialog.Overlay, "More");
        Assert.Same(more, Focused(window));

        MouseClick(window, more);
        Settle(host);
        var dialogs = Dialogs(window);
        Assert.Equal(2, dialogs.Count);
        Assert.Same(outerDialog.Overlay, dialogs[0]);
        var innerDialog = dialogs[1].Placeholder.Live!;
        Assert.Equal("Advanced", innerDialog.TitleBlock.Text);
        Assert.Same(innerDialog.PrimaryButton, Focused(window));
        // The outer dialog is behind the inner one's dimmed layer: a click on its button doesn't reach it.
        MouseClick(window, more);
        Settle(host);
        Assert.Equal(2, Dialogs(window).Count);

        Press(window, PhysicalKey.Escape); // closes only the top one
        Settle(host);
        Assert.Same(outerDialog.Overlay, Assert.Single(Dialogs(window)));
        Assert.Equal(["inner None"], log);
        Assert.Same(more, Focused(window));

        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(["inner None", "outer None"], log);
    }

    [AvaloniaFact]
    public void Closing_a_dialog_with_another_open_over_it_gives_the_focus_back_to_the_page()
    {
        Action<bool>? setOuter = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (outer, set) = ctx.UseState(false);
            setOuter = set;
            return VStack(
                Button("Open", () => set(true)),
                ContentDialog("Settings", VStack(Button("More", () => { }),
                    ContentDialog("Advanced", TextBlock("Careful")) with { IsOpen = true })) with { IsOpen = outer });
        }));
        var window = Show(host);
        var open = Labelled(host.Root, "Open");
        open.Focus();
        setOuter!(true);
        Settle(host);
        Assert.Equal(2, Dialogs(window).Count);
        Assert.Same(Dialogs(window)[1].Placeholder.Live!.PrimaryButton, Focused(window));

        setOuter(false); // the app closes the one below
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Same(open, Focused(window));
    }

    [AvaloniaFact]
    public void Two_dialogs_keep_their_order_when_their_host_leaves_the_window_and_comes_back()
    {
        Action<bool>? setA = null, setB = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (a, sa) = ctx.UseState(false);
            var (b, sb) = ctx.UseState(false);
            (setA, setB) = (sa, sb);
            return VStack(
                ContentDialog("B", TextBlock("b")) with { IsOpen = b },
                ContentDialog("A", TextBlock("a")) with { IsOpen = a });
        }));
        var window = Show(host);
        setA!(true);
        Settle(host);
        setB!(true);
        Settle(host);
        Assert.Equal(["A", "B"], Dialogs(window).Select(d => d.Placeholder.Live!.TitleBlock.Text));

        window.Content = new TextBlock { Text = "elsewhere" };
        Dispatcher.UIThread.RunJobs();
        window.Content = host.Root;
        Settle(host);
        Assert.Equal(["A", "B"], Dialogs(window).Select(d => d.Placeholder.Live!.TitleBlock.Text));
    }

    [AvaloniaFact]
    public void Two_dialogs_opened_one_after_the_other_stack_with_the_later_on_top()
    {
        var host = new TestHost(() => Component(ctx =>
        {
            var (second, setSecond) = ctx.UseState(false);
            return VStack(
                ContentDialog("First", Button("Second", () => setSecond(true))) with { IsOpen = true },
                ContentDialog("Second", TextBlock("on top")) with { IsOpen = second });
        }));
        var window = Show(host);
        MouseClick(window, Labelled(Only(window).Overlay, "Second"));
        Settle(host);
        Assert.Equal(["First", "Second"], Dialogs(window).Select(d => d.Placeholder.Live!.TitleBlock.Text));
    }

    // ── The body ──

    [AvaloniaFact]
    public void The_body_keeps_its_state_and_controls_across_renders_while_open()
    {
        Action<int>? bump = null;
        var label = "a";
        var page = new Page();
        page.Shape = d => d with
        {
            Content = Component(ctx =>
            {
                var (n, setN) = ctx.UseState(0);
                bump = setN;
                return VStack(TextBlock(label + n), TextBox("", _ => { }));
            }),
        };
        var (host, window, _) = Mount(page);
        Open(host, page);
        var dialog = Only(window);
        var box = dialog.Body!.GetVisualDescendants().OfType<TextBox>().Single();
        bump!(5);
        Settle(host);
        Assert.Contains("a5", Texts(dialog.Overlay));

        label = "b"; // the page renders a new body element: the component is updated, not mounted again
        host.Render();
        Settle(host);
        Assert.Contains("b5", Texts(dialog.Overlay));
        Assert.Same(box, dialog.Body!.GetVisualDescendants().OfType<TextBox>().Single());
        Assert.Same(dialog, Only(window).Placeholder.Live);
    }

    [AvaloniaFact]
    public void A_state_change_inside_the_body_renders_under_a_memo_that_skips()
    {
        // The memo's dependency doesn't change, so only the dirty path, which goes from the body to its placeholder, brings
        // the render down to the body.
        Action<int>? bump = null;
        var host = new TestHost(() => Memo(_ => VStack(ContentDialog("Count", Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            bump = setN;
            return TextBlock("count " + n);
        })) with { IsOpen = true }), "fixed"));
        var window = Show(host);
        bump!(4);
        Settle(host);
        Assert.Contains("count 4", Texts(Only(window).Overlay));
    }

    // One element instance: the dialog's element is the same on every render of its owner, so the owner's update skips it
    // unless the dirty path, which goes from the body to its placeholder, says a component inside changed.
    private static readonly List<Action<int>> s_counters = new();
    private static readonly ContentDialogElement s_counterDialog = ContentDialog("Count", Component(ctx =>
    {
        var (n, setN) = ctx.UseState(0);
        s_counters.Add(setN);
        return TextBlock("count " + n);
    })) with { IsOpen = true };

    [AvaloniaFact]
    public void A_state_change_inside_the_body_renders_although_its_owner_skips_the_dialog()
    {
        s_counters.Clear();
        var host = new TestHost(() => Component(_ => VStack(s_counterDialog)));
        var window = Show(host);
        s_counters[^1](3);
        Settle(host);
        Assert.Contains("count 3", Texts(Only(window).Overlay));
    }

    private static readonly Context<string> s_mood = new("calm");

    [AvaloniaFact]
    public void A_body_that_reads_a_context_follows_it_under_a_memo_that_skips()
    {
        var mood = "calm";
        var host = new TestHost(() => VStack(Memo(_ => VStack(ContentDialog("Mood",
                Component(ctx => TextBlock("mood " + ctx.UseContext(s_mood)))) with { IsOpen = true }), "fixed"))
            .Provide(s_mood, mood));
        var window = Show(host);
        Assert.Contains("mood calm", Texts(Only(window).Overlay));

        mood = "busy";
        host.Render();
        Settle(host);
        Assert.Contains("mood busy", Texts(Only(window).Overlay));
    }

    [AvaloniaFact]
    public void Closing_unmounts_the_body_and_a_body_of_another_type_replaces_it()
    {
        var cleanups = new List<string>();
        Element Tracked(string name) => Component(ctx =>
        {
            ctx.UseEffect(() => () => cleanups.Add(name), Array.Empty<object>());
            return TextBlock(name);
        });
        var swapped = false;
        var page = new Page();
        page.Shape = d => d with { Content = swapped ? Button("swapped", () => { }) : VStack(Tracked("first")) };
        var (host, window, _) = Mount(page);
        Open(host, page);
        Assert.Empty(cleanups);

        swapped = true;
        host.Render();
        Settle(host);
        Assert.Equal(["first"], cleanups);
        Assert.Contains("swapped", Only(window).Body!.GetSelfAndVisualDescendants().OfType<Button>().Select(b => (string?)b.Content));

        swapped = false;
        host.Render();
        Settle(host);
        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Equal(["first", "first"], cleanups);
    }

    [AvaloniaFact]
    public void OnClosed_is_the_latest_renders()
    {
        var log = new List<string>();
        var round = 1;
        var host = new TestHost(() => VStack(ContentDialog("Route", TextBlock("x")) with
        {
            IsOpen = true,
            OnClosed = round == 1 ? _ => log.Add("stale") : _ => log.Add("current"),
        }));
        var window = Show(host);
        round = 2;
        host.Render();
        Settle(host);
        Press(window, PhysicalKey.Escape);
        Settle(host);
        Assert.Equal(["current"], log);
    }

    // ── Teardown ──

    [AvaloniaFact]
    public void Unmounting_the_owner_closes_the_dialog_without_OnClosed()
    {
        var cleanups = 0;
        var closed = 0;
        Action<bool>? setShown = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (shown, set) = ctx.UseState(true);
            setShown = set;
            return VStack(
                Button("Page", () => { }),
                shown
                    ? ContentDialog("Teardown", Component(c =>
                    {
                        c.UseEffect(() => () => cleanups++, Array.Empty<object>());
                        return Button("Drop", () => set(false));
                    })) with { IsOpen = true, OnClosed = _ => closed++ }
                    : TextBlock("(gone)"));
        }));
        var window = Show(host);
        var dialog = Only(window);
        MouseClick(window, Labelled(dialog.Overlay, "Drop"));
        Settle(host);
        Assert.Contains("(gone)", host.Texts());
        Assert.Empty(Dialogs(window));
        Assert.Equal(1, cleanups);
        Assert.Equal(0, closed);
        Assert.Null(dialog.Body);
    }

    [AvaloniaFact]
    public void Disposing_the_host_closes_the_dialog_without_OnClosed()
    {
        var closed = 0;
        var cleanups = 0;
        var host = new IsotopeHostControl(_ => VStack(ContentDialog("Bye", Component(c =>
        {
            c.UseEffect(() => () => cleanups++, Array.Empty<object>());
            return TextBlock("body");
        })) with { IsOpen = true, OnClosed = _ => closed++ }));
        _hosts.Add(host);
        var window = new Window { Width = 400, Height = 300, Content = host };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Single(Dialogs(window));

        host.Dispose();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Dialogs(window));
        Assert.Equal(1, cleanups);
        Assert.Equal(0, closed);
    }

    // ── Theme tokens ──

    private sealed class FakeColorValues : IColorValuesSource
    {
        public PlatformColorValues Values = new() { ThemeVariant = PlatformThemeVariant.Light };
        private EventHandler<PlatformColorValues>? _changed;

        public PlatformColorValues GetColorValues() => Values;

        public event EventHandler<PlatformColorValues>? ColorValuesChanged
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public void Set(ColorContrastPreference contrast)
        {
            Values = Values with { ContrastPreference = contrast };
            _changed?.Invoke(this, Values);
        }
    }

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    [AvaloniaTheory]
    // WinUI's ContentDialog resources: SolidBackgroundFillColorBase, SurfaceStrokeColorDefault, TextFillColorPrimary,
    // LayerFillColorAlt and SmokeFillColorDefault (ThemeTokens.cs); in high contrast the Window and WindowText colours.
    [InlineData("Light", false, 0xFFF3F3F3u, 0x66757575u, 0xE4000000u, 0xFFFFFFFFu, 0x4D000000u)]
    [InlineData("Dark", false, 0xFF202020u, 0x66757575u, 0xFFFFFFFFu, 0x0DFFFFFFu, 0x4D000000u)]
    [InlineData("Light", true, 0xFFFFFFFFu, 0xFF000000u, 0xFF000000u, 0xFFFFFFFFu, 0x4D000000u)]
    [InlineData("Dark", true, 0xFF000000u, 0xFFFFFFFFu, 0xFFFFFFFFu, 0xFF000000u, 0x4D000000u)]
    public void The_card_is_drawn_in_theme_tokens(string theme, bool highContrast, uint background, uint border, uint text, uint top, uint smoke)
    {
        var fake = new FakeColorValues();
        if (highContrast) fake.Set(ColorContrastPreference.High);
        var host = new IsotopeHostControl(_ => VStack(ContentDialog("Themed", TextBlock("body")) with { IsOpen = true }))
        {
            ColorValuesOverride = fake,
        };
        _hosts.Add(host);
        var window = new Window { Width = 600, Height = 400, Content = host, RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var dialog = Only(window);
        Assert.Equal(Color.FromUInt32(background), ColorOf(dialog.Card.Background));
        Assert.Equal(Color.FromUInt32(border), ColorOf(dialog.Card.BorderBrush));
        Assert.Equal(Color.FromUInt32(text), ColorOf(dialog.TitleBlock.Foreground));
        var topSection = Assert.IsType<Border>(dialog.Card.Child is Grid g ? g.Children[0] : null);
        Assert.Equal(Color.FromUInt32(top), ColorOf(topSection.Background));
        Assert.Equal(Color.FromUInt32(smoke), ColorOf(((Panel)dialog.Overlay.Child!).Background));
    }

    [AvaloniaFact]
    public void The_card_follows_a_theme_switch_and_a_contrast_switch_while_open()
    {
        var fake = new FakeColorValues();
        var host = new IsotopeHostControl(_ => VStack(ContentDialog("Themed", TextBlock("body")) with { IsOpen = true }))
        {
            ColorValuesOverride = fake,
        };
        _hosts.Add(host);
        var window = new Window { Width = 600, Height = 400, Content = host, RequestedThemeVariant = ThemeVariant.Light };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var dialog = Only(window);
        Assert.Equal(Color.FromUInt32(0xFFF3F3F3), ColorOf(dialog.Card.Background));

        window.RequestedThemeVariant = ThemeVariant.Dark;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Dark, dialog.Overlay.ActualThemeVariant);
        Assert.Equal(Color.FromUInt32(0xFF202020), ColorOf(dialog.Card.Background));

        fake.Set(ColorContrastPreference.High);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Color.FromUInt32(0xFF000000), ColorOf(dialog.Card.Background));
    }

    [AvaloniaFact]
    public void The_default_button_has_the_accent()
    {
        var (host, window, page) = Mount(new Page { Shape = d => d with { SecondaryButtonText = "Keep", DefaultButton = ContentDialogButton.Secondary } });
        Open(host, page);
        var dialog = Only(window);
        Assert.Contains("accent", dialog.SecondaryButton.Classes);
        Assert.DoesNotContain("accent", dialog.PrimaryButton.Classes);
    }

    [AvaloniaFact]
    public void The_guides_example_deletes_only_on_its_primary_button()
    {
        var deleted = 0;
        var host = new TestHost(() => Component(ctx => DialogExamples.DeleteButton(ctx, () => deleted++)));
        var window = Show(host);
        MouseClick(window, Labelled(host.Root, "Delete"));
        Settle(host);
        Press(window, PhysicalKey.Enter); // the default button: Cancel
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(0, deleted);

        MouseClick(window, Labelled(host.Root, "Delete"));
        Settle(host);
        MouseClick(window, Only(window).PrimaryButton);
        Settle(host);
        Assert.Empty(Dialogs(window));
        Assert.Equal(1, deleted);
    }

    [AvaloniaFact]
    public void The_modifiers_set_the_callbacks_and_the_buttons_enabled_state()
    {
        var d = ContentDialog("t", TextBlock("x")).Closed(_ => { }).Opened(() => { });
        Assert.NotNull(d.OnClosed);
        Assert.NotNull(d.OnOpened);
        Assert.Null(d.Closed(null).OnClosed);
        Assert.Null(d.Opened(null).OnOpened);
        Assert.False(d.IsPrimaryButtonEnabled(false).IsPrimaryButtonEnabled);
        Assert.True(d.IsPrimaryButtonEnabled(false).IsPrimaryButtonEnabled().IsPrimaryButtonEnabled);
        Assert.False(d.IsSecondaryButtonEnabled(false).IsSecondaryButtonEnabled);
    }

    [AvaloniaFact]
    public void The_factory_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => ContentDialog(null!, TextBlock("x")));
        Assert.Throws<ArgumentNullException>(() => ContentDialog("t", null!));
        Assert.Throws<ArgumentNullException>(() => ContentDialog("t", TextBlock("x"), null!));
        var d = ContentDialog("t", TextBlock("x"));
        Assert.Equal(("OK", ContentDialogButton.Primary, true, true, false), (d.PrimaryButtonText, d.DefaultButton, d.IsPrimaryButtonEnabled, d.IsSecondaryButtonEnabled, d.IsOpen));
    }
}
