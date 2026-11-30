using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>The dialog (#144), for docs/guide/writing-components.md (DocSnippetTests); ContentDialogTests runs it.</summary>
internal static class DialogExamples
{
    #region content-dialog
    public static Element DeleteButton(RenderContext ctx, Action delete)
    {
        var (open, setOpen) = ctx.UseState(false);
        return VStack(
            Button("Delete", () => setOpen(true)),
            ContentDialog("Delete the file?", TextBlock("This can't be undone."), "Delete") with
            {
                IsOpen = open,
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                OnClosed = result =>
                {
                    if (result == ContentDialogResult.Primary) delete();
                    setOpen(false);
                },
            });
    }
    #endregion
}
