using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Input;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Pointer and key input (#172, #180, #188): a cell that reacts to press, tap, double tap and right tap, a message box
/// that sends on Enter, a card dragged by a pan gesture, and tasks dragged from one column to another.
/// </summary>
public static class PointerPage
{
    public static Element Render(RenderContext ctx) =>
        VStack(12,
            TextBlock("Press, click, double-click or right-click the cell; drag the card; drag a task to Done."),
            SampleApp.Row(Component(Cell), Component(Composer)),
            Component(Board),
            Component(DraggableCard))
            .Margin(12);

    public static Element Cell(RenderContext ctx)
    {
        var (pressed, setPressed) = ctx.UseState(false);
        var (last, setLast) = ctx.UseState("nothing yet");
        return HStack(8,
            Border(TextBlock(pressed ? "down" : "cell"))
                .Size(64, 64)
                .Background(pressed ? Brushes.LightGray : Brushes.Silver)
                .OnPointerPressed((_, _) => setPressed(true))
                .OnPointerReleased((_, _) => setPressed(false))
                .OnPointerExited((_, _) => setPressed(false))
                .OnTapped((_, e) => setLast(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+tapped" : "Tapped"))
                .OnDoubleTapped((_, _) => setLast("Double-tapped"))
                .OnRightTapped((_, e) =>
                {
                    setLast("Right-tapped");
                    e.Handled = true;
                }),
            TextBlock("Cell: " + last));
    }

    public static Element Composer(RenderContext ctx)
    {
        var (draft, setDraft) = ctx.UseState("");
        var (sent, setSent) = ctx.UseState<string[]>([]);
        return VStack(4,
            TextBox(draft, setDraft, placeholderText: "Message, then Enter")
                .Width(220)
                .OnKeyDown((sender, e) =>
                {
                    // The box's own text: a key typed just before Enter may not have rendered into draft yet.
                    var text = ((global::Avalonia.Controls.TextBox)sender).Text ?? "";
                    if (e.Key != Key.Enter || text.Length == 0) return;
                    setSent([.. sent, text]);
                    setDraft("");
                    e.Handled = true;
                }),
            TextBlock(sent.Length == 0 ? "Nothing sent" : "Sent: " + string.Join(", ", sent)));
    }

    public static readonly string[] Tasks = ["Write", "Test", "Ship"];

    public static Element Board(RenderContext ctx)
    {
        var (todo, setTodo) = ctx.UseState(Tasks);
        var (done, setDone) = ctx.UseState<string[]>([]);
        Element Column(string title, Element body) =>
            VStack(4, TextBlock(title).SemiBold(), body).Width(160);
        return HStack(16,
            Column("To do", VStack(4, todo.Select(task => (Element)Border(TextBlock(task)).Padding(8)
                    .Background(Brushes.LightGray)
                    .OnDragStart(() => task, DragOperations.Move)
                    .WithKey(task))
                .ToArray())),
            Column("Done", VStack(4, done.Select(task => (Element)TextBlock(task).WithKey(task)).ToArray())
                .Height(110)
                .Background(Brushes.Honeydew)
                .OnDrop<StackPanelElement, string>(task =>
                {
                    setTodo(todo.Where(t => t != task).ToArray());
                    setDone([.. done.Where(t => t != task), task]);
                })),
            Button("Reset", () =>
            {
                setTodo(Tasks);
                setDone([]);
            }));
    }

    public static Element DraggableCard(RenderContext ctx)
    {
        var (rest, setRest) = ctx.UseState(new Point(0, 0)); // where the last pan left the card
        var (drag, setDrag) = ctx.UseState(new Point(0, 0)); // the pan in progress
        // Kept to the right of and below where it starts; "Put the card back" brings it home from wherever it went.
        static Point Clamp(Point p) => new(Math.Max(p.X, 0), Math.Max(p.Y, 0));
        var at = Clamp(new Point(rest.X + drag.X, rest.Y + drag.Y));
        return VStack(4,
            SampleApp.Row(
                TextBlock($"Card at {at.X:0}, {at.Y:0}"),
                Button("Put the card back", () =>
                {
                    setRest(new Point(0, 0));
                    setDrag(new Point(0, 0));
                })),
            Border(TextBlock("Drag me").Foreground(Brushes.White))
                .Size(120, 60)
                .Background(Brushes.SteelBlue)
                .Margin(at.X, at.Y, 0, 0)
                .OnPan(
                    onChanged: g => setDrag(g.Translation),
                    onEnded: g =>
                    {
                        setRest(Clamp(new Point(rest.X + g.Translation.X, rest.Y + g.Translation.Y)));
                        setDrag(new Point(0, 0));
                    },
                    // The pointer was taken away mid-pan (another window took it): the card goes back to where it was.
                    onCancelled: _ => setDrag(new Point(0, 0))));
    }
}
