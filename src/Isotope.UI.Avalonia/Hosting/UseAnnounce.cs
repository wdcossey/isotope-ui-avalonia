using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Isotope.UI.Core;

namespace Isotope.UI.Hooks;

// Upstream's UseAnnounce (Hooks/UseAnnounce.cs, tier 3: a source-generated WinUI wrapper), written for Avalonia (#231)
// with upstream's names. Upstream raises WinUI's notification event (RaiseNotificationEvent), which Avalonia 12 doesn't
// have; it falls back to a live region, and that is what this is: a hidden TextBlock whose AutomationProperties.LiveSetting
// is polite or assertive, and whose text each announcement sets. Avalonia's TextBlock automation peer reports the text
// change as a name change, and on Windows Avalonia raises UIA's LiveRegionChanged for it (docs/guide/platform-hooks.md
// says what each platform does with it).

/// <summary>
/// Handle returned by <see cref="UseAnnounceExtensions.UseAnnounce(RenderContext)"/>: <see cref="Announce(string)"/> has
/// screen readers announce a message, through <see cref="Region"/>, a hidden live region that must be in the component's
/// rendered tree.
/// </summary>
public sealed class AnnounceHandle
{
    // The region's control, as last mounted or updated: written on the UI thread, read from any thread by Announce.
    private volatile TextBlock? _region;

    /// <summary>
    /// The live region: a hidden, zero-size text block that screen readers read each announcement from. Include it once,
    /// anywhere in the component's tree: it shows nothing and takes no room, though a stack's spacing counts it as a
    /// child. The same element on every render. Rendered in two places, announcements go to the copy that mounted or
    /// updated last, and stop when that one unmounts.
    /// </summary>
    public Element Region { get; }

    internal AnnounceHandle()
    {
        // A setter of the record's own, which runs after every mount and update: unlike .OnMount, a modifier the app
        // chains on the region can't replace it.
        Region = new AnnounceRegionElement { Setters = [SetUp] };
    }

    private void SetUp(TextBlock region)
    {
        region.Width = 0;
        region.Height = 0;
        region.Opacity = 0;
        region.IsHitTestVisible = false;
        region.Focusable = false;
        // Polite on the mount; an update keeps the last announcement's setting.
        if (AutomationProperties.GetLiveSetting(region) == AutomationLiveSetting.Off)
            AutomationProperties.SetLiveSetting(region, AutomationLiveSetting.Polite);
        // Avalonia makes a control's automation peer when an automation client first asks for it, and only a peer
        // reports the text change a screen reader announces: a hidden region a screen reader never visits would have
        // none, so it gets one now (the same one a client would get).
        ControlAutomationPeer.CreatePeerForElement(region);
        _region = region;
    }

    /// <summary>Announces <paramref name="message"/> to screen readers, politely: after what they are saying.</summary>
    public void Announce(string message) => Announce(message, assertive: false);

    /// <summary>Announces <paramref name="message"/> to screen readers.</summary>
    /// <param name="message">The text to announce.</param>
    /// <param name="assertive">
    /// <c>true</c> to interrupt what the screen reader is saying (an assertive live region); <c>false</c> (the default)
    /// to wait for it (a polite one).
    /// </param>
    /// <remarks>
    /// Thread-safe: on the UI thread the region is updated at once; from another thread the update is posted to the UI
    /// thread and may happen after this returns. Calls before <see cref="Region"/> has mounted, or after it unmounted,
    /// are ignored. The same message twice is announced twice.
    /// </remarks>
    public void Announce(string message, bool assertive)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_region is not { } region) return;
        if (!region.CheckAccess())
        {
            region.Dispatcher.Post(() => AnnounceCore(message, assertive));
            return;
        }
        AnnounceCore(message, assertive);
    }

    private void AnnounceCore(string message, bool assertive)
    {
        // An unmounted region is out of the visual tree, so in no top level: it announces nothing.
        if (_region is not { } region || TopLevel.GetTopLevel(region) is null) return;
        AutomationProperties.SetLiveSetting(region, assertive ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        // A text equal to the region's raises no change, so a repeated message gets a zero-width space (which screen
        // readers don't read) added, or taken off.
        region.Text = region.Text == message ? message + ZeroWidthSpace : message;
    }

    private const string ZeroWidthSpace = "\u200B";
}

/// <summary>
/// The live region's element: a text block of a type of its own (as upstream's <c>AnnounceRegionElement</c>), so the
/// reconciler never turns another text block into the region in place, or the region into another one; it mounts as
/// a <see cref="TextBlock"/>, as a record derived from a control's record does.
/// </summary>
internal sealed record AnnounceRegionElement() : TextBlockElement("");

/// <summary>The <c>UseAnnounce</c> hook: screen reader announcements.</summary>
public static class UseAnnounceExtensions
{
    /// <summary>
    /// Returns an <see cref="AnnounceHandle"/> for screen reader announcements, the same one on every render. Include its
    /// <see cref="AnnounceHandle.Region"/> in the rendered tree:
    /// <code>
    /// var announce = ctx.UseAnnounce();
    /// return VStack(
    ///     announce.Region,
    ///     Button("Save", () => { Save(); announce.Announce("Document saved"); }));
    /// </code>
    /// </summary>
    public static AnnounceHandle UseAnnounce(this RenderContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var cell = ctx.UseRef<AnnounceHandle?>(null);
        return cell.Current ??= new AnnounceHandle();
    }

    /// <summary>Returns an <see cref="AnnounceHandle"/> for screen reader announcements, as <see cref="UseAnnounce(RenderContext)"/>.</summary>
    public static AnnounceHandle UseAnnounce(this Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return component.Context.UseAnnounce();
    }
}
