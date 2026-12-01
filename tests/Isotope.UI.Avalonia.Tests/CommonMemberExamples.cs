using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Reactor's common members Isotope gained in #223, for docs/guide/writing-components.md (DocSnippetTests);
/// CommonMemberTests runs it.
/// </summary>
internal static class CommonMemberExamples
{
    #region common-members
    public static Element SettingsPanel(RenderContext ctx)
    {
        var (volume, setVolume) = ctx.UseState(50.0);
        var (theme, setTheme) = ctx.UseState(0);
        var (notes, setNotes) = ctx.UseState("");
        return ScrollViewer(VStack(12,
                Slider(volume, 0, 100, setVolume).StepFrequency(5).Header("Volume"),
                ComboBox(["Light", "Dark"], theme, setTheme).Header("Theme"),
                TextBox(notes, setNotes).AcceptsReturn().TextWrapping(),
                Button("Reset", () => setVolume(50)).SubtleButton()))
            .HorizontalScrollMode(ScrollMode.Disabled);
    }
    #endregion
}
