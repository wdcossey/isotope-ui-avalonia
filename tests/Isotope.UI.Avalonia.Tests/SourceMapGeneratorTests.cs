using Isotope.UI.Core;
using Isotope.UI.SourceMap.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Upstream's source-map generator as vendored for Isotope (#155), run through Roslyn's generator driver over a probe
/// compilation that references the library: its build gate (the IsotopeSourceMap property), what it emits for Isotope's
/// factories and root mounts and that it compiles, and its diagnostic under Isotope's ID.
/// </summary>
public sealed class SourceMapGeneratorTests
{
    private const string Probe = """
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;
        namespace Probe;
        public static class Page
        {
            public static Element Render() => VStack(TextBlock("a"), Button("b"));
        }
        """;

    // An analyzer config with the given build properties, as MSBuild writes them for CompilerVisibleProperty.
    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }

        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed record Result(IReadOnlyList<SyntaxTree> Generated, IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<Diagnostic> Errors);

    // Runs the generator over source with IsotopeSourceMap set or not (and the interceptor namespace opted in, as the
    // targets do with it); returns what it generated, its diagnostics, and the compiler's errors after generation.
    private static Result Run(string source, bool sourceMap)
    {
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat([typeof(Element).Assembly.Location, typeof(global::Avalonia.Controls.TextBox).Assembly.Location,
                typeof(global::Avalonia.AvaloniaObject).Assembly.Location])
            .Distinct()
            .Select(p => MetadataReference.CreateFromFile(p));
        var parse = new CSharpParseOptions(LanguageVersion.Preview)
            .WithFeatures([new("InterceptorsNamespaces", "Isotope.UI.Generated")]);
        var compilation = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(source, parse, path: "/_/Probe/Page.cs")],
            refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var options = new Options(sourceMap ? new() { ["build_property.IsotopeSourceMap"] = "true" } : []);
        var driver = CSharpGeneratorDriver.Create([new SourceMapInterceptorGenerator().AsSourceGenerator()], parseOptions: parse,
                optionsProvider: options)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var result = driver.GetRunResult();
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        return new Result(result.GeneratedTrees, result.Diagnostics, errors);
    }

    [Fact]
    public void Without_the_property_it_generates_nothing()
    {
        var r = Run(Probe, sourceMap: false);

        Assert.Empty(r.Generated);
        Assert.Empty(r.Diagnostics);
        Assert.Empty(r.Errors);
    }

    [Fact]
    public void With_the_property_it_intercepts_each_factory_call_and_the_result_compiles()
    {
        var r = Run(Probe, sourceMap: true);

        var tree = Assert.Single(r.Generated);
        Assert.EndsWith("IsotopeSourceMap.Interceptors.g.cs", tree.FilePath);
        var text = tree.ToString();
        Assert.Equal(3, text.Split("InterceptsLocationAttribute(1,").Length - 1);
        Assert.Contains("global::Isotope.UI.Factories.VStack(", text);
        Assert.Contains("global::Isotope.UI.Factories.TextBlock(", text);
        Assert.Contains("global::Isotope.UI.Factories.Button(", text);
        // Stamps only while the runtime flag is on, and as a copy of the factory's element.
        Assert.Contains("if (!global::Isotope.UI.Diagnostics.IsotopeSourceMap.Enabled) return __e;", text);
        Assert.Contains("return __e with", text);
        Assert.Contains("new global::Isotope.UI.Core.SourceLocation(@\"/_/Probe/Page.cs\", 6, ", text);
        Assert.Empty(r.Errors);
    }

    [Fact]
    public void A_root_mount_is_bracketed_and_compiles_against_the_library()
    {
        var r = Run("""
            using Isotope.UI;
            using static Isotope.UI.Factories;
            public static class Program
            {
                public static int Main(Avalonia.AppBuilder builder) => IsotopeApp.Run(builder, "Probe", _ => TextBlock("x"));
            }
            """, sourceMap: true);

        var mounts = Assert.Single(r.Generated, t => t.FilePath.EndsWith("IsotopeSourceMap.RootMounts.g.cs"));
        Assert.Contains("global::Isotope.UI.Diagnostics.IsotopeSourceMap.EnterRootMountSite(", mounts.ToString());
        Assert.Contains("return global::Isotope.UI.IsotopeApp.Run(", mounts.ToString());
        // Isotope doesn't compile upstream's static-info tables, so the generator writes none.
        Assert.DoesNotContain(r.Generated, t => t.FilePath.Contains("StaticInfo"));
        Assert.Empty(r.Errors);
    }

    [Fact]
    public void A_transparent_helper_it_cannot_honour_is_reported_under_Isotope_s_id()
    {
        var r = Run("""
            using Isotope.UI.Core;
            using Isotope.UI.Diagnostics;
            using static Isotope.UI.Factories;
            public static class Page
            {
                [IsotopeSourceTransparent]
                private static Element Label(string text) => TextBlock(text);
                public static Element Render() => Label("x");
            }
            """, sourceMap: true);

        var d = Assert.Single(r.Diagnostics);
        Assert.Equal("ISOTOPE_SOURCEMAP_001", d.Id);
        Assert.Equal("Isotope.SourceMap", d.Descriptor.Category);
        Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        Assert.Contains("[IsotopeSourceTransparent]", d.GetMessage());
        Assert.DoesNotContain("Reactor", d.GetMessage() + d.Descriptor.Title + d.Descriptor.Description);
    }
}
