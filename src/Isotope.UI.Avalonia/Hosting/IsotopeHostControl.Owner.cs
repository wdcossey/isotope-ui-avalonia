using Avalonia.Controls;
using Isotope.UI.Core;

namespace Isotope.UI.Hosting;

// The host as the owner of its content (upstream's IContentOwner): its reconciler records it on every RenderContext it
// renders, so the platform hooks (RenderContext.PlatformHooks.cs) find their host, its top level and its window.
public sealed partial class IsotopeHostControl : IContentOwner
{
    // A host control has no IsotopeWindow (as upstream's ReactorHostControl has no ReactorWindow), only the Avalonia window it is in.
    IsotopeWindow? IContentOwner.ReactorWindow => null;

    ContentOwnerStatus IContentOwner.TryGetWindowId(out WindowId id)
    {
        id = default;
        if (_disposed) return ContentOwnerStatus.Closed;
        if (!CheckAccess()) return ContentOwnerStatus.WrongThread;
        // The same top level the platform hooks see: for a host in a popup, the window that opened it.
        if (PlatformView.OwningTopLevel(this) is not { } topLevel) return ContentOwnerStatus.Detached;
        // The top level's native handle, 0 when the platform has none (the browser, headless). Nothing reads it on
        // Avalonia yet: upstream's pickers, its only reader, would use the top level's StorageProvider here.
        id = new WindowId(unchecked((ulong)(topLevel.TryGetPlatformHandle()?.Handle ?? 0)));
        return ContentOwnerStatus.Available;
    }

    /// <summary>
    /// Tests only: colour values to report instead of the platform's (headless can't change them). Set it before the host
    /// is shown: the host's own watch of them moves to new values, but controls and hooks already watching keep theirs.
    /// </summary>
    internal IColorValuesSource? ColorValuesOverride
    {
        get => _colorValuesOverride;
        set
        {
            _colorValuesOverride = value;
            WatchColorValues(); // the host's own watch moves to them (#125)
        }
    }

    private IColorValuesSource? _colorValuesOverride;

    /// <summary>Tests only: displays to report instead of the top level's screens (headless can't change them).</summary>
    internal IDisplaySource? DisplaysOverride { get; set; }

    /// <summary>
    /// Tests only: the accessibility preferences Avalonia doesn't report (reduced motion, the high contrast scheme's name)
    /// to report instead of the OS's (headless has no OS to ask). Set it before the host is shown.
    /// </summary>
    internal IAccessibilityPreferences? AccessibilityOverride { get; set; }
}
