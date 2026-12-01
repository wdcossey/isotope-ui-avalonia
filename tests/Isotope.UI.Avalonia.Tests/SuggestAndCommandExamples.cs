using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The guide's examples for the auto-suggest box and commands (#29): each region is a snippet of
/// docs/guide/writing-components.md (DocSnippetTests checks they match), and the tests below run them.
/// </summary>
internal static class SuggestAndCommandExamples
{
    #region auto-suggest-box
    public static Element FruitPicker(RenderContext ctx, string[] fruit)
    {
        var (query, setQuery) = ctx.UseState("");
        var (chosen, setChosen) = ctx.UseState("");
        var matches = query.Length == 0 ? [] : fruit.Where(f => f.StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        return VStack(
            AutoCompleteBox(onTextChanged: setQuery, onQuerySubmitted: setChosen).SuggestionChosen(setChosen)
                with { ItemsSource = matches },
            TextBlock($"Chosen: {chosen}"));
    }
    #endregion

    #region command
    public static Element Uploader(RenderContext ctx, Func<Task> upload)
    {
        var send = ctx.UseCommand(new Command { Label = "Upload", ExecuteAsync = upload, Description = "Upload the file" });
        return VStack(
            Button(send),
            TextBlock(send.IsExecuting ? "Uploading..." : "Ready"));
    }
    #endregion

    #region standard-command
    public static Element Editor(RenderContext ctx, Action save)
    {
        var (text, setText) = ctx.UseState("Hello");
        var (copied, setCopied) = ctx.UseState("");
        // Ctrl+C and Ctrl+V on Windows and Linux, Cmd+C and Cmd+V on macOS.
        var copy = StandardCommand.Copy(() => setCopied(text));
        var paste = StandardCommand.Paste(() => setText(text + copied), canExecute: copied.Length > 0);
        return VStack(
            MenuBar(Menu("Edit", MenuItem(copy), MenuItem(paste))),
            CommandBar([CommandBarButton(StandardCommand.Save(save) with { Label = "Save draft" })]),
            TextBlock(text));
    }
    #endregion

    #region command-host
    public static Element MailAndCalendar(RenderContext ctx)
    {
        var (refreshed, setRefreshed) = ctx.UseState("nothing");
        // F5 refreshes the pane that holds the focus.
        Command Refresh(string pane) =>
            new() { Label = "Refresh", Execute = () => setRefreshed(pane), Accelerator = new(Key.F5, KeyModifiers.None) };
        return VStack(
            HStack(
                CommandHost([Refresh("mail")], TextBox(placeholderText: "Search mail")),
                CommandHost([Refresh("calendar")], TextBox(placeholderText: "Search events"))),
            TextBlock($"Refreshed: {refreshed}"));
    }
    #endregion
}

public sealed class SuggestAndCommandExampleTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        var window = new Window { Width = 400, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Settle(TestHost host)
    {
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void FruitPicker_suggests_from_what_is_typed_and_shows_the_pick()
    {
        var host = new TestHost(() => Component(ctx => SuggestAndCommandExamples.FruitPicker(ctx, ["Apple", "Apricot", "Banana"])));
        var window = Show(host);
        var box = host.All<AutoCompleteBox>()[0];
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("ap");
        Settle(host);
        Assert.Equal(["Apple", "Apricot"], box.ItemsSource!.Cast<string>());
        Assert.True(box.IsDropDownOpen);

        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Settle(host);
        Assert.Equal("Chosen: Apple", host.Texts()[^1]);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(host);
        Assert.False(box.IsDropDownOpen);
        Assert.Equal("Chosen: Apple", host.Texts()[^1]);
    }

    [AvaloniaFact]
    public void Uploader_disables_its_button_while_the_upload_runs()
    {
        var upload = new TaskCompletionSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new TestHost(() => Component(ctx => SuggestAndCommandExamples.Uploader(ctx, () => { started.TrySetResult(); return upload.Task; })));
        var window = Show(host);
        var button = host.All<Button>()[0];
        Assert.Equal(("Upload", "Upload the file"), (button.Content, ToolTip.GetTip(button)));

        var centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        Settle(host);
        Assert.False(button.IsEffectivelyEnabled);
        Assert.Equal("Uploading...", host.Texts()[^1]);

        // The hook runs the upload on the thread pool (as upstream's), and its end clears IsExecuting with a thread-safe
        // setter, which asks the host for a render (#89). Wait for the upload to start, however long the pool takes; then end
        // it from the pool, as a real upload's await ends, so that setter runs off this thread (completed here, the
        // continuation would run inline on this thread); then wait for the render. The 30 s are only guards against a hang.
        Assert.True(started.Task.Wait(TimeSpan.FromSeconds(30)), "the upload didn't start");
        Assert.True(Task.Run(() => upload.SetResult()).Wait(TimeSpan.FromSeconds(30)), "the upload didn't end");
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (host.Texts()[^1] != "Ready" && DateTime.UtcNow < deadline)
        {
            Settle(host);
            Thread.Sleep(10);
        }
        Assert.Equal("Ready", host.Texts()[^1]);
        Assert.True(button.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void Editor_copies_and_pastes_with_its_shortcuts_and_saves_from_its_renamed_preset()
    {
        var saved = 0;
        var host = new TestHost(() => Component(ctx => SuggestAndCommandExamples.Editor(ctx, () => saved++)));
        var window = Show(host);
        var edit = (global::Avalonia.Controls.MenuItem)host.All<global::Avalonia.Controls.Menu>()[0].Items[0]!;
        var (copy, paste) = ((global::Avalonia.Controls.MenuItem)edit.Items[0]!, (global::Avalonia.Controls.MenuItem)edit.Items[1]!);
        Assert.Equal(("Copy", new KeyGesture(Key.C, KeyModifiers.Control)), (copy.Header, copy.InputGesture));
        Assert.Equal(("Paste", false), (paste.Header, paste.IsEnabled)); // nothing copied yet
        var save = Assert.IsType<CommandBarButton>(host.All<CommandBar>()[0].PrimaryCommands[0]);
        Assert.Equal("Save draft", save.Label);

        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        Settle(host);
        Assert.True(paste.IsEnabled);
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal("HelloHello", host.Texts()[^1]);
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Settle(host);
        Assert.Equal(1, saved);
    }

    [AvaloniaFact]
    public void MailAndCalendar_refreshes_the_pane_that_holds_the_focus()
    {
        var host = new TestHost(() => Component(SuggestAndCommandExamples.MailAndCalendar));
        var window = Show(host);
        var (mail, calendar) = (host.All<TextBox>()[0], host.All<TextBox>()[1]);

        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        Settle(host);
        Assert.Equal("Refreshed: nothing", host.Texts()[^1]);
        Assert.True(calendar.Focus());
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        Settle(host);
        Assert.Equal("Refreshed: calendar", host.Texts()[^1]);
        Assert.True(mail.Focus());
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        Settle(host);
        Assert.Equal("Refreshed: mail", host.Texts()[^1]);
    }
}
