using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>ISOMIG009 for Isotope's own type names (#161): the public types that named Reactor take Isotope's prefix.</summary>
public class TypeNameMigrationTests
{
    [Fact]
    public void Reactor_named_types_take_Isotope_names_and_the_code_builds()
    {
        const string reactor = """
            using Isotope.UI;
            using Isotope.UI.Core;
            using Isotope.UI.Core.Diagnostics;
            using Isotope.UI.Core.V1Protocol;
            using Isotope.UI.Hosting;
            using static Isotope.UI.Factories;

            static class C
            {
                public static ReactorHostControl Host() => new ReactorHostControl(_ => TextBlock("Hi"));
                public static ReactorWindow? Window;
                public static void Suppress(Avalonia.Controls.Control c) => ReactorBinding.WriteSuppressed(c, () => { });
                public static void Bind(ReactorBinding<TextBlockElement> binding) { }
                public static RenderErrorHandler? Handler => ReactorApp.DefaultRenderErrorHandler;
                public static readonly System.Type[] Types =
                [
                    typeof(ReactorDiagnostics),
                    typeof(ReactorAppDesktop),
                    typeof(Isotope.UI.Hosting.ReactorHostControl),
                    typeof(global::Isotope.UI.Core.V1Protocol.ReactorBinding<TextBlockElement>),
                ];
            }
            """;
        Assert.Equal([
            "ISOMIG009: Type 'ReactorHostControl' is 'IsotopeHostControl' in Isotope",
            "ISOMIG009: Type 'ReactorHostControl' is 'IsotopeHostControl' in Isotope",
            "ISOMIG009: Type 'ReactorWindow' is 'IsotopeWindow' in Isotope",
            "ISOMIG009: Type 'ReactorBinding' is 'IsotopeBinding' in Isotope",
            "ISOMIG009: Type 'ReactorBinding' is 'IsotopeBinding' in Isotope",
            "ISOMIG009: Type 'ReactorApp' is 'IsotopeApp' in Isotope",
            "ISOMIG009: Type 'ReactorDiagnostics' is 'IsotopeDiagnostics' in Isotope",
            "ISOMIG009: Type 'ReactorAppDesktop' is 'IsotopeAppDesktop' in Isotope",
            "ISOMIG009: Type 'ReactorHostControl' is 'IsotopeHostControl' in Isotope",
            "ISOMIG009: Type 'ReactorBinding' is 'IsotopeBinding' in Isotope",
        ], Migrate.Analyze(reactor).Describe());
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("public static IsotopeHostControl Host() => new IsotopeHostControl(_ => TextBlock(\"Hi\"));", fixedText);
        Assert.Contains("public static IsotopeWindow? Window;", fixedText);
        Assert.Contains("IsotopeBinding.WriteSuppressed(c, () => { });", fixedText);
        Assert.Contains("Bind(IsotopeBinding<TextBlockElement> binding)", fixedText);
        Assert.Contains("IsotopeApp.DefaultRenderErrorHandler", fixedText);
        Assert.Contains("typeof(IsotopeDiagnostics)", fixedText);
        Assert.Contains("typeof(IsotopeAppDesktop)", fixedText);
        Assert.Contains("typeof(Isotope.UI.Hosting.IsotopeHostControl)", fixedText);
        Assert.Contains("typeof(global::Isotope.UI.Core.V1Protocol.IsotopeBinding<TextBlockElement>)", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void Reactor_named_types_under_Reactor_namespaces_take_Isotope_names()
    {
        // The namespace and the type in one edit; a generic type keeps its type arguments.
        const string reactor = """
            using Binding = Microsoft.UI.Reactor.Core.V1Protocol.ReactorBinding<Isotope.UI.Core.TextBlockElement>;

            static class C
            {
                public static object? Handler => Microsoft.UI.Reactor.ReactorApp.DefaultRenderErrorHandler;
                public static Microsoft.UI.Reactor.Hosting.ReactorHostControl? Host;
                public static void Bind(Microsoft.UI.Reactor.Core.V1Protocol.ReactorBinding<Isotope.UI.Core.TextBlockElement> b) { }
                public static void Bind2(global::Microsoft.UI.Reactor.Core.V1Protocol.ReactorBinding<Isotope.UI.Core.ButtonElement> b) { }
                public static void Bind3(Binding b) { }
                public static void Bind4(Microsoft.UI.Reactor.Core.V1Protocol.ReactorBinding<Microsoft.UI.Reactor.Core.TextBlockElement> b) { }
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("using Binding = Isotope.UI.Core.V1Protocol.IsotopeBinding<Isotope.UI.Core.TextBlockElement>;", fixedText);
        Assert.Contains("Isotope.UI.IsotopeApp.DefaultRenderErrorHandler", fixedText);
        Assert.Contains("public static Isotope.UI.Hosting.IsotopeHostControl? Host;", fixedText);
        Assert.Contains("Bind(Isotope.UI.Core.V1Protocol.IsotopeBinding<Isotope.UI.Core.TextBlockElement> b)", fixedText);
        Assert.Contains("Bind2(global::Isotope.UI.Core.V1Protocol.IsotopeBinding<Isotope.UI.Core.ButtonElement> b)", fixedText);
        // A Reactor name inside the type arguments is its own edit, in the same pass.
        Assert.Contains("Bind4(Isotope.UI.Core.V1Protocol.IsotopeBinding<Isotope.UI.Core.TextBlockElement> b)", Migrate.FixOnce(reactor));
        Assert.Empty(Migrate.Errors(fixedText));
    }

    [Fact]
    public void Source_map_and_host_diagnostics_types_take_Isotope_names()
    {
        // Vendored but not compiled yet (#155): the names are renamed now, so the code is right once they are.
        const string reactor = """
            using Isotope.UI;

            static class C
            {
                [ReactorSourceTransparent]
                public static void Helper() { }
                public static bool On => ReactorSourceMap.Enabled;
                public static ReactorHostInfo? Info;
                public static ReactorHostKind Kind = ReactorHostKind.HostControl;
                public static void Fill(ReactorStaticInfoBuilder builder) { }
                public static System.Type Attribute = typeof(ReactorSourceTransparentAttribute);
            }
            """;
        Assert.Equal([
            "ISOMIG009: Type 'ReactorSourceTransparent' is 'IsotopeSourceTransparent' in Isotope",
            "ISOMIG009: Type 'ReactorSourceMap' is 'IsotopeSourceMap' in Isotope",
            "ISOMIG009: Type 'ReactorHostInfo' is 'IsotopeHostInfo' in Isotope",
            "ISOMIG009: Type 'ReactorHostKind' is 'IsotopeHostKind' in Isotope",
            "ISOMIG009: Type 'ReactorHostKind' is 'IsotopeHostKind' in Isotope",
            "ISOMIG009: Type 'ReactorStaticInfoBuilder' is 'IsotopeStaticInfoBuilder' in Isotope",
            "ISOMIG009: Type 'ReactorSourceTransparentAttribute' is 'IsotopeSourceTransparentAttribute' in Isotope",
        ], Migrate.Analyze(reactor).Describe());
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("[IsotopeSourceTransparent]", fixedText);
        Assert.Contains("IsotopeSourceMap.Enabled", fixedText);
        Assert.Contains("public static IsotopeHostInfo? Info;", fixedText);
        Assert.Contains("public static IsotopeHostKind Kind = IsotopeHostKind.HostControl;", fixedText);
        Assert.Contains("Fill(IsotopeStaticInfoBuilder builder)", fixedText);
        Assert.Contains("typeof(IsotopeSourceTransparentAttribute)", fixedText);
        Assert.DoesNotContain("Reactor", fixedText);
        // What is left to build is only these types, under Isotope's names, until #155 compiles them.
        Assert.NotEmpty(Migrate.Errors(fixedText));
        Assert.All(Migrate.Errors(fixedText).Describe(), e => Assert.Matches("'Isotope(SourceTransparent|SourceMap|HostInfo|HostKind|StaticInfoBuilder)", e));
        // Under its Reactor namespace, the source map's is a namespace Isotope doesn't have yet: reported, not renamed.
        Assert.Equal(["ISOMIG002: 'Microsoft.UI.Reactor.Diagnostics' has no Isotope counterpart ('Isotope.UI.Diagnostics' doesn't exist)"],
            Migrate.Analyze("static class D { public static bool On => Microsoft.UI.Reactor.Diagnostics.ReactorSourceMap.Enabled; }").Describe());
    }

    [Fact]
    public void A_project_s_own_type_with_a_Reactor_name_is_left_alone()
    {
        const string code = """
            using Isotope.UI;

            sealed class ReactorApp
            {
                public static int Count => 0;
            }

            static class C
            {
                public static int N => ReactorApp.Count;
                public static ReactorBinding<int>? Binding;
            }

            sealed class ReactorBinding<T> { }
            """;
        Assert.Empty(Migrate.Analyze(code));
    }
}
