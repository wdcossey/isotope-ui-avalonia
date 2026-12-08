using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>Runs the guide's forms and validation examples (ValidationExamples, #320).</summary>
public sealed class ValidationExampleTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        var window = new Window { Width = 600, Height = 400, Content = host.Root };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // Types `text` over what the box holds, as the user would (a text written from code isn't reported).
    private static void Type(Window window, TestHost host, AvTextBox box, string text)
    {
        Assert.True(box.Focus());
        box.SelectAll();
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
        host.Flush();
    }

    private static string[] Errors(TestHost host)
        => host.All<FormFieldPanel>().Where(p => p.Description.IsVisible && p.Description.Opacity == 1.0)
            .Select(p => p.Description.Text ?? "").ToArray();

    [AvaloniaFact]
    public void The_sign_up_form_shows_every_error_on_a_submit_and_signs_up_once_they_are_fixed()
    {
        var signedUp = new List<string>();
        var host = new TestHost(() => Component(ctx => ValidationExamples.SignUp(ctx, (n, e) => signedUp.Add($"{n} {e}"))));
        var window = Show(host);
        host.Flush();
        Assert.Empty(Errors(host)); // nothing touched yet
        Assert.Equal(["Name *", "Email *"], host.All<FormFieldPanel>().Select(p => p.Label.Text ?? ""));

        TestHost.Click(host.All<Button>().Single());
        host.Flush();
        Assert.Equal(["Enter your name", "Enter your email"], Errors(host));
        Assert.Empty(signedUp);

        Type(window, host, host.All<AvTextBox>()[0], "Ada");
        Type(window, host, host.All<AvTextBox>()[1], "ada@");
        Assert.Equal(["That isn't an email address"], Errors(host));

        Type(window, host, host.All<AvTextBox>()[1], "ada@work.example");
        TestHost.Click(host.All<Button>().Single());
        host.Flush();
        Assert.Empty(Errors(host));
        Assert.Equal(["Ada ada@work.example"], signedUp);
    }

    [AvaloniaFact]
    public void The_rule_reports_passwords_that_differ_under_the_second_box()
    {
        var host = new TestHost(() => Component(ValidationExamples.ChangePassword));
        var window = Show(host);
        host.Flush();
        Type(window, host, host.All<AvTextBox>()[0], "correct horse");
        Type(window, host, host.All<AvTextBox>()[1], "correct");
        Assert.Empty(Errors(host)); // the second box isn't touched while it has the focus
        Assert.True(host.All<AvTextBox>()[0].Focus()); // the focus leaves it
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.Equal(["The passwords differ"], Errors(host));

        Type(window, host, host.All<AvTextBox>()[1], "correct horse");
        Assert.Empty(Errors(host));
    }

    [AvaloniaFact]
    public void The_quantity_shows_its_error_under_it()
    {
        var host = new TestHost(() => Component(ValidationExamples.Quantity));
        host.Flush();
        var panel = host.All<ValidationVisualizerPanel>().Single();
        Assert.False(panel.Below.IsVisible);

        ((NumericUpDown)panel.Content!).Value = 12;
        host.Flush();
        Assert.Equal(["Order between 1 and 10"], panel.Below.Children.OfType<TextBlock>().Select(t => t.Text ?? ""));
    }
}
