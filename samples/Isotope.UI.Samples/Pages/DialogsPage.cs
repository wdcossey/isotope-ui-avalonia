using Avalonia.Media;
using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Samples;

/// <summary>
/// Dialogs (#144): Reactor's ContentDialog, drawn inside the window over the dimmed page. A plain dialog, a confirmation
/// with three buttons whose answer the page reads out, one whose primary button waits for a tick in its body, and one that
/// opens a second dialog over itself. Each is shown from state: a button sets it open, and OnClosed sets it closed.
/// </summary>
public static class DialogsPage
{
    public static Element Render(RenderContext ctx)
    {
        var (hello, setHello) = ctx.UseState(false);
        var (confirm, setConfirm) = ctx.UseState(false);
        var (answer, setAnswer) = ctx.UseState("none yet");
        var (terms, setTerms) = ctx.UseState(false);
        var (agreed, setAgreed) = ctx.UseState(false);
        var (accepted, setAccepted) = ctx.UseState(false);
        var (settings, setSettings) = ctx.UseState(false);

        return VStack(12,
            TextBlock("Each button opens a dialog over the page, which takes no input until it closes. Esc closes a dialog, " +
                "Enter presses its accent button.") with { TextWrapping = TextWrapping.Wrap },
            SampleApp.Row(
                Button("Say hello", () => setHello(true)),
                Button("Delete notes.txt", () => setConfirm(true)),
                Button("Accept the terms", () => { setAgreed(false); setTerms(true); }),
                Button("Settings", () => setSettings(true))),
            TextBlock($"Last answer: {answer}").AutomationId("DialogAnswer"),
            TextBlock(accepted ? "Terms: accepted" : "Terms: not accepted").AutomationId("TermsReadout"),

            ContentDialog("Hello", TextBlock("This dialog is drawn inside the window, over the dimmed page."), "OK") with
            {
                IsOpen = hello,
                OnClosed = _ => setHello(false),
            },
            ContentDialog("Delete notes.txt?", TextBlock("Deleting it can't be undone. Archive it to keep a copy.")
                with { TextWrapping = TextWrapping.Wrap }, "Delete") with
            {
                IsOpen = confirm,
                SecondaryButtonText = "Archive",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                OnClosed = result =>
                {
                    setAnswer(result switch
                    {
                        ContentDialogResult.Primary => "Delete",
                        ContentDialogResult.Secondary => "Archive",
                        _ => "Cancel",
                    });
                    setConfirm(false);
                },
            },
            // The primary button waits for the tick: the page's state, which the dialog's body sets, enables it.
            ContentDialog("Terms of use", VStack(8,
                TextBlock("Please read the terms before you accept them.") with { TextWrapping = TextWrapping.Wrap },
                CheckBox(agreed, setAgreed, "I have read the terms")), "Accept") with
            {
                IsOpen = terms,
                CloseButtonText = "Not now",
                IsPrimaryButtonEnabled = agreed,
                OnClosed = result =>
                {
                    if (result == ContentDialogResult.Primary) setAccepted(true);
                    setTerms(false);
                },
            },
            ContentDialog("Settings", Component(SettingsBody), "Done") with
            {
                IsOpen = settings,
                OnClosed = _ => setSettings(false),
            });
    }

    /// <summary>The settings dialog's body: it opens a second dialog, over the first, which stays open below it.</summary>
    public static Element SettingsBody(RenderContext ctx)
    {
        var (advanced, setAdvanced) = ctx.UseState(false);
        var (resets, setResets) = ctx.UseState(0);
        return VStack(8,
            TextBlock(resets == 0 ? "Nothing reset yet." : $"Reset {resets} times."),
            Button("Advanced...", () => setAdvanced(true)),
            ContentDialog("Advanced", TextBlock("Reset every setting? The settings dialog stays open below this one.")
                with { TextWrapping = TextWrapping.Wrap }, "Reset") with
            {
                IsOpen = advanced,
                CloseButtonText = "Back",
                OnClosed = result =>
                {
                    if (result == ContentDialogResult.Primary) setResets(resets + 1);
                    setAdvanced(false);
                },
            });
    }
}
