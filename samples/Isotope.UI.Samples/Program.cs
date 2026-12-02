using Avalonia;
using Avalonia.Themes.Fluent;
using Isotope.UI;

namespace Isotope.UI.Samples;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        IsotopeApp.Run(BuildAvaloniaApp(), "Isotope samples", SampleApp.Root, args, width: SampleApp.WindowWidth, height: SampleApp.WindowHeight);

    // The app's Application, platform and theme, and the platform's services (on Windows, the accessibility preferences
    // the Theme page reads); IsotopeApp.Run adds the window and the root component.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().UseIsotopePlatformServices();
}

/// <summary>The Fluent theme gives the controls their look.</summary>
public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
}
