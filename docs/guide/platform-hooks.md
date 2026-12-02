# Platform hooks

Hooks that read the platform a component runs on: its theme, its accessibility settings, its window and its displays;
one that speaks to screen readers; the window hooks that [open more windows](#more-windows) and
[move and shape them](#window-chrome); and the [focus](#focus) hooks, which move the keyboard focus. They keep
Microsoft.UI.Reactor's names, return Avalonia's types, and work wherever Avalonia runs (nothing here is Windows-only;
where a platform doesn't report a setting, the page says so). Each one is a method of `RenderContext`, called at the top
of a component like any other hook, and a protected method of `Component` with the same name, for class components (as
upstream's). The focus hooks are extension methods instead, as upstream's: import `Isotope.UI.Hooks`, and in a class
component write `this.UseFocus()`.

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
| `UseReducedMotion()` | `true` when the user asked for less motion ([below](#less-motion-and-high-contrast)) | the preference changes | read; followed only by a service that can watch without a window |
| `UseWindow()` | the Avalonia `Window` the host is in | the host moves to another window, or out of one | `null` |
| `UseWindowSize()`, `UseWindowSize(topLevel)` | the top level's client size in DIPs, `(Width, Height)` | it resizes | `(0, 0)` |
| `UseBreakpoint(minWidth)`, `UseBreakpoint(topLevel, minWidth)` | `true` when the width is at least `minWidth` | the width crosses `minWidth` | `false` |
| `UseWindowState()` | Avalonia's `WindowState` | the state changes | `Normal` |
| `UseIsActive()` | `true` while the window is active | it activates or deactivates | `true` |
| `UseWindowPosition()` | the window's position in DIPs, `(X, Y)` | it moves, or its scaling changes | `(0, 0)` |
| `UseDpi()` | 96 x the top level's `RenderScaling` | the scaling changes | 96 |
| `UseDisplays()` | the top level's screens, as `DisplayInfo` snapshots (`Id`, `IsPrimary`, `BoundsDip`, `WorkAreaDip`, `Dpi`) | a display changes | empty |
| `UseClosingGuard(canClose)` | nothing: while mounted, a `canClose` that returns `false` (or throws) cancels the window's close | | no-op |
| `UseIsCovered()` | `true` while the window is minimized or hidden | that changes | `false` |
| `UseWindowDragMove()` | a callback (the same on every render) that starts moving the window from the press being handled | | a callback that does nothing |
| `UseWindowAspectRatio(widthOverHeight)` | nothing: while mounted, the window's client area keeps the ratio | | no-op |
| `UseOpenWindow(key, title, root, width, height)` | the Avalonia `Window` keyed by `key`, opened if none is open | | see [below](#more-windows) |

The "window" is the host's top level; for a host in a popup (a flyout, a tooltip), the window that opened the popup.
On mobile and in the browser, where the top level is a single view and not a
`Window`, the size, breakpoint and DPI hooks still work, `UseWindow` returns `null`, and the state, activation,
position, closing and other window hooks return their fallbacks (`UseOpenWindow` returns `null` and opens nothing).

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

Avalonia 12 doesn't report either setting, and Isotope's core reads no OS: both come from a platform service,
`IsotopePlatformServices.AccessibilityPreferences` (an `IAccessibilityPreferences`, in `Isotope.UI.Hosting`).
Isotope.UI.Avalonia.Desktop registers Windows' own: `IsotopeApp.CreateDefaultAppBuilder()` (which the one-line `Run`
uses) does it, and an app that builds its own `AppBuilder` adds `.UseIsotopePlatformServices()`. With no service
registered, nothing is reported:

| Platform | `UseReducedMotion()` | `UseHighContrastScheme()` while high contrast is on |
|---|---|---|
| Windows, with the desktop package's service | "Show animations" is off (Settings, Accessibility, Visual effects; `SPI_GETCLIENTAREAANIMATION`, which upstream reads through `UISettings.AnimationsEnabled`), followed through `WM_SETTINGCHANGE`, which a hidden window of Isotope's own receives (no hook goes on the app's windows) | the OS's name for the scheme (`SPI_GETHIGHCONTRAST`), or the stand-in below while the OS gives none |
| macOS, Linux, mobile, browser, or no service | always `false`: no service reads it yet | `"High Contrast Black"` or `"High Contrast White"`, from the platform's theme variant |

Whether high contrast is on is Avalonia's `ContrastPreference` on every platform, as `UseHighContrast()` reads it.
On Windows a change is followed for a host in an Avalonia window; in a host embedded in another toolkit's window, and
outside a window, the two are read on each render but a change isn't followed.

An app can register its own service, to read a platform Isotope doesn't yet or to add a setting of its own. Register
it before the first window opens: a component watches the service registered when its host joined its window, until
the host moves to another. To wrap the platform's own, as below, create the builder first
(`IsotopeApp.CreateDefaultAppBuilder()`, or `.UseIsotopePlatformServices()` on your own), register, then pass the
builder to `IsotopeApp.Run(builder, ...)`: the one-line `Run` creates its builder inside, so a service registered
before it wraps nothing, and the platform's own then doesn't replace it. `ReducedMotion` and `HighContrastScheme` are
read on the UI thread at each render; `Watch` calls back when either may have changed, from any thread (a call with
nothing changed re-renders nothing), and is given the component's top level, for a platform that signals through a
window:

<!-- snippet: platform-accessibility-service -->
```csharp
// The app's own "Reduce motion" switch, over what the platform reports.
public sealed class AppMotionSetting(IAccessibilityPreferences platform) : IAccessibilityPreferences
{
    private Action? _changed;
    private bool _reduce;

    public void Set(bool reduce)
    {
        _reduce = reduce;
        _changed?.Invoke();
    }

    public bool ReducedMotion => _reduce || platform.ReducedMotion;
    public string? HighContrastScheme => platform.HighContrastScheme;

    public IDisposable? Watch(TopLevel? topLevel, Action changed)
    {
        _changed += changed;
        var fromPlatform = platform.Watch(topLevel, changed);
        return new Unwatch(() => { _changed -= changed; fromPlatform?.Dispose(); });
    }

    private sealed class Unwatch(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}

// At startup, after the app builder (which registers the platform's own), before the first window:
public static AppMotionSetting RegisterMotionSetting()
{
    var setting = new AppMotionSetting(IsotopePlatformServices.AccessibilityPreferences);
    IsotopePlatformServices.AccessibilityPreferences = setting;
    return setting;
}
```

## Screen reader announcements

`UseAnnounce()` returns a handle, the same on every render: put its `Region` once anywhere in the tree (a hidden,
zero-size live region; rendered in two places, announcements go to the copy that mounted or updated last, and stop
when that one unmounts), and call `Announce(message)` to have screen readers say something the screen doesn't, such as the result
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

## More windows

`UseOpenWindow` keeps a window open while the component that calls it is mounted. The window is
`IsotopeApp.OpenWindow`'s (its content an `IsotopeHostControl` rendering `root`, listed in `IsotopeApp.Windows`), keyed
by a `WindowKey` (a string will do): renders with the same key get the same `Window`, and if a window with that key is
already open, from this component or elsewhere (`IsotopeApp.OpenWindow(..., key: ...)`, `IsotopeApp.FindWindow(key)`),
that one is used. As Reactor's:

- the window **stays open when the component unmounts**; close it in an effect's cleanup for the other behaviour;
- a window the user closed **opens again at the component's next render** (closing it doesn't re-render the component,
  so until then the window it returned is a closed one: `IsotopeApp.Windows` lists only open ones);
- a new key opens (or finds) another window and leaves the first one open;
- a title or size that changes between renders is applied to the window (each on its own, so a new title doesn't undo
  the user's resize); `root` is read only when the window opens.

`root` is a render function, or a factory of a `Component` (`() => new SettingsPage()`). The window's root is a host
of its own: it doesn't see the caller's state, so share state through a store both read (for example
`UseExternalStore`).

It returns `null`, and opens nothing, before the UI thread's queue is known (a test with no host), under an application
lifetime that isn't a desktop one (mobile, the browser), and when the platform can't open a window (then it doesn't
ask again until the key changes).

<!-- snippet: platform-open-window -->
```csharp
public static Element Inspector(RenderContext ctx)
{
    // While this component is mounted, the window keyed "inspector" is open: renders reuse it.
    var inspector = ctx.UseOpenWindow("inspector", "Inspector", _ => TextBlock("Details"), width: 320, height: 240);
    // It would outlive the component; this closes it when the component goes.
    ctx.UseEffect(() => () => inspector?.Close(), inspector);
    return TextBlock(inspector is null ? "No window" : $"{inspector.Title} is open");
}
```

## Window chrome

- **`UseWindowDragMove()`** returns a callback to call from a pointer-pressed handler (`.OnPointerPressed(...)`) while
  the left button is down: it hands that press to Avalonia's `Window.BeginMoveDrag`, so the platform's own move loop runs,
  as it does for the title bar (with its snapping). Called at any other time (no press being handled, another button,
  a press in a popup such as a flyout, or outside a window) it does nothing. A `Button`'s click comes on release, too late: use a press.
- **`UseWindowAspectRatio(widthOverHeight)`** keeps the window's client area at the ratio while the component is mounted:
  it resizes the window when the lock applies (keeping its width) and after each resize the user makes (keeping the
  dimension the user changed more). Several hooks on one window stack: the last mounted (or whose ratio changed last)
  wins, and unmounting restores the one before; `null` lifts the lock while it is the last. A maximized, minimized or
  full-screen window, and one sized to its content, are left alone until it is back to a normal state sized by hand;
  `MinWidth`, `MaxHeight`… win over the ratio. A
  ratio that isn't finite and greater than 0 throws `ArgumentOutOfRangeException`.
- **`UseIsCovered()`** is `true` while the window certainly shows nothing: minimized, or hidden. Avalonia reports no
  z-order or occlusion, so a window behind other windows reads as not covered: like Reactor's, a hint for pausing work
  nobody can see, not pixel-accurate occlusion.

<!-- snippet: platform-window-chrome -->
```csharp
public static Element Player(RenderContext ctx)
{
    var drag = ctx.UseWindowDragMove();   // moves the window from a press, as its title bar does
    ctx.UseWindowAspectRatio(16.0 / 9.0); // the window keeps the video's shape while mounted
    var covered = ctx.UseIsCovered();     // minimized or hidden: nothing to draw
    return VStack(
        Border(TextBlock("Now playing"))
            .Background(Theme.CardBackground)
            .OnPointerPressed((_, _) => drag()),
        TextBlock(covered ? "Paused while hidden" : "Playing"));
}
```

On the headless platform (tests, and the devtools): `UseOpenWindow` opens headless windows; `UseWindowDragMove`'s
callback starts nothing (headless has no move loop); `UseWindowAspectRatio` resizes the window as above; `UseIsCovered`
follows minimized and hidden. The feel of a real drag and of a resize under the lock is for a real window to show.

## Focus

`UseFocus()` returns a `FocusManager` (in `Isotope.UI.Hooks`; the same one on every render) that knows a form's fields
by name, in the order they are registered. `.Focus(manager, name)` registers a `TextBox` or `NumericUpDown`, and
`autoFocus: true` focuses it once it is in the window (when it mounts, not on later renders). Then:

- `FocusField(name)` focuses a field, and `FocusFirst(names)` the first of the names that is a field (a validation's
  invalid fields, say);
- `FocusNext(name)` and `FocusPrevious(name)` move along the order (with `null`, to the first or the last field);
  `FocusNext` from the last field calls the handler given to `SetSubmitHandler`, so Enter can submit.

<!-- snippet: platform-focus-form -->
```csharp
public static Element SignUp(RenderContext ctx)
{
    var fields = ctx.UseFocus();                  // the same FocusManager on every render
    var (name, setName) = ctx.UseState("");
    var (email, setEmail) = ctx.UseState("");
    var (sent, setSent) = ctx.UseState(false);
    fields.SetSubmitHandler(() => setSent(true)); // Enter on the last field submits
    Element Field(string field, string text, Action<string> set) =>
        TextBox(text, set, placeholderText: field)
            .Focus(fields, field, autoFocus: field == "Name")
            .OnKeyDown((_, e) => { if (e.Key == Key.Enter) fields.FocusNext(field); });
    return VStack(8,
        Field("Name", name, setName),
        Field("Email", email, setEmail),
        TextBlock(sent ? $"Signed up {email}" : ""));
}
```

`UseFocusTrap(isActive)` returns a `FocusTrapHandle` (the same one on every render); `.FocusTrap(handle)` puts it on a
container. While `isActive` is true the focus can't leave the container: Tab and Shift+Tab cycle inside it (its
`KeyboardNavigation.TabNavigation` is `Cycle` while the trap holds it, and as it was after), and a click or a
`Focus()` call that would take the focus outside is refused. When `isActive` turns false, or the container leaves the
window, the focus is free again. A trap inside another trap keeps the focus in the inner one while both are active.

`.FocusTrap(handle)` and `.Focus(..., autoFocus: true)` do their work when the control mounts (as `.OnMount` does), so
put a trap on its container from the first render and turn it on and off with `isActive`; a `.FocusTrap` added to a
control already on screen does nothing. After either, add your own mount action with `.OnMountAdd`: `.OnMount` replaces
theirs.

The trap doesn't move the focus in when it activates, nor give it back when it is released, and Escape means nothing to
it, as upstream's: focus a control inside with `UseElementFocus` (below, as the panel opens), and close on Escape with
`.OnKeyDown`.

<!-- snippet: platform-focus-trap -->
```csharp
public static Element ConfirmDelete(RenderContext ctx)
{
    var (open, setOpen) = ctx.UseState(false);
    var trap = ctx.UseFocusTrap(open);              // keeps the focus in the panel while it is open
    var (cancel, focusCancel) = ctx.UseElementFocus();
    ctx.UseEffect(() => { if (open) focusCancel(); }, open); // the trap doesn't move the focus in
    return VStack(8,
        Button("Delete…", () => setOpen(true)),
        Border(
            VStack(8,
                TextBlock("Delete the file?"),
                HStack(8,
                    Button("Cancel", () => setOpen(false)).Ref(cancel),
                    Button("Delete", () => setOpen(false)))))
            .FocusTrap(trap)
            .OnKeyDown((_, e) => { if (e.Key == Key.Escape) setOpen(false); })
            .IsVisible(open));
}
```

A popup (a flyout, a menu, a `ContentDialog`) isn't inside the container that opened it. Where Avalonia shows popups as
top levels of their own (the desktop platforms) the trap lets the focus go into one; with overlay popups (Avalonia's
`OverlayPopups`, and on mobile and in the browser) it refuses it, as upstream's does in WinUI. A `ContentDialog` keeps
Tab inside itself: don't put a trap around one.

Three namespaces have a `FocusManager`: `Isotope.UI.Hooks` (this one), `Isotope.UI.Input` (focus through an element
ref, [UseElementRef](writing-components.md#useelementref)) and Avalonia's `Avalonia.Input`, as Reactor has the first two.
A file that imports two of them and names one aliases it: `using FocusManager = Isotope.UI.Hooks.FocusManager;`.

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
- **`UseReducedMotion`** reads Windows' setting as upstream does, through the desktop package's service, and is
  `false` where no service reads it (above).
- **`UseHighContrastScheme`** stands in upstream's names for a dark or a light scheme where the platform names none,
  so it is `null` exactly when high contrast is off, as upstream's. It may be called with `UseHighContrast` (upstream
  asks for one or the other).
- **`UseAnnounce`** sets a live region's text; upstream raises WinUI's notification event first, which Avalonia 12
  doesn't have, and falls back to the same live region. A repeated message is announced again (upstream's fallback
  doesn't). Upstream's region is in the raw view of the automation tree; this one is in the control view, as live
  regions on the web are, so a screen reader that browses the window can also reach the last announcement.
- **`UseOpenWindow`** returns Avalonia's `Window` (upstream: `ReactorWindow`) and takes the title, the root and the size
  as parameters: Isotope has no `WindowSpec` yet. It opens nothing under a lifetime that isn't a desktop one (upstream
  has only desktop windows).
- **`UseWindowDragMove`** starts the platform's move loop from the press being handled (Avalonia's `BeginMoveDrag`), so
  call it from a pointer-pressed handler; upstream polls the cursor until the left button is released, so it can also be
  started outside a press, and it has no snapping.
- **`UseWindowAspectRatio`** corrects the size after each user resize (Avalonia has no hook into the drag itself, where
  upstream constrains it), so the edge can be seen to settle; it also sizes the window to the ratio as the lock applies
  (upstream waits for the next drag), and the ratio is the client area's (upstream's default is the whole window's).
  A bad ratio throws during the render (upstream: from the effect, in a window), and a window the user can't resize
  (`CanResize = false`) takes the lock without complaint (upstream throws for `NoResize`).
- **`UseIsCovered`** reads minimized or hidden (upstream: Windows' z-order changes, so a window another one moved above
  reads as covered there and not here).
- **`UseFocusTrap`** cycles Tab and Shift+Tab inside an active trap, as upstream's docs say; upstream's only refuses the
  move out, so the focus stops at the first or last control. A popup that is a top level of its own (on desktop) is
  outside the trap's reach, as another window is in upstream's.
- **`UseFocus`'s `.Focus(...)`** registers a `TextBox` or a `NumericUpDown` (Reactor's `NumberBox`).

Not on Avalonia (yet):

- `UseIntl`: upstream's `IntlAccessor` isn't vendored.
- `UseSystemBackButton` (Avalonia has `TopLevel.BackRequested`), `UseTrayIcon` (Avalonia has `TrayIcon`) and the file
  pickers (Avalonia has `StorageProvider`): later issues.
