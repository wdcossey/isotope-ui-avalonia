using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// An exception thrown out of the dispatcher leaves a faulted task nothing observes, and <see cref="UnobservedTasks.Surface"/>
/// raises its unobserved-task exception before the test ends (#273).
/// </summary>
public class UnobservedTasksTests
{
    [AvaloniaFact]
    public void An_exception_out_of_the_dispatcher_leaves_a_faulted_task_that_Surface_raises_now()
    {
        var thrown = new InvalidOperationException("out of the dispatcher");
        var seen = 0;
        EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
        {
            if (!e.Exception.InnerExceptions.Contains(thrown)) return; // another test's
            Interlocked.Increment(ref seen);
            e.SetObserved();
        };
        TaskScheduler.UnobservedTaskException += handler;
        try
        {
            Dispatcher.UIThread.Post(() => throw thrown);
            Assert.Same(thrown, Assert.Throws<InvalidOperationException>(() => Dispatcher.UIThread.RunJobs()));

            UnobservedTasks.Surface();

            Assert.Equal(1, Volatile.Read(ref seen));
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= handler;
        }
    }
}
