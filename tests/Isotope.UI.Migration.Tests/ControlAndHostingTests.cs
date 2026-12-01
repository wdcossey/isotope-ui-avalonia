using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>ISOMIG011 to ISOMIG015: controls and members Isotope lacks, and hosting.</summary>
public class ControlAndHostingTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    [Fact]
    public void WinUI_only_and_unported_controls_are_reported_with_an_alternative()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element[] Render() =>
                [
                    TitleBar("Todos"),
                    PersonPicture(),
                    RelativePanel(TextBlock("x")),
                ];
            }
            """;
        Assert.Equal([
            "ISOMIG011: 'TitleBar' is a WinUI control with no Isotope counterpart: Avalonia's core has no TitleBar element: the window title comes from IsotopeApp.Run's title; to change it from a component (a subtitle, a count), set it on the Avalonia Window that UseWindow() returns, in an effect: var window = ctx.UseWindow(); ctx.UseEffect(() => { if (window is not null) window.Title = $\"{title} - {subtitle}\"; }, window!, title, subtitle);",
            "ISOMIG011: 'PersonPicture' is a WinUI control with no Isotope counterpart: Avalonia's core has no counterpart. Use a Border with a corner radius holding an Image or initials.",
            "ISOMIG012: 'RelativePanel' has no Isotope factory: Not in Isotope yet (Avalonia: RelativePanel).",
        ], Migrate.Analyze(reactor).Describe());
    }

    [Fact]
    public void A_control_called_through_Factories_is_reported_as_a_control()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Render() => Factories.PersonPicture();
            }
            """;
        Assert.Equal([
            "ISOMIG011: 'PersonPicture' is a WinUI control with no Isotope counterpart: Avalonia's core has no counterpart. Use a Border with a corner radius holding an Image or initials.",
        ], Migrate.Analyze(reactor).Describe());
    }

    [Fact]
    public void A_user_method_named_like_a_control_is_left_alone()
    {
        const string code = Usings + """
            static class C
            {
                static Element TitleBar(string title) => TextBlock(title);
                public static Element Render() => TitleBar("Todos");
            }
            """;
        Assert.Empty(Migrate.Analyze(code));
    }

    [Fact]
    public void Members_and_modifiers_Isotope_lacks_are_reported()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element[] Render() =>
                [
                    TextBox() with { Header = "Name" },
                    TextBlock("x").Rotation(1),
                ];
                public static object? Icons => ReactorApp.TrayIcons;
            }
            """;
        Assert.Equal([
            "ISOMIG013: 'TextBoxElement' has no member 'Header' in Isotope",
            "ISOMIG013: 'TextBlockElement' has no member 'Rotation' in Isotope",
            "ISOMIG009: Type 'ReactorApp' is 'IsotopeApp' in Isotope",
        ], Migrate.Analyze(reactor).Describe());
        // Once the type is renamed (#161), its member Isotope lacks is reported.
        Assert.Contains("ISOMIG013: 'IsotopeApp' has no member 'TrayIcons' in Isotope", Migrate.Analyze(Migrate.Fix(reactor)).Describe());
    }

    [Fact]
    public void A_member_missing_on_a_type_parameter_names_its_constraint()
    {
        const string reactor = Usings + """
            static class Modifiers
            {
                public static T Glass<T>(this T el) where T : Element => el.Rotation(1);
            }
            """;
        Assert.Equal(["ISOMIG013: 'Element' has no member 'Rotation' in Isotope"], Migrate.Analyze(reactor).Describe());
    }

    [Fact]
    public void A_window_icon_path_becomes_an_icon_factory()
    {
        const string reactor = Usings + """
            ReactorApp.Run<App>("Chat", width: 1200, height: 800, icon: WindowIcon.FromPath("Assets/chat.ico"));

            sealed class App : Component
            {
                public override Element Render() => TextBlock("Hello");
            }
            """;
        Assert.Equal([
            "ISOMIG009: Type 'ReactorApp' is 'IsotopeApp' in Isotope",
            "ISOMIG014: Isotope's window icon is a factory, called when the window opens: 'WindowIcon.FromPath(\"Assets/chat.ico\")' is '() => new Avalonia.Controls.WindowIcon(\"Assets/chat.ico\")'",
        ], Migrate.Analyze(reactor).Describe());
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("IsotopeApp.Run<App>(\"Chat\", width: 1200, height: 800, icon: () => new Avalonia.Controls.WindowIcon(\"Assets/chat.ico\"))", fixedText);
        // The icon is found after the type rename too (#161).
        Assert.Contains(Migrate.Analyze(reactor.Replace("ReactorApp.Run", "IsotopeApp.Run")), d => d.Id == "ISOMIG014");
        Assert.Empty(Migrate.Errors(fixedText));

        // A named argument to FromPath: Avalonia's constructor names it otherwise.
        var named = Migrate.Fix(reactor.Replace("FromPath(\"Assets", "FromPath(path: \"Assets"));
        Assert.Contains("icon: () => new Avalonia.Controls.WindowIcon(\"Assets/chat.ico\"))", named);
    }

    [Fact]
    public void WinUI_startup_and_multi_window_startup_are_reported()
    {
        const string reactor = Usings + """
            ReactorApp.Run(_ =>
            {
                ReactorApp.OpenWindow(new object());
            });

            class App : Microsoft.UI.Xaml.Application
            {
                protected override void OnLaunched(object args) { }
            }

            static class Other
            {
                public static void Start() => Application.Start(_ => { });
            }
            """;
        var startup = Migrate.Analyze(reactor).Where(d => d.Id == "ISOMIG015").Describe();
        // A parenthesized lambda with one parameter is the same startup, and a lambda with more arguments isn't one.
        Assert.Contains(Migrate.Analyze(Usings + "ReactorApp.Run((app) => { });"), d => d.Id == "ISOMIG015");
        Assert.DoesNotContain(Migrate.Analyze(Usings + "ReactorApp.Run(app => { }, 1);"), d => d.Id == "ISOMIG015");
        Assert.Equal([
            "ISOMIG015: ReactorApp.Run(startup) (several windows): an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop); Run opens the first window, and IsotopeApp.OpenWindow(title, root) the others",
            "ISOMIG015: ReactorApp.OpenWindow (another window): an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop); another window opens with IsotopeApp.OpenWindow(title, root), which has no WindowSpec yet",
            "ISOMIG015: WinUI Application 'App' with OnLaunched: an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop)",
            "ISOMIG015: Application.Start (WinUI startup): an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop)",
        ], startup);
        // After the type rename's fix (#161), the same startups are reported under Isotope's name, and IsotopeApp's
        // missing OpenWindow is the startup's report, not a member Isotope lacks.
        var after = Migrate.Analyze(Migrate.Fix(reactor)).Where(d => d.Id is "ISOMIG013" or "ISOMIG015").Describe();
        Assert.Equal([
            "ISOMIG015: IsotopeApp.Run(startup) (several windows): an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop); Run opens the first window, and IsotopeApp.OpenWindow(title, root) the others",
            "ISOMIG015: IsotopeApp.OpenWindow (another window): an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop); another window opens with IsotopeApp.OpenWindow(title, root), which has no WindowSpec yet",
            "ISOMIG015: WinUI Application 'App' with OnLaunched: an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop)",
            "ISOMIG015: Application.Start (WinUI startup): an Isotope app starts with IsotopeApp.Run<TRoot>(title, width, height) (Isotope.UI.Avalonia.Desktop)",
        ], after);
    }

    [Fact]
    public void One_line_startup_needs_only_the_type_renamed()
    {
        const string reactor = Usings + """
            ReactorApp.Run<App>("Hello", width: 480, height: 240);

            sealed class App : Component
            {
                public override Element Render() => TextBlock("Hello");
            }
            """;
        // #161: ReactorApp is IsotopeApp; the call itself is the same.
        Assert.Equal(["ISOMIG009: Type 'ReactorApp' is 'IsotopeApp' in Isotope"], Migrate.Analyze(reactor).Describe());
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("IsotopeApp.Run<App>(\"Hello\", width: 480, height: 240);", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }
}
