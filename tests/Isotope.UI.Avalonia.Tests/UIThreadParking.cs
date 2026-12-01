using System.Reflection;
using Avalonia.Threading;
using Xunit.v3;

[assembly: Isotope.UI.Avalonia.Tests.ParkUIThread]

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Before each test, binds Avalonia's UI thread, when nothing has bound it, to a thread of its own that runs no test
/// and pumps nothing (#243).
/// </summary>
/// <remarks>
/// Avalonia 12 binds <see cref="Dispatcher.UIThread"/> to the first thread that asks for it, and the headless tests
/// clear that binding when a class of them ends. A plain <c>[Fact]</c> that then made an Avalonia object (a control, a
/// page transition) bound its own thread-pool thread as the UI thread, and the binding stayed until the next class of
/// headless tests. The plain
/// tests that ran on that pool thread in between were on "Avalonia's UI thread", so the engine's hooks, asked for no
/// dispatcher, captured that thread's queue (<c>DispatcherQueue.GetForCurrentThread</c>, as upstream's
/// <c>TryCaptureCurrentDispatcher</c> does on WinUI) and posted their continuations to a queue nothing pumps: upstream's
/// <c>UseResourceTests.Null_Dispatcher_Runs_Continuation_Inline</c> timed out at 10 s whenever the random test order
/// and the pool put it there. On WinUI, a pool thread never has a queue; parked here, a plain test's thread never is
/// Avalonia's UI thread either. A headless class's setup clears the binding again and binds its session's thread, so
/// headless tests are unaffected.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ParkUIThreadAttribute : BeforeAfterTestAttribute
{
    private static readonly SemaphoreSlim s_ask = new(0);
    private static readonly SemaphoreSlim s_answered = new(0);

    static ParkUIThreadAttribute() =>
        new Thread(() =>
        {
            while (true)
            {
                s_ask.Wait();
                _ = Dispatcher.UIThread; // binds it here when unbound; a no-op when a test (or a session) holds it
                s_answered.Release();
            }
        })
        { IsBackground = true, Name = "Parked UI thread" }.Start();

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        s_ask.Release();
        s_answered.Wait();
    }
}
