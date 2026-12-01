using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>
/// Reactor's input-event modifiers (#172): those named after an Avalonia event are Isotope's too, and a handler that only
/// uses what both args have needs nothing; the four whose Isotope counterpart takes another handler are left for a hand fix.
/// </summary>
public class InputEventMigrationTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    [Fact]
    public void Reactor_s_gesture_and_key_preview_modifiers_need_no_change()
    {
        // #180: Reactor's shapes, kept names.
        const string reactor = Usings + """
            static class C
            {
                public static Element Card(Action<double> move, Action<double> zoom, Action<double> turn, Action swallow) => Border(TextBlock("x"))
                    .OnPan(onChanged: g => move(g.Translation.X), onEnded: _ => { }, minimumDistance: 10,
                        axis: Isotope.UI.Input.PanAxis.Horizontal, withInertia: true)
                    .OnPinch(onChanged: g => zoom(g.ScaleDelta), onEnded: _ => { })
                    .OnRotate(onChanged: g => turn(g.AngleDelta))
                    .OnPreviewKeyDown((_, e) => { swallow(); e.Handled = true; })
                    .OnPreviewKeyUp((_, _) => { });
            }
            """;
        Assert.Empty(Migrate.Analyze(reactor));
        Assert.Empty(Migrate.Errors(reactor));
    }

    [Fact]
    public void Reactor_s_input_modifiers_with_Avalonia_s_event_names_need_no_change()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Cell(Action reveal, Action flag, Action<bool> press) => Border(TextBlock("x"))
                    .OnPointerPressed((_, _) => press(true))
                    .OnPointerReleased((_, _) => press(false))
                    .OnPointerExited((_, _) => press(false))
                    .OnPointerCaptureLost((_, _) => press(false))
                    .OnTapped((_, e) => { reveal(); e.Handled = true; })
                    .OnRightTapped((_, e) => { flag(); e.Handled = true; })
                    .OnDoubleTapped((_, _) => reveal())
                    .OnKeyDown((_, e) => e.Handled = true)
                    .OnSizeChanged((_, e) => press(e.NewSize.Width > 10));
            }
            """;
        Assert.Empty(Migrate.Analyze(reactor));
        Assert.Empty(Migrate.Errors(reactor));
    }

    [Theory]
    [InlineData(".OnLongPress(_ => flag(), enableMouseEmulation: false)", "OnLongPress", "e.HoldingState == HoldingState.Started")]
    [InlineData(".OnCharacterReceived((_, e) => flag())", "OnCharacterReceived", "e.Text")]
    [InlineData(".OnPointerCanceled((_, _) => flag())", "OnPointerCanceled", "merge it with the element's own OnPointerCaptureLost")]
    [InlineData(".OnDoubleTap(() => flag())", "OnDoubleTap", ".OnDoubleTapped((_, _) => f())")]
    public void A_modifier_whose_handler_changed_shape_is_left_for_a_hand_fix(string call, string name, string noteText)
    {
        var reactor = Usings + $$"""
            static class C
            {
                public static Element Cell(Action flag) => Border(TextBlock("x")){{call}};
            }
            """;
        var diagnostics = Migrate.Analyze(reactor).Describe();
        Assert.Contains(diagnostics, d => d.StartsWith($"ISOMIG007: 'BorderElement.{name}' changed shape in Isotope:", StringComparison.Ordinal)
            && d.Contains(noteText, StringComparison.Ordinal));
        Assert.DoesNotContain(diagnostics, d => d.StartsWith("ISOMIG009", StringComparison.Ordinal) || d.StartsWith("ISOMIG013", StringComparison.Ordinal));
        // Not renamed: the Isotope modifier's handler wouldn't take the Reactor one.
        Assert.Equal(reactor, Migrate.Fix(reactor));
    }

    [Theory]
    [InlineData(".OnAccessKeyDisplayRequested((_, _) => flag())", "OnAccessKeyDisplayRequested", "Avalonia shows access keys itself")]
    public void An_input_modifier_Isotope_has_none_of_says_what_to_use(string call, string name, string noteText)
    {
        var reactor = Usings + $$"""
            static class C
            {
                public static Element Box(Action flag) => Border(TextBlock("x")){{call}};
            }
            """;
        var diagnostics = Migrate.Analyze(reactor).Describe();
        Assert.Contains(diagnostics, d => d.StartsWith($"ISOMIG010: Modifier '{name}' is gone in Isotope:", StringComparison.Ordinal)
            && d.Contains(noteText, StringComparison.Ordinal));
        Assert.DoesNotContain(diagnostics, d => d.StartsWith("ISOMIG013", StringComparison.Ordinal));
    }
}
