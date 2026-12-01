using Avalonia.Input;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The input-event modifiers (#172), for docs/guide/writing-components.md (DocSnippetTests); InputEventTests runs them.
/// </summary>
internal static class InputEventExamples
{
    #region input-events
    public static Element Cell(RenderContext ctx)
    {
        var (pressed, setPressed) = ctx.UseState(false);
        var (flagged, setFlagged) = ctx.UseState(false);
        var (opened, setOpened) = ctx.UseState("");
        return Border(TextBlock(flagged ? "F" : opened))
            .Size(40, 40)
            .Background(pressed ? Brushes.LightGray : Brushes.Gray)
            .OnPointerPressed((_, _) => setPressed(true))
            .OnPointerReleased((_, _) => setPressed(false))
            .OnPointerExited((_, _) => setPressed(false))
            .OnTapped((_, e) => setOpened(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "all" : "one"))
            .OnRightTapped((_, e) =>
            {
                setFlagged(!flagged); // the latest render's handler, so the latest flagged
                e.Handled = true;
            });
    }
    #endregion

    #region key-events
    public static Element Composer(RenderContext ctx, Action<string> send)
    {
        var (draft, setDraft) = ctx.UseState("");
        return TextBox(draft, setDraft, placeholderText: "Message")
            .OnKeyDown((_, e) =>
            {
                if (e.Key != Key.Enter) return;
                send(draft);
                setDraft("");
                e.Handled = true;
            });
    }
    #endregion
}
