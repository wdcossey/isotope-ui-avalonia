using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Isotope.UI.Hosting;
using Isotope.UI.Samples;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Which of <see cref="Element"/>'s own members are set, and how often (#160, measure first): over the sample app with all
/// its pages mounted (every page is in the tree, one shown), the elements the reconciler recorded on the controls it
/// mounted, each counted once. A recorded element is the one a flyout wrapper was unwrapped to, so it carries its
/// wrappers' modifiers, contexts, theme bindings and resource overrides too. Elements that mount no control of their own
/// (a component's, a function element's) aren't counted.
/// Not a test: it runs only when ISOTOPE_MEASURE names the file to append the lines to (see
/// <see cref="CallSiteMeasurements"/>).
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class ElementMemberMeasurements
{
    private static void Log(string s) => File.AppendAllText(Environment.GetEnvironmentVariable("ISOTOPE_MEASURE")!, s + "\n");

    [AvaloniaFact(SkipUnless = nameof(CallSiteMeasurements.Measuring), SkipType = typeof(CallSiteMeasurements),
        Skip = "a measurement: set ISOTOPE_MEASURE to the output file")]
    public void Members_set_in_the_sample_app()
    {
        var previousDispatcher = IsotopeApp.UIDispatcher;
        DispatcherHost? host = null;
        Window? window = null;
        try
        {
            host = new DispatcherHost(() => new FuncElement(SampleApp.Root));
            window = new Window { Width = SampleApp.WindowWidth, Height = SampleApp.WindowHeight, Content = host.Root };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var elements = new HashSet<Element>(ReferenceEqualityComparer.Instance);
            foreach (var visual in host.Root.GetSelfAndVisualDescendants())
                if (visual is Control c && Reconciler.GetMountedElement(c) is { } e)
                    elements.Add(e);
            Log($"sample app, {Environment.Version}: {elements.Count} elements recorded on mounted controls");
            Count("sample app", elements);
        }
        finally
        {
            host?.Unmount();
            window?.Close();
            IsotopeApp.UIDispatcher = previousDispatcher;
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void Count(string what, ICollection<Element> elements)
    {
        int n = elements.Count;
        Assert.True(n > 0, $"{what}: no element was recorded, so there is nothing to count");
        string Share(Func<Element, bool> set)
        {
            var k = elements.Count(set);
            return $"{k} ({100.0 * k / n:F1}%)";
        }
        Log($"{what}: Key {Share(e => e.Key is not null)}, Modifiers {Share(e => e.Modifiers is not null)}, " +
            $"CallSite {Share(e => e.CallSite is not null)}, ElementTransition {Share(e => e.ElementTransition is not null)}, " +
            $"ResourceOverrides {Share(e => e.ResourceOverrides is not null)}, ThemeBindings {Share(e => e.ThemeBindings is not null)}, " +
            $"ContextValues {Share(e => e.ContextValues is not null)}, Attached {Share(e => e.Attached is not null)}; " +
            $"any of the last six {Share(e => e.CallSite is not null || e.ElementTransition is not null || e.ResourceOverrides is not null || e.ThemeBindings is not null || e.ContextValues is not null || e.Attached is not null)}");
    }
}
