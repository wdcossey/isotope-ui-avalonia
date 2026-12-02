namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Raises, now, the unobserved-task exception Avalonia leaves behind when an exception escapes a dispatcher operation
/// (#273). A test that throws out of the dispatcher on purpose calls <see cref="Surface"/> before it ends.
/// </summary>
/// <remarks>
/// When a posted job throws, Avalonia 12's <c>DispatcherOperation.InvokeCore</c> creates the operation's task, faults
/// it with the exception, then rethrows it out of <c>RunJobs</c>. Nothing holds that task, so the runtime raises
/// <see cref="TaskScheduler.UnobservedTaskException"/> for it whenever a GC collects it: in whichever test runs then.
/// Upstream's <c>UseMutationThreadingTests</c> (and its other tests in the <c>UnobservedTaskException</c> collection)
/// count every such exception while they run, so a task left over from an earlier test failed them. The same comes from
/// an <c>async void</c> method that throws, as a drag source's start does: its exception is posted to the dispatcher.
/// </remarks>
internal static class UnobservedTasks
{
    /// <summary>Collects what is unreachable and waits for its finalizers, which raise the unobserved exceptions.</summary>
    public static void Surface()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }
}
