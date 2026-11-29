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
        Assert.Contains("ISOMIG010: Factory 'ProgressRing with 2 arguments' is gone in Isotope: with 0 arguments it is ProgressIndeterminate; with 1 argument it is ProgressBar", found);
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
                public static Element Bar(ProgressBarElement bar) => bar.IsActive(false);
            }
            """;
        Assert.Contains("Bar(ProgressBarElement bar) => bar.IsVisible(false);", Migrate.Fix(reactor));

        // And an entry for the other record (ProgressElement, read first) is found too: a test-only modifier on it.
        var tables = Migrate.WithRenames(t => t.Modifiers.Add(new NameEntry
            { Reactor = "Shown", Avalonia = "IsVisible", Target = "ProgressElement", Status = "applied" }));
        const string both = Usings + """
            static class D
            {
                public static Element Bar(ProgressBarElement bar) => bar.Shown(true).IsActive(false);
            }
            """;
        Assert.Contains("Bar(ProgressBarElement bar) => bar.IsVisible(true).IsVisible(false);", Migrate.Fix(both, tables));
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
