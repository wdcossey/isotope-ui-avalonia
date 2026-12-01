using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;

namespace Isotope.UI.Hosting;

// The accessibility preferences Avalonia 12 doesn't report (#231): reduced motion, and the high contrast scheme's name
// (Avalonia reports only whether contrast is high: PlatformColorValues.ContrastPreference). Read from the OS where Isotope
// can (Windows), or from a test's stand-in. Tier 3, written for Avalonia; the hooks are in RenderContext.PlatformHooks.cs.

/// <summary>A test's stand-in for the preferences Avalonia doesn't report (headless has no OS to ask).</summary>
internal interface IAccessibilityPreferences
{
    /// <summary>Whether the user asked for less motion.</summary>
    bool ReducedMotion { get; }

    /// <summary>The high contrast scheme's name while high contrast is on, or <c>null</c> when the platform names none.</summary>
    string? HighContrastScheme { get; }

    /// <summary>Raised when either changes.</summary>
    event EventHandler? Changed;
}

/// <summary>
/// The OS's own answers, where Isotope reads them: on Windows, the "Show animations" setting
/// (<c>SPI_GETCLIENTAREAANIMATION</c>, which upstream reads through <c>UISettings.AnimationsEnabled</c>) and the high
/// contrast scheme's name (<c>SPI_GETHIGHCONTRAST</c>), and a window's <c>WM_SETTINGCHANGE</c> for a change of either.
/// Elsewhere nothing is read: no reduced motion, and no scheme name.
/// </summary>
internal static partial class OsAccessibility
{
    /// <summary><c>true</c> when the OS asks for less motion; <c>false</c> where Isotope can't read it (all but Windows).</summary>
    public static bool ReducedMotion() => OperatingSystem.IsWindows() && Win32.ClientAreaAnimation() == false;

    /// <summary>The OS's high contrast scheme name while high contrast is on (Windows only), else <c>null</c>.</summary>
    public static string? HighContrastScheme() => OperatingSystem.IsWindows() ? Win32.HighContrastScheme() : null;

    /// <summary>
    /// Calls <paramref name="changed"/> on each <c>WM_SETTINGCHANGE</c> the top level's window receives (Windows sends it
    /// to every top-level window when a system setting changes, these two included). Null for a top level that isn't a
    /// Win32 window (other platforms, headless).
    /// </summary>
    public static IDisposable? SubscribeSettingChanges(TopLevel? topLevel, Action changed)
    {
        if (topLevel is null || !OperatingSystem.IsWindows() || topLevel.TryGetPlatformHandle()?.HandleDescriptor != "HWND")
            return null;
        var watch = s_settingWatches.GetValue(topLevel, static t => new SettingWatch(t));
        return Subscriptions.Event(() => watch.Add(changed), () => watch.Remove(changed));
    }

    // One window procedure hook per window, however many hooks watch it (the window calls it for every message), which
    // calls each watcher on WM_SETTINGCHANGE. On the UI thread only, as the hooks' effects and the window's messages are.
    private static readonly ConditionalWeakTable<TopLevel, SettingWatch> s_settingWatches = new();

    private sealed class SettingWatch(TopLevel topLevel)
    {
        private readonly List<Action> _watchers = new();
        private Win32Properties.CustomWndProcHookCallback? _hook;

        public void Add(Action changed)
        {
            _watchers.Add(changed);
            if (_hook is not null) return;
            _hook = OnMessage;
            Win32Properties.AddWndProcHookCallback(topLevel, _hook);
        }

        public void Remove(Action changed)
        {
            _watchers.Remove(changed);
            if (_watchers.Count > 0 || _hook is null) return;
            Win32Properties.RemoveWndProcHookCallback(topLevel, _hook);
            _hook = null;
        }

        private nint OnMessage(nint hWnd, uint msg, nint wParam, nint lParam, ref bool handled)
        {
            if (msg == Win32.WM_SETTINGCHANGE)
                foreach (var watcher in _watchers.ToArray()) watcher();
            return 0;
        }
    }

    [SupportedOSPlatform("windows")]
    private static partial class Win32
    {
        public const uint WM_SETTINGCHANGE = 0x001A;
        private const uint SPI_GETHIGHCONTRAST = 0x0042;
        private const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        private const uint HCF_HIGHCONTRASTON = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        private struct HIGHCONTRASTW
        {
            public uint cbSize;
            public uint dwFlags;
            public nint lpszDefaultScheme;
        }

        [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SystemParametersInfo(uint action, uint param, out int value, uint winIni);

        [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SystemParametersInfo(uint action, uint param, ref HIGHCONTRASTW value, uint winIni);

        /// <summary>Whether the OS shows animations; null when it can't say.</summary>
        public static bool? ClientAreaAnimation()
        {
            try
            {
                return SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out var enabled, 0) ? enabled != 0 : null;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                return null; // a Windows without user32's SystemParametersInfoW (Nano Server): not reported
            }
        }

        /// <summary>The scheme's name while high contrast is on; null when it's off, or the OS gives no name.</summary>
        public static string? HighContrastScheme()
        {
            try
            {
                var hc = new HIGHCONTRASTW { cbSize = (uint)Marshal.SizeOf<HIGHCONTRASTW>() };
                if (!SystemParametersInfo(SPI_GETHIGHCONTRAST, hc.cbSize, ref hc, 0) || (hc.dwFlags & HCF_HIGHCONTRASTON) == 0)
                    return null;
                var name = hc.lpszDefaultScheme == 0 ? null : Marshal.PtrToStringUni(hc.lpszDefaultScheme);
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                return null;
            }
        }
    }
}
