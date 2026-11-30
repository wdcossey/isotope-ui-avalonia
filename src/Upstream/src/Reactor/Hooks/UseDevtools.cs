// Vendored by tools/sync from microsoft/microsoft-ui-reactor (MIT): src/Reactor/Hooks/UseDevtools.cs, last changed upstream in a3bd7d449a46; transforms: type-names-isotope, namespace-isotope. Do not edit: change the tools/sync rules.
using Isotope.UI.Core;

namespace Isotope.UI.Hooks;

public static class UseDevtoolsExtensions
{
    /// <summary>
    /// Returns <c>true</c> when the current process is running with the in-app
    /// devtools UI enabled. This is the AND of two independent signals:
    /// <list type="number">
    ///   <item>The binary was built with <c>Reactor.DevtoolsSupport</c>
    ///   enabled (build-time capability gate).</item>
    ///   <item>The process was launched with <c>--devtools app</c> or
    ///   <c>--devtools run</c> (session-scoped opt-in by the user running the app).</item>
    /// </list>
    ///
    /// The value is frozen for the session; this call does not consume a hook
    /// slot and does not cause re-renders. Components use it to gate dev-only
    /// UX so the subtree is never constructed in retail sessions:
    /// <code>
    /// var dev = ctx.UseDevtools();
    /// return VStack(Content(), dev ? DebugOverlay() : null);
    /// </code>
    /// </summary>
    // <snippet:devtools-gate>
    public static bool UseDevtools(this RenderContext ctx) =>
        IsotopeApp.DevtoolsEnabled;
    // </snippet:devtools-gate>
}
