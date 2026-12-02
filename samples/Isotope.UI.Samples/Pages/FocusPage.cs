using Avalonia.Input;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Isotope.UI.Input;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Focus and scoped shortcuts (#205, #230): a form whose fields take the focus by name (Enter moves to the next, and on
/// the last one submits), a panel that keeps the focus in while it is open, and F5 refreshing only the pane that holds
/// the focus.
/// </summary>
public static class FocusPage
{
    public static Element Render(RenderContext ctx) =>
        VStack(16,
            TextBlock("Enter moves to the next field. While the delete panel is open, Tab stays inside it."),
            Component(SignUp),
            Component(ConfirmDelete),
            Component(Panes))
            .Margin(12);

    public static Element SignUp(RenderContext ctx)
    {
        var fields = ctx.UseFocus();
        var (name, setName) = ctx.UseState("");
        var (email, setEmail) = ctx.UseState("");
        var (sent, setSent) = ctx.UseState("");
        fields.SetSubmitHandler(() => setSent($"Signed up {name} <{email}>")); // Enter on the last field
        Element Field(string field, string text, Action<string> set) =>
            TextBox(text, set, placeholderText: field)
                .Width(240)
                .Focus(fields, field)
                .OnKeyDown((_, e) => { if (e.Key == Key.Enter) fields.FocusNext(field); });
        return VStack(8,
            HStack(8,
                Field("Name", name, setName),
                Button("Focus the name", () => fields.FocusField("Name"))),
            Field("Email", email, setEmail),
            TextBlock(sent.Length == 0 ? "Not signed up yet" : sent));
    }

    public static Element ConfirmDelete(RenderContext ctx)
    {
        var (open, setOpen) = ctx.UseState(false);
        var (answer, setAnswer) = ctx.UseState("nothing");
        var trap = ctx.UseFocusTrap(open);
        var (cancel, focusCancel) = ctx.UseElementFocus();
        var (opener, focusOpener) = ctx.UseElementFocus();
        var wasOpen = ctx.UseRef(false);
        ctx.UseEffect(() =>
        {
            // The trap doesn't move the focus in, nor back out: in to Cancel on opening, back to Delete… on closing.
            if (open) focusCancel();
            else if (wasOpen.Current) focusOpener();
            wasOpen.Current = open;
        }, open);
        void Close(string what)
        {
            setOpen(false);
            setAnswer(what);
        }
        return VStack(8,
            HStack(8, Button("Delete…", () => setOpen(true)).Ref(opener), TextBlock("Answer: " + answer)),
            Border(
                VStack(8,
                    TextBlock("Delete the file?"),
                    HStack(8,
                        Button("Cancel", () => Close("cancelled")).Ref(cancel),
                        Button("Delete", () => Close("deleted")))))
                .Padding(12)
                .Background(Theme.CardBackground)
                .FocusTrap(trap)
                .OnKeyDown((_, e) => { if (e.Key == Key.Escape) Close("escaped"); })
                .IsVisible(open));
    }

    public static Element Panes(RenderContext ctx)
    {
        var (refreshed, setRefreshed) = ctx.UseState("nothing");
        Command Refresh(string pane) =>
            new() { Label = "Refresh", Execute = () => setRefreshed(pane), Accelerator = new(Key.F5, KeyModifiers.None) };
        return VStack(8,
            TextBlock("F5 refreshes the pane whose box has the focus:"),
            HStack(8,
                CommandHost([Refresh("mail")], TextBox(placeholderText: "Search mail").Width(180)),
                CommandHost([Refresh("calendar")], TextBox(placeholderText: "Search events").Width(180))),
            TextBlock("Refreshed: " + refreshed));
    }
}
