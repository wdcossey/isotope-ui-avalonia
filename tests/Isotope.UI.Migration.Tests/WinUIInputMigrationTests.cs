using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// The WinUI names a port of upstream's minesweeper sample needed by hand (#174): the keyboard's state, a pointer's
/// cancel, the line stacking, the window backdrop, and the WinUI event args a handler reads, now that Isotope's input
/// modifiers resolve (#172).
/// </summary>
public class WinUIInputMigrationTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    static string[] Analyze(string source) => Migrate.Analyze(source).Describe();

    [Fact]
    public void The_keyboard_s_state_is_read_from_the_event_s_args()
    {
        const string reactor = Usings + """
            using Microsoft.UI.Input;
            using Windows.System;
            using Windows.UI.Core;
            static class C
            {
                public static bool Shift() =>
                    (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) & CoreVirtualKeyStates.Down) == CoreVirtualKeyStates.Down;
            }
            """;
        var described = Analyze(reactor);
        Assert.Contains(described, d => d.StartsWith("ISOMIG005: 'Microsoft.UI.Input.InputKeyboardSource' has no Avalonia counterpart: Avalonia has no query of the keyboard's state", StringComparison.Ordinal)
            && d.Contains("e.KeyModifiers.HasFlag(KeyModifiers.Shift)", StringComparison.Ordinal));
        Assert.Equal(2, described.Count(d => d.StartsWith("ISOMIG005: 'Windows.UI.Core.CoreVirtualKeyStates' has no Avalonia counterpart: Avalonia has no query", StringComparison.Ordinal)));
        // The key it asks about is reported too (#217), and its note says what a "held" check reads.
        Assert.Contains(described, d => d.StartsWith("ISOMIG005: 'VirtualKey.Shift' has no Avalonia counterpart", StringComparison.Ordinal)
            && d.Contains("for whether Shift is held (as GetKeyStateForCurrentThread asked), read e.KeyModifiers.HasFlag(KeyModifiers.Shift)", StringComparison.Ordinal));
        Assert.Equal(4, described.Count(d => d.StartsWith("ISOMIG005", StringComparison.Ordinal)));
    }

    [Fact]
    public void Shift_Control_and_Menu_mean_either_side_so_they_are_reported_not_renamed_to_the_left_key()
    {
        // #217: WinUI's VirtualKey.Shift is either Shift key, and Avalonia's Key has only LeftShift and RightShift, so a
        // rename to LeftShift would miss the right-hand key. The sided keys keep their exact renames.
        const string reactor = Usings + """
            using Windows.System;
            static class C
            {
                static bool Shift(VirtualKey k) => k == VirtualKey.Shift;
                static bool Control(VirtualKey k) => k == VirtualKey.Control;
                static bool Alt(VirtualKey k) => k == VirtualKey.Menu;
                static bool Right(VirtualKey k) => k == VirtualKey.RightShift || k == VirtualKey.LeftControl;
                static bool Full(Windows.System.VirtualKey k) => k == Windows.System.VirtualKey.Shift;
            }
            """;
        var described = Analyze(reactor);
        foreach (var (winui, left, right, modifier) in new[] { ("Shift", "LeftShift", "RightShift", "Shift"), ("Control", "LeftCtrl", "RightCtrl", "Control"), ("Menu", "LeftAlt", "RightAlt", "Alt") })
            Assert.Contains(described, d => d.StartsWith($"ISOMIG005: 'VirtualKey.{winui}' has no Avalonia counterpart: WinUI's VirtualKey.{winui} is either", StringComparison.Ordinal)
                && d.Contains($"For the key pressed, test e.Key is Key.{left} or Key.{right}", StringComparison.Ordinal)
                && d.Contains($"for whether {modifier} is held", StringComparison.Ordinal)
                && d.Contains($"e.KeyModifiers.HasFlag(KeyModifiers.{modifier})", StringComparison.Ordinal));
        // Shift by its full name too (minesweeper's form): once for Shift, once for Windows.System.VirtualKey.Shift.
        Assert.Equal(2, described.Count(d => d.Contains("VirtualKey.Shift' has no Avalonia counterpart", StringComparison.Ordinal)));
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("k == Key.RightShift || k == Key.LeftCtrl", fixedText);
        Assert.DoesNotContain("Key.LeftShift", fixedText);
        Assert.DoesNotContain("Key.LeftAlt", fixedText);
        // The three are left as written, for the hand fix the report asks for (only LeftControl became LeftCtrl).
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(fixedText, @"\bKey\.LeftCtrl\b"));
        foreach (var line in new[] { "k == VirtualKey.Shift;", "k == VirtualKey.Control;", "k == VirtualKey.Menu;", "k == Windows.System.VirtualKey.Shift;" })
            Assert.Contains(line, fixedText);
    }

    [Fact]
    public void A_WinUI_control_member_Avalonia_lacks_is_reported_with_what_to_use()
    {
        const string reactor = Usings + """
            using Microsoft.UI.Xaml;
            static class C
            {
                public static Element Text() => TextBlock("x").Set(tb => tb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight);
                public static Element Cell(Action flag) => Border(TextBlock("x")).Set(b => b.PointerCanceled += (_, _) => flag());
            }
            """;
        var described = Analyze(reactor);
        Assert.Contains("ISOMIG005: 'Microsoft.UI.Xaml.Controls.TextBlock.LineStackingStrategy' has no Avalonia counterpart: Avalonia's TextBlock has no LineStackingStrategy: its LineHeight alone sets each line's height, as BlockLineHeight did.", described);
        Assert.Contains("ISOMIG005: 'Microsoft.UI.Xaml.LineStackingStrategy' has no Avalonia counterpart: Avalonia's TextBlock has no LineStackingStrategy: its LineHeight alone sets each line's height, as BlockLineHeight did.", described);
        Assert.Contains(described, d => d.StartsWith("ISOMIG005: 'Microsoft.UI.Xaml.UIElement.PointerCanceled' has no Avalonia counterpart: Avalonia has no PointerCanceled: a cancelled pointer loses its capture, so handle PointerCaptureLost", StringComparison.Ordinal));
    }

    [Fact]
    public void WinUI_event_args_members_are_renamed_or_reported_in_a_handler()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Cell(Action<object?> use) => Border(TextBlock("x"))
                    .OnPointerPressed((_, e) => { use(e.OriginalSource); use(e.Pointer.PointerDeviceType); use(e.Pointer.PointerId); })
                    .OnTapped((_, e) => use(e.PointerDeviceType))
                    .OnKeyDown((_, e) => { use(e.KeyStatus); use(e.OriginalKey); })
                    .OnPointerMoved((_, e) => use(e.GetCurrentPoint(null).PointerId))
                    .OnHolding((_, e) => use(e.PointerDeviceType));
            }
            """;
        Assert.Equal([
            "ISOMIG004: 'Microsoft.UI.Xaml.RoutedEventArgs.OriginalSource' is 'Avalonia.Interactivity.RoutedEventArgs.Source' on Avalonia",
            "ISOMIG004: 'Microsoft.UI.Xaml.Input.Pointer.PointerDeviceType' is 'Avalonia.Input.IPointer.Type' on Avalonia",
            "ISOMIG004: 'Microsoft.UI.Xaml.Input.Pointer.PointerId' is 'Avalonia.Input.IPointer.Id' on Avalonia",
            "ISOMIG005: 'Microsoft.UI.Xaml.Input.TappedRoutedEventArgs.PointerDeviceType' has no Avalonia counterpart: Avalonia's TappedEventArgs has the Pointer: use e.Pointer.Type (Avalonia.Input.PointerType).",
            "ISOMIG005: 'Microsoft.UI.Xaml.Input.KeyRoutedEventArgs.KeyStatus' has no Avalonia counterpart: Avalonia's KeyEventArgs has no KeyStatus (repeat count, scan code, menu key): use Key, PhysicalKey and KeyModifiers.",
            "ISOMIG005: 'Microsoft.UI.Xaml.Input.KeyRoutedEventArgs.OriginalKey' has no Avalonia counterpart: Avalonia's KeyEventArgs has no original key: use Key, or PhysicalKey for the key's place on the keyboard.",
            "ISOMIG005: 'Microsoft.UI.Input.PointerPoint.PointerId' has no Avalonia counterpart: Avalonia's PointerPoint has the Pointer: use Pointer.Id.",
            "ISOMIG004: 'Microsoft.UI.Xaml.Input.HoldingRoutedEventArgs.PointerDeviceType' is 'Avalonia.Input.HoldingRoutedEventArgs.PointerType' on Avalonia",
        ], Analyze(reactor));
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("use(e.Source); use(e.Pointer.Type); use(e.Pointer.Id);", fixedText);
        Assert.Contains("use(e.PointerType)", fixedText);
    }

    [Fact]
    public void A_typed_handler_s_WinUI_args_take_the_type_of_the_modifier_or_event_it_is_given_to()
    {
        // Before the Reactor names are migrated too: the modifier doesn't bind yet, so Isotope's modifier of that name says.
        const string reactor = """
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using Microsoft.UI.Xaml.Input;
            using static Microsoft.UI.Reactor.Factories;
            static class C
            {
                public static Element Cell() => Border(TextBlock("x"))
                    .OnPointerPressed((object s, PointerRoutedEventArgs e) => { })
                    .OnPointerReleased((object s, PointerRoutedEventArgs e) => { })
                    .OnPointerMoved((object s, PointerRoutedEventArgs e) => { })
                    .OnRightTapped((object s, RightTappedRoutedEventArgs e) => { })
                    .OnKeyDown((object s, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e) => { })
                    .Set(b => b.PointerWheelChanged += (object s, PointerRoutedEventArgs e) => { });
                // Nothing says which pointer event: the table's PointerEventArgs.
                static void Handler(object s, PointerRoutedEventArgs e) { }
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains(".OnPointerPressed((object s, PointerPressedEventArgs e) => { })", fixedText);
        Assert.Contains(".OnPointerReleased((object s, PointerReleasedEventArgs e) => { })", fixedText);
        Assert.Contains(".OnPointerMoved((object s, PointerEventArgs e) => { })", fixedText);
        Assert.Contains(".OnRightTapped((object s, TappedEventArgs e) => { })", fixedText);
        Assert.Contains(".OnKeyDown((object s, Avalonia.Input.KeyEventArgs e) => { })", fixedText);
        Assert.Contains("b.PointerWheelChanged += (object s, PointerWheelEventArgs e) => { }", fixedText);
        Assert.Contains("static void Handler(object s, PointerEventArgs e) { }", fixedText);
        Assert.Contains("using Avalonia.Input;", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
    }

    [Fact]
    public void Typed_handlers_elsewhere_take_their_delegate_s_args_too()
    {
        // A renamed modifier (OnPointerCanceled is OnPointerCaptureLost), a call on the modifiers' class, an anonymous
        // method, and a control subclass's own event.
        const string reactor = """
            using Microsoft.UI.Reactor;
            using Microsoft.UI.Reactor.Core;
            using Microsoft.UI.Xaml.Input;
            using static Microsoft.UI.Reactor.Factories;
            static class C
            {
                public static Element A() => Border(TextBlock("x")).OnPointerCanceled((object s, PointerRoutedEventArgs e) => { });
                public static Element B() => ElementExtensions.OnPointerPressed(Border(TextBlock("x")), (object s, PointerRoutedEventArgs e) => { });
                public static Element D() => Border(TextBlock("x")).OnPointerReleased(delegate (object s, PointerRoutedEventArgs e) { });
            }
            class Pad : Avalonia.Controls.Control
            {
                public Pad() { PointerWheelChanged += (object s, PointerRoutedEventArgs e) => { }; PointerPressed -= delegate (object s, PointerRoutedEventArgs e) { }; }
                public static Element N() => Border(TextBlock("x")).Set(b => Avalonia.Threading.Dispatcher.UIThread.Post(() => b.PointerReleased += (object s, PointerRoutedEventArgs e) => { }));
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("(object s, PointerCaptureLostEventArgs e) => { }", fixedText);
        Assert.Contains("ElementExtensions.OnPointerPressed(Border(TextBlock(\"x\")), (object s, PointerPressedEventArgs e) => { })", fixedText);
        Assert.Contains("delegate (object s, PointerReleasedEventArgs e) { }", fixedText);
        Assert.Contains("PointerWheelChanged += (object s, PointerWheelEventArgs e) => { };", fixedText);
        // An unsubscribe, and an event in a lambda nested in the .Set's.
        Assert.Contains("PointerPressed -= delegate (object s, PointerPressedEventArgs e) { };", fixedText);
        Assert.Contains("b.PointerReleased += (object s, PointerReleasedEventArgs e) => { }", fixedText);
    }

    [Fact]
    public void A_handler_on_a_control_that_never_binds_gets_its_event_s_args()
    {
        // PersonPicture is WinUI-only, so its .Set never binds: every control Isotope's Set gives has the same
        // PointerWheelChanged.
        const string reactor = Usings + """
            using Microsoft.UI.Xaml.Input;
            static class C
            {
                public static Element P() => PersonPicture().Set(b => b.PointerWheelChanged += (object s, PointerRoutedEventArgs e) => { });
            }
            """;
        Assert.Contains("ISOMIG004: 'Microsoft.UI.Xaml.Input.PointerRoutedEventArgs' is 'Avalonia.Input.PointerWheelEventArgs' on Avalonia", Analyze(reactor));
    }

    [Fact]
    public void Reactor_s_window_backdrop_is_reported_with_Avalonia_s_nearest()
    {
        const string reactor = Usings + """
            using Microsoft.UI.Xaml.Media;
            static class C
            {
                public static Element Root() => Border(TextBlock("x")).Backdrop(BackdropKind.Mica);
                public static object Mica() => new MicaBackdrop();
            }
            """;
        var described = Analyze(reactor);
        Assert.Contains(described, d => d.StartsWith("ISOMIG010: Modifier 'Backdrop' is gone in Isotope: Isotope has no window backdrop modifier (#174)", StringComparison.Ordinal)
            && d.Contains("TransparencyLevelHint", StringComparison.Ordinal) && d.Contains("UseWindow()", StringComparison.Ordinal));
        Assert.Contains(described, d => d.StartsWith("ISOMIG010: Type 'BackdropKind' is gone in Isotope: Isotope has no window backdrop modifier", StringComparison.Ordinal));
        Assert.Contains(described, d => d.StartsWith("ISOMIG005: 'Microsoft.UI.Xaml.Media.MicaBackdrop' has no Avalonia counterpart: Set the window's TransparencyLevelHint to [WindowTransparencyLevel.Mica]", StringComparison.Ordinal));
        Assert.DoesNotContain(described, d => d.StartsWith("ISOMIG013", StringComparison.Ordinal));
    }
}
