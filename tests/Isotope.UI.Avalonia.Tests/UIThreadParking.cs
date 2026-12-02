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
/// <para>Avalonia 12 binds <see cref="Dispatcher.UIThread"/> to the first thread that asks for it, and each headless test
/// clears that binding when it ends. A plain <c>[Fact]</c> that then made an Avalonia object (a control, a page
/// transition) bound its own thread-pool thread as the UI thread, and the binding stayed until the next headless test.
/// The plain tests that ran on that pool thread in between were on "Avalonia's UI thread", so the engine's hooks, asked
/// for no dispatcher, captured that thread's queue (<c>DispatcherQueue.GetForCurrentThread</c>, as upstream's
/// <c>TryCaptureCurrentDispatcher</c> does on WinUI) and posted their continuations to a queue nothing pumps: upstream's
/// <c>UseResourceTests.Null_Dispatcher_Runs_Continuation_Inline</c> timed out at 10 s whenever xUnit's seeded test order
/// and the pool put it there. On WinUI, a pool thread never has a queue; parked here, a plain test's thread never is
/// Avalonia's UI thread either. A headless test's setup clears the binding again and binds its session's thread, so
/// headless tests are unaffected.</para>
/// <para>So a plain test must not use <see cref="Dispatcher.UIThread"/>: what it posts there never runs, and
/// <c>RunJobs</c> fails its thread check. A test that needs the UI thread is an <c>[AvaloniaFact]</c>. xUnit builds the
/// test class before <c>Before</c> runs, so a plain test class's constructor or fields mustn't make Avalonia objects
/// either: one made there, while the UI thread is free, would bind the test's thread before it is parked.</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ParkUIThreadAttribute : BeforeAfterTestAttribute
{
    /// <summary>The parked thread's name, by which a test can tell that the UI thread is parked.</summary>
    internal const string ThreadName = "Parked UI thread";

    private static readonly SemaphoreSlim s_ask = new(0);
    private static readonly SemaphoreSlim s_answered = new(0);
    private static Exception? s_error;

    static ParkUIThreadAttribute() =>
        new Thread(() =>
        {
            while (true)
            {
                s_ask.Wait();
                try
                {
                    _ = Dispatcher.UIThread; // binds it here when unbound; a no-op when a test (or a session) holds it
                    s_error = null;
                }
                catch (Exception e)
                {
                    s_error = e; // the waiting test fails with it, rather than the test host
                }
                s_answered.Release();
            }
        })
        { IsBackground = true, Name = ThreadName }.Start();

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        s_ask.Release();
        if (!s_answered.Wait(TimeSpan.FromSeconds(30)))
            throw new TimeoutException("The parked UI thread didn't answer within 30 s (#243).");
        if (s_error is { } error)
            throw new InvalidOperationException("Parking Avalonia's UI thread failed (#243).", error);
    }
}
