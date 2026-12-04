using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The popup (#225): Reactor's Popup as an Avalonia Popup in the tree, shown at its place, IsOpen written when it changes,
/// its child reconciled in place while it is open or closed, the callbacks the current render's, and closed with its child
/// unmounted when its element goes.
/// </summary>
public sealed class PopupTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is Window shown) return shown;
        var window = new Window { Width = 800, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static bool IsShown(Control control) => TopLevel.GetTopLevel(control) is not null;

    private static Element Counter(List<string> log, string label, Action<Action>? expose = null) => Component(ctx =>
    {
        var (count, setCount) = ctx.UseState(0);
        ctx.UseEffect(() =>
        {
            log.Add("mount " + label);
            return () => log.Add("cleanup " + label);
        });
        expose?.Invoke(() => setCount(count + 1));
        return TextBlock($"{label} {count}");
    });

    [AvaloniaFact]
    public void It_is_an_Avalonia_popup_in_the_tree_that_takes_no_room_and_shows_its_child_at_its_place_while_open()
    {
        var open = false;
        var host = new TestHost(() => VStack(0,
            TextBlock("above").Height(40),
            Popup(TextBlock("hello"), open).Offset(10, 5),
            TextBlock("below").Height(40)));
        var window = Show(host);
        var stack = Assert.IsType<StackPanel>(host.Root.Child);
        var popup = Assert.IsType<Popup>(stack.Children[1]);
        Assert.IsType<PopupElement>(Reconciler.GetElementTag(popup));
        var child = Assert.IsType<TextBlock>(popup.Child);
        Assert.Equal("hello", child.Text); // mounted while closed
        Assert.False(popup.IsOpen);
        Assert.Equal(0, popup.Bounds.Height);
        Assert.Equal(40, stack.Children[2].Bounds.Top);

        open = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen);
        Assert.True(IsShown(child));
        // At the popup's place (below the first text), moved by the offsets, as WinUI's.
        var at = child.TranslatePoint(new Point(0, 0), window)!.Value;
        Assert.Equal(new Point(10, 45), at);

        open = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.False(popup.IsOpen);
    }

    [AvaloniaFact]
    public void IsOpen_on_mount_opens_it_once_it_is_in_a_window_and_OnOpened_is_raised()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(Popup(TextBlock("hello"), true).Opened(() => log.Add("opened"))));
        var popup = Assert.IsType<Popup>(Assert.IsType<StackPanel>(host.Root.Child).Children[0]);
        Assert.Empty(log);

        Show(host);
        Assert.True(popup.IsOpen);
        Assert.True(IsShown(popup.Child!));
        Assert.Equal(["opened"], log);
    }

    [AvaloniaFact]
    public void A_light_dismiss_raises_OnClosed_and_the_app_s_true_does_not_open_it_again_until_it_goes_false_and_true()
    {
        var log = new List<string>();
        var open = true;
        var renders = 0;
        var host = new TestHost(() =>
        {
            var current = renders;
            return VStack(
                TextBlock("page").Height(200),
                Popup(TextBlock("hello").Width(50).Height(20), open, () => log.Add("closed " + current)).IsLightDismissEnabled());
        });
        var window = Show(host);
        var popup = host.All<Popup>().Single();
        Assert.True(popup.IsOpen);

        renders = 1;
        host.Render(); // the callback is the current render's
        window.MouseDown(new Point(700, 350), MouseButton.Left); // outside the popup
        window.MouseUp(new Point(700, 350), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(popup.IsOpen);
        Assert.Equal(["closed 1"], log);

        host.Render(); // still true: written when it changes, so it stays closed
        Dispatcher.UIThread.RunJobs();
        Assert.False(popup.IsOpen);

        open = false;
        host.Render();
        open = true;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen);
    }

    [AvaloniaFact]
    public void The_app_opening_and_closing_it_raises_the_render_s_own_OnOpened_and_OnClosed()
    {
        var log = new List<string>();
        var open = false;
        var n = 0;
        var host = new TestHost(() =>
        {
            var current = n;
            return VStack(Popup(TextBlock("hello"), open, () => log.Add("closed " + current)).Opened(() => log.Add("opened " + current)));
        });
        Show(host);
        var popup = host.All<Popup>().Single();

        (open, n) = (true, 1);
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen);

        (open, n) = (false, 2);
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.False(popup.IsOpen);
        Assert.Equal(["opened 1", "closed 2"], log);
    }

    [AvaloniaFact]
    public void The_child_is_reconciled_in_place_while_open_and_a_component_inside_keeps_its_state()
    {
        var log = new List<string>();
        Action? bump = null;
        var label = "a";
        var host = new TestHost(() => VStack(Popup(VStack(TextBlock("label " + label), Counter(log, "inner", b => bump = b)), true)));
        Show(host);
        var popup = host.All<Popup>().Single();
        var panel = Assert.IsType<StackPanel>(popup.Child);
        var labelText = Assert.IsType<TextBlock>(panel.Children[0]);
        Assert.True(IsShown(labelText));

        bump!(); // the component inside re-renders itself while the popup is open
        host.Flush();
        var inner = Assert.IsType<TextBlock>(Assert.IsType<Border>(panel.Children[1]).Child);
        Assert.Equal("inner 1", inner.Text);

        label = "b";
        host.Render();
        Assert.True(popup.IsOpen);
        Assert.Same(panel, popup.Child);
        Assert.Same(labelText, panel.Children[0]);
        Assert.Equal("label b", labelText.Text);
        Assert.Equal("inner 1", inner.Text);
        Assert.Equal(["mount inner"], log);
    }

    [AvaloniaFact]
    public void An_unchanged_popup_is_not_skipped_when_a_component_in_its_child_read_a_context_value_that_changed()
    {
        // The same element each render: the child diff would skip it, but the context check walks into the child.
        var theme = new Context<string>("none");
        var value = "light";
        var same = Popup(Component(ctx => TextBlock("theme " + ctx.UseContext(theme))));
        var host = new TestHost(() => VStack(same).Provide(theme, value));
        var popup = host.All<Popup>().Single();
        var text = Assert.IsType<TextBlock>(Assert.IsType<Border>(popup.Child).Child);
        Assert.Equal("theme light", text.Text);

        value = "dark";
        host.Render();
        Assert.Equal("theme dark", text.Text);
    }

    [AvaloniaFact]
    public void Removing_the_popup_while_it_is_open_closes_it_unmounts_its_child_and_raises_no_OnClosed()
    {
        var log = new List<string>();
        var shown = true;
        var host = new TestHost(() => VStack(
            TextBlock("page"),
            shown ? Popup(Counter(log, "c"), true, () => log.Add("closed")) : null));
        Show(host);
        var popup = host.All<Popup>().Single();
        Assert.True(popup.IsOpen);

        shown = false;
        host.Render();
        Dispatcher.UIThread.RunJobs();
        Assert.False(popup.IsOpen);
        Assert.Empty(host.All<Popup>());
        Assert.Equal(["mount c", "cleanup c"], log);
    }

    [AvaloniaFact]
    public void Set_runs_on_the_popup_after_its_own_placement_so_it_can_place_it_elsewhere()
    {
        var host = new TestHost(() => VStack(Popup(TextBlock("hello")).Set(p => p.Placement = PlacementMode.Top)));
        var popup = host.All<Popup>().Single();
        Assert.Equal(PlacementMode.Top, popup.Placement);
        Assert.Same(popup, popup.PlacementTarget);
    }

    [AvaloniaFact]
    public void A_null_child_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => Popup(null!));
    }

    [AvaloniaFact]
    public void A_setter_s_placement_wins_over_the_popup_s_own()
    {
        // The popup writes its placement on mount, before the setters (#302).
        var host = new TestHost(() => VStack(Popup(TextBlock("hello")).Set(p => p.Placement = PlacementMode.Top)));
        var popup = Assert.IsType<Popup>(Assert.IsType<StackPanel>(host.Root.Child).Children[0]);
        Dispatcher.UIThread.RunJobs(); // nothing written later takes it back
        Assert.Equal(PlacementMode.Top, popup.Placement);
    }
}
