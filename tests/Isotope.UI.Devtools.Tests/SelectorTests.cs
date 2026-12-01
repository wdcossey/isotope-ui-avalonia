using Avalonia.Headless.XUnit;
using Isotope.UI.Devtools.TestApp;
using Xunit;
using static Isotope.UI.Factories;
using static Isotope.UI.Devtools.Tests.Harness;

namespace Isotope.UI.Devtools.Tests;

/// <summary>Selectors (upstream's grammar, Avalonia's names) and window addressing.</summary>
public sealed class SelectorTests
{
    [Fact]
    public void Each_form_parses_to_its_kind()
    {
        Assert.Equal(SelectorKind.NodeId, Selector.Parse(" r:main/Counter/#increment ").Kind);
        Assert.Equal("increment", Selector.Parse("#increment").AutomationId);
        Assert.Equal("Save", Selector.Parse("[name='Save']").Name);
        Assert.Equal("It's", Selector.Parse("[name=\"It's\"]").Name);
        var path = Selector.Parse("StackPanel > Button[2]").TypePath!;
        Assert.Equal([new TypeStep("StackPanel", null), new TypeStep("Button", 2)], path);
        Assert.Equal(new SourceStep(1, null, "A"), Selector.Parse("{component:'A',line:1}").Source);
        foreach (var bad in new[] { "", "  ", "#", "Button[x]", "Stack Panel", "{component:'A'}", "Button[99999999999]" })
            Assert.Equal("invalid-selector", Assert.Throws<DevtoolsException>(() => Selector.Parse(bad)).Code);
        Assert.Equal("main", Selector.WindowOf("r:main/Counter"));
        Assert.Equal("win2", Selector.WindowOf("r:win2/~"));
        Assert.Null(Selector.WindowOf("r:" + "/x")); // no window before the slash
    }

    [AvaloniaFact]
    public async Task Type_paths_index_matches_in_document_order_and_several_matches_are_ambiguous()
    {
        using var h = Open(TestComponents.Root);
        Assert.Contains(await h.Nodes("ListBoxItem[1]"), n => (string?)n["text"] == "Pears");
        Assert.Contains(await h.Nodes("ListBox > ListBoxItem[1]"), n => (string?)n["text"] == "Pears");
        Assert.DoesNotContain(await h.Nodes("ListBoxItem[1]"), n => (string?)n["text"] == "Apples");
        var ambiguous = Error(await h.Tools.Click("TextBlock"), "ambiguous-selector");
        Assert.True((int)ambiguous["count"]! > 10);
        Assert.Equal(10, ambiguous["candidates"]!.AsArray().Count);
        Assert.All(ambiguous["candidates"]!.AsArray(), c => Assert.StartsWith("r:main/", (string?)c));
        Error(await h.Tools.Click("ListBoxItem[3]"), "unknown-selector");
        Error(await h.Tools.Click("Button > ListBoxItem"), "unknown-selector");
    }

    [AvaloniaFact]
    public async Task A_name_matches_the_automation_name_or_the_text_and_claims_its_subtree()
    {
        using var h = Open(_ => VStack(
            Button("Save", () => { }).AutomationId("save"),
            TextBlock("Status").AutomationName("Save state")));
        // The button's text block says "Save" too, but the button claims it: one match.
        Assert.Equal("r:main/root/#save", (string?)(await h.Nodes("[name='Save']"))[0]["id"]);
        Assert.Equal("Status", (string?)(await h.Nodes("[name='Save state']"))[0]["text"]);
    }

    [AvaloniaFact]
    public async Task A_headered_controls_string_header_is_its_text_and_a_name_matches_the_item_not_its_presenter()
    {
        var chosen = "";
        using var h = Open(_ => VStack(
            MenuBar(Menu("Game", MenuItem("Beginner", () => chosen = "Beginner"), MenuItem("Expert", () => chosen = "Expert")),
                Menu("Help", MenuItem("About"))),
            TabControl(TabItem("Board", TextBlock("cells")), TabItem("Scores", TextBlock("table"))),
            Expander("Options", TextBlock("inside"), isExpanded: true)));
        var nodes = await h.Nodes();
        // Each menu item, tab and expander carries its header as its text, as a button carries its content (#175).
        Assert.Equal(["Game", "Help"], nodes.Where(n => (string?)n["type"] == "MenuItem").Select(n => (string?)n["text"]));
        Assert.Equal(["Board", "Scores"], nodes.Where(n => (string?)n["type"] == "TabItem").Select(n => (string?)n["text"]));
        Assert.Equal(["Options"], nodes.Where(n => (string?)n["type"] == "Expander").Select(n => (string?)n["text"]));
        // A name is the item, which claims the presenter and text block inside it that show the same text: one match (a
        // tree with a selector is that one match's subtree; several would be an error).
        foreach (var (name, type) in new[] { ("Game", "MenuItem"), ("Help", "MenuItem"), ("Scores", "TabItem"), ("Options", "Expander") })
            Assert.Equal(type, (string?)(await h.Nodes($"[name='{name}']"))[0]["type"]);

        // A submenu's items, once it opens, are matched the same way.
        Ok(await h.Tools.Click("[name='Game']"));
        var expert = (await h.Nodes("[name='Expert']"))[0];
        Assert.Equal(("MenuItem", "Expert"), ((string?)expert["type"], (string?)expert["text"]));
        Ok(await h.Tools.Click("[name='Expert']"));
        Assert.Equal("Expert", chosen);
    }

    [AvaloniaFact]
    public async Task With_several_windows_a_window_is_needed_and_an_id_names_its_own()
    {
        using var h = Open(TestComponents.Root);
        h.OpenWindow(TestComponents.Counter, "Second", 300, 100);
        Assert.Equal(["main", "win2"], Error(await h.Tools.Click("#increment"), "window-required")["activeIds"]!.AsArray().Select(i => (string?)i));
        Ok(await h.Tools.Click("#increment", window: "win2"));
        Assert.Equal("Clicked 1 times", Text(await h.Nodes(window: "win2"), "r:win2/Counter/#count"));
        Assert.Equal("Clicked 0 times", Text(await h.Nodes(window: "main"), "r:main/Root/Counter/#count"));
        // An id carries its window: no 'window' needed, and a different one is a mismatch.
        Ok(await h.Tools.Click("r:main/Root/Counter/#increment"));
        Error(await h.Tools.Click("r:main/Root/Counter/#increment", window: "win2"), "window-mismatch");
        Error(await h.Tools.Tree(window: "win9"), "unknown-window");
    }
}
