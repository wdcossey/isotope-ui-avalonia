using Avalonia.Controls;
using Avalonia.Threading;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// A plain test that makes an Avalonia object stays off Avalonia's UI thread (ParkUIThread, #243), so the engine's
/// hooks find no dispatcher on its thread, as on WinUI's thread pool.
/// </summary>
public class UIThreadParkingTests
{
    [Fact]
    public void A_plain_test_that_makes_a_control_has_no_UI_thread_queue_and_the_UI_thread_is_parked()
    {
        _ = new Border();
        Assert.Null(DispatcherQueue.GetForCurrentThread());
        Assert.Equal(ParkUIThreadAttribute.ThreadName, Dispatcher.UIThread.Thread.Name);
    }

    [Fact]
    public async Task A_resource_with_no_dispatcher_completes_inline_after_the_test_made_a_control()
    {
        _ = new Border();
        var fetch = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rerendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ctx = new RenderContext();
        ctx.BeginRender(() => rerendered.TrySetResult());
        ctx.UseResource(_ => fetch.Task, new QueryCache(), [], null, dispatcher: null);

        fetch.SetResult(7);

        await rerendered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }
}
