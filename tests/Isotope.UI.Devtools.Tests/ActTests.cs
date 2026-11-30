using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Isotope.UI.Devtools.TestApp;
using Xunit;
using static Isotope.UI.Factories;
using static Isotope.UI.Devtools.Tests.Harness;

namespace Isotope.UI.Devtools.Tests;

/// <summary>The tools that act, through Avalonia's own pointer and keyboard: click, type, key, focus, scroll, toggle, select, waitFor.</summary>
public sealed class ActTests
{
    [AvaloniaFact]
    public async Task Click_presses_and_releases_at_the_centre_and_the_next_tree_shows_the_render()
    {
        using var h = Open(TestComponents.Root);
        var clicked = Ok(await h.Tools.Click("#increment"));
        Assert.Equal("pointer", (string?)clicked["via"]);
        Assert.Equal("r:main/Root/Counter/#increment", (string?)clicked["id"]);
        // No pump here: the tool waited for the render pass and layout.
        Assert.Equal("Clicked 1 times", Text(await h.Nodes(), "r:main/Root/Counter/#count"));
        Ok(await h.Tools.Click("[name='Increment']"));
        Ok(await h.Tools.Click("Button"));
        Assert.Equal("Clicked 3 times", Text(await h.Nodes(), "r:main/Root/Counter/#count"));
    }

    [AvaloniaFact]
    public async Task Click_on_a_covered_hidden_or_disabled_control_is_an_error_and_clicks_nothing()
    {
        int clicks = 0;
        using var h = Open(_ => Grid([GridSize.Star()], [GridSize.Star()],
            Button("Under", () => clicks++).AutomationId("under"),
            Border(TextBlock("cover")).Background(Brushes.Gray).AutomationId("cover")));
        var obscured = Error(await h.Tools.Click("#under"), "obscured");
        // What is on top: the cover, or the text inside it.
        Assert.Contains((string?)obscured["hit"], new[] { "r:main/root/#cover", "r:main/root/TextBlock[0]" });
        Assert.Equal(0, clicks);

        using var h2 = Open(_ => VStack(Button("Off", () => clicks++).IsEnabled(false).AutomationId("off"),
            Button("Hidden", () => clicks++).IsVisible(false).AutomationId("hidden")));
        Assert.Equal("it is disabled", (string?)Error(await h2.Tools.Click("#off"), "not-interactable")["reason"]);
        Assert.Equal("it is hidden", (string?)Error(await h2.Tools.Click("#hidden"), "not-interactable")["reason"]);
        Assert.Equal(0, clicks);
        Error(await h2.Tools.Click("#nothing"), "unknown-selector");
        Error(await h2.Tools.Click("#off", button: "fourth"), "invalid-argument");
    }

    [AvaloniaFact]
    public async Task Type_types_into_a_text_box_and_clear_replaces_its_text()
    {
        using var h = Open(TestComponents.Root);
        var typed = Ok(await h.Tools.Type("#name", "Ada"));
        Assert.Equal("keyboard", (string?)typed["via"]);
        Assert.Equal("Ada", (string?)typed["text"]);
        Assert.Equal("Hello, Ada", Text(await h.Nodes(), "r:main/Root/Form/#greeting"));
        Assert.Equal("Ada Lovelace", (string?)Ok(await h.Tools.Type("#name", " Lovelace"))["text"]);
        Assert.Equal("Grace", (string?)Ok(await h.Tools.Type("#name", "Grace", clear: true))["text"]);
        Assert.Equal("", (string?)Ok(await h.Tools.Type("#name", "", clear: true))["text"]);
        Assert.Equal("Hello, ", Text(await h.Nodes(), "r:main/Root/Form/#greeting"));
        Error(await h.Tools.Type("#increment", "x"), "no-pattern");
    }

    [AvaloniaFact]
    public async Task Key_presses_a_key_on_the_focused_control_or_a_selected_one()
    {
        using var h = Open(TestComponents.Root);
        // Space on the focused check box toggles it, as a user's key press does.
        var pressed = Ok(await h.Tools.Key("Space", selector: "#agree"));
        Assert.Equal("Space", (string?)pressed["key"]);
        Assert.Equal("r:main/Root/Form/#agree", (string?)pressed["focused"]);
        Assert.Equal("Agreed", Text(await h.Nodes(), "r:main/Root/Form/#agreement"));
        // Shift+Tab moves focus back to the text box.
        var back = Ok(await h.Tools.Key("Tab", ["Shift"]));
        Assert.Equal(["Shift"], back["modifiers"]!.AsArray().Select(m => (string?)m));
        Assert.Equal("r:main/Root/Form/#name", (string?)back["focused"]);
        // Focus from key (and focus) doesn't select a text box's text, as a Tab would: Back deletes one character.
        Ok(await h.Tools.Type("#name", "Ada"));
        Ok(await h.Tools.Focus("#agree"));
        Ok(await h.Tools.Key("Back", selector: "#name"));
        Assert.Equal("Hello, Ad", Text(await h.Nodes(), "r:main/Root/Form/#greeting"));
        // A letter types its character too, as a keyboard's does.
        Ok(await h.Tools.Key("x"));
        Assert.Equal("Hello, Adx", Text(await h.Nodes(), "r:main/Root/Form/#greeting"));
        Error(await h.Tools.Key("NoSuchKey"), "unknown-key");
        Error(await h.Tools.Key("A", ["Hyper"]), "unknown-key");
    }

    [Fact]
    public void Key_names_aliases_letters_and_digits_parse()
    {
        Assert.Equal(Avalonia.Input.Key.Enter, Input.ParseKey("enter").Key);
        Assert.Equal(Avalonia.Input.Key.Escape, Input.ParseKey("Esc").Key);
        Assert.Equal(Avalonia.Input.Key.Down, Input.ParseKey("ArrowDown").Key);
        Assert.Equal((Avalonia.Input.Key.B, "b"), Input.ParseKey("b"));
        Assert.Equal(Avalonia.Input.Key.D7, Input.ParseKey("7").Key);
        Assert.Equal(Avalonia.Input.Key.F2, Input.ParseKey("F2").Key);
        Assert.Throws<DevtoolsException>(() => Input.ParseKey("42"));
        Assert.Equal(Avalonia.Input.RawInputModifiers.Control | Avalonia.Input.RawInputModifiers.Shift, Input.ParseModifiers(["ctrl", "Shift"]));
    }

    [AvaloniaFact]
    public async Task Focus_moves_keyboard_focus()
    {
        using var h = Open(TestComponents.Root);
        Assert.Equal("r:main/Root/Form/#name", (string?)Ok(await h.Tools.Focus("#name"))["id"]);
        var box = Node(await h.Nodes("#name", view: "full"), "r:main/Root/Form/#name");
        Assert.True((bool)box["isFocused"]!);
        Error(await h.Tools.Focus("#count"), "not-interactable"); // a text block takes no focus
    }

    [AvaloniaFact]
    public async Task Scroll_scrolls_by_pixels_with_the_wheel_or_brings_a_control_into_view()
    {
        using var h = Open(TestComponents.Root);
        // Row 5 is below the viewer's 120 px, clipped: a click there would land on something else.
        Error(await h.Tools.Click("[name='Row 5']"), "obscured");
        var scrolled = Ok(await h.Tools.Scroll("#rows", by: new ScrollBy(Vertical: 90)));
        Assert.Equal("wheel", (string?)scrolled["via"]);
        Assert.Equal(90, (double)scrolled["scrollOffsetPx"]!["vertical"]!);
        Assert.Null(scrolled["scrollOffsetPx"]!["horizontal"]);
        // 30 rows of 30 px with the stack's 8 px between them, less the 120 px viewport.
        const double scrollable = 30 * 30 + 29 * 8 - 120;
        Assert.Equal(scrollable, (double)scrolled["scrollableSizePx"]!["height"]!);
        Assert.Equal(Math.Round(90 / scrollable * 100, 2), (double)scrolled["scrollPercent"]!["vertical"]!);

        var into = Ok(await h.Tools.Scroll("#rows", to: "[name='Row 20']"));
        Assert.Equal("bringIntoView", (string?)into["via"]);
        Assert.True((double)into["scrollOffsetPx"]!["vertical"]! >= 20 * 38 + 30 - 120);
        Ok(await h.Tools.Click("[name='Row 20']")); // in view now

        Assert.Equal("horizontal", (string?)Error(await h.Tools.Scroll("#rows", by: new ScrollBy(Horizontal: 10)), "not-scrollable")["axis"]);
        Error(await h.Tools.Scroll("#rows"), "invalid-argument");
        Error(await h.Tools.Scroll("#increment", by: new ScrollBy(Vertical: 10)), "no-pattern");
    }

    [AvaloniaFact]
    public async Task Toggle_clicks_a_toggle_button_and_returns_its_state()
    {
        using var h = Open(TestComponents.Root);
        var on = Ok(await h.Tools.Toggle("#agree"));
        Assert.Equal("on", (string?)on["state"]);
        Assert.Equal("pointer", (string?)on["via"]);
        Assert.Equal("Agreed", Text(await h.Nodes(), "r:main/Root/Form/#agreement"));
        Assert.Equal("off", (string?)Ok(await h.Tools.Toggle("#agree"))["state"]);
        Error(await h.Tools.Toggle("#count"), "no-pattern");
    }

    [AvaloniaFact]
    public async Task Select_clicks_an_item_of_a_list_box_and_opens_a_combo_box_first()
    {
        using var h = Open(TestComponents.Root);
        var pears = Ok(await h.Tools.Select("#fruit", "[name='Pears']"));
        Assert.True((bool)pears["selected"]!);
        Assert.StartsWith("r:main/Root/Choices/ListBoxItem[", (string?)pears["id"]);
        Assert.Equal("Pears, Small", Text(await h.Nodes(), "r:main/Root/Choices/#choice"));

        var large = Ok(await h.Tools.Select("#size", "[name='Large']"));
        Assert.True((bool)large["selected"]!);
        Assert.Equal("Pears, Large", Text(await h.Nodes(), "r:main/Root/Choices/#choice"));
        Assert.Equal(false, (bool?)Node(await h.Nodes("#size", view: "full"), "r:main/Root/Choices/#size")["state"]!["isDropDownOpen"]);

        Error(await h.Tools.Select("#fruit", "[name='Large']"), "unknown-selector"); // not one of the list's items
        // A select that fails leaves the window as it was: the drop-down it opened is closed again.
        Error(await h.Tools.Select("#size", "[name='Huge']"), "unknown-selector");
        Assert.Equal(false, (bool?)Node(await h.Nodes("#size", view: "full"), "r:main/Root/Choices/#size")["state"]!["isDropDownOpen"]);
        Error(await h.Tools.Select("#count", "[name='Pears']"), "no-pattern");
    }

    [AvaloniaFact]
    public async Task WaitFor_waits_for_text_count_and_visibility_and_reports_what_it_saw_on_a_timeout()
    {
        using var h = Open(TestComponents.Root);
        Assert.True((bool)Ok(await h.Tools.WaitFor(new WaitPredicate("#count", TextEquals: "Clicked 0 times")))["ok"]!);
        Ok(await h.Tools.Click("#increment"));
        Assert.True((bool)Ok(await h.Tools.WaitFor(new WaitPredicate("#count", TextMatches: @"^Clicked \d+ times$", Visible: true)))["ok"]!);
        Assert.True((bool)Ok(await h.Tools.WaitFor(new WaitPredicate("#nothing", Count: 0)))["ok"]!);
        Assert.True((bool)Ok(await h.Tools.WaitFor(new WaitPredicate("ListBoxItem", Count: 3)))["ok"]!);

        var timedOut = Ok(await h.Tools.WaitFor(new WaitPredicate("#count", TextEquals: "Clicked 9 times"), timeoutMs: 150));
        Assert.False((bool)timedOut["ok"]!);
        Assert.Equal("timeout", (string?)timedOut["reason"]);
        Assert.True((long)timedOut["elapsedMs"]! >= 150);
        Assert.Equal(1, (int)timedOut["observed"]!["count"]!);
        Assert.Equal("Clicked 1 times", (string?)timedOut["observed"]!["text"]);

        Error(await h.Tools.WaitFor(new WaitPredicate()), "invalid-argument");
        Error(await h.Tools.WaitFor(new WaitPredicate("#count", TextMatches: "(")), "invalid-argument");
    }
}
