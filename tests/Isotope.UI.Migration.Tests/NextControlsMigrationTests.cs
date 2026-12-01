using Xunit;

namespace Isotope.UI.Migration.Tests;

/// <summary>The migration of the controls #43 added: Reactor's names become the Avalonia names the table marks applied.</summary>
public class NextControlsMigrationTests
{
    const string Usings = """
        using System;
        using Isotope.UI;
        using Isotope.UI.Core;
        using static Isotope.UI.Factories;

        """;

    // What ScrollView becomes: a ScrollViewer whose content is as wide as the view, as WinUI ScrollView's.
    const string Disabled = " with { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled })";

    [Fact]
    public void ScrollView_becomes_a_ScrollViewer_with_its_layout_and_its_type_is_renamed()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Render() => ScrollView(child: TextBlock("x"));
                public static Element Nested() => ScrollView(ScrollView(TextBlock("z"))).Margin(4);
                public static ScrollViewElement Qualified() => Factories.ScrollView(TextBlock("f"));
            }
            """;
        var before = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG009: Factory 'ScrollView' is 'ScrollViewer' in Isotope", before);
        Assert.Contains("ISOMIG009: Type 'ScrollViewElement' is 'ScrollViewerElement' in Isotope", before);

        var fixedText = Migrate.Fix(reactor);
        // Written in full, with no using: Avalonia.Controls.Primitives would make Reactor's Popup and UniformGrid name its types.
        Assert.DoesNotContain("using Avalonia.Controls.Primitives;", fixedText);
        Assert.Contains("Render() => (ScrollViewer(content: TextBlock(\"x\"))" + Disabled + ";", fixedText);
        Assert.Contains("Nested() => (ScrollViewer((ScrollViewer(TextBlock(\"z\"))" + Disabled + ")" + Disabled + ".Margin(4);", fixedText);
        Assert.Contains("ScrollViewerElement Qualified() => (Factories.ScrollViewer(TextBlock(\"f\"))" + Disabled + ";", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void A_ProgressRing_becomes_a_progress_bar_by_its_argument_count_and_IsActive_becomes_IsVisible()
    {
        // #142: Avalonia's core has no ring. With no value it is an indeterminate bar, with one a bar of that value; its
        // type and its IsActive (and Reactor's Active) follow, as the samples use them.
        const string reactor = Usings + """
            static class C
            {
                public static Element Spinner(bool busy) => ProgressRing().Width(20).Height(20).IsActive(busy);
                public static Element Done(double value) => ProgressRing(value).Active(true);
                public static ProgressRingElement Typed() => Factories.ProgressRing();
            }
            """;
        var before = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG009: Factory 'ProgressRing' is 'ProgressIndeterminate' in Isotope", before);
        Assert.Contains("ISOMIG009: Factory 'ProgressRing' is 'ProgressBar' in Isotope", before);
        Assert.DoesNotContain(before, d => d.StartsWith("ISOMIG011", StringComparison.Ordinal));

        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Spinner(bool busy) => ProgressIndeterminate().Width(20).Height(20).IsVisible(busy);", fixedText);
        Assert.Contains("Done(double value) => ProgressBar(value).IsVisible(true);", fixedText);
        Assert.Contains("ProgressBarElement Typed() => Factories.ProgressIndeterminate();", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void A_PasswordBox_keeps_its_factory_and_CalendarView_becomes_a_Calendar()
    {
        // #228: a password box is a TextBox with its PasswordChar, built by Reactor's factory, so its type and parameters
        // take the text box's names; CalendarView is Avalonia's Calendar; CalendarDatePicker and PipsPager are ported.
        const string reactor = Usings + """
            static class C
            {
                public static Element Login(string pw, Action<string> set) => PasswordBox(password: pw, onPasswordChanged: set);
                public static PasswordBoxElement Typed() => PasswordBox();
                public static CalendarViewElement Days() => CalendarView();
                public static Element Picker(DateTime? d, Action<DateTime?> set) => CalendarDatePicker(date: d, onDateChanged: set).IsCalendarOpen(true);
                public static Element Pager(int page, Action<int> set) => PipsPager(5, page, set).MaxVisiblePips(3);
            }
            """;
        var before = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG009: Factory 'CalendarView' is 'Calendar' in Isotope", before);
        Assert.Contains("ISOMIG009: Type 'PasswordBoxElement' is 'TextBoxElement' in Isotope", before);
        Assert.DoesNotContain(before, d => d.StartsWith("ISOMIG012", StringComparison.Ordinal));

        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Login(string pw, Action<string> set) => PasswordBox(text: pw, onTextChanged: set);", fixedText);
        Assert.Contains("TextBoxElement Typed() => PasswordBox();", fixedText);
        Assert.Contains("CalendarElement Days() => Calendar();", fixedText);
        Assert.Contains("CalendarDatePicker(selectedDate: d, onSelectedDateChanged: set).IsDropDownOpen(true);", fixedText);
        Assert.Contains("Pager(int page, Action<int> set) => PipsPager(5, page, set).MaxVisiblePips(3);", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void FlipView_becomes_a_Carousel_ItemsView_a_ListBox_and_GridView_and_RefreshContainer_keep_their_names()
    {
        // #229: FlipView is Avalonia's Carousel and ItemsView a ListBox, by name; GridView is a ListBox over a WrapPanel,
        // built by Reactor's factory; RefreshContainer is Avalonia's, its pull direction Avalonia's enum.
        const string reactor = Usings + """
            record Photo(string Id, string Title);
            static class C
            {
                public static Element Pages(int page, Action<int> set) => FlipView(page, set, TextBlock("a"), TextBlock("b"));
                public static FlipViewElement Typed(Photo[] photos) => FlipView(photos, p => p.Id, viewBuilder: (p, i) => TextBlock(p.Title));
                public static Element Grid(Photo[] photos) => GridView(photos, p => p.Id, viewBuilder: (p, i) => TextBlock(p.Title)).SelectionMode(Microsoft.UI.Xaml.Controls.ListViewSelectionMode.Extended);
                public static GridViewElement Tiles() => GridView(TextBlock("a"), TextBlock("b"));
                public static Element View(Photo[] photos) => ItemsView(photos, p => p.Id, (p, i) => TextBlock(p.Title));
                public static Element Pull(Action refresh) => RefreshContainer(ScrollViewer(TextBlock("x")), refresh).PullDirection(Microsoft.UI.Xaml.Controls.RefreshPullDirection.BottomToTop);
            }
            """;
        var before = Migrate.Analyze(reactor).Describe();
        Assert.Contains("ISOMIG009: Factory 'FlipView' is 'Carousel' in Isotope", before);
        Assert.Contains("ISOMIG009: Factory 'ItemsView' is 'ListBox' in Isotope", before);
        Assert.Contains("ISOMIG009: Type 'GridViewElement' is 'ListBoxElement' in Isotope", before);
        Assert.DoesNotContain(before, d => d.StartsWith("ISOMIG012", StringComparison.Ordinal));

        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Pages(int page, Action<int> set) => Carousel(page, set, TextBlock(\"a\"), TextBlock(\"b\"));", fixedText);
        Assert.Contains("CarouselElement Typed(Photo[] photos) => Carousel(photos, p => p.Id, itemTemplate: (p, i) => TextBlock(p.Title));", fixedText);
        Assert.Contains("GridView(photos, p => p.Id, itemTemplate: (p, i) => TextBlock(p.Title)).SelectionMode(Avalonia.Controls.SelectionMode.Multiple);", fixedText);
        Assert.Contains("ListBoxElement Tiles() => GridView(TextBlock(\"a\"), TextBlock(\"b\"));", fixedText);
        Assert.Contains("View(Photo[] photos) => ListBox(photos, p => p.Id, (p, i) => TextBlock(p.Title));", fixedText);
        Assert.Contains(".PullDirection(Avalonia.Input.PullDirection.BottomToTop);", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }

    [Fact]
    public void A_factory_entry_for_one_argument_count_leaves_other_counts_alone()
    {
        // An entry with "arguments" renames only calls with that many: here ProgressRing(1, 2) matches neither entry,
        // so it is left to the compiler (Reactor has no such overload).
        const string reactor = Usings + """
            static class C
            {
                public static Element Odd() => ProgressRing(1, 2);
            }
            """;
        var found = Migrate.Analyze(reactor).Describe();
        Assert.DoesNotContain(found, d => d.StartsWith("ISOMIG009", StringComparison.Ordinal));
        // Reported with what each count becomes, rather than left to a bare compiler error (review pass 1).
        Assert.Contains("ISOMIG007: 'Factories.ProgressRing' changed shape in Isotope: with 2 arguments it has no counterpart; with no argument it is ProgressIndeterminate; with 1 argument it is ProgressBar", found);
        Assert.Contains("ProgressRing(1, 2)", Migrate.Fix(reactor));
    }

    [Fact]
    public void A_ring_s_IsActive_with_Reactor_s_default_or_a_named_argument_still_compiles()
    {
        // Reactor's IsActive(bool active = true): Isotope's IsVisible has no default, and names its parameter isVisible
        // (review pass 1 of #142).
        const string reactor = Usings + """
            static class C
            {
                public static Element Default() => ProgressRing().IsActive();
                public static Element Named(bool busy) => ProgressRing().Active(active: busy);
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Default() => ProgressIndeterminate().IsVisible(true);", fixedText);
        Assert.Contains("Named(bool busy) => ProgressIndeterminate().IsVisible(busy);", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
    }

    [Fact]
    public void A_ring_s_IsActive_beside_IsVisible_is_left_for_a_hand_fix()
    {
        // WinUI draws a ring only when it is visible and active: two IsVisible calls would let the last win, so a chain
        // with both is reported (ISOMIG007), on either side, and left as it is.
        const string reactor = Usings + """
            static class C
            {
                public static Element Before(bool show, bool busy) => ProgressRing().IsVisible(show).IsActive(busy);
                public static Element After(bool show, bool busy) => ProgressRing().IsActive(busy).IsVisible(show);
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Before(bool show, bool busy) => ProgressIndeterminate().IsVisible(show).IsActive(busy);", fixedText);
        Assert.Contains("After(bool show, bool busy) => ProgressIndeterminate().IsActive(busy).IsVisible(show);", fixedText);
        var left = Migrate.Analyze(fixedText).Describe();
        Assert.Equal(2, left.Count(d => d.StartsWith("ISOMIG007: 'ProgressBarElement.IsActive' changed shape in Isotope:", StringComparison.Ordinal)
            && d.Contains(".IsVisible(show && active)", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_ring_s_IsActive_property_is_reported_with_the_modifier_to_use()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Init(bool busy) => ProgressRing() with { IsActive = busy };
            }
            """;
        Assert.Contains(Migrate.Analyze(Migrate.Fix(reactor)).Describe(), d => d.Contains("IsActive", StringComparison.Ordinal)
            && d.Contains("use the .IsVisible(active) modifier", StringComparison.Ordinal));
    }

    [Fact]
    public void A_modifier_on_a_record_two_Reactor_records_became_finds_both_records_entries()
    {
        // ProgressElement and ProgressRingElement are both ProgressBarElement (#142): a ring's IsActive is still found on
        // the bar the ring became, so a record's Reactor names are a list, not the last one read.
        const string reactor = Usings + """
            static class C
            {
                public static Element Bar() => ProgressBar(50).IsActive(false);
            }
            """;
        Assert.Contains("Bar() => ProgressBar(50).IsVisible(false);", Migrate.Fix(reactor));

        // And an entry for the other record (ProgressElement, read first) is found too: a test-only modifier on it. It is
        // renamed to IsVisible, so beside the ring's IsActive it conflicts as IsVisible would (review pass 2).
        var tables = Migrate.WithRenames(t => t.Modifiers.Add(new NameEntry
            { Reactor = "Shown", Avalonia = "IsVisible", Target = "ProgressElement", Status = "applied" }));
        const string both = Usings + """
            static class D
            {
                public static Element Bar(bool show) => ProgressBar(50).Shown(show);
                public static Element Both(bool show, bool busy) => ProgressBar(50).Shown(show).IsActive(busy);
            }
            """;
        var fixedText = Migrate.Fix(both, tables);
        Assert.Contains("Bar(bool show) => ProgressBar(50).IsVisible(show);", fixedText);
        Assert.Contains("Both(bool show, bool busy) => ProgressBar(50).IsVisible(show).IsActive(busy);", fixedText);
        Assert.Contains(Migrate.Analyze(fixedText, tables).Describe(), d => d.StartsWith("ISOMIG007: 'ProgressBarElement.IsActive'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_ring_s_IsActive_where_its_IsVisible_could_be_out_of_sight_is_left_for_a_hand_fix()
    {
        // Renamed only in a chain that starts at a factory call: a variable, a parameter, a parenthesised part or a ?.
        // call could carry an IsVisible the analyzer can't see, and two IsVisible calls would let the last win
        // (review pass 2 of #142).
        const string reactor = Usings + """
            static class C
            {
                public static Element Local(bool show, bool busy) { var r = ProgressRing().IsVisible(show); return r.IsActive(busy); }
                public static Element Parameter(ProgressRingElement r, bool busy) => r.IsActive(busy);
                public static Element Parenthesised(bool show, bool busy) => (ProgressRing().IsVisible(show)).IsActive(busy);
                public static Element? Conditional(ProgressRingElement? r, bool busy) => r?.IsActive(busy);
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("return r.IsActive(busy);", fixedText);
        Assert.Contains("Parameter(ProgressBarElement r, bool busy) => r.IsActive(busy);", fixedText);
        Assert.Contains("(ProgressIndeterminate().IsVisible(show)).IsActive(busy);", fixedText);
        Assert.Contains("r?.IsActive(busy);", fixedText);
        Assert.Equal(4, Migrate.Analyze(fixedText).Describe().Count(d => d.StartsWith("ISOMIG007: 'ProgressBarElement.IsActive'", StringComparison.Ordinal)));
    }

    [Fact]
    public void ScrollView_s_content_orientation_is_left_for_a_hand_fix_with_the_table_s_note()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Sideways() => ScrollView(TextBlock("y")) with { ContentOrientation = default };
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("Sideways() => (ScrollViewer(TextBlock(\"y\"))" + Disabled + " with { ContentOrientation = default };", fixedText);
        // ScrollViewerElement's own member entries and those of the record it replaced (ScrollViewElement) both apply.
        Assert.Contains(Migrate.Analyze(fixedText).Describe(), d =>
            d.StartsWith("ISOMIG007: 'ScrollViewElement.ContentOrientation'", StringComparison.Ordinal) && d.Contains("Disabled horizontal scroll bar", StringComparison.Ordinal));
        Assert.Contains("ISOMIG006: 'ScrollViewerElement.Child' is 'Content' in Isotope",
            Migrate.Analyze(Usings + "static class D { static object? C(ScrollViewerElement s) => s.Child; }").Describe());
    }

    [Fact]
    public void A_Reactor_tree_view_takes_the_Avalonia_names_and_builds()
    {
        const string reactor = Usings + """
            static class C
            {
                public static Element Render(Action<string> open) =>
                    TreeView(TreeNode("Documents", TreeNode("Report.docx")), TreeNode(content: "Music"))
                        with { OnItemInvoked = node => open(node.Content), OnExpanding = node => open(node.Children?[0].Content ?? "") };

                public static TreeViewNodeData Leaf(string name) => new(Content: name) { IsExpanded = true };
            }
            """;
        var fixedText = Migrate.Fix(reactor);
        Assert.Contains("TreeView(TreeViewItem(\"Documents\", TreeViewItem(\"Report.docx\")), TreeViewItem(header: \"Music\"))", fixedText);
        Assert.Contains("OnItemInvoked = node => open(node.Header), OnExpanding = node => open(node.Items?[0].Header ?? \"\")", fixedText);
        Assert.Contains("public static TreeViewItemData Leaf(string name) => new(Header: name) { IsExpanded = true };", fixedText);
        Assert.Empty(Migrate.Errors(fixedText));
        Assert.Empty(Migrate.Analyze(fixedText));
    }
}
