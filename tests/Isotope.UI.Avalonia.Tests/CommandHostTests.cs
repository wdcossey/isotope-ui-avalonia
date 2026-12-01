using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// <c>CommandHost</c> (#205, upstream's): a command's shortcut runs only while the focus is inside the host, the host
/// nearest the focus first, then the shortcuts of the controls on screen, with Isotope's shortcut rules (#254, #255):
/// a focused text box keeps its keys and characters. Real headless keys. The dialog cases are in
/// <see cref="ContentDialogTests"/>.
/// </summary>
public sealed class CommandHostTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is Window shown) return shown;
        var window = new Window { Width = 600, Height = 400, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private void Press(TestHost host, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.Control)
    {
        var window = Show(host);
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Focus(InputElement control)
    {
        Assert.True(control.Focus());
        Dispatcher.UIThread.RunJobs();
    }

    // A command logging its name, on Ctrl and a key.
    private static Command Logged(List<string> log, string name, Key key, bool isEnabled = true) =>
        new() { Label = name, Execute = () => log.Add(name), Accelerator = new(key, KeyModifiers.Control), CanExecute = isEnabled };

    // The text box whose text is `text`.
    private static AvTextBox Box(TestHost host, string text) => host.All<AvTextBox>().Single(b => b.Text == text);

    private static Element Field(string text) => TextBox(text, _ => { });

    [AvaloniaFact]
    public void Two_hosts_share_a_shortcut_and_the_one_holding_the_focus_runs_it()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            CommandHost([Logged(log, "left", Key.S)], Field("left")),
            CommandHost([Logged(log, "right", Key.S)], Field("right"))));
        Show(host);

        Focus(Box(host, "left"));
        Press(host, PhysicalKey.S);
        Focus(Box(host, "right"));
        Press(host, PhysicalKey.S);
        Focus(Box(host, "left"));
        Press(host, PhysicalKey.S);

        Assert.Equal(["left", "right", "left"], log);
    }

    [AvaloniaFact]
    public void With_the_focus_outside_every_host_no_host_s_shortcut_runs_and_the_key_goes_on()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            CommandHost([Logged(log, "hosted", Key.S)], Field("inside")),
            Field("outside")));
        var window = Show(host);
        var reached = 0;
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (!e.Handled && e.Key == Key.S) reached++; }, handledEventsToo: true);

        Focus(Box(host, "outside"));
        Press(host, PhysicalKey.S);
        Assert.Empty(log);
        Assert.Equal(1, reached);

        Focus(Box(host, "inside"));
        Press(host, PhysicalKey.S);
        Assert.Equal(["hosted"], log);
    }

    [AvaloniaFact]
    public void Nested_hosts_run_the_inner_host_s_shortcut_first_and_the_outer_one_s_from_inside_the_inner()
    {
        var log = new List<string>();
        var host = new TestHost(() => CommandHost(
            [Logged(log, "outer save", Key.S), Logged(log, "outer open", Key.O)],
            VStack(
                Field("outer"),
                CommandHost([Logged(log, "inner save", Key.S)], Field("inner")))));
        Show(host);

        Focus(Box(host, "inner"));
        Press(host, PhysicalKey.S);
        Press(host, PhysicalKey.O);
        Focus(Box(host, "outer"));
        Press(host, PhysicalKey.S);

        Assert.Equal(["inner save", "outer open", "outer save"], log);
    }

    [AvaloniaFact]
    public void A_host_s_shortcut_wins_over_a_button_s_on_the_same_key_only_while_the_focus_is_inside_the_host()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            Button(Logged(log, "window", Key.S)),
            CommandHost([Logged(log, "hosted", Key.S)], Field("inside")),
            Field("outside")));
        Show(host);

        Focus(Box(host, "inside"));
        Press(host, PhysicalKey.S);
        Focus(Box(host, "outside"));
        Press(host, PhysicalKey.S);

        Assert.Equal(["hosted", "window"], log);
    }

    [AvaloniaFact]
    public void A_button_s_shortcut_inside_a_host_still_runs_on_a_key_the_host_doesn_t_take()
    {
        var log = new List<string>();
        var host = new TestHost(() => CommandHost(
            [Logged(log, "hosted", Key.S)],
            VStack(Field("inside"), Button(Logged(log, "button", Key.B)))));
        Show(host);

        Focus(Box(host, "inside"));
        Press(host, PhysicalKey.B);
        Press(host, PhysicalKey.S);

        Assert.Equal(["button", "hosted"], log);
    }

    [AvaloniaFact]
    public void A_disabled_command_takes_its_key_from_the_hosts_further_out_and_the_window_as_upstream_s()
    {
        var log = new List<string>();
        var innerEnabled = false;
        var host = new TestHost(() => VStack(
            Button(Logged(log, "window", Key.S)),
            CommandHost([Logged(log, "outer", Key.S)],
                VStack(
                    Field("outer"),
                    CommandHost([Logged(log, "inner", Key.S, innerEnabled)], Field("inner"))))));
        Show(host);

        Focus(Box(host, "inner"));
        Press(host, PhysicalKey.S);
        Assert.Empty(log);

        innerEnabled = true;
        host.Render();
        Press(host, PhysicalKey.S);
        Focus(Box(host, "outer"));
        Press(host, PhysicalKey.S);
        Assert.Equal(["inner", "outer"], log);
    }

    [AvaloniaFact]
    public void A_host_command_still_running_keeps_its_key_from_a_button_s_on_the_same_key()
    {
        var log = new List<string>();
        var runs = 0;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource();
        var host = new TestHost(() => Component(ctx =>
        {
            var draft = ctx.UseCommand(new Command
            {
                Label = "Save draft",
                ExecuteAsync = () => { Interlocked.Increment(ref runs); started.TrySetResult(); return pending.Task; },
                Accelerator = new(Key.S, KeyModifiers.Control),
            });
            return VStack(Button(Logged(log, "save all", Key.S)), CommandHost([draft], Field("inside")));
        }));
        Show(host);
        Focus(Box(host, "inside"));

        // UseCommand runs the action on the thread pool: wait for it to start (30 s only guards against a hang).
        Press(host, PhysicalKey.S);
        Assert.True(started.Task.Wait(TimeSpan.FromSeconds(30)), "the draft save didn't start");
        Press(host, PhysicalKey.S);

        Assert.Equal(1, Volatile.Read(ref runs));
        Assert.Empty(log);
        Assert.True(Task.Run(() => pending.SetResult()).Wait(TimeSpan.FromSeconds(30)));
    }

    [AvaloniaFact]
    public void A_command_with_nothing_to_run_takes_its_key_and_an_async_one_runs()
    {
        var log = new List<string>();
        var host = new TestHost(() => CommandHost(
            [Logged(log, "outer", Key.S), Logged(log, "outer open", Key.O)],
            CommandHost(
                [
                    new Command { Label = "Nothing", Accelerator = new(Key.S, KeyModifiers.Control) },
                    new Command { Label = "Open", ExecuteAsync = () => { log.Add("async open"); return Task.CompletedTask; }, Accelerator = new(Key.O, KeyModifiers.Control) },
                ],
                Field("inner"))));
        Show(host);

        Focus(Box(host, "inner"));
        Press(host, PhysicalKey.S);
        Press(host, PhysicalKey.O);

        Assert.Equal(["async open"], log);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_disabled_or_hidden_host_loses_the_focus_and_its_key_goes_on_to_the_window(bool hide)
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            Button(Logged(log, "window", Key.S)),
            CommandHost([Logged(log, "hosted", Key.S)], Field("inside"))));
        Show(host);
        var box = Box(host, "inside");
        Focus(box);
        var decorator = host.All<Decorator>().Single(d => d.Child == box);

        if (hide) decorator.IsVisible = false;
        else decorator.IsEnabled = false;
        Dispatcher.UIThread.RunJobs();
        Press(host, PhysicalKey.S);

        // Avalonia moves the focus out of a subtree disabled or hidden, so the host needs no check of its own.
        Assert.Equal(["window"], log);
    }

    [AvaloniaFact]
    public void A_key_runs_the_current_render_s_commands()
    {
        var log = new List<string>();
        var name = "first";
        var key = Key.S;
        var host = new TestHost(() => CommandHost([Logged(log, name, key)], Field("inside")));
        Show(host);
        Focus(Box(host, "inside"));

        Press(host, PhysicalKey.S);
        name = "second";
        key = Key.O;
        host.Render();
        Press(host, PhysicalKey.S);
        Press(host, PhysicalKey.O);

        Assert.Equal(["first", "second"], log);
    }

    [AvaloniaFact]
    public void A_focused_text_box_in_a_host_keeps_its_keys_and_characters()
    {
        var log = new List<string>();
        var text = "hello";
        var host = new TestHost(() => CommandHost(
            [
                StandardCommand.SelectAll(() => log.Add("select all")),
                new Command { Label = "Next", Execute = () => log.Add("next"), Accelerator = new(Key.N, KeyModifiers.None) },
            ],
            VStack(TextBox(text, t => text = t), Button("Elsewhere", () => { }))));
        Show(host);
        var box = host.All<AvTextBox>()[0];
        Focus(box);

        Press(host, PhysicalKey.A);
        Assert.Equal(5, box.SelectionEnd - box.SelectionStart);
        Press(host, PhysicalKey.N, RawInputModifiers.None);
        Assert.Empty(log);

        Focus(host.All<Button>()[0]);
        Press(host, PhysicalKey.A);
        Press(host, PhysicalKey.N, RawInputModifiers.None);
        Assert.Equal(["select all", "next"], log);
    }

    [AvaloniaFact]
    public void The_host_is_a_decorator_around_its_child_reconciled_in_place()
    {
        var label = "one";
        var host = new TestHost(() => CommandHost([], TextBlock(label)));
        var decorator = Assert.IsType<Decorator>(host.Root.Child);
        var block = Assert.IsType<TextBlock>(decorator.Child);

        label = "two";
        host.Render();

        Assert.Same(decorator, host.Root.Child);
        Assert.Same(block, decorator.Child);
        Assert.Equal("two", block.Text);
    }

    [Fact]
    public void The_factory_keeps_upstream_s_shape_and_rejects_null()
    {
        Command[] commands = [new() { Label = "Save" }];
        var child = TextBlock("x");
        var element = CommandHost(commands, child);
        Assert.Same(commands, element.Commands);
        Assert.Same(child, element.Child);
        Assert.Throws<ArgumentNullException>(() => CommandHost(null!, child));
        Assert.Throws<ArgumentNullException>(() => CommandHost(commands, null!));
    }
}
