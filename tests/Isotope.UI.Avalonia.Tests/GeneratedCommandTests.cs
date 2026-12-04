using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Wrappers;
using Xunit;
using static Isotope.UI.Factories;
using AvToolTip = Avalonia.Controls.ToolTip;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>A library's button, with a text property a command's description can fill.</summary>
public class TestCommandButton : Button
{
    protected override Type StyleKeyOverride => typeof(Button); // Button's template, so a click lands on it

    public static readonly StyledProperty<string?> CaptionProperty =
        AvaloniaProperty.Register<TestCommandButton, string?>(nameof(Caption));

    public string? Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }
}

/// <summary>A full wrapper of a <see cref="Button"/>-derived control: it gets a Reactor <see cref="Command"/> (#299).</summary>
[GenerateIsotopeWrapper(typeof(TestCommandButton))]
public partial record GeneratedCommandButtonElement;

/// <summary>The same, with the command's label shown as the content and its description as the caption.</summary>
[GenerateIsotopeWrapper(typeof(TestCommandButton))]
[WrapCommand(Label = "Content", Description = "Caption")]
public partial record GeneratedLabelledCommandButtonElement;

/// <summary>An app's record derived from a generated one: it mounts through its base's descriptor.</summary>
public sealed record DerivedCommandButtonElement : GeneratedCommandButtonElement;

/// <summary>
/// Upstream's Reactor Command on a generated wrapper (its #1805, #299), on Avalonia: a click runs the command unless the
/// element's own <c>OnClick</c> takes it, the button is disabled while the command can't run, the command's description
/// is its tooltip and help text, and <c>[WrapCommand]</c> shows the command's label and description in the control's
/// own properties when the element leaves them unset.
/// </summary>
public sealed class GeneratedCommandTests : IDisposable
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
        var window = new Window { Width = 400, Height = 300, Content = host.Root, SizeToContent = SizeToContent.Manual };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // A real headless click at the control's centre, then the root passes the state changes asked for.
    private void Click(TestHost host, Control control)
    {
        Show(host);
        var top = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("the control isn't shown");
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new InvalidOperationException("the control isn't shown");
        TestHost.HoldOffRepeat(control);
        top.MouseDown(centre, MouseButton.Left);
        top.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_click_runs_the_command_once_and_an_OnClick_takes_it_instead()
    {
        var log = new List<string>();
        var own = false;
        var host = new TestHost(() => new GeneratedCommandButtonElement
        {
            Content = TextBlock("Save"),
            Command = new Command { Label = "Save", Execute = () => log.Add("command") },
            OnClick = own ? () => log.Add("own") : null,
        });
        var button = host.All<TestCommandButton>()[0];

        Click(host, button);
        Assert.Equal(["command"], log); // once: the button's Avalonia Command doesn't run it again

        own = true;
        host.Render();
        Click(host, button);
        Assert.Equal(["command", "own"], log);
    }

    [AvaloniaFact]
    public void The_button_is_disabled_while_the_command_cannot_run()
    {
        var log = new List<string>();
        var can = false;
        var host = new TestHost(() => new GeneratedCommandButtonElement
        {
            Content = TextBlock("Send"),
            Command = new Command { Label = "Send", CanExecute = can, Execute = () => log.Add("send") },
        });
        Show(host);
        var button = host.All<TestCommandButton>()[0];
        Assert.False(button.IsEffectivelyEnabled);
        Click(host, button);
        Assert.Empty(log);

        can = true;
        host.Render();
        Assert.True(button.IsEffectivelyEnabled);
        Click(host, button);
        Assert.Equal(["send"], log);
    }

    [AvaloniaFact]
    public void The_commands_description_is_the_tooltip_and_help_text_until_the_command_goes()
    {
        Command? command = new() { Label = "Open", Description = "Open a file", Execute = () => { } };
        var host = new TestHost(() => new GeneratedCommandButtonElement { Content = TextBlock("Open"), Command = command });
        var button = host.All<TestCommandButton>()[0];
        Assert.Equal("Open a file", AvToolTip.GetTip(button));
        Assert.Equal("Open a file", AutomationProperties.GetHelpText(button));

        command = null;
        host.Render();
        Assert.Null(AvToolTip.GetTip(button));
        Assert.Null(AutomationProperties.GetHelpText(button));
        Assert.Null(button.Command);
    }

    [AvaloniaFact]
    public void A_record_derived_from_a_generated_one_shows_the_commands_description_too()
    {
        var host = new TestHost(() => new DerivedCommandButtonElement
        {
            Content = TextBlock("Open"),
            Command = new Command { Label = "Open", Description = "Open a file", Execute = () => { } },
        });
        var button = host.All<TestCommandButton>()[0];
        Assert.Equal("Open a file", AvToolTip.GetTip(button));
        Assert.Equal("Open a file", AutomationProperties.GetHelpText(button));
    }

    [AvaloniaFact]
    public void The_commands_shortcut_clicks_the_button()
    {
        var log = new List<string>();
        var host = new TestHost(() => VStack(
            new GeneratedCommandButtonElement
            {
                Content = TextBlock("Save"),
                Command = new Command { Label = "Save", Accelerator = new(Key.S, KeyModifiers.Control), Execute = () => log.Add("save") },
            },
            TextBox("")));
        var window = Show(host);
        host.All<TextBox>()[0].Focus();
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.Equal(["save"], log);
    }

    [AvaloniaFact]
    public void WrapCommand_shows_the_label_and_description_where_the_element_leaves_them_unset()
    {
        Element? content = null;
        string? caption = null;
        var host = new TestHost(() => new GeneratedLabelledCommandButtonElement
        {
            Content = content,
            Caption = caption is { } text ? Optional<string>.Of(text) : default, // unset, rather than null, until there is one
            Command = new Command { Label = "Print", Description = "Print the page", Execute = () => { } },
        });
        var button = host.All<TestCommandButton>()[0];
        Assert.Equal("Print", Assert.IsType<TextBlock>(button.Content).Text);
        Assert.Equal("Print the page", button.Caption);
        // The description is shown on the control, so it isn't the tooltip as well.
        Assert.Null(AvToolTip.GetTip(button));

        content = TextBlock("Print now");
        caption = "Prints";
        host.Render();
        Assert.Equal("Print now", Assert.IsType<TextBlock>(button.Content).Text);
        Assert.Equal("Prints", button.Caption);
    }
}
