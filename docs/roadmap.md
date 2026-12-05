# Roadmap: the first alpha

The developer's plan (2026-12-01): finish the Reactor → Avalonia core before more migration work, and release a first
`-alpha` package. The milestone **v0.1.0-alpha.1** holds an issue per item below; pick work from it first.

## What the alpha is

- **A usable core for new apps:** Isotope's element model, the controls Avalonia has, commands, the common hooks, and
  basic animation. The API may still change; the alpha's notes say what works and what doesn't.
- **Packages:** `Isotope.UI.Avalonia`, `Isotope.UI.Avalonia.Desktop` and `Isotope.UI.Devtools`. The migration analyzer
  and the MCP server stay unpublished until after.
- **Version:** `0.1.0-alpha.1`, then `alpha.2`…; `preview` later.
- **Real windows:** the sample app's checklist passes on Windows and Linux before the alpha; macOS (#62) after.
- **Publishing** stays the developer's: the tag and the NuGet account (docs/releasing.md). A `v*` tag publishes the
  three packages, and untagged builds are `0.1.0-alpha.0.<height>`, which NuGet orders below `0.1.0-alpha.1` (#240).
- **The alpha's notes:** [`CHANGELOG.md`](../CHANGELOG.md) and [the known issues](known-issues.md).

## Frozen until after the alpha

- **Migration tooling:** no new work. Its tables follow only when a library feature lands (renames.json,
  reactor-controls.json), and CI's samples job stays as a regression gate. The migrate-reactor tool (#221) is parked
  as draft PR #222.
- **Upstream's samples** never come into the repo (CLAUDE.md).

## The work, in order

What blocks upstream's samples most set the order within each area (measured: FINDINGS, "What blocks upstream's
samples", 2026-12-01).

### A. Element basics

- #200 per-control resources (`.Resources(...)`), #199 per-subtree theme (`.RequestedTheme(...)`)
- #195 TextBox selection
- #223 common members: `Header` on Slider and ComboBox, TextBox `TextWrapping`, Slider `StepFrequency`, scroll
  modes, `SubtleButton`
- #224 app and host API: `IsotopeApp.PrimaryWindow` and `IsotopeApp.Windows` (Avalonia's `Window`, whose `Closed`
  stands for `IsotopeWindow.Closed`), `IsotopeHostControl.Reconciler`

### B. Controls Avalonia has

- #225 Flyout, ContentFlyout, MenuFlyout, Popup (done; Reactor's `.WithFlyout(...)` is #250)
- #226 DropDownButton, SplitButton, ToggleSplitButton (done; any flyout as the drop-down, #256, done)
- #227 Canvas, UniformGrid, RelativePanel, Line, Path (done; the factory stays `Path2D`)
- #228 PasswordBox, Calendar (CalendarView, CalendarDatePicker), PipsPager (done; `PasswordBox(...)` is a TextBox with its `PasswordChar`)
- #229 Carousel (FlipView), RefreshContainer, GridView/ItemsView/ItemsRepeater (done; `GridView(...)` is a ListBox over a WrapPanel, `ItemsView` a ListBox; ItemsRepeater waits on the separate package)

### C. Commands

- #193 StandardCommand (done), #205 CommandHost (done; a host's shortcut runs while the focus is inside it, nearest host first)

### D. Hooks

- #230 UseFocus, UseFocusTrap (done; Tab cycles inside an active trap)
- #231 UseReducedMotion, UseHighContrastScheme, UseAnnounce (done: the two preferences come from a platform service,
  which the desktop package registers on Windows; the core reads no OS)
- #232 UseOpenWindow, UseWindowDragMove, UseWindowAspectRatio, UseIsCovered (done; on Avalonia's API only: the drag is
  `BeginMoveDrag` from a press, the ratio is kept after each user resize, covered means minimized or hidden)
- #233 UseMemoCells and its variants (done; upstream's hooks compiled as they are, with their tests)

### E. Animation (basic)

- #234 spike: how Reactor's animation maps onto Avalonia's (done: property transitions, one transform per channel;
  transforms pivot on the centre)
- #235 Opacity, Scale, Translation and Rotation, and their transitions (done). Layout animation, springs and interaction
  states come after the alpha.

### Readiness and release

- #236 a public API snapshot test (done: `api/` lists the three packages' public API; the tests fail on a difference)
- #237 docs pass, and the README's status (done: a guide index, an async data page, a heading per area in Writing
  components, the README's status brought up to date)
- #238 the sample app shows each area (done: ten new pages, 23 in all, each with checklist lines and a headless test)
- #239 real-window checklist runs on Windows and Linux
- #240 release config: `-alpha` versions, the three packages, known issues and a CHANGELOG (done: untagged builds
  are `0.1.0-alpha.0.<height>`; the migration analyzer and the MCP tool are still packed and checked in CI)

## After the alpha

Forms and validation (#201: the engine is in, #319; the reconciler's wiring and upstream's look are #320, and the
setting to show it through Avalonia's `DataValidationErrors` is #321), localization (`UseIntl`, `LocaleProvider`), PropertyGrid, masked text, the tray icon,
the rest of Reactor's animation, macOS's run (#62), the migration tooling again (#221/#222), and what the alpha's users
report.
