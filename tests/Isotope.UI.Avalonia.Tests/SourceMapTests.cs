using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Isotope.UI.Core;
using Isotope.UI.Diagnostics;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Source mapping (#155): upstream's source-map generator stamps the elements this project's factory calls build with
/// their call site, while <see cref="IsotopeSourceMap.Enabled"/> is on, in a build with <c>IsotopeSourceMap</c> (a Debug
/// build, by default: CI's). The reconciler keeps each mounted control's element, so <see cref="IsotopeSourceMap.GetSource"/>
/// reads a control's call site. The tests that need the interceptors skip in a build without them, and the one that
/// checks a build without them skips in a build with them, so the count is the same in either.
/// </summary>
public sealed class SourceMapTests : IDisposable
{
    /// <summary>True when this assembly was built with the source-map generator (the define the targets set with it).</summary>
    public static bool Intercepted =>
#if ISOTOPE_SOURCEMAP
        true;
#else
        false;
#endif

    public static bool NotIntercepted => !Intercepted;

    private const string NeedsInterceptors = "needs the source-map generator: a build with IsotopeSourceMap (Debug, by default)";

    private readonly bool _was = IsotopeSourceMap.Enabled;

    public SourceMapTests() => IsotopeSourceMap.Enabled = false;

    public void Dispose() => IsotopeSourceMap.Enabled = _was;

    private static int Line([CallerLineNumber] int line = 0) => line;

    private static string FileName(SourceLocation? site) => Path.GetFileName(site!.Value.FilePath.Replace('\\', '/'));

    [Fact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void A_factory_call_is_stamped_with_its_file_and_line_while_the_flag_is_on()
    {
        IsotopeSourceMap.Enabled = true;
        var (element, line) = (TextBlock("hello"), Line());

        Assert.NotNull(element.CallSite);
        Assert.Equal("SourceMapTests.cs", FileName(element.CallSite));
        Assert.Equal(line, element.CallSite!.Value.LineNumber);
        Assert.True(element.CallSite.Value.ColumnNumber > 0);
        Assert.Equal("hello", element.Text);
    }

    [Fact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void Nothing_is_stamped_while_the_flag_is_off()
    {
        var element = TextBlock("hello");

        Assert.Null(element.CallSite);
    }

    [Fact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void Containers_with_params_children_and_their_children_are_each_stamped_at_their_own_column()
    {
        IsotopeSourceMap.Enabled = true;
        var (stack, line) = (HStack(TextBlock("a"), TextBlock("b")), Line());

        var a = stack.Children[0]!;
        var b = stack.Children[1]!;
        Assert.All(new Element[] { stack, a, b }, e => Assert.Equal(line, e.CallSite?.LineNumber));
        Assert.True(stack.CallSite!.Value.ColumnNumber < a.CallSite!.Value.ColumnNumber);
        Assert.True(a.CallSite.Value.ColumnNumber < b.CallSite!.Value.ColumnNumber);
    }

    [Fact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void A_string_converted_to_a_text_block_in_an_argument_is_stamped_too()
    {
        IsotopeSourceMap.Enabled = true;
        var (border, line) = (Border("inside"), Line());

        var text = Assert.IsType<TextBlockElement>(border.Child);
        Assert.Equal(line, text.CallSite?.LineNumber);
        Assert.Equal(line, border.CallSite?.LineNumber);
    }

    [Fact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void The_shared_empty_element_is_never_stamped()
    {
        IsotopeSourceMap.Enabled = true;

        Assert.Same(EmptyElement.Instance, Empty());
        Assert.Null(EmptyElement.Instance.CallSite);
    }

    [AvaloniaFact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void A_mounted_control_reports_the_line_that_built_its_element()
    {
        IsotopeSourceMap.Enabled = true;
        int line = 0;
        var host = new TestHost(() => (VStack(Button("Save"), TextBlock("total")), line = Line()).Item1);

        var stack = Assert.IsType<StackPanel>(host.Root.Child);
        var button = Assert.IsType<Button>(stack.Children[0]);
        Assert.Equal(line, IsotopeSourceMap.GetSource(stack)?.LineNumber);
        Assert.Equal(line, IsotopeSourceMap.GetSource(button)?.LineNumber);
        Assert.Equal("SourceMapTests.cs", FileName(IsotopeSourceMap.GetSource(stack.Children[1])));
        // The same read the devtools make.
        Assert.Equal(IsotopeSourceMap.GetSource(button), Reconciler.GetMountedElement(button)?.CallSite);
        // A control the reconciler didn't mount (here, the test's own root) has none.
        Assert.Null(IsotopeSourceMap.GetSource(host.Root));
    }

    [AvaloniaFact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void An_equal_render_skips_as_many_elements_with_the_flag_on_as_with_it_off()
    {
        static int SkippedByASecondRender(bool flag)
        {
            IsotopeSourceMap.Enabled = flag;
            var host = new TestHost(() => VStack(TextBlock("a"), TextBlock("b"), Button("c"), Border(TextBlock("d"))));
            var before = host.Reconciler.DebugElementsSkipped;
            host.Render();
            return host.Reconciler.DebugElementsSkipped - before;
        }

        var off = SkippedByASecondRender(false);
        var on = SkippedByASecondRender(true);

        // Each call site is the same on every render, so a stamped element is as equal to the last as an unstamped one.
        Assert.True(off > 0);
        Assert.Equal(off, on);
    }

    [AvaloniaFact(SkipUnless = nameof(Intercepted), Skip = NeedsInterceptors)]
    public void An_element_equal_but_for_its_line_moves_the_control_to_the_new_line()
    {
        IsotopeSourceMap.Enabled = true;
        bool second = false;
        int first = Line() + 1, other = Line() + 2;
        var host = new TestHost(() => VStack(!second ? TextBlock("same")
            : TextBlock("same")));
        var control = ((StackPanel)host.Root.Child!).Children[0];
        Assert.Equal(first, IsotopeSourceMap.GetSource(control)?.LineNumber);

        second = true;
        host.Render();

        // A child equal but for its call site is skipped (Reconciler.CallSiteChangedOnSkip), and the skip refreshes the
        // element the control records: the same control, now reporting the other line.
        Assert.Same(control, ((StackPanel)host.Root.Child!).Children[0]);
        Assert.Equal(other, IsotopeSourceMap.GetSource(control)?.LineNumber);
    }

    [Fact(SkipUnless = nameof(NotIntercepted), Skip = "checks a build without the source-map generator (Release, by default)")]
    public void Without_the_generator_nothing_is_stamped_even_with_the_flag_on()
    {
        IsotopeSourceMap.Enabled = true;

        Assert.Null(TextBlock("hello").CallSite);
        Assert.Null(HStack(TextBlock("a")).CallSite);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(" 1", false)]
    [InlineData(null, false)]
    public void ISOTOPE_SOURCEMAP_turns_the_flag_on_at_start_up_only_when_it_is_exactly_1(string? value, bool enabled) =>
        Assert.Equal(enabled, IsotopeSourceMap.IsEnabledByEnvironment(value));
}
