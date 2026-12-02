using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Isotope.UI.Hosting;

namespace Isotope.UI.Platform;

/// <summary>
/// Windows' accessibility preferences (#231), which Avalonia 12 doesn't report: the "Show animations" setting
/// (<c>SPI_GETCLIENTAREAANIMATION</c>, which upstream reads through <c>UISettings.AnimationsEnabled</c>), the high
/// contrast scheme's name (<c>SPI_GETHIGHCONTRAST</c>), and a window's <c>WM_SETTINGCHANGE</c> for a change of either.
/// Registered by <see cref="IsotopePlatformServicesExtensions.UseIsotopePlatformServices"/> on Windows.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsAccessibilityPreferences : IAccessibilityPreferences
{
    public bool ReducedMotion => ClientAreaAnimation() == false;

    public string? HighContrastScheme
    {
        get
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
                return null; // a Windows without user32's SystemParametersInfoW (Nano Server): not reported
            }
        }
    }

    /// <summary>
    /// Follows the top level's window's <c>WM_SETTINGCHANGE</c> (Windows sends it to every top-level window when a
    /// system setting changes, these two included). Null for a top level that isn't a Win32 window (headless) or none.
    /// </summary>
    public IDisposable? Watch(TopLevel? topLevel, Action changed)
    {
        if (topLevel?.TryGetPlatformHandle()?.HandleDescriptor != "HWND") return null;
        var watch = s_settingWatches.GetValue(topLevel, static t => new SettingWatch(t));
        watch.Add(changed);
        return new Unwatch(watch, changed);
    }

    private static bool? ClientAreaAnimation()
    {
        try
        {
            return SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out var enabled, 0) ? enabled != 0 : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    // One window procedure hook per window, however many hooks watch it (the window calls it for every message), which
    // calls each watcher on WM_SETTINGCHANGE. On the UI thread only, as the hooks' effects and the window's messages are.
    private static readonly ConditionalWeakTable<TopLevel, SettingWatch> s_settingWatches = new();

    private sealed class Unwatch(SettingWatch watch, Action changed) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            watch.Remove(changed);
        }
    }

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
            if (msg == WM_SETTINGCHANGE)
                foreach (var watcher in _watchers.ToArray()) watcher();
            return 0;
        }
    }

    private const uint WM_SETTINGCHANGE = 0x001A;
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
}
