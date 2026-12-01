# Platform hooks

Hooks that read the platform a component runs on: its theme, its accessibility settings, its window and its
displays, and one that speaks to screen readers. They keep Microsoft.UI.Reactor's names, return Avalonia's types, and
work wherever Avalonia runs (nothing here is Windows-only; where a platform doesn't report a setting, the page says
so).
Each one is a method of `RenderContext`, called at the top of a component like any other hook, and a protected method
of `Component` with the same name, for class components (as upstream's).

Every code block on this page is a region of the test project, run by `PlatformHooksTests` in a headless window.

## How they behave

- **The first render is right.** The value is read during the render, not first in an effect.
- **They re-render only on a real change.** A hook subscribes to the platform after the render is applied, and when the
  platform signals it reads the value again: the component re-renders only if it differs from what it rendered.
  `UseBreakpoint` re-renders only when the width crosses the breakpoint, not on every resize.
- **They unsubscribe on unmount**, and follow the host: an `IsotopeHostControl` moved to another window re-subscribes there.
  A host taken out of its window (or whose window closed) without being disposed watches nothing app-wide until it
  joins a window again, so the application's events don't keep it alive.
- **They work outside a window too.** With no window (a test host, or a host not yet in a window) each returns
  upstream's fallback, and it takes the same hook slots, so a component can move between the two.

## The hooks

| Hook | Returns | Re-renders when | Outside a window |
|---|---|---|---|
| `UseColorScheme()` | `ColorScheme.Light` or `Dark`: the host's theme variant (it inherits the window's and the app's) | the theme variant changes | the app's theme |
| `UseIsDarkTheme()` | `UseColorScheme() == ColorScheme.Dark` | as above | as above |
| `UseHighContrast()` | `true` when the platform asks for high contrast (`PlatformColorValues.ContrastPreference`) | the preference changes | the app's platform settings |
| `UseHighContrastScheme()` | the high contrast scheme's name while `UseHighContrast()` is `true`, else `null` ([below](#less-motion-and-high-contrast)) | the preference or the scheme changes | as above |
| `UseReducedMotion()` | `true` when the user asked for less motion ([below](#less-motion-and-high-contrast)) | the preference changes | read, not followed |
| `UseWindow()` | the Avalonia `Window` the host is in | the host moves to another window, or out of one | `null` |
| `UseWindowSize()`, `UseWindowSize(topLevel)` | the top level's client size in DIPs, `(Width, Height)` | it resizes | `(0, 0)` |
| `UseBreakpoint(minWidth)`, `UseBreakpoint(topLevel, minWidth)` | `true` when the width is at least `minWidth` | the width crosses `minWidth` | `false` |
| `UseWindowState()` | Avalonia's `WindowState` | the state changes | `Normal` |
| `UseIsActive()` | `true` while the window is active | it activates or deactivates | `true` |
| `UseWindowPosition()` | the window's position in DIPs, `(X, Y)` | it moves, or its scaling changes | `(0, 0)` |
| `UseDpi()` | 96 x the top level's `RenderScaling` | the scaling changes | 96 |
| `UseDisplays()` | the top level's screens, as `DisplayInfo` snapshots (`Id`, `IsPrimary`, `BoundsDip`, `WorkAreaDip`, `Dpi`) | a display changes | empty |
| `UseClosingGuard(canClose)` | nothing: while mounted, a `canClose` that returns `false` (or throws) cancels the window's close | | no-op |

The "window" is the host's top level; for a host in a popup (a flyout, a tooltip), the window that opened the popup.
On mobile and in the browser, where the top level is a single view and not a
`Window`, the size, breakpoint and DPI hooks still work, `UseWindow` returns `null`, and the state, activation,
position and closing hooks return their fallbacks.

## A layout that adapts

<!-- snippet: platform-adaptive -->
```csharp
public static Element Adaptive(RenderContext ctx)
{
    var wide = ctx.UseBreakpoint(640);   // re-renders when the window's width crosses 640
    var dark = ctx.UseIsDarkTheme();     // the window's (and the app's) theme variant
    var (width, height) = ctx.UseWindowSize();
    var summary = TextBlock($"{width:0} x {height:0}, {(dark ? "dark" : "light")}");
    return wide
        ? HStack(8, summary, TextBlock("Details beside"))
        : VStack(8, summary, TextBlock("Details below"));
}
```

## Less motion and high contrast

`UseReducedMotion()` is `true` when the user asked for less motion: skip entrance and exit animations, stop what moves
on its own, and keep only short fades.

<!-- snippet: platform-reduced-motion -->
```csharp
public static Element Loading(RenderContext ctx)
{
    // With less motion asked for, a still text says what the moving bar would.
    return ctx.UseReducedMotion()
        ? TextBlock("Loading...")
        : ProgressIndeterminate();
}
```

Avalonia 12 doesn't report either setting below, so Isotope reads the OS where it can:

| Platform | `UseReducedMotion()` | `UseHighContrastScheme()` while high contrast is on |
|---|---|---|
| Windows | "Show animations" is off (Settings, Accessibility, Visual effects; `SPI_GETCLIENTAREAANIMATION`, which upstream reads through `UISettings.AnimationsEnabled`), followed through the window's `WM_SETTINGCHANGE` | the OS's name for the scheme (`SPI_GETHIGHCONTRAST`), or the stand-in below while the OS gives none |
| macOS, Linux, mobile, browser | always `false`: not read yet | `"High Contrast Black"` or `"High Contrast White"`, from the platform's theme variant |

Whether high contrast is on is Avalonia's `ContrastPreference` on every platform, as `UseHighContrast()` reads it.
Windows sends `WM_SETTINGCHANGE` to top-level windows only, so in a host embedded in another toolkit's window, and
outside a window, the two are read on each render but a change isn't followed.

## Screen reader announcements

`UseAnnounce()` returns a handle, the same on every render: put its `Region` anywhere in the tree (a hidden, zero-size
live region), and call `Announce(message)` to have screen readers say something the screen doesn't, such as the result
of an action. `Announce(message, assertive: true)` interrupts what the screen reader is saying; the default waits.

<!-- snippet: platform-announce -->
```csharp
public static Element Inbox(RenderContext ctx)
{
    var (count, setCount) = ctx.UseState(0);
    var announce = ctx.UseAnnounce();
    return VStack(
        announce.Region,   // hidden: the live region screen readers read from
        TextBlock($"{count} new"),
        Button("Refresh", () =>
        {
            setCount(count + 1);
            announce.Announce($"{count + 1} new messages");
        }));
}
```

`UseAnnounce` is in the `Isotope.UI.Hooks` namespace. `Announce` may be called from any thread (off the UI thread it
is posted there); calls before the region mounts, or after it unmounts, are ignored. The same message twice is
announced twice. The region takes no room, but a stack's spacing still counts it as a child.

The region is a `TextBlock` whose `AutomationProperties.LiveSetting` is polite or assertive, and each announcement
sets its text. What a screen reader does with that is the platform's, in Avalonia 12.1:

- **Windows:** Avalonia raises UI Automation's live region event for it, the event Narrator and NVDA announce; not
  checked with either yet.
- **macOS:** Avalonia passes the name change and the live setting to its native side; not checked with VoiceOver yet.
- **Linux:** Avalonia's AT-SPI bridge sends the name change but not the live setting, so Orca isn't expected to read
  it.

## Keeping unsaved work

Guards stack: any guard that returns `false` cancels the close, and later guards aren't asked. The guard of the latest
render is the one asked, so it can read the render's state.

<!-- snippet: platform-closing-guard -->
```csharp
public static Element Editor(RenderContext ctx)
{
    var (draft, setDraft) = ctx.UseState("");
    var (saved, setSaved) = ctx.UseState("");
    // The window doesn't close while there are unsaved changes.
    ctx.UseClosingGuard(() => draft == saved);
    return VStack(
        TextBox(draft, setDraft),
        Button(draft == saved ? "Saved" : "Save", () => setSaved(draft)));
}
```

## Coming from Reactor

What differs from upstream's hooks:

- **Avalonia's types:** `UseWindow` returns Avalonia's `Window` (upstream: `ReactorWindow`), `UseWindowState` Avalonia's
  `WindowState` (the same four states), and the explicit overloads take a `TopLevel` (upstream: a WinUI `Window`).
  `DisplayInfo` keeps upstream's members with Avalonia's `Rect`; its `Id` is the display's platform handle.
- **The host's window, also in an `IsotopeHostControl`.** Upstream's window hooks return their fallbacks in an
  `IsotopeHostControl` (it has no `IsotopeWindow`); here they read the window the host control is in.
- **The theme is the host's, not only the app's.** Upstream's `UseColorScheme` reads the application's theme and misses
  a window's own; here a window's `RequestedThemeVariant` counts too. A subtree's own variant
  (`.RequestedThemeVariant(...)`, [theme tokens](theme-tokens.md#a-subtree-in-another-theme)) doesn't, as upstream's
  `.RequestedTheme(...)` doesn't.
- **Outside a window**, `UseDpi` returns 96 (upstream: the system DPI) and `UseDisplays` is empty (upstream lists the
  displays without a window): Avalonia reaches screens and scaling through a top level.
- **`UseBreakpoint`** re-renders only when the width crosses the breakpoint (upstream: on every resize), and is
  `false` outside a window for any `minWidth` (upstream: `true` for a `minWidth` of 0 or less).
- **`UseWindow`** follows the host, so it takes hook slots like the others (upstream's is a plain read, with no slot).
- **`UseClosingGuard`** keeps one registration while mounted and asks the latest render's predicate (upstream
  re-registers when the predicate changes).
- **`UseReducedMotion`** reads Windows' setting as upstream does, and is `false` on other platforms (above).
- **`UseHighContrastScheme`** stands in upstream's names for a dark or a light scheme where the platform names none,
  so it is `null` exactly when high contrast is off, as upstream's. It may be called with `UseHighContrast` (upstream
  asks for one or the other).
- **`UseAnnounce`** sets a live region's text; upstream raises WinUI's notification event first, which Avalonia 12
  doesn't have, and falls back to the same live region. A repeated message is announced again (upstream's fallback
  doesn't). Upstream's region is in the raw view of the automation tree; this one is in the control view, as live
  regions on the web are, so a screen reader that browses the window can also reach the last announcement.

Not on Avalonia (yet):

- `UseIntl`: upstream's `IntlAccessor` isn't vendored.
- `UseWindowAspectRatio`, `UseIsCovered`: no Avalonia API. `UseWindowDragMove`: Avalonia's `BeginMoveDrag` needs the
  pointer event, so it would take a different shape.
- `UseSystemBackButton` (Avalonia has `TopLevel.BackRequested`), `UseOpenWindow`, `UseTrayIcon` (Avalonia has
  `TrayIcon`) and the file pickers (Avalonia has `StorageProvider`): later issues.
