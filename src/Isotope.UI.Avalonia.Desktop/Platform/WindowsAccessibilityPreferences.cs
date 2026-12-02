using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Isotope.UI.Hosting;

namespace Isotope.UI.Platform;

/// <summary>
/// Windows' accessibility preferences (#231), which Avalonia 12 doesn't report: the "Show animations" setting
/// (<c>SPI_GETCLIENTAREAANIMATION</c>, which upstream reads through <c>UISettings.AnimationsEnabled</c>), the high
/// contrast scheme's name (<c>SPI_GETHIGHCONTRAST</c>), and <c>WM_SETTINGCHANGE</c> for a change of either.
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
    /// Follows <c>WM_SETTINGCHANGE</c>, which Windows sends to every top-level window when a system setting changes,
    /// these two included, through a hidden window of Isotope's own (<see cref="SettingChangeWindow"/>), so no hook goes
    /// on the app's windows. Null for a top level that isn't a Win32 window (headless: no Win32 message loop runs on the
    /// UI thread), or none.
    /// </summary>
    public IDisposable? Watch(TopLevel? topLevel, Action changed)
    {
        if (topLevel?.TryGetPlatformHandle()?.HandleDescriptor != "HWND") return null;
        return SettingChangeWindow.Shared?.Add(changed);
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

/// <summary>
/// A hidden top-level window of Isotope's own that calls its watchers on each <c>WM_SETTINGCHANGE</c>. Not a hook on the
/// app's windows: Avalonia chains every window procedure hook into one delegate and keeps the last one's result, so a
/// hook that answers every message would override an app's own (#231 review). Not a message-only window: those get no
/// broadcasts. One per process, made on the UI thread on the first watch and kept, whose Win32 message loop delivers its
/// messages; its watchers are called there.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class SettingChangeWindow
{
    private const string ClassName = "IsotopeSettingChangeWindow";
    internal const uint WM_SETTINGCHANGE = 0x001A;

    private static SettingChangeWindow? s_shared;
    private static bool s_failed;

    // Kept alive for as long as the window: Windows calls it through a function pointer.
    private static readonly WndProc s_wndProc = OnMessage;
    private static readonly List<Action> s_watchers = new();

    /// <summary>The window, made on first use; null when Windows refused it (then no change is followed).</summary>
    public static SettingChangeWindow? Shared
    {
        get
        {
            if (s_shared is null && !s_failed)
            {
                s_shared = Create();
                s_failed = s_shared is null;
            }
            return s_shared;
        }
    }

    public nint Handle { get; }

    private SettingChangeWindow(nint handle) => Handle = handle;

    public IDisposable Add(Action changed)
    {
        s_watchers.Add(changed);
        return new Unwatch(changed);
    }

    private sealed class Unwatch(Action changed) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            s_watchers.Remove(changed);
        }
    }

    /// <summary>Tests only: how many watchers are registered.</summary>
    internal static int WatcherCount => s_watchers.Count;

    private static SettingChangeWindow? Create()
    {
        try
        {
            var instance = GetModuleHandle(null);
            var className = Marshal.StringToHGlobalUni(ClassName); // kept: the class names it while registered
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_wndProc),
                hInstance = instance,
                lpszClassName = className,
            };
            if (RegisterClassEx(in wc) == 0 && Marshal.GetLastPInvokeError() != ERROR_CLASS_ALREADY_EXISTS) return null;
            // WS_POPUP, never shown, no owner: a top-level window, so broadcasts reach it.
            var hwnd = CreateWindowEx(0, ClassName, ClassName, WS_POPUP, 0, 0, 0, 0, 0, 0, instance, 0);
            return hwnd == 0 ? null : new SettingChangeWindow(hwnd);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private static nint OnMessage(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_SETTINGCHANGE)
            foreach (var watcher in s_watchers.ToArray()) watcher();
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private const uint WS_POPUP = 0x80000000;
    private const int ERROR_CLASS_ALREADY_EXISTS = 1410;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public nint lpszMenuName;
        public nint lpszClassName;
        public nint hIconSm;
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
    private static partial ushort RegisterClassEx(in WNDCLASSEXW wc);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint exStyle, string className, string windowName, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? moduleName);

    /// <summary>Tests only: sends a message to the window, which Windows delivers at once on this thread.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static partial nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);
}
