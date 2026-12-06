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
        // The source map's types are compiled since #155 (Isotope.UI.Diagnostics); the host list's and the static-info
        // builder aren't. Every name is renamed, so the code is right once each is compiled.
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
        // What is left to build is only these types, under Isotope's names: the host list's and the static-info builder,
        // which Isotope doesn't compile, and the source map's, which this file uses without importing Isotope.UI.Diagnostics.
        Assert.NotEmpty(Migrate.Errors(fixedText));
        Assert.All(Migrate.Errors(fixedText).Describe(), e => Assert.Matches("'Isotope(SourceTransparent|SourceMap|HostInfo|HostKind|StaticInfoBuilder)", e));
        // Under its Reactor namespace: Isotope.UI.Diagnostics exists since #155 (before, this was ISOMIG002, a namespace
        // with no counterpart), so the qualified name is renamed, namespace and type, and the code builds.
        const string qualified = "static class D { public static bool On => Microsoft.UI.Reactor.Diagnostics.ReactorSourceMap.Enabled; }";
        var described = Migrate.Analyze(qualified).Describe();
        Assert.StartsWith("ISOMIG009: Type 'Microsoft.UI.Reactor.Diagnostics.ReactorSourceMap'", Assert.Single(described));
        var fixedQualified = Migrate.Fix(qualified);
        Assert.Contains("Isotope.UI.Diagnostics.IsotopeSourceMap.Enabled", fixedQualified);
        Assert.Empty(Migrate.Errors(fixedQualified));
    }

    [Fact]
    public void The_keyed_interface_and_the_wrapper_attributes_take_Isotope_names_and_the_code_builds()
    {
        // #167: IReactorKeyed and the wrappers generator's attributes, by short and full name, in a base list, an
        // explicit implementation, a constraint and typeof.
        const string reactor = """
            using System.Collections.Generic;
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            using static Isotope.UI.Factories;

            sealed record Fruit(string Id) : IReactorKeyed
            {
                string IReactorKeyed.Key => Id;
            }

            [GenerateReactorDescriptor(typeof(Avalonia.Controls.Slider))]
            sealed partial record MySliderElement(double Value) : Element;

            static class C
            {
                public static Element List(IReadOnlyList<Fruit> items) => LazyVStack(items, (f, i) => TextBlock(f.Id));
                public static string KeyOf<T>(T item) where T : Isotope.UI.Core.IReactorKeyed => item.Key;
                public static readonly System.Type[] Types =
                [
                    typeof(GenerateReactorDescriptorAttribute),
                    typeof(Isotope.UI.Wrappers.GenerateReactorWrapperAttribute),
                ];
            }
            """;
        Assert.Equal([
            "ISOMIG009: Type 'IReactorKeyed' is 'IIsotopeKeyed' in Isotope",
            "ISOMIG009: Type 'IReactorKeyed' is 'IIsotopeKeyed' in Isotope",
            "ISOMIG009: Type 'GenerateReactorDescriptor' is 'GenerateIsotopeDescriptor' in Isotope",
            "ISOMIG009: Type 'IReactorKeyed' is 'IIsotopeKeyed' in Isotope",
            "ISOMIG009: Type 'GenerateReactorDescriptorAttribute' is 'GenerateIsotopeDescriptorAttribute' in Isotope",
            "ISOMIG009: Type 'GenerateReactorWrapperAttribute' is 'GenerateIsotopeWrapperAttribute' in Isotope",
        ], Migrate.Analyze(reactor).Describe());
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("sealed record Fruit(string Id) : IIsotopeKeyed", fixedText);
        Assert.Contains("string IIsotopeKeyed.Key => Id;", fixedText);
        Assert.Contains("[GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Slider))]", fixedText);
        Assert.Contains("where T : Isotope.UI.Core.IIsotopeKeyed => item.Key;", fixedText);
        Assert.Contains("typeof(GenerateIsotopeDescriptorAttribute)", fixedText);
        Assert.Contains("typeof(Isotope.UI.Wrappers.GenerateIsotopeWrapperAttribute)", fixedText);
        Assert.DoesNotContain("Reactor", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void The_keyed_interface_and_the_wrapper_attributes_under_Reactor_namespaces_take_Isotope_names()
    {
        const string reactor = """
            sealed record Fruit(string Id) : Microsoft.UI.Reactor.Core.IReactorKeyed
            {
                string Microsoft.UI.Reactor.Core.IReactorKeyed.Key => Id;
            }

            [Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Avalonia.Controls.Slider))]
            sealed partial record MySliderElement(double Value) : Isotope.UI.Core.Element;
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("sealed record Fruit(string Id) : Isotope.UI.Core.IIsotopeKeyed", fixedText);
        Assert.Contains("string Isotope.UI.Core.IIsotopeKeyed.Key => Id;", fixedText);
        Assert.Contains("[Isotope.UI.Wrappers.GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Slider))]", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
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

    [Fact]
    public void Reactor_s_feature_flags_are_Isotope_s_and_a_switch_Isotope_lacks_is_reported_after_the_rename()
    {
        // #286: IsotopeFeatureFlags has only FocusRevalidation; Reactor's other switches have nothing to act on.
        const string reactor = """
            using Isotope.UI.Core;
            static class C
            {
                public static void Start()
                {
                    ReactorFeatureFlags.FocusRevalidation = true;
                    ReactorFeatureFlags.WarnLayoutFootguns = true;
                }
            }
            """;
        Assert.Equal(2, Migrate.Analyze(reactor).Describe().Count(d => d == "ISOMIG009: Type 'ReactorFeatureFlags' is 'IsotopeFeatureFlags' in Isotope"));
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("IsotopeFeatureFlags.FocusRevalidation = true;", fixedText);
        Assert.Equal(["ISOMIG013: 'IsotopeFeatureFlags' has no member 'WarnLayoutFootguns' in Isotope"],
            Migrate.Analyze(fixedText).Describe().Select(d => d.Split(" @ ")[0]));
    }
}
