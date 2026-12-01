using Avalonia.Input;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The platform hooks' examples, for docs/guide/platform-hooks.md: each region is a snippet of the page (DocSnippetTests
/// checks they match) and PlatformHooksTests runs it in a headless window.
/// </summary>
internal static class PlatformHookExamples
{
    #region platform-adaptive
    public static Element Adaptive(RenderContext ctx)
    {
        var wide = ctx.UseBreakpoint(640);   // re-renders when the window's width crosses 640
        var dark = ctx.UseIsDarkTheme();     // the window's (and the app's) theme variant
        var (width, height) = ctx.UseWindowSize();
        var summary = TextBlock($"{width:0} x {height:0}, {(dark ? "dark" : "light")}");
        return wide
            ? HStack(8, summary, TextBlock("Details beside"))
            : VStack(8, summary, TextBlock("Details below"));
    }
    #endregion

    #region platform-closing-guard
    public static Element Editor(RenderContext ctx)
    {
        var (draft, setDraft) = ctx.UseState("");
        var (saved, setSaved) = ctx.UseState("");
        // The window doesn't close while there are unsaved changes.
        ctx.UseClosingGuard(() => draft == saved);
        return VStack(
            TextBox(draft, setDraft),
            Button(draft == saved ? "Saved" : "Save", () => setSaved(draft)));
    }
    #endregion

    #region platform-focus-form
    public static Element SignUp(RenderContext ctx)
    {
        var fields = ctx.UseFocus();                  // the same FocusManager on every render
        var (name, setName) = ctx.UseState("");
        var (email, setEmail) = ctx.UseState("");
        var (sent, setSent) = ctx.UseState(false);
        fields.SetSubmitHandler(() => setSent(true)); // Enter on the last field submits
        Element Field(string field, string text, Action<string> set) =>
            TextBox(text, set, placeholderText: field)
                .Focus(fields, field, autoFocus: field == "Name")
                .OnKeyDown((_, e) => { if (e.Key == Key.Enter) fields.FocusNext(field); });
        return VStack(8,
            Field("Name", name, setName),
            Field("Email", email, setEmail),
            TextBlock(sent ? $"Signed up {email}" : ""));
    }
    #endregion

    #region platform-focus-trap
    public static Element ConfirmDelete(RenderContext ctx)
    {
        var (open, setOpen) = ctx.UseState(false);
        var trap = ctx.UseFocusTrap(open);              // keeps the focus in the panel while it is open
        var (cancel, focusCancel) = ctx.UseElementFocus();
        ctx.UseEffect(() => { if (open) focusCancel(); }, open); // the trap doesn't move the focus in
        return VStack(8,
            Button("Delete…", () => setOpen(true)),
            Border(
                VStack(8,
                    TextBlock("Delete the file?"),
                    HStack(8,
                        Button("Cancel", () => setOpen(false)).Ref(cancel),
                        Button("Delete", () => setOpen(false)))))
                .FocusTrap(trap)
                .OnKeyDown((_, e) => { if (e.Key == Key.Escape) setOpen(false); })
                .IsVisible(open));
    }
    #endregion
}
