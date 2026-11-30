using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Diagnostics;
using Xunit;
using static Isotope.UI.Factories;
using static Isotope.UI.Devtools.Tests.Harness;

namespace Isotope.UI.Devtools.Tests;

/// <summary>
/// The source file and line of each tree node (#155), and selecting a control by them. This project is built with the
/// source-map generator in Debug (CI's build), so its own factory calls below are stamped while the flag is on; in a build
/// without it, the tests that need stamps skip.
/// </summary>
public sealed class SourceTests : IDisposable
{
    public static bool Intercepted =>
#if ISOTOPE_SOURCEMAP
        true;
#else
        false;
#endif

    private const string NeedsInterceptors = "needs the source-map generator: a build with IsotopeSourceMap (Debug, by default)";

    private readonly bool _was = IsotopeSourceMap.Enabled;

    // As UseDevtools() does for an app started with the flag.
    public SourceTests() => IsotopeSourceMap.Enabled = true;

    public void Dispose() => IsotopeSourceMap.Enabled = _was;

    private static int Line([CallerLineNumber] int line = 0) => line;

    // Panel's lines: the stack on the first, the total on the second, the row and its two buttons on the third. The row's
    // padding puts a border (PanelChrome) around its stack panel, and both carry the row's element.
    private static readonly int PanelLine = Line() + 1;
    private static Element Panel(RenderContext ctx) => VStack(
        TextBlock("total").AutomationId("total"),
        HStack(Button("Save").AutomationId("save"), Button("Cancel").AutomationId("cancel")).Padding(2));

    // An element built once and placed twice: two controls from one line, and one element instance.
    private static readonly int SharedLine = Line() + 3;
    private static Element Shared(RenderContext ctx)
    {
        var divider = TextBlock("-").AutomationId("divider");
        return VStack(divider, TextBlock("between"), divider);
    }

    private static string FileName(JsonNode? source) => Path.GetFileName(((string)source!["file"]!).Replace('\\', '/'));

    [AvaloniaFact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public async Task Tree_gives_each_control_a_factory_built_the_file_and_line_of_the_call()
    {
        using var h = Open(Panel);
        var nodes = await h.Nodes();

        var total = Node(nodes, "r:main/Panel/#total")["source"];
        Assert.Equal("SourceTests.cs", FileName(total));
        Assert.Equal(PanelLine + 1, (int)total!["line"]!);
        Assert.Equal(PanelLine + 2, (int)Node(nodes, "r:main/Panel/#save")["source"]!["line"]!);
        Assert.Equal(PanelLine, (int)Node(nodes, "r:main/Panel/StackPanel[0]")["source"]!["line"]!);
        // Only file and line, as spec 024's block.
        Assert.Equal(["file", "line"], total.AsObject().Select(p => p.Key));
        // The button's template parts and the window aren't built by a factory call: no source.
        Assert.Null(Node(nodes, "r:main/~")["source"]);
        var save = Node(nodes, "r:main/Panel/#save");
        var parts = nodes.Where(n => (string?)n["parentId"] == (string?)save["id"]).ToList();
        Assert.NotEmpty(parts);
        Assert.All(parts, p => Assert.Null(p["source"]));
    }

    [AvaloniaFact]
    public async Task Elements_built_while_the_flag_is_off_have_no_source()
    {
        IsotopeSourceMap.Enabled = false;
        using var h = Open(Panel);

        Assert.All(await h.Nodes(), n => Assert.Null(n["source"]));
    }

    [AvaloniaFact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public async Task A_source_selector_names_the_control_its_line_built()
    {
        using var h = Open(Panel);

        Assert.Equal("r:main/Panel/#total", (string?)(await h.Nodes($"{{file:'SourceTests.cs',line:{PanelLine + 1}}}"))[0]["id"]);
        Assert.Equal("r:main/Panel/#total", (string?)(await h.Nodes($"{{component:'Panel',line:{PanelLine + 1}}}"))[0]["id"]);
        Assert.Equal("r:main/Panel/#total",
            (string?)(await h.Nodes($"{{ line: {PanelLine + 1}, file: \"Isotope.UI.Devtools.Tests/SourceTests.cs\", component: 'Panel' }}"))[0]["id"]);
        // Selects for the other tools too.
        Assert.True((bool)Ok(await h.Tools.WaitFor(new WaitPredicate($"{{file:'SourceTests.cs',line:{PanelLine + 1}}}", TextEquals: "total"), 1000))["ok"]!);
    }

    [AvaloniaFact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public async Task A_line_that_built_several_controls_is_ambiguous_and_one_with_none_matches_nothing()
    {
        using var h = Open(Panel);

        // The row and its two buttons: the row once, as its outermost control (the chrome, not the stack panel inside it).
        var nodes = await h.Nodes();
        Assert.Equal(PanelLine + 2, (int)Node(nodes, "r:main/Panel/PanelChrome[0]")["source"]!["line"]!);
        Assert.Equal(PanelLine + 2, (int)Node(nodes, "r:main/Panel/StackPanel[1]")["source"]!["line"]!);
        var ambiguous = Error(await h.Tools.Tree($"{{file:'SourceTests.cs',line:{PanelLine + 2}}}"), "ambiguous-selector");
        Assert.Equal(3, (int)ambiguous["count"]!);
        Assert.Equal(["r:main/Panel/PanelChrome[0]", "r:main/Panel/#save", "r:main/Panel/#cancel"],
            ambiguous["candidates"]!.AsArray().Select(c => (string?)c));
        Error(await h.Tools.Tree($"{{file:'SourceTests.cs',line:{PanelLine - 1}}}"), "unknown-selector");
        Error(await h.Tools.Tree($"{{file:'Other.cs',line:{PanelLine + 1}}}"), "unknown-selector");
        Error(await h.Tools.Tree($"{{component:'Other',line:{PanelLine + 1}}}"), "unknown-selector");
        // An element placed twice is two controls: still ambiguous, not the first of them.
        using var shared = Open(Shared);
        Assert.Equal(2, (int)Error(await shared.Tools.Tree($"{{file:'SourceTests.cs',line:{SharedLine}}}"), "ambiguous-selector")["count"]!);
        // A file name must match whole segments.
        Error(await h.Tools.Tree($"{{file:'Tests.cs',line:{PanelLine + 1}}}"), "unknown-selector");
    }

    [Fact]
    public void A_source_selector_needs_a_line_and_a_file_or_component()
    {
        var both = Selector.Parse("{component:'Counter', file:'Pages/Counter.cs', line:12}");
        Assert.Equal(SelectorKind.Source, both.Kind);
        Assert.Equal(new SourceStep(12, "Pages/Counter.cs", "Counter"), both.Source);
        Assert.Equal(new SourceStep(3, null, "A"), Selector.Parse("{component:'A',line:3}").Source);
        foreach (var bad in new[]
        {
            "{line:12}", "{file:'a.cs'}", "{}", "{file:'a.cs',line:0}", "{file:'a.cs',line:'12'}", "{file:a.cs,line:12}",
            "{file:'a.cs',line:1,line:2}", "{file:'a.cs',line:12,}", "{file:'a.cs' line:12}", "{file:'',line:12}",
            "{column:3,file:'a.cs',line:12}", "{file:'a.cs',line:99999999999}", "{file:'a.cs',line:12",
        })
            Assert.Equal("invalid-selector", Assert.Throws<DevtoolsException>(() => Selector.Parse(bad)).Code);
    }

    [Fact]
    public void A_file_matches_the_whole_path_or_its_last_segments_with_either_separator()
    {
        var site = new SourceLocation("/src/app/Pages/Counter.cs", 12, 5);
        Assert.True(new SourceStep(12, "Counter.cs", null).Matches(site, "Counter"));
        Assert.True(new SourceStep(12, "Pages/Counter.cs", null).Matches(site, null));
        Assert.True(new SourceStep(12, "Pages\\Counter.cs", null).Matches(site, null));
        Assert.True(new SourceStep(12, "/src/app/Pages/Counter.cs", null).Matches(site, null));
        Assert.True(new SourceStep(12, "C.cs", "Counter").Matches(new SourceLocation("\\app\\C.cs", 12, 1), "Counter"));
        Assert.True(new SourceStep(12, "./pages/COUNTER.cs", null).Matches(site, null));
        Assert.False(new SourceStep(12, "ounter.cs", null).Matches(site, null));
        Assert.False(new SourceStep(13, "Counter.cs", null).Matches(site, null));
        Assert.False(new SourceStep(12, "Counter.cs", "Other").Matches(site, "Counter"));
    }
}
