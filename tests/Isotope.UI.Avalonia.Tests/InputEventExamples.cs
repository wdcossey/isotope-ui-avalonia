using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Input;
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

    #region gestures
    public static Element DraggableCard(RenderContext ctx)
    {
        var (rest, setRest) = ctx.UseState(new Point(0, 0)); // where the last pan left the card
        var (drag, setDrag) = ctx.UseState(new Point(0, 0)); // the pan in progress
        return Border(TextBlock("Drag me"))
            .Size(120, 80)
            .Background(Brushes.SteelBlue)
            .Margin(rest.X + drag.X, rest.Y + drag.Y, 0, 0)
            .OnPan(
                onChanged: g => setDrag(g.Translation),
                onEnded: g =>
                {
                    setRest(new Point(rest.X + g.Translation.X, rest.Y + g.Translation.Y));
                    setDrag(new Point(0, 0));
                });
    }
    #endregion

    #region drag-drop
    public static Element Board(RenderContext ctx)
    {
        var (todo, setTodo) = ctx.UseState<string[]>(["Write", "Test"]);
        var (done, setDone) = ctx.UseState<string[]>([]);
        return HStack(16,
            VStack(todo.Select(task => (Element)Border(TextBlock(task)).Padding(8).Background(Brushes.LightGray)
                    .OnDragStart(() => task, DragOperations.Move))
                .ToArray()).Width(120),
            VStack(done.Select(task => (Element)TextBlock(task)).ToArray()).Width(120).Height(200)
                .Background(Brushes.Transparent)
                .OnDrop<StackPanelElement, string>(task =>
                {
                    setTodo(todo.Where(t => t != task).ToArray());
                    setDone([.. done, task]);
                }));
    }
    #endregion
}
