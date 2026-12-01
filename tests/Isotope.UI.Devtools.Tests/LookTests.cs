using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Devtools.TestApp;
using ModelContextProtocol.Protocol;
using Xunit;
using static Isotope.UI.Factories;
using static Isotope.UI.Devtools.Tests.Harness;

namespace Isotope.UI.Devtools.Tests;

/// <summary>The tools that look: windows, components, tree, screenshot, state, version.</summary>
public sealed class LookTests
{
    [AvaloniaFact]
    public async Task Windows_lists_the_open_windows_with_stable_ids()
    {
        using var h = Open(TestComponents.Root);
        var first = Ok(await h.Tools.Windows())["windows"]!.AsArray();
        var main = Assert.Single(first)!.AsObject();
        Assert.Equal("main", (string?)main["id"]);
        Assert.Equal("Devtools test", (string?)main["title"]);
        Assert.True((bool)main["isMain"]!);
        Assert.Equal("Root", (string?)main["rootComponent"]);
        Assert.Equal(600, (double)main["bounds"]!["width"]!);
        Assert.Equal(600, (double)main["bounds"]!["height"]!);

        h.OpenWindow(TestComponents.Counter, "Second", 200, 100);
        var both = Ok(await h.Tools.Windows())["windows"]!.AsArray().Select(w => (string?)w!["id"]).ToList();
        Assert.Equal(["main", "win2"], both);
    }

    [AvaloniaFact]
    public async Task Components_lists_the_mounted_components_with_their_kind_parent_and_hooks()
    {
        using var h = Open(TestComponents.Root);
        var result = Ok(await h.Tools.Components());
        Assert.Equal("Root", (string?)result["current"]);
        var components = result["components"]!.AsArray().Select(c => c!.AsObject()).ToList();
        Assert.Equal(["r:main/Root", "r:main/Root/Counter", "r:main/Root/Form", "r:main/Root/Choices", "r:main/Root/Rows"],
            components.Select(c => (string?)c["id"]));
        Assert.Equal(["root", "function", "function", "function", "function"], components.Select(c => (string?)c["kind"]));
        Assert.Null(components[0]["parentId"]);
        Assert.All(components.Skip(1), c => Assert.Equal("r:main/Root", (string?)c["parentId"]));
        Assert.Equal([0, 1, 2, 2, 0], components.Select(c => (int)c["hookCount"]!));
    }

    [AvaloniaFact]
    public async Task Class_and_memo_components_and_namesakes_get_their_own_path_segments()
    {
        using var h = Open(_ => VStack(Component<Labelled>(), Memo(TestComponents.Counter), Component(TestComponents.Counter)));
        var ids = Ok(await h.Tools.Components())["components"]!.AsArray().Select(c => ((string?)c!["id"], (string?)c["kind"])).ToList();
        Assert.Equal([("r:main/root", "root"), ("r:main/root/Labelled", "class"), ("r:main/root/Counter", "memo"), ("r:main/root/Counter[1]", "function")], ids);
        var nodes = await h.Nodes();
        Assert.Equal("Clicked 0 times", Text(nodes, "r:main/root/Counter[1]/#count"));
        Assert.Equal("a label", Text(nodes, "r:main/root/Labelled/TextBlock[0]"));
    }

    private sealed class Labelled : Component
    {
        public override Element Render() => TextBlock("a label");
    }

    [AvaloniaFact]
    public async Task Tree_gives_each_node_its_id_type_text_bounds_component_and_family()
    {
        using var h = Open(TestComponents.Root);
        var result = Ok(await h.Tools.Tree());
        Assert.Equal("isotope-tree/1", (string?)result["$schema"]);
        Assert.Equal("main", (string?)result["windowId"]);
        var nodes = result["nodes"]!.AsArray().Select(n => n!.AsObject()).ToList();
        Assert.Equal("r:main/~", (string?)nodes[0]["id"]);
        Assert.Equal("Window", (string?)nodes[0]["type"]);

        var button = Node(nodes, "r:main/Root/Counter/#increment");
        Assert.Equal("Button", (string?)button["type"]);
        Assert.Equal("Increment", (string?)button["text"]);
        Assert.Equal("increment", (string?)button["automationId"]);
        Assert.Equal("Counter", (string?)button["component"]);
        Assert.True((bool)button["isVisible"]!);
        // Post-layout bounds in the window's coordinates: right of the count's text, in the first row.
        var count = Node(nodes, "r:main/Root/Counter/#count");
        Assert.True((double)count["bounds"]!["x"]! + (double)count["bounds"]!["width"]! <= (double)button["bounds"]!["x"]!);
        Assert.Equal(0, (double)button["bounds"]!["y"]!);
        Assert.True((double)button["bounds"]!["width"]! > 20);

        // The family links agree, and template parts are nodes too (the button's presenter and its text).
        foreach (var n in nodes)
            foreach (var child in n["childIds"]?.AsArray() ?? [])
                Assert.Equal((string?)n["id"], (string?)Node(nodes, (string)child!)["parentId"]);
        var presenter = Node(nodes, (string)button["childIds"]![0]!);
        Assert.Equal("ContentPresenter", (string?)presenter["type"]);
        Assert.Equal("Counter", (string?)presenter["component"]);

        var counter = Node(nodes, "r:main/Root/Counter");
        Assert.Equal("function", (string?)counter["componentKind"]);
        Assert.Equal("Border", (string?)counter["type"]);
        Assert.Null(Node(nodes, "r:main/~")["component"]);
    }

    [AvaloniaFact]
    public async Task Tree_with_a_selector_is_that_subtree_and_full_view_adds_layout_and_state()
    {
        using var h = Open(TestComponents.Root);
        var form = await h.Nodes("r:main/Root/Form", view: "full");
        Assert.Equal("r:main/Root/Form", (string?)form[0]["id"]);
        Assert.All(form, n => Assert.Equal("Form", (string?)n["component"]));
        var agree = Node(form, "r:main/Root/Form/#agree");
        Assert.Equal(false, (bool?)agree["state"]!["isChecked"]);
        Assert.True((bool)agree["isEnabled"]!);
        Assert.True((bool)agree["isKeyboardFocusable"]!);
        Assert.Equal("Avalonia.Controls.CheckBox", (string?)agree["typeFullName"]);
        Assert.Equal("StackPanel", (string?)agree["context"]!["parentType"]);
        Assert.Equal("Vertical", (string?)agree["context"]!["stackOrientation"]);
        Assert.Equal(4, agree["layout"]!["margin"]!.AsArray().Count);

        var summary = await h.Nodes("#agree");
        Assert.Null(Node(summary, "r:main/Root/Form/#agree")["layout"]);
        Error(await h.Tools.Tree(view: "everything"), "invalid-argument");
    }

    [AvaloniaFact]
    public async Task Ids_stay_the_same_across_calls_and_renders_and_a_removed_control_is_gone()
    {
        bool shown = true;
        Action<bool>? setShown = null;
        using var h = Open(ctx =>
        {
            var (show, set) = ctx.UseState(true);
            setShown = set;
            shown = show;
            // Keyed, so the kept text and the counter keep their controls when the first text goes.
            return VStack(
                show ? TextBlock("transient").WithKey("transient") : null,
                TextBlock("kept").WithKey("kept"),
                Component(TestComponents.Counter).WithKey("counter"));
        });
        var before = await h.Nodes();
        var transient = before.Single(n => (string?)n["text"] == "transient");
        var kept = before.Single(n => (string?)n["text"] == "kept");
        Assert.Equal("r:main/root/TextBlock[0]", (string?)transient["id"]);
        Assert.Equal("r:main/root/TextBlock[1]", (string?)kept["id"]);

        Ok(await h.Tools.Click("#increment"));
        setShown!(false);
        var after = await h.Nodes();
        Assert.False(shown);
        // The kept text is the same control: its id stays, though it is now the root's first text block.
        Assert.Equal("kept", Text(after, "r:main/root/TextBlock[1]"));
        Assert.Equal("Clicked 1 times", Text(after, "r:main/root/Counter/#count"));
        Assert.DoesNotContain(after, n => (string?)n["id"] == "r:main/root/TextBlock[0]");
        var gone = Error(await h.Tools.Click("r:main/root/TextBlock[0]"), "gone");
        Assert.Equal("r:main/root/TextBlock[0]", (string?)gone["id"]);
        Error(await h.Tools.Click("r:main/root/Nothing[0]"), "unknown-selector");
    }

    [AvaloniaFact]
    public void A_control_back_in_its_window_never_shares_its_old_id_with_the_one_that_took_it()
    {
        var panel = new Avalonia.Controls.StackPanel();
        var window = new Avalonia.Controls.Window { Content = panel };
        window.Show();
        try
        {
            var registry = new NodeRegistry();
            var a = new Avalonia.Controls.TextBlock();
            panel.Children.Add(a);
            Assert.Equal("r:main/x", registry.Assign(a, "r:main/x"));
            // While a is out of the window, b takes its place and its id.
            panel.Children.Remove(a);
            var b = new Avalonia.Controls.TextBlock();
            panel.Children.Add(b);
            Assert.Equal("r:main/x", registry.Assign(b, "r:main/x"));
            // a comes back: b keeps the id, and a gets another.
            panel.Children.Add(a);
            Assert.Equal("r:main/x", registry.Assign(b, "r:main/x"));
            Assert.Equal("r:main/y", registry.Assign(a, "r:main/y"));
            Assert.Same(b, registry.Find("r:main/x"));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Screenshot_is_a_png_of_the_window_or_of_one_control()
    {
        using var h = Open(TestComponents.Root, 400, 300);
        var whole = await h.Tools.Screenshot();
        var (png, info) = Image(whole);
        Assert.Equal(400, (int)info["width"]!);
        Assert.Equal(300, (int)info["height"]!);
        Assert.Equal(400, PngWidth(png));

        var nodes = await h.Nodes();
        var bounds = Node(nodes, "r:main/Root/Counter/#increment")["bounds"]!;
        var (button, buttonInfo) = Image(await h.Tools.Screenshot("#increment"));
        Assert.Equal((int)Math.Ceiling((double)bounds["width"]!), (int)buttonInfo["width"]!);
        Assert.Equal((int)Math.Ceiling((double)bounds["height"]!), (int)buttonInfo["height"]!);
        Assert.Equal((int)buttonInfo["width"]!, PngWidth(button));
        // The button is drawn: its pixels are not all the window's white.
        Assert.True(button.Length > 200);
    }

    private static (byte[] Png, JsonObject Info) Image(CallToolResult result)
    {
        Assert.NotEqual(true, result.IsError);
        var image = Assert.IsType<ImageContentBlock>(result.Content[0]);
        Assert.Equal("image/png", image.MimeType);
        var png = image.DecodedData.ToArray();
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        return (png, Ok(result));
    }

    // A PNG's width, from its IHDR chunk.
    private static int PngWidth(byte[] png) => (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];

    [AvaloniaFact]
    public async Task State_reads_a_components_hooks_by_id_name_or_a_control_inside_it()
    {
        using var h = Open(TestComponents.Root);
        var hooks = Ok(await h.Tools.State("Counter"))["hooks"]!.AsArray();
        var count = Assert.Single(hooks)!.AsObject();
        Assert.Equal("Counter", (string?)count["component"]);
        Assert.Equal("r:main/Root/Counter", (string?)count["instanceId"]);
        Assert.Equal("useState", (string?)count["hook"]);
        Assert.Equal(0, (int)count["index"]!);
        Assert.Equal("System.Int32", (string?)count["valueType"]);
        Assert.Equal(0, (int)count["value"]!);

        Ok(await h.Tools.Click("#increment"));
        Assert.Equal(1, (int)Assert.Single(Ok(await h.Tools.State("#increment"))["hooks"]!.AsArray())!["value"]!);
        Assert.Equal(1, (int)Assert.Single(Ok(await h.Tools.State("r:main/Root/Counter"))["hooks"]!.AsArray())!["value"]!);

        var form = Ok(await h.Tools.State("Form"))["hooks"]!.AsArray();
        Assert.Equal(["", false], form.Select(x => x!["value"]!.GetValueKind() == System.Text.Json.JsonValueKind.String ? (object)(string)x["value"]! : (bool)x["value"]!));

        // Every component's, with no selector.
        var all = Ok(await h.Tools.State())["hooks"]!.AsArray();
        Assert.Equal(5, all.Count);
        Error(await h.Tools.State("r:main/~"), "not-a-component");
    }

    [Fact]
    public void Hook_values_are_shaped_as_upstreams()
    {
        Assert.Equal(3, (int)HookValues.Shape(3)!);
        Assert.Equal("Medium", (string?)HookValues.Shape(Size.Medium));
        var list = HookValues.Shape(new List<int> { 1, 2 })!.AsObject();
        Assert.Equal("collection", (string?)list["$shape"]!["kind"]);
        Assert.Equal(2, (int)list["$shape"]!["count"]!);
        var lazy = HookValues.Shape(Enumerable.Range(0, int.MaxValue).Select(i => i))!.AsObject();
        Assert.Null(lazy["$shape"]!["count"]); // never enumerated
        var record = HookValues.Shape(new Todo("water the plants", Done: false))!.AsObject();
        Assert.Equal(typeof(Todo).FullName, (string?)record["$type"]);
        Assert.Equal("String", (string?)record["$shape"]!["Title"]);
        Assert.Equal("Boolean", (string?)record["$shape"]!["Done"]);
        Assert.DoesNotContain("water", record.ToJsonString()); // shape, not values
    }

    private enum Size { Small, Medium }

    private sealed record Todo(string Title, bool Done);

    [Fact]
    public void UseDevtools_refuses_a_real_platform_put_back_after_it_and_matches_the_librarys_version()
    {
        // Without the flag, the builder is left as it was.
        var plain = AppBuilder.Configure<Application>().UsePlatformDetect();
        var name = plain.WindowingSubsystemName;
        Assert.Same(plain, DevtoolsAppBuilderExtensions.UseDevtools(plain, []));
        Assert.Equal(name, plain.WindowingSubsystemName);
        // UsePlatformDetect after UseDevtools puts a real window back: refused at set-up, before anything opens.
        var headless = AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
        DevtoolsAppBuilderExtensions.CheckPlatform(headless);
        var error = Assert.Throws<InvalidOperationException>(() => { DevtoolsAppBuilderExtensions.CheckPlatform(headless.UsePlatformDetect()); });
        Assert.Contains("after the builder's platform calls", error.Message);
        // The package and the library ship together, at one version.
        DevtoolsAppBuilderExtensions.CheckVersions();
    }

    [Fact]
    public async Task Version_names_the_build_and_the_versions()
    {
        var v = Ok(await new DevtoolsTools(new DevtoolsSession(() => [], () => null)).Version(TestContext.Current.CancellationToken));
        Assert.Equal(Environment.ProcessId, (int)v["pid"]!);
        Assert.Equal("stdio", (string?)v["transport"]);
        Assert.Equal("headless", (string?)v["platform"]);
        Assert.Equal((string?)v["isotope"], (string?)v["devtools"]);
        Assert.StartsWith("12.", (string?)v["avalonia"]);
        Assert.False(string.IsNullOrEmpty((string?)v["build"]));
    }
}
