# Reactor → Avalonia: findings

Research project: an Avalonia 12 version of microsoft/microsoft-ui-reactor (MIT, WinUI 3 only).

**Updated 2026-11-22 with measured results from Spikes A to D.** Upstream baseline: `28a87225` (UPSTREAM.lock). The first version of this file (a grep survey) is in git history at `2c2baf3`; its estimates are replaced below.

Detailed reports:

| Report | Topic |
|---|---|
| `docs/spikes/A-engine-compile.md` | how much of the engine compiles without WinUI |
| `docs/spikes/B-upstream-churn.md` | how fast upstream moves, and where |
| `docs/spikes/C-uno-and-upstream-openness.md` | how Uno did it; how open upstream is |
| `docs/spikes/D-flex-slice.md` | FlexPanel on Avalonia over upstream's Yoga |

## Recommendation: how to stay in sync

**A separate repo that imports upstream files through a scripted, deterministic pipeline, sorted into three tiers, pulled weekly with a per-PR report.** Not a git-merge fork, not a hard fork, and not a core/platform split proposed upstream.

| Tier | What | How it syncs | Size today (measured) |
|---|---|---|---|
| **1. Verbatim** | Yoga, most of Data, the helper files that compile unmodified (including Navigation and Localization), upstream's Yoga tests | The import script diffs baseline → new upstream commit on these paths, copies them (or keeps linking them), builds, and runs upstream's own tests for them. | 74 files, 12,957 lines compile unmodified (Spike A); 780 upstream Yoga tests pass unmodified (Spike D) |
| **2. Verbatim + transforms** | Engine files that need aliases, shims, mechanical rewrites, our layer providing upstream's member names, or small edits turned into transforms: KeyedListDiff, most of Validation and Hooks, RenderContext's hooks core, ChildReconciler | The same import, plus deterministic transforms (text rules, plus an optional Roslyn step, #4). No hand patches. A transform that stops matching fails the import loudly. | 770 lines after the 3 rewrite rules, 7,703 lines verbatim given the seam and shims, and the 18 "needs edits" files (7,746 lines, 89 edit lines, 52 of them in 4 files) as candidates for transforms (Spike A) |
| **3. Rewritten, watched** | Element vocabulary, Reconciler, V1Protocol handlers, Hosting, FlexPanel, and RenderContext's ~25 WinUI hooks (window, theme, pickers, tray…) | Written fresh for Avalonia. The weekly sync report lists every upstream PR that touched them, because the compiler can't flag behaviour changes there. | the WinUI-heavy layer stubbed in Spike A: 66 files, 43,428 lines (split table in the Spike A report); 69% of engine PRs also change this layer (Spike B) |

**Why this shape:**

- **Upstream's engine is not a quiet core** (Spike B).
  - Engine files take 14% of `src/Reactor` churn: 35 commits and 5,067 lines in 13 weeks.
  - 28 of those 35 commits hit `RenderContext.cs` or `ChildReconciler.cs`, the two hottest engine files that need edits here (12 and 5 edit lines, Spike A). Six Hooks and Validation files need 16 more edit lines between them.
  - So the hot files need a mechanism that survives weekly change without hand patches. That is what transforms are for.
- **Text sync is cheap; semantic sync is the cost.**
  - A weekly engine-only pull is a median of 2 files and 63 lines; 10 of 13 weeks had any change at all.
  - But 69% of engine PRs also change the WinUI layer we rewrite, and only 11% touch no other source code.
  - Each pull means reading 2 or 3 PRs a week and porting their WinUI half by hand. *(Judgement: 1 to 3 hours a week while upstream keeps its current pace.)*
- **A git-merge fork like Uno's doesn't fit us** (Spike C).
  - Uno compiles 83% of `src/Reactor` with 5 patched files *because* it keeps WinUI's API.
  - With an Avalonia-native API, our tier 3 is a rewrite, and a merge-based fork would conflict on every upstream change to it.
  - Even Uno's best case is 13 days behind and has been stuck 11 days on 2 conflicts, one of them upstream's .NET 11 SDK bump.
- **A hard fork throws away about 380 engine lines a week** (Spike B): keyed-child fixes, a validation rework (#1270, the largest single share), and allocation, diagnostics and picker changes in RenderContext. We would be re-deriving those fixes ourselves.
- **Proposing a core/platform split upstream isn't realistic** (Spike C).
  - Upstream's specs reject an abstractions layer (062) and make anything but Win32 a non-goal (036).
  - Uno's port was sent off to be hosted elsewhere.
  - Decided 2026-11-23: we treat upstream as locked and send nothing upstream.
- **Paths are stable enough for path-based import:** no engine file has been renamed, moved, split or deleted since 2026-04-17 (Spike B). The import script still has to flag new and renamed files, and fail on includes that silently match nothing (a trap Uno hit: 74 files dropped with a green build).

**The price of tiers 1 and 2:** our Avalonia layer has to present upstream's *member names* to the engine: 226 members on 55 types, mostly `ElementModifiers` (54), `Reconciler` (33), `ReactorWindow` (16) and `Element` (10) (Spike A, `spikes/A-engine/seam.json`). The *value types* can be Avalonia's (`Thickness`, `IBrush`), so this fits decision 2 (Avalonia-native API) everywhere except RenderContext's public WinUI-typed hooks, which go to tier 3.

## Spike A: how much of the engine compiles without WinUI (measured)

A `net10.0` library links upstream files, never copies them. The WinUI-heavy layer is replaced by generated stubs; then come aliases, shims, a mechanical import rewrite, and finally edits.

- **The 50 candidate files (18,025 lines) aren't self-contained.** Followed to closure they pull in 165 files and 71,086 lines, 80 of which reference WinUI. The engine's input type is upstream's own `Element`, which shares `Element.cs` (8,141 lines) with about 160 WinUI-typed records.
- **With the WinUI layer stubbed,** 117 upstream files (29,176 lines) were linked:

| Outcome | Files | Lines |
|---|---|---|
| Compiles unmodified | 74 | 12,957 |
| After the mechanical rewrite (3 regex rules) | 4 | 770 |
| Verbatim, given our layer provides the seam | 15 | 5,818 |
| Verbatim plus WinUI-concept shims | 6 | 1,885 |
| Needs edits (89 edit lines) | 18 | 7,746 |
| Rewrite (`Hooks/UseAnnounce.cs`, a generated WinUI wrapper) | 1 | 173 |

- **73% of the linked lines need no edits.** Yoga's 5,046 lines are completely free.
- **The seam is 226 members on 55 types; the shim surface is 52 members on 14 WinUI-concept types** (pickers, `UISettings`, `DispatcherQueue`, focus/key args…).
- **Upstream's public hooks expose WinUI types** (`PickFileResult`, `FocusState`, `SystemBackdrop`, `Window` parameters), so a verbatim RenderContext would leak WinUI-named shims into our public API.
- **C# 15 files compile unmodified with the .NET 11 SDK** (pinned since 2026-11-22). Under the earlier net10 pin each `closed` hierarchy needed an edit; the step 3b total was the same either way (567).
- **The edit count is a lower bound:** implementing the seam will type-check more expressions.

## Spike B: how upstream moves (measured, 13 weeks to 2026-11-22)

- 334 mainline commits, all squash merges with PR numbers (3.6 a day).
- Engine (E) 35 commits and 5,067 lines; WinUI layer 96 commits and 20,286 lines; the rest of `src/Reactor` 10,626 lines; tests 148,478 lines.
- Engine churn is well down from the March to May build-out (6.6 commits a week) to 2.6 a week now, but rising again within the window: 6 commits in W35 to W40, 29 in W41 to W47.
- Hot files: RenderContext (16 commits), ChildReconciler (12), KeyedListDiff (3). Yoga had one PR, a facebook/yoga resync. FlexPanel had none.
- Coupling: 69% of engine commits also touch the WinUI layer.
- First real sync delta (`28a87225` → `14172dce`): 2 commits, nothing in `src/`.

## Spike C: Uno, and upstream's openness (researched)

- **The "Reactor runs on Uno" claim holds:** Uno Platform 7.0 ships it, in preview. Microsoft didn't retarget Reactor, though: **Uno maintains a fork** (`unoplatform/Uno.microsoft-ui-reactor`), shipped as `Uno.Microsoft.UI.Reactor`.
- **Its sync mechanics:** a nightly merge bot, a "don't modify Microsoft's files" rule with a patch ledger, build checks against silently-empty includes, and triage of new `Hosting/` files. Worth copying (MIT).
- **Upstream's stance:** the maintainers asked Uno to host the port itself. Specs 062 and 036 reject in-repo abstraction and non-Win32 windowing. Upstream's own `docs/research/compare/avalonia.md` treats Avalonia as a competitor.

## Spike D (reduced): FlexPanel on Avalonia 12 (built and run)

- Upstream Yoga (10 files, 5,046 lines) is linked verbatim under a 415-line Avalonia port of `FlexPanel.cs` (978 lines upstream).
- **780 of upstream's Yoga tests (35 of 36 files, linked verbatim) pass on net10.0 with no WinUI.**
- **14 Avalonia headless FlexPanel tests pass**, 794 in all. 11 of 11 behaviours were proven to fail when broken. A clean clone of `main` at `7f5670f` on SDK 11.0.100 passes 794 of 794, and re-runs Spike A to exactly 567 errors.
- **Leaks:**
  - An explicit `Width` beats flex-grow at Arrange (the same as upstream on WinUI).
  - A child's own Width, Height, Margin or Visibility change doesn't reach the panel by itself in Avalonia, where WinUI re-measures the parent. The port registers those properties with `AffectsParentMeasure`; review pass 2 found this.
  - Avalonia 12 lays out on the render tick, so headless tests pump the dispatcher.
  - Avalonia.Headless.XUnit needs xunit v3 3.2.x, while upstream is on 4.0.3.
- **Not run:** the hooks, controlled `TextBox` and keyed-list half of the slice. It needs our layer to implement the Spike A seam first. See "Decisions taken while you were away".

## Still true from the first survey

- **WinUI is in the public contract:** `IElementHandler<TElement,TControl> where TControl : UIElement`; `Reconciler.Mount` returns `UIElement?`; `Element.cs` records carry WinUI types. There is no plug-in route.
- **Friction points for the rewritten layer:**
  - The property model: DependencyProperty → StyledProperty/DirectProperty; change-echo suppression; pooled-control reset.
  - Control gaps: NavigationView, TabView, ItemsView, ItemsRepeater and InfoBar have no 1:1 Avalonia equivalents.
  - Styling and theming: Avalonia selectors and ControlTheme vs ThemeResource.
  - Hosting: window, title bar, backdrop and MSIX are Windows-specific.
- **Other upstream projects:** Reactor.Advanced (44k lines, Win2D/WinAppSDK), Devtools 9.6k, Analyzers 22k, Cli 11k, Wrappers.Generator 3.5k. All are out of scope so far.
- `src/Reactor.Wrappers.Generator` might generate much of the element/handler layer from Avalonia metadata. Still unexamined.

## Decisions taken while you were away (from 2026-11-22 23:09)

| What | Options | Chosen | Why |
|---|---|---|---|
| Spike D scope | full slice (hooks, TextBox, keyed list, FlexPanel) / FlexPanel and Yoga only | **FlexPanel and Yoga only** | The engine half needs the 226-member seam implemented; it wouldn't fit, and a half-done seam would measure nothing |
| Review depth for spike tooling (A) | two passes (high, medium) / one pass at medium as chore | **one pass, medium** | measurement tooling, not product code; all 9 findings fixed and re-measured |
| Review of the B and C report docs | one medium pass / checked against the agents' output | **checked by hand, pass waived** | they transcribe agent measurements; recorded in the merge commit |
| Spike D review | per PROCESS: high then medium | **as PROCESS** | it ports product code with tests |
| xunit version for Spike D | upstream's 4.0.3 / 3.2.2 | **3.2.2** | what Avalonia.Headless.XUnit 12.1.6 is built against; upstream tests ran unchanged |
| Screenshots | real window / headless render | **headless render** | a real window is ask-first |
| SDK after you installed 11.0.100 | keep the net10 pin / pin 11.0.100 | **pinned 11.0.100**, targets stay `net10.0` | you had said you would install it; it was open question 3; upstream and Uno both hinge on it |
| Spike D review findings on behaviour inherited from upstream (ambient Yoga mode) | fix in our port / keep upstream parity | **keep parity**, logged as upstream-fix candidates (superseded by #9: fixed in our port as an intended divergence) | a tier 3 file is easier to watch when it diffs cleanly against upstream |

## Decisions on the open questions (2026-11-23)

1. **Three-tier import strategy: adopted.**
2. **Upstream's member names on the engine-facing seam, with Avalonia value types: adopted.**
3. **Next session:** the engine half of Spike D (a minimal Avalonia `Reconciler`/`Element`/`ElementModifiers` implementing the seam, then `UseState` plus a button, a controlled `TextBox` and a keyed list) and a `tools/sync` import script. Agreed.
4. **GitHub remote:** you will create a private repo; then add it as `origin` and push.
5. **Upstream is treated as locked (user, 2026-11-23):** substantial changes are unlikely to be accepted, so we plan as if we can't change upstream at all. We send no contributions or issues.
   - Every gap is ours to absorb: transforms on import, the tier 3 rewrite, or fixes in our own port.
   - The two inherited FlexPanel ambient-mode bugs get fixed in our port (tier 3) if we hit them, and are noted as a divergence from upstream.
   - The earlier list of upstream-change candidates is withdrawn.
6. **Targets stay `net10.0` (LTS);** the .NET 11 SDK is installed for the C# 15 compiler only. *(Since #67, 2026-11-25:
   the packages target `net9.0`, `net10.0` and `net11.0`.)*
7. **Upstream model: vendor and regenerate.** There is no private fork and no submodule.
   - `upstream/` is a git-ignored cache.
   - Tier 1 and tier 2 files are vendored into our repo after transforms, and never edited by hand. CI regenerates them from the pinned commit and fails on any difference.
   - A sync is a regeneration, not a merge. A transform that stops matching fails loudly, and the tier 3 paths get a report of the upstream PRs that touched them.
   - Why not a fork: a fork of a public repo can't be private on GitHub, and a merge-based fork only fits a tree that mirrors upstream's (Uno's case, not ours).
   - Why not a submodule: `UPSTREAM.lock` already pins the commit, and a submodule adds friction and keeps builds dependent on upstream.
   - The harness is #3, and #6 runs the regeneration check.

## Repo state at the end of the session

- Everything is merged into `main` (this file included); no other branches or worktrees were left. The clean run above is of `7f5670f`, the commit before this file.
- Merged: the repo setup, Spike A (plus review fixes), the Spike B and C reports, the .NET 11 SDK pin, and Spike D (plus two review rounds).
- `upstream/` is still at `28a87225` with a clean status. Its `origin/main` has been fetched to `14172dce`.

## Upstream sync 7020f0c8 → 02d8c28e (issue #327, 2026-12-12)

- **Range:** 9 first-parent commits (2026-12-03 to 2026-12-11), taken to upstream's latest instead of the issue's
  7d7284f9: the 6 after it are dependency bumps outside the vendored paths. No vendored file changed, was added or was
  removed (266 vendored files); upstream's 780 Yoga tests pass. Report: `docs/sync/7020f0c8-02d8c28e.md`.
- **Paths to classify:** upstream added `tests/Reactor.Tests/ModifierLayeringTests.cs` and
  `tests/Reactor.AppTests.Host/SelfTest/Fixtures/LayeredModifierPrecedenceFixture.cs`. Both test Reactor's per-layer
  modifier code in its reconciler (tier 3 here), so they stay not imported, under the `tests/**` rule.
- **Spike A's error counts:** unchanged, 482 at step 3 and 434 at step 4 (`run-spike.mjs`, measured).
- **Migration baseline, measured again:** unchanged (`measure-samples.mjs --write-baseline`, 36 projects,
  358 files). Compile errors are 13,697 before the fixes and 2,518 after; 141 of 358 files and 3 of 36 projects build.
  Only the baseline's upstream commit moved.
- **Tier 3, read: upstream PR #1787, nothing to port.** In Reactor a flyout decorator or keyed `Memo` puts its own
  modifiers on the control of the element it wraps, and each layer applies its own bag. The wrapper applies last at
  mount, so its value showed; but an update that changed only the inner value wrote it over the wrapper's, and
  dropping the wrapper's value cleared the property. #1787 masks each layer's bags with the fields a layer above
  declares, so the wrapper wins on every update too, with extra rules for the inline-edge margin families and a
  Border's background. Isotope has neither half of the problem:
  - `Reconciler.Unwrap` merges a flyout wrapper's modifiers with its target's into one set before the update compares
    old and new, so an update writes what a mount of the same render writes. Two new tests check each update against a
    fresh mount: a wrapper and a target through seven renders (widths, backgrounds and padding modifiers on both, and a
    padding member on the target that comes back when the wrapper's modifier goes), and two nested wrappers through
    five.
  - A `MemoElement` mounts its own `Border`, so it shares no control with what it wraps. Isotope has no inline-edge
    family yet (`MarginInlineStart` and the like), and no interaction-state brushes on a shared target.
  - **The winner differs, as before:** Isotope's target wins, key by key (`ChildDiffTests`, since #1), and Reactor's
    wrapper wins. `what-wins.md` didn't say Reactor decides differently; it does now, and the migration guide lists it
    with the other differences. Kept as is, as the reviewed rule (#304–#306); flipping it to Reactor's order means turning
    both merges in `Unwrap` around (between wrappers, and with the target) and is the developer's call.
- **Tests:** library 2,886 → 2,888 per framework. Breaks (`tools/breaks`), all caught: an update that applies only
  the target's modifiers fails both tests (B1); the wrapper's modifiers over the target's, Reactor's order, fails the
  first (B2); the outer wrapper's over the inner one's fails the nested test (B3); and an update that clears the
  padding when the wrapper's goes, instead of writing the target's member again, fails the first (B4).
- **Review:** medium, 5 findings, all nits, all fixed: the target's member and a target padding modifier added to
  the first test, the nested test added, the `what-wins.md` row limited to modifiers, and two wording fixes here.

## The sample app's Forms page (issue #333, 2026-12-11)

- **Why:** forms and validation (#201: #319, #320, #321, #331) landed after #238 gave the sample app a page per area, so
  the real-window checklist (#239) had no line for a form field's border and messages, a rule across fields, a
  visualizer or Avalonia's look. The developer asked for the page before #239's runs (2026-12-11).
- **Done:** a **Forms** page after Numbers (24 pages): a sign-up form whose editors validate themselves (required,
  email, a range on a number box, a minimum length, a check box that must be ticked), a warning and a rule across fields
  on the passwords (`ValidationRule`), a `Summary` visualizer shown once the form is sent, **Sign up**
  (`MarkAllTouched`, then `IsValid`), **Start again** (`ResetAll`), and a switch for
  `ValidationDisplay.UseDataValidationErrors`. Seven checklist lines (139 in all, `grep -cE '^- \[( |x)\]'`), and the
  window lines list it. Measured headless while writing the lines: a field joins all its messages with " • " (an empty
  password gave "Choose a password • At least 8 characters", so the page keeps only the length rule), and in Reactor's
  look a warning's border is in the caution brush but its text under the field in the error brush, as upstream's
  `ApplyFormFieldDescription` does; the checklist says so.
- **Review** (high): the summary listed a password warning after a sign-up went through (fixed: it lists errors only);
  Password again was required with nothing checking it was filled in (fixed: a rule); an emptied Age box kept the last
  number, so the form signed up (fixed: the age is then missing, and required); the setting's doc said to set it once at
  startup while the page switches it (fixed: the doc says a later change shows on each field's next render, as #331's
  tests show). Each fix is in the test.
- **Review** (medium, all nits, fixed): the switch is app-wide and stays as left (the page says so); the result line
  stayed "Signed up as …" while the form was edited (an edit puts it back to "Not sent yet"); the age rounded halves to
  even while the box's `F0` shows them away from zero (it rounds as shown); the test now checks Avalonia's look on the
  number box, each message shown once, and a warning under its field, not in the box; the side text said a warning's
  text takes its brush (it says the text is red, the border the severity's).
- **Tests:** library 2,885 → 2,886 (`SampleAppTests.Forms_page_…`: no message until a field is left; the number box's
  own text box and the password-again rule show theirs once left; **Sign up** shows every message and the summary; a
  filled form signs up with a password warning showing; in Avalonia's look a text box's error is its
  `DataValidationErrors`' and the check box's stays under the field). Renders `sample-forms.png` and
  `sample-forms-avalonia.png`.

## Validation: the editors that can't show `DataValidationErrors`, and warnings (issue #331, 2026-12-08)

- **Decided** (the developer, 2026-12-08, both of the recommended options): with
  `ValidationDisplay.UseDataValidationErrors`, (1) an editor whose template has no `DataValidationErrors` keeps its
  messages as text under the field, decided by its template, not by a list of types; (2) only Error-severity messages go
  to `DataValidationErrors`, and warnings and info stay as text under the field.
- **Done:** the field gives the editor only its errors, so a field with only warnings gives none (no `:error`). Its
  description shows the description, or its warnings and info when they show (joined with " • " as upstream's, in the
  brush of the highest severity among them: with no border to tell them, a warning mustn't look like an error), when the
  editor shows the errors; otherwise all its messages, as before. Whether the editor shows them is its template's: a
  `DataValidationErrors` whose templated parent is the editor, or a part of the editor's template whose
  `DataValidationErrors.Errors` the template sets (measured headless on 12.1.6's Fluent theme: the text box, combo box,
  numeric up-down, date and time pickers, slider and masked text box have one of their own; the auto-complete box's is
  its text box's, whose errors the template binds to the box's; the numeric up-down's and date picker's inner text boxes
  have theirs unset). Not a part's whose errors the template leaves alone (it shows the part's own), nor one inside
  content the editor presents (a text box in an expander shows its own errors). False for a control with no template or
  none applied yet. It is checked when the template is applied (an own part is there then, so the message leaves the
  field in that layout pass, with no frame showing it twice) and again after layout, at `Loaded` priority (a part's own
  template is applied while it is measured: the auto-complete box's moves one frame later), and the same two ways when a
  field takes the editor. The answer is kept per editor; the field is shown again (no render) when it changes, while
  that editor is still its own, and stops being told when its editor is replaced or it unmounts (only that field:
  another that has taken the editor since keeps hearing). While no field watches the editor, applying its template
  checks nothing.
- **Review** (high): the check counted a `DataValidationErrors` anywhere below the editor, so an expander holding a text
  box hid the message from under the field while the expander showed none (fixed: the template-part rule above, measured
  first, with tests for the expander and the auto-complete box); the check ran only after layout, so a frame showed the
  message twice (fixed: checked as the template is applied too, tested with one layout pass and no jobs); a field's
  cleanup dropped the watch of another field that had taken the editor (fixed); the docs said "only its description"
  beside the warnings that show there (fixed); FINDINGS named where the developer answered (removed). Waived: a note for
  apps that wrapped such fields in a visualizer after #321 (not released yet).
- **Review** (medium): any part's `DataValidationErrors` counted, though a part the template gives no errors shows its
  own (fixed: only one whose errors the template sets, tested with a slider whose template is a bare text box); an
  editor whose template was applied before the field looked was never checked after layout (fixed: a field that takes an
  editor checks it both ways, tested with an auto-complete box styled in a hidden holder); applying a template checked
  even with no field watching (fixed); warnings under the field were in the error brush (fixed, tested); a long doc line
  and a doubled comma (fixed). Waived: turning the setting on or off shows on the next render, as its doc says to set it
  once at startup.
- **Tests:** library 2,876 → 2,885 (`ValidationDisplayTests`: a check box keeps its message under the field and still
  gets the error; a slider with a template of its own keeps it there while the Fluent slider wouldn't, and so does one
  whose template is a text box given no errors; a text box mounted before it's shown has its message under the field,
  then in its template once shown; the message leaves the field in the layout pass that applies the template; an editor
  templated before the field looked is checked again after layout; a text box in an expander's content leaves the
  expander's message under the field; an auto-complete box shows it through its text box; only errors go to the editor,
  a warning beside an error and warnings and info alone staying under the field in the warning brush).

## A flaky upstream stress test (issue #328, 2026-12-08)

- **What failed:** upstream's `ThreadSafeHookTests.Stress_Rapid_Render_Cycles_With_Background_Writers` ("Counter should
  have been incremented"), once, on CI's ubuntu library job on net9.0 (#326's run; net10.0 and net11.0 passed in the
  same job). Each of its three background writers signals that it started before its first write, and the test cancels
  them right after 200 render cycles, which take well under a millisecond: on a busy runner the counter writer's first
  `setCount` could come after the cancellation, so the count stayed 0.
- **Done:** transform rule `test-ThreadSafeHook-stress-first-write` waits up to 5 s before cancelling until `writeCount`
  is past 1 (the writer increments before each `setCount`, so a second increment means the first `setCount` returned),
  on the same line, so the file keeps upstream's line numbers; the file moves to tier 2. A run that isn't stalled waits
  no longer, and a wait that runs out fails with its own message, not the flake's (the review's one nit).
- **Proved by forcing the race** (net9.0): with the counter writer's first write delayed 500 ms, the test fails with the
  rule's wait taken out (break R1) and passes with it in (R2). The class's 19
  tests pass; `tools/sync --check` passes.

## Validation, part 3: Avalonia's look through `DataValidationErrors` (issue #321, 2026-12-08)

- **Done:** `ValidationDisplay.UseDataValidationErrors` (Isotope's own, off by default; set once at startup, read on
  each render). With it on, a form field gives its field's messages, all of them in order, to its editor with Avalonia's
  `DataValidationErrors.SetErrors` while they should show (the same `showWhen`), and `ClearErrors` when they go, when
  its editor is replaced or when the field unmounts. It writes no border then, and its description stays under the
  editor without the message. Turned off between renders, a field swaps back to the border and the text.
- **Whose errors the editor holds:** the field remembers the collection the editor holds for its errors. It gives them
  again when their text changes or the editor no longer holds them (something cleared or replaced them), so an equal
  render doesn't rebuild the editor's error template and errors something else cleared come back; it clears them only
  while the editor still holds them, so errors the app set since stay once the field's go. While the field's show, they
  replace any the editor has on each render, the app's included. An error converter set on the editor makes Avalonia
  store the errors again, converted (measured: `GetErrors` returns a new array); the field then compares the editor's
  errors with its texts through the converter, so a converter whose results don't compare equal (a new object each call,
  with no value equality) makes the field give its errors on every render and leave them when they go. Avalonia's errors
  as given (`OriginalErrors`) would avoid that, but that property isn't public.
- **Which editors show it** (measured headless with Avalonia 12.1.6's Fluent theme, the version the library pins:
  `SetErrors` on each control, then whether its template has a `DataValidationErrors` showing the text): text box, combo
  box, numeric up-down, calendar date picker, date picker, time picker, auto-complete box, slider and Avalonia's masked
  text box (Isotope has no factory for it yet) do; check box, toggle switch, radio button, list box and button don't
  (they take the `:error` pseudo-class only), and nor does a panel a component wraps its editor in. The guide sends
  those to a visualizer.
- **Decided** (the developer, 2026-12-08) and done in #331 (below): an editor whose template has no
  `DataValidationErrors` keeps its messages as text under the field; only Error-severity messages go to
  `DataValidationErrors`, warnings and info stay as text.
- **Tests:** library 2,866 → 2,876 (10 on top of main's, which #326 had taken to 2,866; `ValidationDisplayTests`: the
  error given and shown in the template and no border or text, the description kept, every message in order and a picker
  showing it, an equal render keeping the errors, the app's own errors left alone, the app's errors set while the
  field's showed kept when the field's go, the field's errors given again after something cleared them, an error
  converter set later, the setting turned off and on again, and the errors taken off a replaced editor and when the
  field goes).

## Elements' rarely set members in a side bucket (issue #160, 2026-12-05)

- **Measured first** (`ElementMemberMeasurements`, a skipped measurement, run as `CallSiteMeasurements` is: Release,
  `DOTNET_TieredCompilation=0`, net10.0, headless on Linux). Over the sample app with every page mounted, 404 elements
  are recorded on the controls the reconciler mounted (a flyout wrapper's merged into its target's). Elements that mount
  no control of their own (a component's, a function element's) aren't counted, so a member those carry, as
  `ContextValues` can be, may be set more often than the table shows:

  | Member | Set on |
  |---|---|
  | `Modifiers` | 133 (32.9%) |
  | `Attached` | 15 (3.7%) |
  | `ThemeBindings` | 8 (2.0%) |
  | `Key` | 6 (1.5%) |
  | `ContextValues` | 4 (1.0%) |
  | `CallSite`, `ElementTransition`, `ResourceOverrides` | 0 |
  | any of `CallSite`, `ElementTransition`, `ResourceOverrides`, `ThemeBindings`, `ContextValues`, `Attached` | 25 (6.2%) |

  The 1,101-element list of `CallSiteMeasurements` sets none of those six.
- **Done:** those six members moved into an internal `ElementExtras` record behind one reference, as upstream's
  `ElementExtras` (spec 047). The public properties keep their names and `init`, so `with { … }` and the source map's
  `with { CallSite = … }` work as before. A bucket whose members are all null is dropped, so an element that had one set
  and cleared equals one that never had it, and `ShallowEquals` reads none of them when neither element has a bucket.
  `Key` stays inline (the keyed match reads it on every child) and `Modifiers` too (a third of elements set it).
- **What it saves** (`CallSiteMeasurements`, three interleaved rounds, medians of 101 after 20 warm-ups, before on
  `main` and after on the final version, each one run on an idle machine):

  | | Before | After |
  |---|---|---|
  | `TextBlockElement` / `ButtonElement` / `ProgressBarElement` | 224 / 144 / 136 B | 168 / 88 / 80 B |
  | Build of 1,101 elements, nothing stamped | 344,152 B, 0.021–0.024 ms | 276,896 B (−19.5%), 0.021–0.022 ms |
  | Equal render (900 skips), nothing stamped | 353,080 B, 0.181–0.186 ms | 285,824 B, 0.176–0.179 ms |
  | One text per row changed, nothing stamped | 363,480 B, 0.251–0.256 ms | 296,224 B, 0.251–0.255 ms |
  | Build, every element stamped in place | 344,152 B, 0.028–0.029 ms | 364,976 B, 0.037–0.040 ms |
  | Equal render, stamped in place | 353,080 B, 0.187–0.188 ms | 373,904 B, 0.198–0.200 ms |
  | Build, upstream's copying stamp | 552,280 B, 0.045–0.047 ms | 511,448 B, 0.050–0.054 ms |
  | Equal render, upstream's copying stamp | 561,208 B, 0.205–0.211 ms | 520,376 B, 0.214–0.220 ms |
  | Reading 1,101 controls' call sites | 6.2–6.3 µs | 7.0–7.3 µs |

  The bytes were measured again after merging #317, #318, #323 and #324 (main at `0511afa` against the merged branch,
  one run of three rounds each): 800 B more for the 1,101 elements on both sides, from those merges, and the same
  67,256 B saved; the element sizes and the sample app's counts above are unchanged. The times are the idle runs'
  (the machine was shared for the second runs, so their times aren't comparable).

  So an app without stamping allocates 56 B less per element and renders as fast; stamping, on only in Debug with the
  devtools (#155), now pays for it: a bucket of 80 B per stamped element and about 10 µs more for an equal render of
  1,101 of them (6%). Reading both buckets once in `ShallowEquals`, instead of each member through the element, was
  meant to take some of that back; it gave 0.198–0.200 ms against the first version's 0.205–0.206, within what the
  two runs' noise allows. Two stamped renders' elements never share a bucket, so that comparison always reads the
  members. And each member an element sets makes a new bucket (`with` on the bucket), so an initializer that sets three
  of them makes three, where it wrote three fields before (a flyout wrapper's unwrap can set three, one `with` each,
  on each render of a wrapped element); with 6.2% of elements setting any, left as is.
- **Tests:** library 2,857 → 2,866 (2,330 → 2,339 before merging #317, #318, #323 and #324; 8 in `ElementExtrasTests`:
  no bucket when empty, clearing drops it, read-back and copies of all six, record equality, `ShallowEquals` as before
  with each member that takes part declining a skip alone, and the measurement's in-place stamp; and the measurement,
  skipped). `CallSiteMeasurements` stamps in place through the bucket's field now, resolved at run time, so the test
  that calls it fails if the field is renamed.

## Validation, part 2: the wiring and the controls (issue #320, 2026-12-05)

- **Done:** as upstream's reconciler and hosts, a frame of the validation render scope around each component render
  (`RenderComponent`), each reconcile pass (`Reconcile`) and a host's root render, with the claims of a root render
  that failed, rendered null or was cut short by the host's disposal withdrawn. A `.Validate(...)` verdict is tied to
  the control it produced (mount, update, the skip path too, and unmount), also through flyout wrappers (`Unwrap`
  carries each wrapper's validation attachment to its target, each in a slot of its own). A panel's child that carries
  one is never skipped by the child diff's per-element skip, which doesn't take the claim; it goes to the update, whose
  own skip does; the container-level fast paths skip only reused elements, which made no claim. Found by the review of
  the merge with main (2026-12-06): upstream's child diff skips it, so its pass retires the verdict of a field whose
  element is equal to the last render's.
  Differences from upstream, each with a test: an element reused without being rendered again (a memo's) keeps its
  control's verdict, which upstream's update arm withdraws; an attachment a control held before is judged again when
  it mounts again without a render (a memo's element moved); and a list row's attachment is judged when its container
  is realised (the realization frame has a validation frame too), since the render's pass retired its claim before the
  row existed. A row scrolled out of view has no control, so it holds no verdict (known issues). So `UseValidationContext()` shares its context with the components below,
  `.Validate(...)` runs while rendering, and a context's `Changed` waits for the end of the render or pass.
- **The controls** (`Seam/ValidationElements.cs`, our version of upstream's `CompositeLifecycle`): `FormField`'s label,
  editor and description or error, its editor marked touched when the focus leaves it (`LosingFocus`, not a move between
  the editor's own parts); the visualizer's four styles; the rule's message, async rules included. Upstream's records
  have no static constructor of ours, so `Reconciler.TryGetV1Handler` registers their handlers on first use.
- **Differences from upstream,** in the guide and the migration guide:
  - the error border is written above the editor's own (`BindingPriority.Animation`, as the focus trap and the control
    header do) and taken off when the error goes, so the editor's own border comes back. Upstream writes the local value
    and clears it, which would also wipe a border Isotope's table of sources (#305) wrote once and won't write again.
    The border so wins over a setter too (what-wins lists it), an exception to the ranking where setters have the last
    word (#304). **Decided** (the developer, 2026-12-06): kept at `Animation` priority, so the error always shows over a
    setter's `BorderBrush`; to revisit if it gets in the way. The other way is a border under the editor's own values,
    which a `BorderBrush` member or modifier then hides;
  - the visualizer keeps its content's control across renders (upstream's mounts the whole visualizer again on every
    update, which would take the focus from a text box being typed in);
  - the `InfoBar` style is a card in the severity's background: Avalonia has no InfoBar;
  - `.Immediate()` changes nothing: Avalonia's `NumericUpDown` reports each keystroke that parses (measured headless:
    typing `7` reported 7 with the focus still in the box, with and without `.Immediate()`).
- **Docs:** `docs/guide/forms-and-validation.md`, its examples tested regions (`ValidationExamples`,
  `ValidationExampleTests`); what-wins rows for the error border and `.WithErrorStyling(...)`.
- **Tests:** library 2,814 → 2,857 (`ValidationWiringTests.cs`, which also holds `ValidationHostTests`;
  `ValidationExampleTests`; and the new page's snippet check). The public API listing is unchanged: everything added is internal.
- **The review of the merge with main** (2026-12-06, medium) found four bugs, each fixed with a test that fails without
  the fix: a panel's validated child equal to the last render's lost its verdict (above); nested flyout wrappers kept
  only the outermost one's `.Validate(...)`; the error brushes were resolved once, often before the field's window
  showed it, so a dark app got the light brush and a theme change didn't reach them (they are theme tokens now, the
  error border's bound above the editor's own values); and focus moving into a picker's own drop-down marked the field
  touched. A row a list realises is judged whether or not a render built it; the docs say so now. A second medium
  review, of those fixes, found three more, fixed with tests: the parts a form field and a visualizer make bind their
  tokens as local values (as their brushes were), so an app's text style doesn't restyle an error; the error border's
  token is applied on each render, so a resource refresh resolves it again; and focus coming back to the editor itself
  (a combo box closing its drop-down) doesn't mark the field touched.

## Validation, part 1: the engine vendored (issue #319, 2026-12-05)

- **Decided** (the developer, 2026-12-05, on #315's measurement): bring Reactor's validation over as upstream's model,
  with upstream's look from theme tokens (#320), and later an Isotope-wide setting that shows it through Avalonia's
  `DataValidationErrors` instead (#321).
- **Done:** the 11 engine files compile as #315 measured, through three rules: `validation-error-border-thickness`
  (Avalonia's `Thickness`), `drop-Validation-FormField-descriptor` (the overload that needs the PropertyGrid's
  `TypeRegistry`) and `validation-drop-registration-touch` (upstream's WinUI handler registrations). The mask engine and
  the input formatters compile unmodified (tier 1).
- **Tests:** upstream's 12 validation test files and its mask and formatter tests run, 461 tests in all, through
  four test rules plus five drops (the tests of `MaskedTextBoxElement`, which isn't compiled). The UseFocus test that was
  dropped for reading `ValidationContext` (#230) runs again. Library tests: 2,352 → 2,814.
- **Placeholder addresses:** the validation tests feed made-up addresses (`@test.com`, `a@b.com`, `@email.com`) to an
  email validator; the sync's personal-data check flagged 19 lines, each read and allowlisted by hash in
  `tools/sync/personal-data.json` as an example. None names a person.
- **The off-thread sweep** (`OffThreadElementTests`) also calls the factories of upstream's `*Dsl` classes
  (`FormField`, `ValidationRule`, `ValidationVisualizer`), so the modifiers of their elements, a rule's `Evaluate`
  included, have an element to run on; none registers an Avalonia property.
- **Upstream's samples:**
  - compile errors after the fixes: 2,570 → 2,518;
  - migration diagnostics: 864 → 818;
  - ISOMIG002: 197 → 189;
  - ISOMIG013: 120 → 113;
  - ISOMIG018: 141 → 110.
- **Not run yet:** nothing calls the render scope or the rules from the reconciler. `FormField`,
  `ValidationVisualizer` and `ValidationRule` have no handler, so mounting one throws, and the migration no longer
  reports them (they are Isotope's names now, so the samples' ISOMIG018 count fell). `UseValidationContext()` works
  without the render scope's frames: it doesn't share its context with child components, and `Changed` isn't deferred
  to after the render. #320 does all of that (above).
- **Waived** (high review): the `using V1 = …` alias left in the three element files, and three usings in `FormField.cs`
  that only the dropped overload used. A file-scoped rule can't drop them: the same lines are in other vendored files,
  which the sync refuses for a rule that doesn't list them. They are harmless.

## Reactor's `.WithFlyout(...)` as `.AttachedFlyout(...)` (issue #250, 2026-12-05)

- **Name** (the developer, 2026-12-05): `.AttachedFlyout(...)`, after Avalonia's `FlyoutBase.AttachedFlyout`, which works
  on any control (`Button.Flyout` is a button's only). The rename table maps it, and its test now accepts an attached
  property of `FlyoutBase`, as it does one of `AutomationProperties`.
- **Done:** the modifier fills the slot a `Flyout(...)` wrapper fills (`FlyoutSlots.Slot.Attached`): a button's own
  `Flyout`, which a click opens, else the attached flyout, as upstream's `ResolveFlyoutSlot`. It takes a menu, a content
  flyout or any element, as `.ContextFlyout(...)` does.
- **Differs from Reactor:** upstream lets each layer that set `.WithFlyout` keep and patch the flyout it installed even
  when another writer has taken the slot. Here the slot has one winner, as #304–#306 settled for properties: a flyout
  element around the control (a flyout, a menu flyout or a command bar flyout) wins and the modifier's flyout isn't
  made while it does (a handler's remount during an update leaves the flyouts to the update, which sees the wrapper); a
  setter's wins over both. When the slot passes between a wrapper and the modifier, the last flyout closes and goes with
  its content, so nothing carries over. `docs/guide/what-wins.md` lists the rows.

## Migration: a null check on a pointer point (issue #218, 2026-12-05)

- **Done:** ISOMIG019 reports a null check on Avalonia's `PointerPoint` or `PointerPointProperties`, classes in WinUI
  and structs in Avalonia: `is null` and `is not null` (CS0037), `?.` (CS0023), `??` (CS0019), a conditional with a
  null branch (CS0173, as upstream's minesweeper sample has it), and `== null` or `!= null`, which compile but are
  always false (warning CS8073). A conditional target-typed to `PointerPoint?` compiles and isn't reported. No fix:
  the point is always there, so the check goes.
- **Samples baseline:** ISOMIG019 0 → 1 (minesweeper's `CellComponent.cs`), diagnostics left 864 → 865.

## Async data: refetch on window focus, and Pending (issue #286, 2026-12-05)

- **Done:** `ResourceOptions.RefetchOnWindowFocus` now works. Each `IsotopeHostControl` watches the window it is shown
  in (`IsotopeHostControl.Activation.cs`) and, on its `Activated` event, asks `AppContexts.FocusRevalidation` to
  revalidate, as upstream's `ReactorHost` does. It is behind the same switch as upstream's, off by default:
  `IsotopeFeatureFlags.FocusRevalidation` (Isotope's own class, with Isotope's prefix as #161 gave the other types that
  named Reactor; it has only this switch, as Reactor's three others have nothing to act on here). A host taken out of
  its window stops listening, and a disposed one too.
- **`Pending(fallback, child)` is vendored** (tier 2, one rule, `pending-grid-avalonia-names`: its one-cell grid takes
  Isotope's `columnDefinitions`/`rowDefinitions`). Upstream tests the element only in its WinUI app self-tests
  (`PendingFixtures`), which can't be vendored, so `PendingElementTests` (after those fixtures: nested, and a child with
  a placeholder of its own) and a guide example cover it. Its child shows on the first render, until the hooks under it
  report `Loading` and it renders again with the fallback, as upstream's.
- **Found:** the sweep covers the app's cache only (`AppContexts.FocusRevalidation` is bound to
  `QueryCache.DefaultValue`, as upstream's): a subtree with its own `QueryCache` isn't refetched; the guide says so.
- **Samples baseline:** ISOMIG018 145 → 141 and ISOMIG013 117 → 121: upstream's samples set `ReactorFeatureFlags` 4
  times, now renamed, and two of them set a switch Isotope lacks (`UseHookBasedPaging`, `HighlightReconcileChanges`).
- **Found:** showing a window activates it, so with the switch on before a window is shown, its first activation
  sweeps too (a resource already fetched by then refetches at once). Upstream's host behaves the same; the tests turn
  the switch on after showing.

## Forms and validation: what it takes to bring them over (issue #201, 2026-12-05)

Measured on scratch copies outside `src/Upstream/` (no vendored file was edited), against `main` at `29130dd`, upstream
at `UPSTREAM.lock`'s baseline, built and tested on `net10.0`.

- **The engine compiles with three small changes.** Upstream's `Controls/Validation/` is 13 files, 3,596 lines (3,333 of them in the 11 outside `Validators/`), all
  vendored already (tiers.json) but only `IValidator` and `ValidationMessage` compiled. Adding the other 11 to the
  library gave 2 errors, and 12 more hidden behind them (a declaration error stops method bodies binding):
  - `ErrorStyling.ErrorBorderThickness` is WinUI's `Thickness` (1 line: Avalonia's);
  - `FormField(FieldDescriptor, …, TypeRegistry?)` needs upstream's `TypeRegistry`, which is vendored with the
    PropertyGrid but not compiled (one 41-line overload to drop until the PropertyGrid comes over);
  - 6 lines `_ = V1.RegDecorator<…, V1.Handlers.…Handler>.Done` register WinUI handlers (FormField 1, ValidationRule 2,
    ValidationVisualizer 3; to drop, as our handlers register themselves).
  With those, the library built with no errors or warnings. `BuiltInValidators.cs` compiled unmodified.
- **Upstream's tests for it pass.** 12 of upstream's 13 validation test files compiled with 5 edit lines (a text box's
  `Value` is `Text`, `NumberBox(42.0)` is `NumericUpDown(42.0)`, `CheckBox`'s `label:` is `content:`, and two WinUI
  `Thickness`es) and ran: **401 tests, all passed.** None mounts a control: they cover the context, rules, render
  scope, validators, dirty and touched tracking, and the `FormField`, `ValidationVisualizer` and `ValidationRule`
  records. The 13th, `FormFieldDescriptorTests` (11 tests), needs the dropped `TypeRegistry` overload.
- **Masks and formatters are plain logic.** `Formatting/InputFormatter.cs` (273 lines) and
  `MaskedTextBox/MaskEngine.cs` (228) compiled unmodified; `MaskEngineTests` and `InputFormatterTests` passed 60 of 65,
  the other 5 using `MaskedTextBoxElement`. Upstream's `MaskedTextBoxElement` has no handler, so nothing mounts it;
  upstream's validation sample applies a `MaskEngine` to a `TextBox` itself. Its mask syntax isn't Avalonia
  `MaskedTextBox`'s (`A` is a required letter in Reactor's, a required letter or digit in Avalonia's), so the two
  shouldn't be joined under one name.
- **Already there:** `UseFocus` and the focus order (#230), which the sample uses for enter-to-advance; the three error
  brushes' keys (`SystemFillColorCritical`, `…Caution`, `…SolidNeutral`, with `Brush` stripped) are in
  `ThemeTokens`, so `ErrorStyling`'s theme references resolve (not yet tried in a render).
- **What's left is tier 3, the wiring:**
  - the validation half of upstream's `CompositeLifecycle.cs` (its lines 58 to 950: 540 lines of code, 48 of them
    naming WinUI types): mounting and updating `FormField` and `ValidationVisualizer` as panels, a
    `ValidationRule`'s placeholder and its async rules, marking a field touched when its control loses focus, and the
    bindings that withdraw a field's messages when its element moves or goes;
  - about 40 call sites in upstream's reconciler and host: a render scope around each component render (and one per
    reconcile), tracking each element's `.Validate(...)` at mount and update, withdrawing it at unmount, and
    `.Immediate()` on a number box's text changes (upstream applies it to `NumberBox` only: a text box already
    reports every keystroke).
- **Proposed** (a decision for the developer): bring it over as upstream's model. Tier 2 for the 11 engine files (three
  rules: one retype, one member drop, one line drop), tier 1 for the masks and formatters, the 12 test files vendored as
  tier 2 tests (401 tests), and our own tier 3 wiring in the reconciler and three handlers, with Avalonia's controls for
  the visuals. `FormField(FieldDescriptor, …)` waits for the PropertyGrid (and its 11 tests with it). It isn't in the alpha's milestone.

## How Isotope renders, and no proxy controls (issue #312, 2026-12-05)

- **Done:** `docs/guide/how-isotope-renders.md` follows one element from a component's render to its control: the
  reconciler's compare and skip, the handler's members and children, the table of sources, flyouts and the enabled
  state, setters, then input handlers, the ref and `.OnMount` (the order `Reconciler.UpdateChildTracked` writes in). Its
  example is a tested region (`RenderingExamples`, `RenderingGuideTests`).
- **Proxy controls dropped** (the developer, 2026-12-05, on the retrospective's proposals): an Isotope control per
  Avalonia control (`IsoButton` over `Button`) was proposed to settle clashes between sources. The table of sources
  (#305) and the ranking (#306) settle them on Avalonia's own controls, so no spike; the guide says why.

## A modifier wins over the record's own member (issue #306, 2026-12-04)

- **Done:** part 3 of "one winner per property". `Ranked`/`RankedRef` (`Seam/Reconciler.Sources.cs`) put the modifier
  first, so a border's `Background`, `BorderBrush`, `BorderThickness`, `CornerRadius` and `Padding`, a font icon's font
  and size, and a text block's fonts take a modifier over the member; an inline's five text properties that are also
  element-wide modifiers rank the same way. This closes #296, and goes further than upstream, which does it only for a
  border's `.Background(brush)` and `.BorderBrush(brush)`. `.WithBorder(...)`'s width (the thickness modifier) now wins
  over a Border's own `BorderThickness`, which reverses the #302 row above.
- **A theme token modifier still yields to the member:** it is a style binding, under every local value. Pinned by
  `ThemeTokenTests.A_border_s_own_brushes_win_over_token_modifiers_which_show_when_the_brushes_go`.
- **`Card(...)` had to change:** its width was `.WithBorder`'s modifier, which would now beat
  `Card(child) with { BorderThickness = n }` (review pass 1). Its sizes are now the border's members and its brushes
  tokens, so both ways change them; a card's `.Padding(...)` and `.CornerRadius(...)` now take effect.
- **A flyout wrapper's modifier now beats its target's own member** (review pass 2): wrappers still merge modifiers
  inner over outer, and the merged modifier then outranks the member. Kept, as the decided rule says, with a what-wins
  row and a test.
- **Tests:** 7 rewritten to the new order and 3 new; library 2,325 per framework. Breaks: with the member first again
  the 7 rewritten fail; theme tokens bound as local values fail the token test; Card's width as `.WithBorder` again
  fails the card test; the wrapper test fails with the member first.
- **Reviews:** pass 1 high (120,426 tokens), 5 findings, all fixed (the Card regression; 4 wording). Pass 2 medium
  (111,842 tokens), 6 findings: 5 wording, fixed; 1 (wrapper modifier over target member) documented and pinned.

## One table of sources per control (issue #305, 2026-12-04)

- **Done:** part 2 of "one winner per property". Each property the reconciler writes on a control from its element's
  members and modifiers is a row of a table kept per control (`Seam/Reconciler.Sources.cs`): the row's sources give one
  value, written when it differs from the value the row wrote last and cleared when no source has one. The Border's,
  the text block's, the text tooltip's and the help text's folds are rows; the member still outranks the modifier, in
  one place (`Ranked`), which #306 flips. The command binding no longer writes the help text: the command's description
  and `.HelpText(...)` are one row. Outside the table: `IsEnabled` (any source disables; compared with the control),
  inlines (not controls) and what a handler writes from the record's other members.
- **No visible change,** with one exception found in review: a library record derived from a built-in button whose
  descriptor calls `BindCommand(applyDescription: false)` now shows no description, as documented (before, the built-in
  button's case won, for the tooltip already and, with this change, the help text too).
- **Measured** (`SourceTableMeasurements`: 200 rows of a border, a text block, a button and a text box under changing
  members and modifiers, 1,001 elements, Release, net10.0, tiered compilation off, median of 101 renders per round;
  the baseline commit and the branch run alternately, three runs of three rounds each). The machine was shared and
  loaded (4 to 11 on 8 cores), and rounds varied up to 2x, so these are medians of the nine rounds with the best round
  in brackets: an update that leaves every modifier as it was 2.14 ms (1.69) before, 2.08 ms (1.51) after; one that
  changes them 1.81 ms (1.42) before, 2.29 ms (1.49) after; a mount and unmount 18.9 ms (15.1) before, 21.2 ms (18.2)
  after. So updates show no difference beyond the noise, and a mount may be 12-20% slower. Allocation, which doesn't
  vary: a mount +163 KiB (7,096 to 7,259 KiB, the tables), an update 84 KiB less unchanged and 42 KiB less changed.
- **Reviews:** pass 1 high, 136,874 tokens, 4 findings, all fixed (the important one: the help text's "leave another
  writer's value" rule stopped the row for good once anything else wrote it; it now backs off only when the modifier
  goes, and follows its next change). Pass 2 medium, 117,828 tokens, 3 findings: 2 fixed (the `BindCommand` case above;
  a comment), 1 waived as it was already so: a help-text modifier and a setter that wrote the help text, both removed
  in one render, leave the setter's text until the description changes (a setter's write stays when the setter goes,
  for every property).
- **Proved:** eight breaks of the final head (always rewrite, keep any written value, no tooltip hand-back, no help-text
  row, the help text always or never backing off, backing off without recording, the built-in button's command first),
  each failing the tests that pin it.

## Setters have the last word (issue #304, 2026-12-04)

- **Decided** (the developer, 2026-12-04): one winner per property, ranked low to high as control
  default or theme, theme token, record member, modifier, setter. Isotope may differ from Reactor here, with each
  difference documented. Steps 1–3 (#304, #305, #306) come before the alpha, and #307 after.
- **How:** setters ran inside the vendored descriptor handler (`DescriptorHandler.Mount`/`Update`), after the members and
  before the children; the reconciler wrote the modifiers after that. No vendored file changes. While the reconciler
  mounts or updates an element, `Reconciler.ApplySetters` (Isotope's own, which upstream's `MountContext.ApplySetters`
  calls) holds the setters in a thread-static frame and runs them at the end of that element's mount or update: after the
  modifiers, flyouts, enabled state and input events, and before the ref and `.OnMount`. A child's frame opens and closes
  inside its parent's, so a child's setters run first. A frame that fails drops what it held. Outside a reconciler pass,
  setters run at once, as before.
- **What changed, measured by tests that fail with the old order** (7, checked in a scratch worktree with the hold
  disabled):
  - a setter beats a modifier on every render (it was the modifier on the mount, then the setter);
  - a setter's content beats a declared element (it was the declared element);
  - a setter sees the children mounted and the enabled state written;
  - a child's setters run before its parent's;
  - a setter's flyout beats a flyout wrapper's, and a setter's context flyout beats `.ContextFlyout(...)`;
  - **a setter that writes `Transitions` on every render now owns them,** so an opacity change doesn't animate on that
    control (the transform transitions are on the transforms, which a setter's `Transitions` doesn't touch). It already cut a fade that was running when a render came; now it also cuts the one the
    render starts. Merging Isotope's transitions in again after the setters restores the collection but not the fade:
    Avalonia ends a transition's animation when it leaves the collection, which the setter's write does. Writing
    `Transitions` once in `.OnMount(...)` works, as before. The animation test now does that, and a new test pins the
    setter case.
- Library 2,305 → 2,316 on each framework: eleven new tests (children and enabled state, nested order, flyout wrapper,
  `Transitions`, three from review pass 1 and four from pass 2). Four tests were rewritten to the new rule.
- **Review `high`** (121,014 tokens by its usage report), 9 findings:
  - **Fixed, important:**
    - a flyout element's own setters were held past its `IsOpen` opening it. They now run at once on the flyout
      (`ApplySettersNow`), as its own writes come before them anyway;
    - an open flyout a setter put in the attached, context or command bar slot closed on every render, since the
      wrapper's or modifier's flyout was written into the slot first. Those are no longer written over an open flyout;
    - the update path where a handler remounts for a control of another type (upstream's #919 guard) ran the setters
      inside its nested mount, before the update's own modifier writes. That mount now joins the update's frame;
    - setters applied after a frame ran its own (from `.OnMount` code, say) were dropped. A frame now closes when it
      runs, so later ones join the enclosing frame or run at once. The public `ApplySetters` documents the hold.
  - **Fixed, minor:** a stale comment in `CommandBarFlyoutElement`; the transform claim (only opacity is affected); the
    mention of where the decision was taken; and a closure and a list per held setter (now a struct entry and a cached
    runner per control type).
  - **Measured, no change:** an open tooltip a setter writes stays open across a render (`True setter` before and after,
    by a throwaway probe test). The declared child that a setter's `Content` displaces stays mounted and is attached and
    detached on each render. Now documented in the "what wins" row, which says to give one or the other. Kept: leaving the
    slot to a setter would need the strategy to track what it wrote last, for a combination the page advises against.
  - Each new review test fails with its fix reversed (scratch worktree); the flyout-opening one only once its setter
    writes a new value on the opening render.
- **Review `medium`** (118,140 tokens by its usage report), 7 findings:
  - **Fixed, important:**
    - pass 1's open-flyout guard kept any open flyout in the slot, the button's own included, so a wrapper arriving
      while it was open was left out and opened outside the slot. The guard now covers only flyouts Isotope didn't
      create (marked when created);
    - an install skipped for a setter's open flyout was never made if no render came after it closed. It is now made
      when that flyout closes, if the slot still holds it;
    - on the remount path, the joined mount still ran the ref and `.OnMount` before the setters. It now leaves them to
      the update, which runs them after.
  - **Fixed, minor:** the remount marker is restored after a nested update rather than cleared (only a custom handler
    that updates children before remounting could reach it, so no test); the setters now run before the element's input
    handlers are subscribed, so an event a setter raises on the mount doesn't reach them, as before; the public
    `ApplySetters` hold is in the guide for control authors and in the changelog.
  - **Waived:** a setter that writes `Transitions` on every render makes Isotope merge its opacity transition in again
    on every render, which the setter then replaces: an allocation and a cancelled animation per render. The
    combination is documented as one to avoid (`.OnMount` instead).
  - Each new test fails with its fix reversed (scratch worktree).
- **A fresh-clone run once reported 2,216 library tests on net9.0** (2,312 on net10.0 and net11.0, all passed). The next
  fresh run of the same code gave 2,316 on all three, and so did each local run. The cause is unknown; CI checks the
  total on each framework.

## What wins when two things set the same property (issue #302, 2026-12-04)

- **The page:** `docs/guide/what-wins.md`, linked from the guide's index. A read-only sweep of the library, tests and
  docs (an agent, 117,520 tokens by its usage report) found the clashes: a record's member against a modifier, a literal
  against a token, a setter against anything, a callback against a command, and so on, plus the compile-time name
  clashes. Each row names what wins, where Reactor differs, and the test that pins it.
- **Five had no test, and two of them were only inferred.** Each is measured now, and each test fails with its rule
  reversed (a sixth, a popup's placement, had one the sweep missed, which now also runs pending jobs):
  - `.WithBorder(...)`'s width is the thickness modifier, so a Border's own `BorderThickness` wins over it and a later
    `.BorderThickness(...)` replaces it;
  - `.IsEnabled(true)` doesn't enable a button whose command can't run (`IsEnabled` reads true, `IsEffectivelyEnabled`
    false);
  - a content control's declared element wins over a setter's content, and text content doesn't, on the mount and on
    an update;
  - `OnDrop<T>` takes a drag of its type and `OnDrop` the rest;
  - **a setter against a modifier on the same property:** the modifier wins on the mount, and the setter from the next
    render on, since an unchanged modifier isn't written again. The page says to set a property one way only. Left as
    it is: it follows from Reactor's order (setters, then modifiers) and from writing only a changed modifier again.
- Still without a test: an `ICommand` against a generated button's `Command` (one replaces the other), `FocusManager`'s
  three namespaces, and a transform transition against `RenderTransform`.
- Library 2,299 → 2,305 on each framework: the five tests, and the snippet check's case for the new page.
- **Review:** `medium` (87,224 tokens by its usage report), 4 findings, all fixed: the popup test repeated one already
  there; the page said Avalonia adds the command's state to `IsEnabled` (it's `IsEffectivelyEnabled`); a skipped element
  runs neither setters nor modifiers; the content test checks an update too.

## Upstream sync 53b094b8 → 7020f0c8 (issue #299, 2026-12-04)

- **Range:** 6 first-parent commits (2026-12-03). 4 vendored files changed and one was added
  (`WrapperGenerator.Command.cs`): the wrappers generator, its attributes, and `KeyedListDiff.cs`. 250 vendored files.
  Report: `docs/sync/53b094b8-7020f0c8.md`.
- **Spike A's error counts** go from 484 to 482 at step 3 and from 436 to 434 at step 4 (`run-spike.mjs`, measured):
  upstream's #1820 took `ModifiedElement` uses out of engine files the spike compiles against its stubs.
- **Migration baseline, measured again** (`measure-samples.mjs --write-baseline`, 36 projects, 358 files): unchanged.
  Compile errors are 13,697 before the fixes and 2,571 after; 141 of 358 files and 3 of 36 projects build. Only the
  baseline's upstream commit moved.
- **What failed loudly:** four rules (`gen-uielement`, `gen-polymorphic-textblock`, `winui-qualified-element` and
  `winui-global-controls`) matched the new `WrapperGenerator.Command.cs`. It goes to tier 2 with the generator, and the
  first two list it. The `winui-*` pair is for engine files, so `gen-command-slot-types` and
  `gen-command-no-icon-element` replace what they matched.
- **Reactor `Command` on a generated button (upstream PR #1805), taken.** A full wrapper of a control derived from
  WinUI's `ButtonBase` gets a `Command? Command` member, factory parameter and modifier. A click runs it unless
  `OnClick` is set, and upstream's `CommandBindings.BindCommand` entry disables the control while it can't run and
  writes its description, accelerator and access key (Isotope's writes no access key, below). `[WrapCommand(Label, Description, Icon)]` fills the control's own
  properties from the command when the element leaves them unset (`ISOTOPEGEN024` when one can't take it). On Avalonia:
  - `ButtonBase` is `Button` (`gen-command-buttonbase`, `gen-command-button-reason`), the base of `ToggleButton`,
    `RepeatButton`, `HyperlinkButton` and `DropDownButton`. The button's own `ICommand` isn't surfaced under that name,
    as upstream's.
  - `CommandBindings` is public now, with upstream's three public members (`BindCommand`, `Invoke`,
    `EffectiveCallback`), since generated code in a library's assembly calls them. `BindCommand` reuses Isotope's
    command binding for `Button(Command)` (#29): the button's `Command` is an adapter whose `CanExecute` is
    `Command.IsEnabled`, so Avalonia disables the button. Upstream writes `IsEnabled` directly. Here the adapter's
    `Execute` does nothing, because the generated click handler runs the command, and a second run from the adapter
    would run it twice (a test pins once). `BindCommand` constrains the control to `Button`, where upstream's takes any
    `Control`: the adapter needs a `Command` property.
  - The description is the tooltip and help text through the same path as a button's (`CommandOf`). `BindCommand`
    records, by element type, how to read the command. With `applyDescription: false` (a `[WrapCommand]` that maps
    `Description`), it isn't recorded, so the description isn't also the tooltip. No access key is written, as for
    `Button(Command)` (Avalonia's come from an underscore in the content), so the generated doc no longer mentions one
    (`gen-command-no-access-key`).
  - An icon fallback goes only in a slot that takes any control (`gen-command-no-icon-element`, as #294's
    `gen-no-icon-slots`). The attribute's doc is reworded: Avalonia's `Button`, an example on a button's own content,
    and the icon's slot (`attr-doc-wrap-command-*`).
- **Tier 3, read:**
  - Upstream PR #1790 puts a concrete `.BorderBrush(brush)` modifier first on a Border, and a `.Background(brush)` on a
    Canvas. Isotope's `CanvasElement` has no `Background` of its own, so only the modifier writes one and nothing
    changes. The Border half joins #296 (Background), which now asks for both.
  - Upstream PR #1820 removes the legacy `ModifiedElement`. Its tier 2 part (`KeyedListDiff.CallSiteOf` no longer
    looks through one) came with the sync, so Isotope's goes in the same PR (#300, the developer's call): nothing in the
    library built one, only tests. `Reconciler.Unwrap` keeps its loop for the flyout decorators, which merge their
    modifiers, keys, provided values, theme tokens and resource overrides onto their target as the wrapper did. Of the
    15 tests that built one, 13 now build a flyout wrapper (`Flyout(target, content)`), keeping that merge covered, and
    2 set the modifiers inline. None was dropped. The migration's table of Reactor names, written from upstream at the
    lock (`reactor-api.mjs`), drops it and gains `CommandBindings`, now public upstream; a Reactor app that still built
    one gets the compiler's error for an unknown type.
- **Tests:** `GeneratedCommandTests` (5, a library button `TestCommandButton : Button`):
  - a click runs the command once, and `OnClick` takes it instead;
  - the button is disabled while the command can't run;
  - the description is the tooltip and help text until the command goes;
  - the accelerator clicks the button;
  - `[WrapCommand]` shows the label as content and the description as a caption, not the tooltip, until the element
    sets its own.
  Two `GeneratorTests`: a button wrapper gets the command and a card doesn't (and the member's doc reads right in both
  forms), and `[WrapCommand]` on a card is `ISOTOPEGEN024`. Then, from review pass 2, a record derived from a generated
  one shows the description too. Library 2,291 → 2,299 on each framework. Each fails with its behaviour broken. Without
  `gen-command-buttonbase`, the test project doesn't compile at all: `Command` is the button's `ICommand` again.
- **Reviews:** pass 1 `high` (159,580 tokens by its usage report), 5 findings:
  - fixed: the generated `Command` doc, where `gen-command-no-access-key` matched both of upstream's lines and garbled
    them (now two exact rules, pinned by a test); and FINDINGS contradicting itself on access keys;
  - documented: a native `ICommand` set through `.Set(...)` or a `[WrapAlias]` clashes with the Reactor `Command` on
    the same property (the guide and `BindCommand`'s remarks), and whether the description is the tooltip is recorded
    per element type, so the last `BindCommand` for a type decides;
  - no longer applies: the keyed-list call site lost through a `ModifiedElement`, since the type went too.
  Pass 2 `medium` (128,699 tokens), 4 findings, all fixed:
  - `CommandOf` returns at once while nothing is bound, so other elements pay no lookup;
  - a record derived from a bound one finds its base's entry (cached);
  - `Invoke`'s doc says an async command's fault isn't observed (older than this PR, public now);
  - a comment named #299 for the removal instead of #300.

## A component in an element slot re-renders on its own (issue #295, 2026-12-03)

- **The bug:** a component inside a generated element slot (`[WrapElementSlot]`) never showed a change of its own
  state. A state change re-renders from the root, and the card's element is the same one, so the card is skipped
  unless it's on the dirty path: the controls from the root to each component whose state changed. That path walks up
  logical parents, and a slot's control isn't its owner's logical child when the property is a plain `object` one
  (`TestCard.Footer`). The context check, which declines a skip when a component below read a changed context value,
  walks children the same way and missed slots too. Same on `main` before #294, so not the sync's doing.
- **The fix:** as a flyout's content (#225) and an element tooltip (#29) already do, the slot's control records its
  owner. The generated slot code writes its `Owned` property through `SlotValues.Own` and `SlotValues.Disown`
  (`gen-slot-own`, `gen-slot-disown`), which also record the owner on the child and the slot's children on the owner
  (`Reconciler.Slots.cs`). The dirty path goes on from the owner, with no child edge (the slot isn't a children
  strategy); the context check visits the owner's slot children, and so does the navigation walk, so a component in a
  slot gets its lifecycle callbacks (a slot that is also content isn't visited twice there). With the card not skipped,
  the generated update already reconciles the slot's element in place, and the component's own skip gate lets it render.
- **Tests:** `GeneratedSlotsTests` gains 5: a component in a slot shows two state changes in turn; one nested under a
  panel in the slot, and one put there in place of it, both show theirs, and the owner holds only the current slot
  control (none once the slot is empty); one in a slot whose property makes it a logical child (a `Header`) shows its
  state, a guard for the owner taking precedence over the logical parent (it passes either way); an unchanged card isn't
  skipped when a component in its slot read a context value that changed; and a component in a slot can refuse a
  navigation away. Library 2,286 → 2,291 on each framework.
- **Reviews:** pass 1 `medium` (86,368 tokens by its usage report), 6 findings: fixed, the navigation walk missing slot
  children, the tests' coverage (nested, swapped, logical-child slots), and `Own`/`Disown`'s docs (generated code only;
  `Disown` doesn't unmount); a comment on the context walk visiting a slot that is also content twice (the same answer,
  and slots are rare); waived, the owner recorded before the generated cast to the property's type, which a mismatch
  makes throw (upstream writes its `Owned` property in the same order, and a stale entry points at an unmounted control,
  which the walks pass over). Pass 2 `medium` (83,005 tokens), 5 findings, no bugs: fixed, the navigation walk's filter
  reads a snapshot, a control moved to another owner leaves the first owner's list, the walk's order (slot children
  first, in the order they were put there) and the dirty path's comments name the slot owner; the cast order again,
  waived as above.

## Upstream sync 93ecabb7 → 53b094b8 (issue #294, 2026-12-03)

- **Range:** 35 first-parent commits (2026-11-27 to 2026-12-03). 7 vendored files changed and one was added
  (`WrapperGenerator.Modifiers.cs`), all in the wrappers generator, the source-map generator and the wrapper attributes;
  no vendored engine file changed. 249 vendored files. Upstream's Yoga tests: 780 of 780. Report:
  `docs/sync/93ecabb7-53b094b8.md`.
- **Migration baseline, measured again** (`measure-samples.mjs --write-baseline`, 36 projects, 358 files): compile
  errors before the fixes 13,699 → 13,697; after the fixes unchanged (2,571, 141 of 358 files and 3 of 36 projects
  build, none broken by the migration).
- **What failed loudly, and the fixes.** The upstream-sync dry run on #293's push failed with 13 rule errors:
  - Upstream moved full-wrapper mode's cut-off table into `SourceMapShared.cs` (`WrapperModifiers.SurfacedChain`,
    shared with the source-map generator). That file goes from tier 1 to tier 2, and `gen-full-wrapper-cutoffs`
    rewrites it there, which also stops the four `winui-*` rules matching it.
  - Four anchors in `WrapperGenerator.cs` moved: the model's `with` initialiser, the descriptor-only output's
    reporting, and the descriptor's access (`public` or `internal` by the control's). The items-plan and callback
    checks inserted before `var ns = …`, which the new `WrapperGenerator.Modifiers.cs` also has, so the anchor now
    requires the line break that only the generator's own has.
- **What compiled but wouldn't have worked.** Isotope's suites never built a full wrapper or an element slot, so they
  passed while upstream's new code emitted WinUI calls into the generated code. A probe of each, compiled through the
  generator, gave 40 and 31 errors; on `main` both compile. The new rules:
  - **Slot state** (`gen-slot-*`; upstream's #1799 and #1807): a slot remembers what it mounted and the control's own
    local value, in WinUI attached properties. They become Avalonia attached properties of `object`, named
    `IsotopeOwned{Slot}`, `IsotopeDefault{Slot}` and `IsotopeHolds{Slot}` (#161's prefix: devtools shows them); the
    held flag is read as a pattern (`is true`), since the nullable unboxing was CS8605 under warnings-as-errors. WinUI's
    `ReadLocalValue` becomes `SlotValues.ReadLocalValue`, and the snapshot and the restore become
    `SlotValues.Snapshot` and `SlotValues.Restore` (`gen-slot-snapshot`, `gen-slot-release-read`, `gen-slot-restore`):
    public seam helpers, since generated code in a library's assembly calls them. The value at local priority is
    remembered, or nothing. A direct property's value counts as local, and so does a `SetCurrentValue` on a property
    with no other value: Avalonia reports that with no priority (measured), and a constructor that sets its default
    that way would otherwise lose it. It's marked, and put back as a current value after clearing the slot's own
    (`SetCurrentValue` keeps the priority of the value there, measured), so a style still overrides it. A remembered
    control is put back only while it has neither a visual nor a logical parent: one with no template yet has only a
    logical one, and Avalonia would throw on a second. A local value under a running animation reports the
    animation's priority, so a slot that first writes then won't put it back: a documented limit.
  - **Bindings, a difference:** upstream keeps a local binding as its `Binding` and sets it again on release. Avalonia
    doesn't give a binding back, so the slot puts back its value.
  - **Icon slots** (#1800): a control property typed exactly WinUI's `IconElement` takes `IconData`, mounted through
    `Factories.Icon`. Isotope's icon element mounts a `PathIcon`, a text block or a bitmap presenter by the data's kind,
    so no Avalonia property type takes every kind. **Dropped:** no property becomes an icon slot by its type
    (`gen-no-icon-slots`). Upstream's opt-in stays: a slot member the record declares as `IconData?` is an icon slot,
    which works on a property that takes any control (tested on an `object` property).
  - **`RegisterAssembly`**, now on descriptor-only records too: Avalonia has no XAML metadata to register, so nothing
    is emitted (`gen-no-register-assembly`). The member stays, inert, as the wrapper attribute's already was. Upstream's new
    diagnostic asking for `RegisterAssembly` looks up WinUI's `IXamlMetadataProvider`, which Avalonia doesn't have, so
    it never fires.
  - **Text-or-element inference** (#1808): a `{Prop}Template` companion is Avalonia's `IDataTemplate`.
  - **Doc comments and messages:** the new attribute docs (icon slots, the template companion, `RegisterAssembly`) are
    reworded for Avalonia, and ISOTOPEGEN022 names Isotope's core modifiers, so `WrapperAttributes.cs` and
    `WrapperGenerator.Modifiers.cs` are tier 2.
- **Taken as upstream's:** text-or-element slots (`TextProperty`), the event gate (`Enables`), the object-property
  modes, and fluent modifiers for a full wrapper's members (`GenerateModifiers`, on by default, full wrappers only).
  Upstream skips a modifier named like one in the core assembly; that's Isotope's assembly here, so the skip list is
  Isotope's own modifiers.
- **Tests:** `GeneratedSlotsTests` (9: in-place reconcile and the constructor default put back, a component in a slot
  cleaned up on release, text or element, a value someone else wrote left alone, a CLR-only slot, a `SetCurrentValue`
  default put back as one (a style still wins), a default control put back only while nothing else has taken it, a
  declared icon slot with two kinds of icon, `ReadLocalValue`) and two `GeneratorTests`: a full wrapper and a
  descriptor's slots compile, with no WinUI name left. Library 2,275 → 2,286 on each framework.
- **Reviews:** pass 1 `high` (172,641 tokens by its usage report), 6 findings, all checked and fixed: the
  `SetCurrentValue` default (confirmed by a probe first), declared icon slots, Reactor-named slot properties and
  ISOTOPEGEN022 text, WinUI wording in the new attribute docs, FINDINGS' counts, and the CHANGELOG's missing full-wrapper
  changes. The full build also caught CS8605 on the generated `(bool)` unboxing (`gen-slot-holds-test`). Pass 2
  `medium` (140,886 tokens), 6 findings: fixed, a default control with a logical parent elsewhere, the
  `SetCurrentValue` default coming back as a local value (it now comes back as a current value; the first try kept the
  slot's local priority, which the new test caught), and the generator's comments; waived, a binding coming back as its
  value and an animated local value (both documented limits, above) and #295 (tracked). Each new test fails with its
  behaviour broken, on committed work.
- **Found, not caused, by this sync: #295.** A component inside an element slot doesn't show a change of its own state.
  It's the same with `main`'s generator.
- **Classified:** 29 new paths. `AccessibilityApplier.Generated.cs` is tier 3 beside `AccessibilityApplier.cs`; the
  pooling files are tier 3 through the existing globs; the new tests, fixtures and CLI files aren't imported.
- **Tier 3 PRs:** 11 were read (an Opus agent: 142,024 tokens and 2.7 minutes by its usage report; the verdict that
  changes something was checked against our code).
  - **Filed as #296:** #1783's Border background order. Upstream now lets a concrete `.Background(brush)` modifier win
    over the record's `Background`; ours, consistently, lets the record win. Flipping that is a deliberate change of
    tested behaviour, so it's its own PR.
  - **Noted on #250:** #1754's `.WithFlyout` release on drop and unmount, for whoever builds `.WithFlyout`.
  - **Not applicable:** the other 9. Interaction states, pooling, connected animations and the RichTextBlock scroll
    anchor aren't ported. #1768 and #1772 are code motion; the agent compared the moved code to the generated code.

## Item controls from the generator (issue #281, part 2, 2026-12-03)

- **The gap:** after part 1 a library could wire an item control by hand in `Customize`, but the generator still gave
  its record upstream's items host with `ItemsList.Of` (no echo scope, no selection kept), wrote `SelectedIndex` one
  way, and reported `OnSelectedIndexChanged` as never wired (ISOTOPEGEN1002); a pivot's pages, data in a container,
  couldn't be generated at all.
- **What the generator does now,** for a record outside the library (Isotope's own records wire theirs in
  `Customize`, as before): an `Items` over an `ItemsControl` is edited through `ItemsDescriptor.EditableItems` (public,
  new); on a `SelectingItemsControl`, `SelectedIndex` (`Optional<int>`, `int?` or `int`) and `OnSelectedIndexChanged`
  become `ControlledSelectedIndex` when the items go through the helper (the generator's host, or `Items` taken over
  in `Customize`; items set through `ItemsSource` keep the vendored one-way `SelectedIndex`, as their edits aren't echo
  suppressed); `[WrapItemContainer(typeof(PivotItem))]` (new, `Isotope.UI.Wrappers`) makes each
  item's container through `ContainerItems`, positional as decided in part 1, writing the item's other members to the
  container's properties of the same name and clearing one set back to null. The helper's calls are in a generated
  `__Items` method the descriptor is passed through, so its entries come after the generated ones and `Customize`'s.
  Done in our generator part (`WrapperGenerator.Items.cs`) and three call-site transform rules.
- **New diagnostics:** `ISOTOPEGEN1005` at the attribute (a container that isn't a `ContentControl` with a public
  parameterless constructor, `Items` that isn't an array or `IReadOnlyList<T>` of an `ItemsControl`'s items, an item
  without exactly one element member, an item member the container has no property for), and `ISOTOPEGEN1006` at the
  member (a `SelectedIndex` that isn't an int); an `OnSelectedIndexChanged` that can't take an `int` is
  `ISOTOPEGEN1003`. When the containers can't be made, the items host is dropped too, so only the attribute's
  diagnostic shows (it otherwise added a compile error in the generated file).
- **An item's element members:** an item has one, its content. A second (an element header) would have been written
  to the container as an object, shown by its `ToString`, as upstream's tab host mounts only the content; so it's
  ISOTOPEGEN1005, and the attribute has no option to name the content.
- **Found before review:** a control with only an `IList Items` (not an `ItemsControl`) would have been given the
  helper's collection, which takes an `ItemsControl`, and failed to build; it keeps the vendored host. An item's
  non-public members aren't mapped.
- **Review pass 1** (`high`, 160,870 tokens, 8 findings, all fixed): an `OnSelectedIndexChanged` of another delegate
  that takes an int (`Action<int?>`, the library's own) passed the check but failed to build in the generated file; it
  is called through an `Action<int>` now. A nullable value member on a plain property (`int?` to `int`) failed to
  build; a null leaves the last value. An item member named `Content` would have been written over the mounted
  content (and `IsSelected` over the selection): both are ISOTOPEGEN1005. The selection was generated for items set
  through `ItemsSource`, whose edits aren't echo suppressed; now only for the helper's items. A control whose `Items`
  is assigned takes the vendored host's other branch, where the helper's collection wasn't applied; it keeps the
  vendored host. A plan the generated source didn't fit was dropped silently; it is `ISOTOPEGEN1007` now. ISOTOPEGEN1006
  and 1003 point at source (a base record's member from another assembly has no source location), and ISOTOPEGEN1005
  says when the control isn't an `ItemsControl` rather than that the record has no `Items`. Its tests found one more:
  two nullable members of an item each declared the same pattern variable in the container's factory (CS0128); each
  is named after its member.
- **Review pass 2** (`medium`, 119,037 tokens, 7 findings: 6 fixed, 1 wrong): a nullable value to a plain property
  that takes null kept its last value instead of being written null. ISOTOPEGEN1005 now says when `Items` is
  `[WrapManual]` or excluded (it said the record had none). A nested or generic record ignored the attribute silently,
  leaving the pages to the vendored host as objects; it is reported. `Exclude = ["Items"]` got the generated selection
  as `[WrapManual]` does, though such items can come from `ItemsSource`; only `[WrapManual]` does now. A null `Items`
  is no items (it threw at mount), and a nullable item type is reported. An item member named `c` clashed with the
  update's `__c` parameter (CS0136). Wrong: a `SelectedIndex` of another type also getting ISOTOPEGEN1001 (it is
  marked mapped before the type check; `A_SelectedIndex_that_isnt_an_int...` asserts no 1001).
- **Tests:** library 2,246 → 2,275 on each framework (6 in `GeneratedItemsTests`: records with nothing hand-written
  over part 1's test pivot and list, mounted; 23 generator cases in `GeneratorTests`); spike J 39 → 43 (`PivotTests`
  and the guide's pivot example) and the `ItemsDiagnostics` probe. Each break was run on committed work, the items,
  generator, TabControl and carousel tests filtered on net10.0: no editable collection fails the generated list's
  keyed move and 4 generator tests; a getter always Unset fails the generated pivot's state test; null written
  instead of cleared fails 2; the host kept when containers fail, no reserved members, no callback adapter, a nullable
  value written with `!`, assigned `Items` hosted (ISOTOPEGEN1007), the selection for any declared index, any `Items`
  list hosted, and a shared pattern variable each fail their test; after pass 2, a null to a nullable property kept,
  the old taken-over message, a nested record ignored, `Exclude` counted as taken over, a null `Items` unguarded, a
  nullable item type allowed and the `__c` parameter each fail theirs (the last only once its test gave the update a
  pattern variable: it first passed broken). The getter break also failed the sample's carousel test once, which
  can't reach this code (the library's own records skip the plan) and passed 3 of 3 unbroken, at a load of about 12 on
  8 cores: a flaky test under load, not this change.
- **Spike J** gains `Pivot` (a `SelectingItemsControl` showing the selected page's content, as Avalonia's
  `TabControl` does) and `PivotItem`, the record (`[WrapItemContainer]`, nothing hand-written), the factory, the
  guide's example, `PivotTests` and the `ItemsDiagnostics` probe; the guide has a section on item controls.

## A public items helper for item controls (issue #281, part 1, 2026-12-03)

- **The gap:** a control library could reach upstream's items hosts (`ItemsHost`, `TabItemsHost`) and
  `HandCodedControlled`, but not what makes them behave on Avalonia: each host edit in an echo-suppression scope, the
  selected item kept across the edits (#229, #280), and a `SelectionChanged` trampoline that reports only the
  control's own changes. Wired by hand, an item control had both bugs those issues fixed.
- **The helper:** `ItemsDescriptor` (`Isotope.UI.Core.V1Protocol.Descriptor`, public, in `api/`): `ElementItems`
  (element items, keyed, upstream's `ItemsHost`), `ContainerItems` (items in the library's containers, matched by
  position as upstream's `TabItemsHost`; the developer chose upstream's positional matching over a keyed container
  host, 2026-12-03) and `ControlledSelectedIndex` (on a `SelectingItemsControl`: the user's changes only, the restore
  before the controlled write). Isotope's `TabControl` and `Carousel` now use it, so their tests cover it; their
  payload types are gone, and one internal payload serves every control.
- **One payload per type on a control:** upstream's per-control payload box held one type, and asking for another
  replaced it. A record's generated events (the generator's `__EventPayload`) beside the helper's selection dropped
  each other's trampoline slot on every render and subscribed again: with the old store, the generated-event test's
  one click after a mount and three renders is reported four times. The custom-event anchor list
  (`IsotopeBinding.OnCustomEvent`) was kept in the same box, so it and a hand-coded payload replaced each other too
  (read from the code, not tested). The seam's store now holds a short list, one payload per type.
- **The generator:** a record's `HasCallbacks` override was emitted `protected`, which CS0507 rejects in an assembly
  that sees Isotope's internals (its own test projects); it is `protected internal` there now. A library elsewhere
  still gets `protected`.
- **A descriptor needs a public parameterless constructor:** `ControlDescriptor<TElement, TControl>` requires
  `TControl : new()`, so a control without one can't have a record; its `Factory` changes only how the control is
  made.
- **Review pass 1** (`high`): the restore's fallback (the item now at the index of one that left) now applies only
  where Avalonia selected an item itself, a control that always keeps one selected; a control that can have none (a
  library's list) keeps its cleared selection, with nothing reported, while an item that only moved stays selected
  where it went. `ContainerItems` takes a `ContentControl` whose `Content` is the mounted content, as upstream's host
  reconciles and tears the content down through it, and refuses another when the item mounts. Elsewhere: the doc says
  a selecting control needs `ControlledSelectedIndex` to keep its selection, the descriptor is null-checked, and the
  comments saying a control holds one payload are updated.
- **Review pass 2** (`medium`): a selection the edits cleared (the selected item left a control that can have none, or
  the last item went) is reported as -1, so an uncontrolled app's index doesn't go stale; closing a TabControl's last
  tab is reported too (#280 had waived it), while the first item added still isn't reported, as before. A multiple
  selection is left as Avalonia makes it, neither restored nor reported: writing the index would deselect the rest
  (`SelectionMode`, protected on Avalonia's `SelectingItemsControl`, is read through a subclass). The item kept for
  the restore is held weakly, since a selecting control whose record has no controlled selection never restores.
  Waived: a container refused at mount leaves its already-mounted content mounted (a library's programming error,
  found on its first mount; the host's container callback has no reconciler to unmount with).
- **Tests:** library 2,238 → 2,246 on each framework (8 new in `ItemsDescriptorTests`, over a test pivot (a
  `SelectingItemsControl` always selected, with a plain .NET event), test lists with a single selection that can be
  empty and with a multiple one, and a plain `ItemsControl`, each as a library writes them; a TabControl test gains
  the last tab closed). Each break was run on committed work: a one-type store fails the generated-event test (one
  click after a mount and three renders reported four times); no restore fails the pivot's close test with the
  TabControl and carousel restore tests (5); no echo scope fails 8; no source filter fails the two nested-list tests;
  the fallback on any control fails the list test; no container check fails the wrapping-container test; restoring a
  multiple selection fails the multiple-selection test; no -1 report fails the list test and the TabControl close
  test. The weak reference isn't tested. Reverting the generator's access fails the test project's build.

## A TabControl's selection when a tab is closed (issue #280, 2026-12-03)

- **The question:** whether a keyed move of the selected tab makes the TabControl jump to its first tab, as it made
  the carousel jump (#229). Measured headless (tabs `A, B, C`, keyed contents, the selection set as a click does; the
  same with and without a window): it doesn't. The TabControl doesn't use the carousel's keyed items host but
  upstream's `TabItemsHost`, which matches tabs by position: a reorder keeps every `TabItem` and reconciles each tab's
  content where it stands, so the selected index stays and shows the tab moved there (`C, A, B` with the third
  selected shows `B`), with nothing reported. A moved tab's state doesn't follow it, as upstream's: keyed content is
  remounted, and unkeyed content of the same type keeps the state of its position (known issues).
- **What did jump:** the host removes the surplus containers from the end, so closing a tab while the last one is
  selected (`A` closed, `C` selected) or closing the selected last tab takes the selected container, and Avalonia
  selected the first tab without a report. The carousel's restore now serves both controls (`SelectionKeptItems`): an
  uncontrolled TabControl selects the tab now at the index it had, the last when it was past the end (`C` stays
  selected in the first case, `B` in the second), and reports the new index. A controlled one selects the state's
  index, as before. A tab closed before the selected one, with the selected container kept, leaves the selected index
  as it was, so the tab shown changes (`B` selected, `A` closed: `C` is shown): a host that matches by position can't
  tell that close from a move.
- **Tests:** library 2,234 → 2,238 on each framework (4 new in `TabControlTests`: closing a tab that takes the
  selected container; the restored index reported into component state, which the next render shows; a controlled -1,
  which is the state's and gets no report (TabControl writes it to the control, where the carousel leaves a negative
  index to it; review pass 1 had suggested the carousel's rule, pass 2 found why it doesn't fit); and moving the
  selected tab). Each break was run on committed work: without the restore, the closing test fails (index 0, expected
  1); without the report, it fails with the state test and the carousel's two restore tests; ignoring any controlled
  index fails the two existing controlled-index tests, and taking the carousel's rule fails the -1 test. The move test
  pins upstream's positional behaviour and passes either way.
- **Waived:** no report when the last tab closes or the first arrives (the carousel's gap too, and TabControl's before
  this change; pre-existing).

## A single slot unmounts first (issue #284, 2026-12-03)

- **What changed:** when a slot that holds one control (the root, a component's output, an error boundary's child) gets
  an element it can't update, the seam's `ReconcileSlot` now unmounts the old control and then mounts the replacement,
  as upstream's `ReconcileImperative` does. The old component's cleanups and `.OnUnmount` run before the new one
  renders, and a shared element ref is cleared and then taken by the replacement. (React renders the new one first and
  runs the old cleanups before the new effects; upstream's single slot is the reference here.) The same path serves an
  element tooltip, a flyout's content and a dialog's body, which upstream also reconciles through its single slot. A
  child list is unchanged: upstream's vendored `ChildReconciler` mounts the replacement first, and its effects run
  before the old one's cleanups. A flyout whose target becomes another control unmounts the old target first, in a slot
  and in a child list, as upstream's `UpdateFlyoutElement` does (review pass 1 found the seam mounting first there). One
  single-slot path still mounts first, as upstream's does: a control handler whose `Update` returns a new control has
  mounted it before the slot unmounts the old one (upstream's `ReconcileImperative` does the same).
- **#157's rule corrected:** "a replacement takes the ref before the old control unmounts" holds in a child list only.
  Its test in the root slot (`A_replacement_mounts_before_the_control_it_replaces_unmounts`) pinned the seam's order,
  not upstream's; it is now `A_replacement_mounts_after_the_control_it_replaces_unmounts`.
- **A replacement that throws:** the slot has already torn the old control down but still holds it, and whatever
  discards the failed tree (a boundary's retry, the host's release) would walk it again. A component's cleanups and
  `.OnUnmount` were already safe to call twice, but a control handler's or descriptor's unmount hook was not. The
  reconciler now records such a control, and `UnmountChild` skips it (a flag spares every other unmount the lookup). A
  control's content or named slot (`ReconcileV1Child`), which already unmounted first, records it the same way (review
  pass 2). A teardown that itself throws part-way is still walked again by whatever discards the tree; recording it
  would skip the cleanups of the children the throw never reached, so it is left as it was (waived, pre-existing). The
  boundary's retry from its fallback still mounts the child first, on purpose: if the child fails again, the fallback is
  updated in place and keeps its state.
- **Tests:** library 2,225 → 2,234 on each framework (9 new in `SlotReplacementOrderTests`: the order in the root slot,
  a component's output and a boundary's child, the child list's unchanged order, a flyout's target replaced in the root
  slot and in a child list, and a replacement that fails in a boundary (a component's render, and a control's content)
  and at the root (a control's creation; a component's render there is caught first and never reaches the slot), each
  tearing the old control down once, counted by a descriptor's unmount hook). Each failed with its behaviour broken:
  mounting first fails the three order tests, the boundary failure and #157's ref test; dropping the record fails both
  failure tests (the hook ran twice). The child list's test pins upstream's order and passes either way.

## Accessibility hooks through a platform service (issue #231, 2026-12-02)

- **What:** `UseReducedMotion`, `UseHighContrastScheme` and `UseAnnounce`, with Reactor's names. The first draft (PR
  #260) read Windows' settings from the core with `LibraryImport` and a window hook; the developer decided against OS
  code in the core (2026-12-01), so the two preferences now come from a platform service: the core defines
  `IAccessibilityPreferences` and `IsotopePlatformServices.AccessibilityPreferences`, whose default reports nothing, and
  Isotope.UI.Avalonia.Desktop registers Windows' reader (`SPI_GETCLIENTAREAANIMATION`, `SPI_GETHIGHCONTRAST`,
  `WM_SETTINGCHANGE`) from `CreateDefaultAppBuilder()`, or `.UseIsotopePlatformServices()` on an app's own builder, and
  only over the default. Tests register a fake service instead of a host override. The sample app registers it too,
  and its Theme page shows both preferences and an **Announce** button, with three new checklist lines (132 in all).
- **Found by the reviews:** Avalonia chains every window procedure hook (`Win32Properties.AddWndProcHookCallback`) into
  one delegate and returns the last one's result when any set `handled`, so a hook that answers every message, as the
  draft's did, overrides an app's own (custom chrome's `WM_NCHITTEST`, for one). Windows' changes now reach a hidden
  top-level window of Isotope's own (a message-only window gets no broadcasts), one per process, made on the UI thread.
  Avalonia makes automation peers when a client first asks, and only a peer reports the text change a screen reader
  announces, so the announce region makes its peer at mount (not checked with a screen reader: a checklist line).
  Making the hooks bind five more calls in upstream's samples, so the samples baseline moves: compile errors after the
  fixes 2,576 → 2,571, ISOMIG013 122 → 117.
- **Tests:** library 2,194 → 2,225 on each framework (15 skipped here, the two new Windows-only ones among them: the
  Windows reader, and the hidden window's delivery through `SendMessage`, which CI's Windows legs run). 16 deliberate
  breaks each failed at least one test. Not provable on Linux: the Windows-only tests, the default builder's
  registration (on Linux it registers nothing either way) and `Announce` posting to the region's own dispatcher
  (headless has one). A `Task.Run(...).Wait()` in the off-thread test ran inline on the UI thread, so the test passed
  with the fix broken; it uses a thread of its own now.
- **Review:** `high` (179,280 tokens): 7 findings, all fixed (the region rendered twice is documented, not changed).
  `medium` (125,583 tokens): 4 findings, all fixed.
- **Not checked:** no real window or screen reader here. The Theme page's three lines are for the next run.

## The sample app shows each area (issue #238, 2026-12-02)

- **What:** ten new pages, so the real-window checklist covers every area the alpha holds: Flyouts (flyouts, a menu
  flyout, a right-click flyout with its own state, the drop-down, split and toggle split buttons, the popup), Inputs
  (a controlled text selection, the password box, the auto-complete box, the date and time pickers, the calendar date
  picker, a range calendar, the pips pager), Focus (`UseFocus`, `UseFocusTrap`, `UseElementFocus`, F5 scoped by
  `CommandHost`), Pointer (pointer and key events, a pan, drag and drop), Panels (canvas, shapes, relative panel,
  uniform grid), Animation (the four transitions), Collections (carousel, grid view, refresh container), Navigation
  (a stack with a slide, a page cache and a cancelled leave), Async data (the three hooks against a pretend server
  with a switch that fails its next answer) and Windows (the window hooks, drag-move, the aspect ratio and a second
  window). 23 pages in all; the checklist has 129 lines, 43 of them new (86 before; `grep -cE '^- \[( |x)\]'`), none run in a real window yet.
- **Found:** the shell's split view was 30 too tall: it grew to fill the column under the menu bar but wouldn't shrink
  below its content, as CSS's `min-height: auto` doesn't, so it took the window's whole height and the bottom 30 of
  every page and of the list lay below the window's edge. It shows now that the list is longer than the window; it
  is `Flex(grow: 1, basis: 0, minHeight: 0)`, and the fit test checks the list's bottom and that no page's control
  hangs below its edge (outside a scroll viewer).
- **The page list scrolls:** 23 names at the theme's item height don't fit 680, and the list box element has no item
  padding to make them; a style in `Program` wouldn't reach the headless tests. The tests scroll an item into view
  before clicking it, as a user does.
- **Headless page transitions:** a navigation's transition stood still in a test that only ran the dispatcher's jobs,
  whatever the transition, as #235 found for the transform transitions: an animation asks for its next frame through
  a dispatcher timer, which `RunJobs()` on an empty queue doesn't fire. With an empty job posted and the render timer
  ticked on each pump, every push and pop finished in 260 to 340 ms (a probe of slide and cross-fade, with and without
  the cache, alone and in a run). The host was never at fault.
- **Self-review** (`high`, then `medium`): the `high` pass found eleven issues, all fixed. Four were the pages' own
  faults: a Ctrl+click on the grid's selected tile set the photo to -1 and threw in the render (the shell's list
  ignores -1 for the same reason); the long list counted the placeholder rows of a page in flight as fetched; the
  "next answer fails" box stayed checked when a request other than the add used it up (the server now says so); and a
  pan cancelled mid-drag left the card at its offset (`onCancelled` now puts it back). The rest: closing the delete
  panel left the focus on a hidden button (it goes back to **Delete…**); a second window the user closed would open
  again at the next render, as `UseOpenWindow` does, so closing it now unchecks its box; a failed add took a task
  number; the Inputs page's dates followed the machine's calendar (now invariant); a checklist line said the chart
  shifts on the fifth value; the count of new checklist lines was wrong; and the two traps went into LESSONS.
  The `medium` pass found eight; six are fixed. The sample tests now unmount the app they open (`DispatcherHost`
  gained `Unmount`), so the Async data page's fetches are cancelled rather than landing in a later test; the composer
  sends the box's own text (a key typed just before Enter may not have rendered); the card has **Put the card back**;
  the calendar's line counts days, not nights; and the list's bottom is compared within half a pixel. The rename
  flyout keeping a dismissed draft is now a checked line: its component stays mounted, so it keeps its state. Not
  fixed: after a Ctrl+click on the selected tile the grid shows no selection (a controlled value equal to the last
  render's isn't re-applied, and `AlwaysSelected` makes Avalonia select the first tile, as the shell's list does on a
  Ctrl+click: #288); and `AsyncDataPage.Latency` is a static the tests set, safe while every test that opens the app
  is in the one serialized collection.
- **Tests:** library 2,183 → 2,194 on each framework: a `SampleAppTests` test per new page (each page's main
  interaction, and the Windows page in the app's own host, where the window hooks read the window), and one with a
  server that doesn't answer, for the loading states. Each fails with its page broken (19 breaks, among them each
  review fix but the pan's cancel and the invariant dates, which aren't driven headless). Drag and drop isn't driven
  headless either (the headless platform has no drag source; `DragDropTests` fakes it), so the checklist has it.
  CI's first run failed one test on Ubuntu (net9.0): a headless Ctrl+click on the grid's selected tile left it
  selected there, though it cleared it locally and on Windows. The test now clears the selection directly (-1, as the
  deselect does), which is what the page's guard is about.

## Docs pass for the alpha (issue #237, 2026-12-02)

- **What:** each area the alpha holds now has a page or a section of its own, listed in a new index,
  `docs/guide/README.md` (an area per row, from the CHANGELOG's list). The one area with no docs at all, the async data
  hooks (`UseResource`, `UseMutation`, `UseInfiniteResource`), has its own page, `docs/guide/async-data.md`, written
  for Isotope from the hooks' sources and upstream's page; its three examples are regions of the test project, run
  headless by `AsyncDataExampleTests`. Writing components' vocabulary (1,100 lines with no heading) has a heading per
  area, so each one has an anchor the index links to; nothing else in it moved, but the function component paragraph,
  now under its heading.
- **Kept as one page:** splitting Writing components into several would change the MCP server's guide names (its
  tests and agents read `writing-components`), the migration's messages that point to its "WinUI symbols" section, and
  the example files that name it. The headings and the index give each area a place without that.
- **Found:** Isotope's host never calls `FocusRevalidationService.RevalidateNow()`, so `RefetchOnWindowFocus` does
  nothing (upstream's `ReactorHost` does it on window activation), and Reactor's `Pending` element isn't ported (#286;
  the page and the known issues say so). The README's "not there yet" still listed grid views and flip views, which
  #229 added; its status now points to the guide index and the known issues and says the API may change until 1.0.
- **The public API note:** the known issues now have a section on it (see #236 below: `V1Protocol` stays public for
  control libraries' generated descriptors; `Core.Internal` will most likely become internal).
- **Checked:** every relative link and heading anchor in the README, the CHANGELOG, `docs/` and the guide resolves (a
  script that builds GitHub's anchors from the headings). The MCP server embeds the two new pages (its 112 tests pass).
- **Self-review** (one `medium` pass) found seven issues; six are fixed. The mutation example discarded `RunAsync`'s
  task, so a failed add left a faulted task nobody observed (#273's trap: it raised `UnobservedTaskException` in a later
  test): it awaits it now, and its test fails if the failure goes unobserved (it did, with the task discarded). Three
  claims were wrong against the hooks' source: without a `CacheKey` an entry belongs to the mounted component (its key
  holds a GUID per instance), so a remount starts from `Loading`; a `CacheKey` replaces the dependencies, so a change of
  dependencies alone doesn't fetch; and every page but the last must hold `PageSize` items, since rows map to pages by
  it. The index said every block is run (they are compiled and checked) and missed three areas. Waived: the MCP server
  lists the index as a guide named `README`; every guide's links are relative, and its names are the guide names.
- **Tests:** library 2,176 → 2,183 on each framework (5 example tests, and the snippet check for the two new pages).
  Each example test fails with its example broken (no dependencies, the wrong invalidation key, no error line, no row
  for the next page, the add's task discarded), and the snippet check fails on a changed block.

## Function components swapped in one slot (issue #282, 2026-12-02)

- **Found:** a root that rendered `page == 0 ? Component(Settings) : Component(Tasks)` threw `HookOrderException` when the
  page changed: the reconciler kept the first function's node and ran the second function on its hooks.
- **Upstream does the same:** its `Reconciler.CanUpdate` matches a `FuncElement` or `MemoElement` by element type and
  key only (a class component by its type too), and it resets a component's hooks after a `HookOrderException` only
  inside a hot-reload pass. So this was upstream's rule, not a seam mistake.
- **Decided (the developer, 2026-12-02): Isotope differs.** `CanUpdate` (the seam, `Reconciler.cs`) compares a
  function or memo component's render method (`RenderFunc.Method`): another method mounts afresh, with its own hooks,
  and the old one unmounts, as React does with another function. The method, not the delegate, so a lambda written
  inline, a new delegate on each render, keeps its state. Every match goes through `CanUpdate`, the vendored child
  reconciler's included, so one rule covers a slot, children and keyed lists. Two inline lambdas in one slot are the
  same component only if they are the same lambda; a delegate to the same method on two objects is one component, and
  so is one lambda that calls whichever page is current (`ctx => pages[page](ctx)`): those still need a key per page
  (the guide and the known issues say so; a test keys one). A delegate bound to another delegate's `Invoke`
  (`pages[i].Invoke`, or another delegate type converted) is compared by the inner delegate's method, as every page
  would otherwise share `Invoke` (review pass 2). A delegate compiled on each render (an expression tree, a
  `DynamicMethod`) is a new method each time, so it mounts afresh on each render.
- **Where the method can't be read** (trimmed or AOT metadata; upstream's `DiagnosticText` and the devtools' tree walk
  catch the same `NotSupportedException`), the first failure turns the rule off and components match by position and
  key, as upstream's do. No test reaches it: the JIT always reads a delegate's method. The switch is process-wide (a
  fallback per pair would throw on every render of that component).
- **Cost, measured:** `Delegate.Method` on two new delegates and the compare took 97–108 ns over creating them (26–27
  ns), in a Release console app on net10.0, 1M pairs, rounds 2 and 3 of 3. A render of 1,000 inline components pays
  about 0.1 ms more. Kept.
- **Hot reload:** an edit that makes the compiler emit a new method for a lambda (a change to what it captures) now
  mounts that component afresh, losing its state, where before it kept the old hooks. Isotope's reconciler has no
  hot-reload support yet (tier 3). The known issues list it.
- **Found on the way, not changed:** a replacement mounts the new component, running its effects, before the old
  one's cleanups run (React runs the cleanups first). Upstream's child lists do the same, but its single slot (the
  root, a component's output) unmounts first, and the seam's `ReconcileSlot` has mounted first since #1. Unmounting
  first there passes every test but #157's, which pins the order on purpose (a replacement takes the element ref
  before the old control unmounts), so it changes a #157 rule and is left to #284 (review pass 2 flagged it; waived
  here: control and class component swaps already ran in this order, and a function component swap threw before).
  The known issues list it.
- **Tests:** library 2,168 → 2,176 on each framework (8 new in `FunctionComponentIdentityTests`: the swap both ways in
  the root slot, among children and among keyed children, with `Component` and with `Memo` (one with no dependencies,
  which would otherwise skip its render), pages passed through another delegate type's `Invoke`, a lambda that calls
  either page and is keyed by page, and an inline lambda that keeps its state).
  With the rule reverted, the six swap tests fail; without unwrapping `Invoke`, the `Invoke` test fails; comparing
  delegates instead of methods failed all six tests of pass 1's set; dropping the key check fails the keyed one.

## Public API snapshot (issue #236, 2026-12-02)

- **What:** `api/` holds a text listing of the public API of each package the alpha publishes: the library, the desktop
  startup and the devtools. `PublicApiTests` (in the library's tests and the devtools tests) writes the listing from the
  built assembly and fails on any difference, showing the lines added and removed. A PR that changes the API on purpose
  runs the tests with `ISOTOPE_UPDATE_API=1` and commits `api/`, so the change shows in its diff (PROCESS §3).
- **How:** written over reflection in `tests/Shared/PublicApiListing.cs`, so no package is added (PublicApiGenerator or
  the public API analyzers would each be a new dependency, and their Roslyn would lag the C# 15 compiler). It lists public
  and protected members of public types, one per line in C# syntax. Nullable annotations and tuple element names are
  read from the compiler's `[Nullable]`, `[NullableContext]` and `[TupleElementNames]` attributes: .NET's
  `NullabilityInfoContext` marks every unconstrained `T` as `T?`, and has no tuple names (`UseState` returns
  `(T Value, Action<T> Set)`). The flags follow Roslyn's layout: one per position in a depth-first walk, none for a
  value type that isn't generic or for `Nullable<T>` itself, and 0 for another generic value type (a tuple). An
  `extension(IsotopeApp)` block is shown as written, without the static methods that implement it. `closed` records
  are marked. `notnull` comes from the parameter's own flag or its nullable context. A nested type is named
  `Outer<T>.Inner`. The compiler's own `[Obsolete]` on constructors of types with required members, and on ref
  structs, is left out.
- **The listing is tested on its own:** a fixture of each shape (tuples, nested and nullable; `T`, `T?` and
  `notnull`; records and record structs; extension blocks; indexers; `ref`/`out`/`in`/`params`; defaults; operators;
  nested generics; static abstract and default interface members) is compared with the C# it should read as. Writing
  it found three mistakes in the first version: a `?` inside a tuple was lost, `notnull` was missed when the context
  gave it, and nested types lost their outer type's name. A record struct's synthesized `Equals(object)` shows no
  `?` because the compiler records no nullability for it (.NET's `NullabilityInfoContext` says Unknown too).
- **Self-review** (one `medium` pass) found ten more issues; nine are fixed and each fix has a fixture case. An
  indexer's parameters took their nullable context from the property instead of its accessor. A generic member of a
  generic extension block didn't match its implementation, and the block showed the compiler's `$T0`. The three
  frameworks' update runs could collide writing one file on Windows: each now writes its own file and moves it into
  place, which `ISOTOPE_UPDATE_API=1 dotnet test` over all three exercised. The failure message counted repeated lines
  as a set, and now names each line's type. A base type's nullability was ignored. Escapes were missing in `char`,
  `string` and `NaN` defaults. An author's own `[Obsolete]` was dropped next to the compiler's. A `sealed` interface
  member showed as `virtual`.
- **Left out:** a base list shows only the interfaces a type adds (as C# writes it), and their type arguments carry no
  `?`: reflection can't read an interface's or a constraint's nullability. Tuples of eight or more elements aren't
  written as tuples. Neither occurs in the alpha's API.
- **Measured** from the listings: the library has 326 public types in 18 namespaces and 4,034 member lines. The desktop
  startup has one type (`IsotopeAppDesktop`: a constant and the `extension(IsotopeApp)` block with `CreateDefaultAppBuilder` and two
  `Run` overloads). The devtools have one (`DevtoolsAppBuilderExtensions`: `Flag` and `UseDevtools`). The listings
  are the same on net9.0, net10.0 and net11.0: each framework's run compared against the same files and passed.
- **What the listing shows about the alpha's API:** upstream's engine protocol is public: `Isotope.UI.Core.V1Protocol`
  (21 types) and `.Descriptor` (6), and `Isotope.UI.Core.Internal` (2 interfaces) is public despite its name. Both
  come from vendored files as upstream ships them. Decided (the developer, 2026-12-02, after #237 found it): both stay
  public. The descriptors the generator writes into a third-party control library call `V1Protocol` directly
  (`ControlRegistry`, `ControlDescriptor`, `DescriptorHandler`, `Panel`, `SingleContent`, the items hosts), so making
  it internal would break every such library; `Core.Internal` isn't used by generated code and will most likely
  become internal later. The known issues say so.
- **Tests:** library 2,165 → 2,168 on each framework, devtools 35 → 36.

## Collections: carousel, refresh container, grid view (issue #229, 2026-12-01)

- **What:** Reactor's FlipView is Avalonia's `Carousel(...)` (`CarouselElement`, `CarouselElement<T>`): every page
  mounted up front through upstream's items host, keyed. `RefreshContainer(content, onRefreshRequested)` is Avalonia's.
  `GridView(...)` keeps Reactor's name over a ListBox whose new `ItemsPanel` member is a WrapPanel (the #228 rule);
  ItemsView is renamed to `ListBox(items, keySelector, itemTemplate)`. ItemsRepeater isn't ported: Avalonia's is the
  separate Avalonia.Controls.ItemsRepeater package (12.0.0, 107,281-byte nupkg, Avalonia its only dependency; measured
  from the NuGet API), not added (adding a package is the developer's call; the agent recommends leaving it out of
  alpha.1).
- **Found:** upstream's items host edits a plain list with RemoveAt and Insert, and Avalonia's carousel (always
  selected) picks the first page when the shown one is taken out, so a keyed move jumped to page 0 unreported. An
  uncontrolled carousel now shows the page shown before where it went (or the page now at its index) and reports the
  new index; a controlled one shows the state's page; a negative controlled index is left to the control.
  RefreshRequested bubbles, so a nested container's refresh reached the outer callback: only the container's own is
  reported. The generator pairs an Action only with a RoutedEventArgs event, so OnRefreshRequested is hand-wired, and it
  can't map ListBox.ItemsPanel (ISOTOPEGEN1001), so that is hand-written too. TabControl uses the same items host and
  may jump the same way (#280).
- **Tests:** library 2,146 → 2,165 on each framework (2,086 → 2,105 on the PR's base) (19 new), migration 131 → 132; 20 deliberate breaks, 19 turned a test
  red (the value-diff and counter echo channels both suppress the carousel's synchronous echo).
- **Samples baseline** (CI's samples job): ISOMIG012 27 → 13, ISOMIG018 152 → 145, ISOMIG010 81 → 90 (7 the new
  `ItemsViewLayoutKind` note), ISOMIG013 119 → 122 (code the missing controls hid, 4 of it `UseReducedMotion`, #231),
  all diagnostics 878 → 869, files that build 139 → 141, compile errors after the fixes 2,582 → 2,576.

## Release configuration for the alpha (issue #240, 2026-12-01)

- **Versions:** untagged builds are `0.1.0-alpha.0.<height>` (MinVer's default pre-release identifiers, in
  `src/Directory.Build.props`), ordered below `0.1.0-alpha.1`; after a `v0.1.0-alpha.1` tag, `0.1.0-alpha.1.<height>`.
- **Published:** release.yml publishes the library, the desktop startup and the devtools (one list, `PUBLISHED_PACKAGES`,
  checked against `tools/packaging/lib/checks.mjs` by `tools/packaging/test/release.test.mjs`); the migration analyzer
  and the MCP server still build, pack and smoke-test in CI and the release run, unpublished. Triggers, permissions and
  secrets unchanged.
- **Notes:** `CHANGELOG.md` (Keep a Changelog, `0.1.0-alpha.1 (not released yet)`) and `docs/known-issues.md`;
  `docs/releasing.md` gains a step to bring both up to date through a PR before the tag. Publishing stays the
  developer's.
- **Tests:** packaging tests 28 → 32 (each new one red under a deliberate break); the five packages pack with warnings
  as errors. Samples unchanged (no library code).

## UseMemoCells, UseMemoCellsByKey and UseMemoCellsByIndex (issue #233, 2026-12-01)

- **Result:** upstream's `Hooks/UseMemoCells.cs` compiles on Avalonia as tier 2. The "theme layer" it waited for was
  `ResourceOverrides.ThemeRefs` (#200) read by `ChildDiffHints.IsThemeSensitive`; `ChildReconciler`'s ChildDiffHint fast
  path was already compiled. Upstream's UseMemoCellsTests (35), UseMemoCellsThemeSafetyTests (4),
  ChildReconcilerStructuralSkipTests (10) and HookDelegateCachingTests' 3 memo-cells tests pass unchanged or through
  rules. Library tests 2,086 → 2,146 per framework (2,069 → 2,129 on the PR's base: 52 upstream, 8 ours, each of ours
  red under a deliberate break); upstream engine tests 646 → 698.
- **Resource refresh, beyond upstream** (listed for the developer): a refresh pass (`Theme.NotifyResourcesChanged()`,
  contrast or accent) renders past memoized components so a render-time token is resolved again; the cell-memo hooks
  would have handed back cells holding the old brush, so the rule `memo-cells-resource-refresh` treats the pass as a
  change of dependencies (`RenderContext.InResourceRefreshPass`). Upstream's hooks don't do this.
- **Theme gate:** upstream returns a fresh array when a cell carries a ThemeRef override, because WinUI resolves it to a
  concrete brush that a skipped subtree would keep. On Avalonia the override set re-resolves on a theme switch with no
  render (ResourceOverrideTests), so the gate only costs a new array and a child walk here; kept to track upstream.
- **Not in Isotope:** Reactor's `REACTOR_HOOKS_007` analyzer (missing dependencies); the guide and the hooks' XML docs
  (rules `memo-cells-doc-*`) say to list dependencies by hand. UseMemoCellsByIndex's skip needs the hook's array to be the
  panel's whole children with no null, `Empty()` or group cell; otherwise the panel walks every child (same result).
- **Samples baseline:** unchanged (CI's samples job): no upstream sample calls these hooks.

## CommandHost: shortcuts scoped to a subtree (issue #205, 2026-12-01)

- **What:** Reactor's `CommandHost(commands, child)`, with its name and shape (`CommandHostElement(Command[] Commands,
  Element Child)`), as our own code (tier 3: upstream's host is a WinUI Grid with WinUI `KeyboardAccelerators`). The
  host is an Avalonia `Decorator` with a generated descriptor; `renames.json` keeps the record, factory and `Commands`.
- **How:** the commands go through `AcceleratorScope` (#254, #255), not Avalonia key bindings. When a key reaches the
  TopLevel unhandled (or the dialog's key handler or shadow binding), the hosts around the focus, found by walking the
  visual tree up from it (upstream's check), go first, nearest first; then the live controls' shortcuts in the order
  they went live (#196). This answers #265's "two shortcuts on one gesture" note for hosts. As upstream's, the first
  host command on the key takes it even when it can't run (disabled, still running, no action); `ExecuteAsync` runs
  too. #265's rules hold: a focused text box keeps its keys and characters, and while a dialog is open only a host
  inside it runs. A disabled or hidden host needs no check: Avalonia moves the focus out (tested).
- **Left as is** (listed for the developer): a host goes before the focused button's own shortcut on the same key
  (WinUI's order wasn't checked); a flyout's content isn't inside the host that opened it (visual tree, as upstream's);
  the dialog's key-binding path doesn't apply the typed-character rule (pre-existing, now for hosts too).
- **Tests:** library 2,069 → 2,086 on each framework (14 `CommandHostTests`, 2 `ContentDialogTests`, 1 guide example),
  real headless keys; 22 deliberate breaks, each new test turned red by at least one.
- **Samples baseline** (CI's samples job): ISOMIG012 34 → 27, ISOMIG010 78 → 81 (three `.Backdrop` calls the missing
  CommandHost hid, 20 → 23), all diagnostics 882 → 878, files that build 138 → 139, compile errors after the fixes
  2,586 → 2,582.

## Unobserved faulted tasks from tests that throw out of the dispatcher (issue #273, 2026-12-01)

- **Cause:** in Avalonia 12, when a posted job throws, `DispatcherOperation.InvokeCore` creates the operation's task in
  its `catch`, faults it and rethrows out of `RunJobs` (Avalonia.Base 12.1.6, decompiled). Nothing holds that task, so
  when a GC collects it the runtime raises `TaskScheduler.UnobservedTaskException` in whatever test is running then. A
  throwing `async void` (the drag source's `Start`) does the same through the dispatcher's synchronization context.
  Upstream's `UseMutationThreadingTests.OnOptimistic_Crash_Aborts_Before_Mutator` counts every such exception, so it
  failed when `DragDropTests.A_drag_the_platform_fails_ends_cancelled_and_the_error_goes_on` ran before it. That drag
  test was the only one whose task outlived it (a temporary hook forcing a GC after every test of a full net10.0 run
  found no other). A real app that handles `Dispatcher.UnhandledException` gets the same `UnobservedTaskException` noise:
  Avalonia's behaviour, not the library's.
- **Fix (test project only):** `UnobservedTasks.Surface()` (collect and wait for finalizers) replaces four inline loops,
  and the drag test calls it too. Upstream's check is unchanged. A GC after every test was ruled out: it added 70 s of
  GC to a ~2-minute net10.0 run.
- **Measured:** the pair, filtered with `dotnet test --filter` on net10.0, failed 10 of 20 runs before the fix, 0 of 20
  after, and 6 of 10 with `Surface()` emptied. Library tests 2,068 → 2,069 (`UnobservedTasksTests`, red with
  `Surface()` emptied).

## A flaky UseResource test: a plain test bound a pool thread as the UI thread (issue #243, 2026-12-01)

- **Cause:** Avalonia 12 binds `Dispatcher.UIThread` to the first thread that asks, and each headless test clears that
  binding when it ends. A plain `[Fact]` that then makes an Avalonia object (`NavigationHostTests`' `CrossFade`) bound its
  own thread-pool thread as the UI thread until the next headless test. A later plain test on that pool thread got a
  queue from `DispatcherQueue.GetForCurrentThread()`; `UseResource(dispatcher: null)` captures it, as upstream's
  `TryCaptureCurrentDispatcher` does, and posted its continuation into a queue nothing pumps: the 10 s timeout. When it
  hit depended on xUnit v3's seeded order and on which pool thread ran the test, so load changed it. The library and the
  seam were right.
- **Fix (test project only):** an assembly-level `[ParkUIThread]` reads `Dispatcher.UIThread` from a dedicated
  background thread before each test, so when nothing holds the binding the UI thread is a thread that runs no test.
  Headless tests reset and rebind it as before.
- **Measured:** with xUnit seed 1252376084 and the pair `NavigationHostTests.Transitions_map_to_Avalonias_page_transitions`
  and `UseResourceTests.Null_Dispatcher_Runs_Continuation_Inline` on net9.0, 27 of 60 runs failed before the fix and 0
  of 60 after (twice); 6 full net9.0 runs, 3 at a time, 0 failures. Library 2,066 → 2,068 (2 `UIThreadParkingTests`,
  each red without the attribute).
- **Not this cause:** `UseMutationThreadingTests.OnOptimistic_Crash_Aborts_Before_Mutator`'s rare failure is unobserved
  faulted tasks leaked by tests that throw out of the dispatcher on purpose (#273, above).

## Window hooks (issue #232, 2026-12-01)

- **What:** upstream's `UseOpenWindow`, `UseWindowDragMove`, `UseWindowAspectRatio` and `UseIsCovered` as our own tier 3
  part of `RenderContext` (`Hosting/RenderContext.WindowHooks.cs`, plumbing in `Hosting/WindowHooks.cs`), with
  `Component` forwarders, on Avalonia's API only (no OS conditionals). `UseOpenWindow(key, title, root | factory, width,
  height)` returns Avalonia's `Window` through `IsotopeApp.OpenWindow` (new optional `key`; new `IsotopeApp.FindWindow`).
  `UseWindowDragMove` hands the press being handled to `Window.BeginMoveDrag`. `UseWindowAspectRatio` is a per-window
  stack (last mounted wins) that resizes the client area to the ratio when it applies, after each `WindowResizeReason.User`
  resize (keeping the dimension the user changed), and when the window opens or returns to normal. `UseIsCovered` is
  minimized or hidden.
- **Differs from upstream:** no `WindowSpec` yet (title and size are parameters); the drag must start from a press
  (upstream polls the cursor); the ratio is corrected after each resize rather than during the drag, applies at once,
  and is the client area's; covered isn't z-order (Avalonia reports none; a platform service in the desktop package
  could add it later). Desktop lifetimes only: elsewhere `UseOpenWindow` returns null and the others fall back.
- **Measured:** library 2,038 → 2,066 on each framework (28 `WindowHooksTests`; 1,989 → 2,017 on the PR's base); each
  new test but a no-throw smoke test went red under a deliberate break (30 breaks, by script). A user resize is
  simulated through the headless window's internal `Resize(size, User)` by reflection.
- **Hands-on:** #270, the real-window check (drag, resize under the lock, minimize, a second window).
- **Samples baseline** (CI's samples job): ISOMIG013 120 → 119, all diagnostics 883 → 882.

## Basic animation (issue #235, 2026-12-01)

- **What:** spike L's design (`docs/spikes/L-animation.md`, section 5). `.Scale(uniform)` / `.Scale(x, y)`,
  `.Rotation(degrees)`, `.Translation(x, y)`, `.RenderTransformOrigin(RelativePoint)`, and `.OpacityTransition`,
  `.ScaleTransition`, `.RotationTransition`, `.TranslationTransition` (`TimeSpan? duration, Easing? easing`; Reactor's
  300 ms and `SplineEasing(0.8, 0, 0.2, 1)`). The pivot is the centre (decided). A `ScaleTransform`, `RotateTransform`
  and `TranslateTransform` in one `TransformGroup`, set once as `RenderTransform`; `ElementModifiers.Transitions`
  (`VisualTransitions`) compares by value (`TransitionTiming`: spline and spring easings by their values, Avalonia's
  parameterless ones by type, others by reference). Guide: `docs/guide/animation.md`.
- **Beyond the spike:** while the transforms are set, the theme's `RenderTransform` transition is left out of the
  control's `Transitions`. It animates `TransformOperations` only, so on the button family it held an identity transform
  in the group's place for 75 ms. A `Transitions` written with `.Set(...)` is kept under Isotope's. The theme's
  collection is read again only on attach, because taking Isotope's off an attached control drops the opacity
  transition, and Avalonia ends the animation of a transition that leaves the collection. A local `RenderTransform` (a
  Path's, or an action's) comes back when the transform modifiers go.
- **Left as built** (listed for the developer): a transform transition declared with no value still takes over
  `RenderTransform` (a button's pressed shrink goes while it is set), as the spike says; a theme changed while the
  control stays attached isn't re-read; a `.Set(...)` writing `Transitions` each render can end a running opacity fade
  (the guide says to set it once in `.OnMount(...)`).
- **Headless tests:** a transition asks for its next frame through a dispatcher timer, and `RunJobs()` on an empty
  queue fires no due timer, so a lone transform transition stood still. The tests post an empty job before each pump.
  They check progress against the range of time measured around the frames, never a fixed sleep.
- **Migration (frozen):** rename-table entries only. `TransformOrigin` → `RenderTransformOrigin` is a hand fix
  (ISOMIG007); the other seven keep their names with notes. `.Translation(x, y, z)` and the `Vector3` overloads now
  get a compiler error, not a migration note, until the analyzer is unfrozen.
- **Tests:** library 2,017 → 2,038 on each framework (1,989 → 2,010 on the PR's base) (17 `AnimationTests`, 3 `AnimationModifierTests`,
  the guide's page). 23 deliberate breaks each turned a test red. The new tests passed 45 of 45 runs before the review
  fixes (15 per framework, 5 of them with every core busy) and 15 of 15 after.
- **Samples baseline** (CI's samples job, after #228): ISOMIG013 138 → 120, ISOMIG007 22 → 24 (`.TransformOrigin`
  now a hand fix with its note), all diagnostics 899 → 883, compile errors after the fixes 2,588 → 2,586.

## Password box, calendars and pips pager (issue #228, 2026-12-01)

- **What:** `PasswordBox(text, onTextChanged, placeholderText)` keeps Reactor's name over Avalonia's TextBox with its
  `PasswordChar` set (the developer's decision: a Reactor-named factory over the Avalonia control, preconfigured, as
  VStack is); `TextBoxElement` gains `PasswordChar` and `RevealPassword`. Reactor's CalendarView is Avalonia's
  `Calendar(selectedDates, onSelectedDatesChanged)`; `CalendarDatePicker(selectedDate, onSelectedDateChanged)` and
  `PipsPager(numberOfPages, selectedPageIndex, onSelectedPageIndexChanged)` are Avalonia's (12.1.6 ships a PipsPager).
  Avalonia's calendars take DateTime, not DateTimeOffset.
- **Defaults kept from Avalonia** where Reactor's differ (the migration notes and the guide say so): a pips pager shows
  its previous/next buttons, a picker doesn't highlight today, and `PasswordBox` has no reveal (eye) button unless the
  Fluent theme's `revealPasswordButton` class is added (Reactor's default, Peek, had one).
- **Found:** Avalonia's CalendarDatePicker raises SelectedDateChanged from its template's calendar: posted after a
  write, inside it when the date is cleared, and again for the mount date when the template is applied. Upstream's
  armed echo (one write, one event) can't follow that; the picker keeps the date last written or reported instead.
  Avalonia's Calendar raises SelectedDatesChanged for each date, so one gesture is coalesced into one report; it moves
  a display bound to take in a selected date, so the range is written after the dates. A PipsPager clamps its page
  inside a NumberOfPages write and raises SelectedIndexChanged: a shrinking count goes after the element's page.
  Clearing a CalendarDatePicker's FirstDayOfWeek gives Sunday, where a new picker has the culture's day.
- **Tests:** library 1,989 → 2,017 on each framework (28 new), migration 130 → 131; 34 deliberate breaks, 31 turned a
  test red, 3 showed orderings that don't matter on Avalonia (simplified).
- **Samples baseline** (CI's samples job): ISOMIG012 45 → 34, ISOMIG007 20 → 22, ISOMIG010 77 → 78,
  ISOMIG013 136 → 138 (members the missing controls hid), diagnostics left 905 → 899, files that build 137 → 138, compile errors
  2,597 → 2,588.

## Shortcuts after the focused control, through the control (issues #254 and #255, 2026-12-01)

- **The bugs** (headless probes, #193 and #226): Isotope's shortcuts were Avalonia hot keys, key bindings on the
  TopLevel that run before the focused control's KeyDown, so a preset's Copy, Paste, Undo, Select all or Delete took
  a focused text box's keys; and a hot key runs an `ICommandSource`'s command without its click, so a toggle's shortcut
  didn't toggle and a ToggleSplitButton with a callback and a command did nothing.
- **WinUI's rules** (Microsoft Learn, "Keyboard accelerators"; upstream adds a `KeyboardAccelerator` and gets them):
  KeyDown bubbles from the focused element, an accelerator outside its route runs only if the key is unhandled at the
  root, and it invokes the control's automation pattern (Invoke, then Toggle).
- **The fix:** `AcceleratorScope` writes no `HotKey`. It keeps the live shortcuts (#196) and runs one when KeyDown
  reaches the TopLevel unhandled (a handler added when the first shortcut there goes live, after Avalonia's own),
  through the control's automation peer. A key that types a character in a focused, editable text box doesn't run a
  shortcut. While a dialog is open, only its shortcuts run (from its key handler and its shadow bindings); before, a
  shortcut inside a dialog did nothing. The automation accelerator key is `AutomationProperties.AcceleratorKey`. The
  guide's `with { Accelerator = null }` is gone. The text box's own keys come from Avalonia's
  `PlatformHotkeyConfiguration`, with no OS conditionals.
- **Left as is:** focus in a windowed popup reaches no page shortcut (as before; WinUI would run them); two shortcuts on
  one gesture run in the order they went live (#196), not nearest the focus; a window `KeyBinding` on a dialog
  shortcut's gesture runs it before the dialog's focused text box; app `window.KeyDown` handlers added before the first
  shortcut goes live run before it.
- **Tests:** library 1,960 → 1,989 on each framework (26 `ShortcutRoutingTests`, 3 `ContentDialogTests`); 13
  deliberate breaks each turned tests red.
- **Samples baseline:** unchanged (CI's samples job).

## Any flyout on the drop-down and split buttons (issue #256, 2026-12-01)

- **What:** `DropDownButton`, `SplitButton` and `ToggleSplitButton` take any flyout element as upstream's do (`Flyout` is
  `Element?` again): `MenuItems(...)`, `ContentFlyout(...)`, or any element as a flyout's content (a `Flyout(...)` or
  `MenuFlyout(...)` element there is content mounted as itself, as in the context slot and upstream's
  `CreateFlyoutFromElement`). The three `Flyout` shape entries left `renames.json`.
- **How:** a third flyout slot, the button's own (`FlyoutSlots.Slot.Own`, its own attached property), written from the
  descriptor, so a setter, a flyout element or a command bar flyout around the button writes after it and wins. #226's
  rules hold: it takes another flyout's place only when it comes and that one isn't open (Avalonia hides an open flyout
  when the slot changes), and goes back in as soon as the slot is emptied. Its content is in `OwnedFlyoutContentsOf`, so
  the dirty path and the context check reach it; on unmount the flyout slots are released before a command bar flyout.
  A switch between a menu and a flyout of elements makes a new flyout, so an open one closes (upstream's makes a new one
  too).
- **Tests:** library 1,952 → 1,960 on each framework (8 new); 9 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job): ISOMIG007 21 → 20 (FlyoutDemo's `SplitButton(..., ContentFlyout(...))` no
  longer reported as changed shape), all diagnostics 906 → 905.

## Animation on Avalonia: spike L (issue #234, 2026-12-01)

- **Recommendation for the alpha (#235), accepted by the developer (2026-12-01): Avalonia's property transitions, one
  transform per channel.** Report:
  `docs/spikes/L-animation.md`; measured with the programs in `spikes/L-animation/` (untested spike code; its README
  gives the command behind each number). `.OpacityTransition()` is a `DoubleTransition` in the control's `Transitions`;
  `.Scale()`, `.Rotation()` and `.Translation()` write a `ScaleTransform`, `RotateTransform` and `TranslateTransform` in
  one `TransformGroup` set once as `RenderTransform`, each with its own `Transitions`, so only the declared channels
  animate, as Reactor's. One `TransformOperations` with one transition can't do that (measured).
- **Five reconciler rules, each measured to matter:** write a value only when it changed; keep the transition objects
  while their declaration is equal (rebuilding them mid-flight cuts the animation to its end); on a control in the tree
  write the transitions before the values, on a mount the values first; merge the opacity transition with the theme's
  own `Transitions` (a Button keeps its press animation). A retarget continues from the current value with nothing
  extra.
- **Measured (headless, real time):** each channel mid-flight at progress 0.51 at about 306 ms of a 600 ms linear
  transition; an unchanged re-render through the library's reconciler doesn't restart it; of 126 Fluent control types,
  4 set `Transitions` and 6 set `RenderTransform` on themselves (a transform modifier replaces the button family's
  press scale while set); on 1,000 controls animating at once, per-channel transitions add 4 to 23 µs per animating
  control per frame above rendering.
- **Later, not in the alpha:** layout animation through the compositor's implicit `Offset` animation (works headless),
  springs, interaction states, connected animation.
- **Decided (the developer, 2026-12-01): transforms pivot on the centre**, Avalonia's default `RenderTransformOrigin`,
  not Reactor's top-left corner. Migrated code that scales or rotates without `.TransformOrigin` turns about a different
  point; the migration should report it once the migration side is unfrozen (noted on #235).

## Focus hooks (issue #230, 2026-12-01)

- **What:** upstream's `UseFocus` and `UseFocusTrap` vendored as tier 2 (rules `use-focus-*`, `focus-trap-*`).
  `UseFocus()` returns upstream's `FocusManager` (`Isotope.UI.Hooks`): fields registered by name with
  `.Focus(fm, name, autoFocus)` on a `TextBox` or `NumericUpDown`; `FocusField`, `FocusFirst`, `FocusNext` (submits
  from the last field), `FocusPrevious`; `autoFocus` focuses once the field is in the window (Avalonia's `Loaded`).
  `UseFocusTrap(isActive)` with `.FocusTrap(handle)` refuses a move out of the container on Avalonia's bubbling
  `LosingFocus` (`FocusChangingEventArgs.TryCancel`); `TopLevel` stands in for `XamlRoot`, `IsEffectivelyVisible` for
  `Visibility`, `GetVisualParent` for `VisualTreeHelper`.
- **Differs from upstream:** Tab cycles inside an active trap, as upstream's docs say; upstream's handler only refuses
  the move out, so its focus stops at the edge. The container's `KeyboardNavigation.TabNavigation` is `Cycle` while a
  trap holds it, counted per handle and removed on release (`Seam/FocusTrapTabCycle.cs`). As upstream's, the trap
  doesn't move the focus in, restore it or handle Escape, and refuses moves into overlay popups (documented).
- **Source break, kept (the developer, 2026-12-01):** `Isotope.UI.Hooks.FocusManager` beside
  `Isotope.UI.Input.FocusManager`, as Reactor has both. A file importing both namespaces aliases the one it names.
- **Tests:** library 1,919 → 1,952 on each framework (19 `FocusHookTests`, upstream's 12 `UseFocusTests` vendored,
  the one reading `ValidationContext` dropped, 2 guide examples); upstream engine tests 634 → 646; 20 deliberate
  breaks each turned a new test red; two tests no break could turn red were removed (Avalonia itself takes the focus
  off an unmounted or hidden container).
- **Samples baseline** (CI's samples job): ISOMIG013 142 → 136 (`UseFocus` and `UseFocusTrap` no longer reported),
  all diagnostics 912 → 906, compile errors after the fixes 2,599 → 2,597.

## StandardCommand (issue #193, 2026-12-01)

- **What:** upstream's `StandardCommand.cs` vendored as tier 2 (rules `standard-command-*`), its 32 presets with
  upstream's labels and docs: WinUI's keys become Avalonia's; Ctrl becomes the platform's command modifier from
  Avalonia's `PlatformHotkeyConfiguration` (Ctrl on Windows and Linux, Cmd on macOS; read on the UI thread only, else
  Cmd on macOS and Ctrl elsewhere); Redo is Shift+Cmd+Z where the modifier is Cmd; each symbol icon becomes its Segoe
  Fluent Icons glyph (`FontIconData`, a Windows font, as Isotope's other WinUI symbols).
- **Found:** like every Isotope shortcut (an Avalonia hot key, run before the focused control's KeyDown), a preset
  takes Copy, Paste, Undo, Select all and Delete from a focused text box (headless probe); WinUI lets the text box go
  first. #254 fixed it; until then the guide said to use `with { Accelerator = null }`.
- **Tests:** library 1,898 → 1,919 on each framework (21 new); 6 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #226): ISOMIG018 170 → 152 (StandardCommand no longer reported), all
  diagnostics 930 → 912, compile errors after the fixes 2,617 → 2,599.

## Drop-down and split buttons (issue #226, 2026-12-01)

- **What:** `DropDownButton(content, flyout)`, `SplitButton(content, onClick, flyout)` / `SplitButton(command, flyout)`
  and `ToggleSplitButton(content, isChecked, onIsCheckedChanged, flyout)` on Avalonia's controls. `OnClick` is
  Avalonia's `Click`, raised by the primary part only; `SplitButton.Command` is mapped as `Button.Command` (the whole
  button, arrow too, is disabled while it can't run, as Avalonia's is); `ToggleSplitButton.IsChecked` is controlled
  (`Optional<bool>`), echo-suppressed, as `ToggleSwitch`'s.
- **The drop-down** was a menu at first (`MenuItems(...)`: an Avalonia `MenuFlyout` in the button's `Flyout`, updated in
  place; it never replaces an open flyout and goes back when the slot is emptied). Any flyout (`ContentFlyout`, #225)
  came with #256.
- **Found:** Avalonia's `HotKeyManager` runs an `ICommandSource`'s command directly, not its click, so a command's
  shortcut doesn't toggle a toggle button (#255, fixed).
- **Tests:** library 1,871 → 1,898 on each framework (27 new); 27 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #227): ISOMIG012 52 → 45, ISOMIG007 20 → 21 (the drop-down's
  `Flyout` is a menu, a shape change), all diagnostics 936 → 930, files that build after the fixes 134 → 137, compile
  errors 2,623 → 2,617.

## Panels and shapes (issue #227, 2026-12-01)

- **What:** `Canvas(...)` with `.Canvas(left, top)` (and Reactor's anchored forms, `.CenterAt(x, y)`), `UniformGrid(...)`
  on Avalonia's control, `RelativePanel(...)` with `.RelativePanel(name, rightOf:, …)`, `Line` (Avalonia's
  `StartPoint`/`EndPoint`; Reactor's positional `Line(x1, y1, x2, y2)` kept) and `Path2D` (Avalonia's `Path`, with
  `Data` or path markup parsed by `PathGeometry.Parse` when it changes).
- **`Path2D` keeps Reactor's name:** a `Path` factory makes `Path.Combine(...)` fail with CS0119 in every file that
  imports the factories, since implicit usings import `System.IO` (10 of the repo's 138 such files use `Path.`).
- **RelativePanel:** Avalonia's attached properties take the sibling control, not a name, so names are resolved among
  the panel's children after every reconcile; a cycle throws, as WinUI's does. A fill rule is drawn through a copy of a
  `Data` geometry (Avalonia's `PathGeometry.FillRule` doesn't redraw), never written onto the caller's. Avalonia's path
  parser rejects NaN, Infinity and 1e400 (measured headless). Reactor's `WrapGrid` is reported as WinUI-only (use
  WrapPanel); `InterspersedGrid` says how to build its Grid.
- **Tests:** library 1,846 → 1,871 on each framework (25 new); 24 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #225): files that build after the fixes 131 → 134, compile errors
  2,640 → 2,623, all diagnostics 955 → 936 (ISOMIG012 64 → 52, ISOMIG013 152 → 142; ISOMIG011 117 → 120, WrapGrid now
  reported as WinUI-only).

## Flyouts and popups (issue #225, 2026-12-01)

- **What:** `Flyout(target, content)` and `MenuFlyout(target, items...)` wrap their target as `CommandBarFlyout` does:
  on an Avalonia `Button` (`SplitButton` too) the flyout is the button's own `Flyout`, so a click opens it; on anything
  else it is `FlyoutBase.AttachedFlyout`, which only `IsOpen` opens. `IsOpen` is one-shot, as upstream's (opens on
  mount and on a false→true edge; `false` doesn't close). `ContentFlyout(content, placement)` is an Avalonia `Flyout` for
  a slot: `.ContextFlyout(...)` now takes it, `MenuItems(...)` or any element (`ElementModifiers.ContextFlyout` became
  `Element?`). `Popup(child, isOpen, onClosed)` mounts Avalonia's `Popup` in the tree, at its own place (WinUI's),
  moved by `.Offset(h, v)`.
- **Content:** a flyout's content is a subtree owned beside its control (as an element tooltip's), mounted with the
  flyout (also while closed, as upstream's) and reconciled in place on every update, so it follows state while open.
  `OnOpened`/`OnClosed` are posted (WinUI raises them synchronously) and not raised once the element is unmounted.
- **Unlike upstream:** Avalonia's `ToggleButton`, `RepeatButton` and `HyperlinkButton` are `Button`s, so a click opens
  their flyout; Popup's `IsOpen` is written only when it changes (Isotope's controlled-value rule), so a dismissed
  popup doesn't reopen on a render while the state stays true.
- **Tests:** library 1,809 → 1,846 on each framework (37 new); 22 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #195): ISOMIG012 73 → 64, all diagnostics 964 → 955, files that build
  after the fixes 129 → 131, compile errors 2,649 → 2,640.

## TextBox selection (issue #195, 2026-12-01)

- **What:** `TextBoxElement.SelectionStart` and `SelectionEnd` (`int?`, Avalonia's names; Reactor's `SelectionLength`
  has a `shape` entry, so the migration reports it for a hand fix rather than renaming a length to an end) and
  `OnSelectionChanged(selectedText, start, length)`, kept as Reactor's: Avalonia's TextBox has no SelectionChanged
  event, and two callbacks (`OnSelectionStartChanged`, `OnSelectionEndChanged`) would each fire per gesture with an
  in-between state, while a migrated handler computing with the length keeps its meaning.
- **Behaviour:** the selection is written after the text, only when it differs from the last render's and the box
  doesn't already hold it; one posted report per change; Isotope's own write isn't reported, while changes the app
  didn't ask for are (a shorter text moving the caret; Avalonia clearing the selection on lost focus, which WinUI
  doesn't: `.Set(tb => tb.ClearSelectionOnLostFocus = false)` keeps it, documented and tested).
- **Tests:** library 1,795 → 1,809 on each framework (14 new); 16 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #223): ISOMIG013 155 → 152, ISOMIG007 19 → 20 (`SelectionLength`, left for
  a hand fix on purpose), all diagnostics 966 → 964, compile errors after the fixes 2,651 → 2,649.

## Common members (issue #223, 2026-12-01)

- **`Header` on Slider and ComboBox:** Avalonia's core controls have none, so the control's template is wrapped
  (`ControlHeader`): the theme's template under a header TextBlock, set at animation priority so the theme's template
  stays readable and is wrapped again when it changes (a vertical slider, a class, a template from `.Set`). The control
  stays the element's control; the header has WinUI's margins and colours, isn't hit-testable, and labels the control
  for assistive technology unless the app set a label.
- **`StepFrequency`:** Avalonia's snapping to ticks plus `SmallChange`; default 0 (moves freely, as Avalonia's; Reactor's
  default is 1, so a migrated slider moves freely until given `.StepFrequency(1)`). Ticks set too win over the step.
- **`HorizontalScrollMode`/`VerticalScrollMode`:** Isotope's `ScrollMode` (Avalonia has none; the migration maps WinUI's
  to it); `Disabled` is that axis's `ScrollBarVisibility.Disabled`, so the content fits the view on that axis, where
  WinUI's only blocks the user's scrolling.
- **`.SubtleButton()`:** WinUI's subtle brushes set on the button as theme tokens (`ButtonLookBrushes`, which
  `AccentButtonLook` now shares); the look named last wins. TextBox gains `.TextWrapping()` and `.AcceptsReturn()`.
- **Tests:** library 1,782 → 1,795 on each framework (13 new); 23 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #224): files that build after the fixes 126 → 129, compile errors
  2,699 → 2,651, all diagnostics 1,018 → 966 (ISOMIG013 196 → 155; ISOMIG005 118 → 107, WinUI's `ScrollMode` now
  renamed).

## App and host API (issue #224, 2026-12-01)

- **What:** `IsotopeApp.Windows` (the windows `IsotopeApp` opened that are still open, in order; a read-only
  snapshot, readable from any thread) and `IsotopeApp.PrimaryWindow` (the first of them; when it closes the next takes
  its place, as upstream's), both Avalonia's `Window`; `IsotopeHostControl.Reconciler` public, as upstream's.
- **As upstream:** a window is listed once its `configure` has run and unlisted when it closes, before its host is
  disposed; a failed open is unlisted, closed and disposed, and its own exception propagates.
- **Not added:** `IsotopeWindow.Closed`: nothing creates an `IsotopeWindow` on Avalonia (a placeholder for the
  vendored engine); a window's `Closed` is Avalonia's. Isotope's reconciler takes no registrations (upstream's
  `RegisterType`): controls register by their descriptors. ISOMIG015's note no longer says one window per app.
- **Left for after the alpha:** the migration still renames `ReactorWindow` to the placeholder `IsotopeWindow`, so
  `ReactorWindow w = ReactorApp.PrimaryWindow;` becomes a type mismatch (migration frozen).
- **Tests:** library 1,775 → 1,782 on each framework (7 new); 13 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, after #200): `host.Reconciler`, `PrimaryWindow` and `IsotopeApp.Windows` no
  longer reported, so ISOMIG013 214 → 196, all diagnostics 1,036 → 1,018, compile errors after the fixes 2,710 → 2,699.

## Per-control resource overrides (issue #200, 2026-12-01)

- **What:** `.Resources(r => r.Set(key, value))`, Reactor's lightweight styling: the values go into the control's
  Avalonia `Resources` on every render, a key a render drops is removed (only keys the overrides wrote, and only while
  they still hold that value; a value they replaced comes back), and values set on a panel reach the controls inside.
  Upstream's overloads with Avalonia's types, plus `Set(key, int)` (Avalonia's `FontWeight` is an enum, so `Set(key,
  0)` was ambiguous).
- **Tokens:** a `ThemeRef` resolves through Isotope's token map (the resources outside the control first, then the
  built-in WinUI values) for the control's variant and contrast, again on a theme, contrast or resource change, with no
  re-render. A token and a literal for one key: the token wins, as upstream's.
- **Keys:** every key upstream's samples set (13 `Button*` keys, `ControlCornerRadius`, `TextControl*`,
  `ContentControlThemeFontFamily`) has the same name in Avalonia's Fluent theme (checked against the strings in its
  compiled assembly), so there is no key table; an unknown key is stored and changes nothing.
- **Types:** Avalonia throws when a control reads a resource of the wrong type, so a number under a `Thickness` or
  `CornerRadius` key is converted (upstream's `ButtonBorderThemeThickness` 3.0), and a brush or token under a `Color`
  key becomes its colour; redone once the control is in the tree. Beyond upstream, which has no such check. An invalid
  colour string throws `FormatException`, as Isotope's other colour overloads do (upstream stores a grey brush).
- **Tests:** library 1,760 → 1,775 on each framework (15 new); 19 deliberate breaks each turned a test red.
- **Samples baseline** (CI's samples job, `measure-samples.mjs --check`, after #199): the 15 `.Resources` calls no
  longer reported, so ISOMIG013 229 → 214, all diagnostics 1,051 → 1,036, files that build after the fixes 125 → 126,
  compile errors 2,724 → 2,710.

## A subtree in another theme (issue #199, 2026-12-01)

- **What:** `.RequestedThemeVariant(ThemeVariant)`, Avalonia's name for Reactor's `.RequestedTheme(ElementTheme)` (the
  migration renames it). `ThemeVariant.Default` inherits again; `null` takes the modifier off.
- **How:** it writes Avalonia's `RequestedThemeVariant` on the element's own control. Avalonia registers that property
  on every styled element (`ThemeVariantScope`, `TopLevel` and `Application` only add themselves as owners; read in
  12.1.6), so the control is the scope of its subtree and no scope control is added: adding, switching or removing the
  modifier remounts nothing and keeps the subtree's state (tested, with a TextBox and a component's state). The issue
  proposed a `ThemeVariantScope` around the element; that would remount on every add or remove.
- **Inside the subtree:** bound tokens (`.Background(Theme.CardBackground)`) and the Fluent theme's resources follow
  the variant with no re-render, and so do a context menu and a tooltip opened from inside (headless). The theme hooks
  (`UseColorScheme`, `UseIsDarkTheme`), `ThemeRef.Resolve` in a render and `ThemeResource` keep the host's theme, as
  upstream's keep the app's.
- **Tests:** library 1,752 → 1,760 on each framework, migration 129 → 130; 8 deliberate breaks each turned a test red.
- **Samples baseline** (`measure-samples.mjs --check`): files that build after the fixes 124 → 125, compile errors
  2,728 → 2,724, migration diagnostics left 1,057 → 1,051 (ISOMIG013 235 → 229).

## What blocks upstream's samples, and the plan to the alpha (2026-12-01)

- **The developer's plan:** finish the core before more migration work, and release `0.1.0-alpha.1`
  (`docs/roadmap.md`, milestone `v0.1.0-alpha.1`). The migration side is frozen; its tables follow the library.
- **Measured** (`node tools/migration/measure-samples.mjs --out <folder> --jobs 2` at `UPSTREAM.lock`'s commit, then
  each project's migration diagnostics left, grouped by name): of the 1,057 left, about 555 name something Isotope
  lacks: members and modifiers 235, Reactor types 170, removed names 77, Reactor controls 73. WinUI-only controls
  (117) and Reactor.Advanced (197) no library work removes.
- **Most samples blocked** (projects, then uses): the window backdrop (9 projects, 44 uses; WinUI-only, reported),
  `CommandHost` (5, 7), `.Resources` on a button (4, 14), the host control's `Reconciler` (4, 8),
  `IsotopeApp.PrimaryWindow` (4, 7), ScrollViewer's scroll modes (3, 5), `.RequestedTheme` (3, 5),
  `UseReducedMotion` (3, 4), `StandardCommand` (3, 17), `SubtleButton` (2, 16), `Validate` (2, 17), `Header` on
  ComboBox and Slider (2, 5 each), the transforms and transitions (`Scale`, `Translation`, `Transition`, 2 each), the
  shapes' `Fill` and `Stroke` (2), `GridView` (2, 6), `PasswordBox` (2, 4), and FlipView, ItemsView, UniformGrid,
  MenuFlyout, WrapGrid, DropDownButton, SplitButton and Hyperlink (2 each).
- **Isotope's surface against Reactor's:** 94 factories; of Reactor's controls Isotope lacks, 29 have an Avalonia
  counterpart and 31 are WinUI-only (`reactor-controls.json`); 18 of Reactor's 52 hooks are missing (`reactor-api.json`'s
  notes); Reactor's `Animation/` folder (12 files) has no counterpart.

## WinUI names from the minesweeper port in the migration (issue #174, 2026-12-01)

- **Table notes** (`Tables/winui-types.json`, where a member can now carry its own note): the keyboard's state
  (`InputKeyboardSource`, `CoreVirtualKeyStates`: read the event's `KeyModifiers`), `LineStackingStrategy` (`LineHeight`
  alone), `PointerCanceled` (handle `PointerCaptureLost`), the window backdrops (`TransparencyLevelHint`), `PointerPoint`
  (a struct in Avalonia: a null check doesn't compile; a note only, not detected), and the members of WinUI's input
  event args (tapped, double-tapped, right-tapped, holding, character-received, key and pointer args).
- **WinUI members on the Avalonia type they became** are renamed (ISOMIG004) or reported with their note (ISOMIG005):
  a handler's `e.KeyStatus`, a `.Set` lambda's `tb.LineStackingStrategy`.
- **Typed handlers:** a handler's WinUI args take the args of the modifier or event it is given to
  (`.OnPointerPressed((object s, PointerRoutedEventArgs e) => …)` gets `PointerPressedEventArgs`, not
  `PointerEventArgs`), for `+=`/`-=`, anonymous methods, renamed modifiers and nested lambdas, before the Reactor names
  are migrated too.
- **Removed entries:** Reactor's `Backdrop` and `BackdropKind` (ISOMIG010, pointing to `TransparencyLevelHint` through
  `UseWindow()`); the TitleBar alternative shows the window title set from a component with `UseWindow()`.
- **MCP:** `map_reactor_name` answers members and their notes, and Reactor's modifiers Isotope lacks (from #173's
  table).
- **Measured** (`measure-samples.mjs --jobs 2`, upstream 93ecabb7): ISOMIG005 108 → 116, ISOMIG010 16 → 60, ISOMIG013
  265 → 245, ISOMIG016 42 → 38, all diagnostics 855 → 883; files that build and compile errors unchanged.
- **Tests:** migration 111 → 118, MCP 81 → 100; each new test shown to fail with its behaviour broken.

## Chained modifiers in the migration (issue #173, 2026-12-01)

- **The gap:** past the first modifier Isotope lacks, the rest of a fluent chain doesn't bind, so the compiler and
  ISOMIG013 saw only the first (found by the minesweeper migration, #177).
- **The fix:** the analyzer keeps walking such a chain by syntax and reports, as ISOMIG013 with the suffix "found by
  name, not by binding", each later link that is one of Reactor's modifiers for the element and that nothing in scope
  answers. Names that are neither Reactor's nor Isotope's get nothing (they may be the app's own). The walk stops at a
  link that binds again and past Reactor's six methods that return another type (`"chains": false`). Renamed and
  removed modifiers in a chain keep ISOMIG009/010 and their fix, as before.
- **New table:** `src/Isotope.UI.Migration/Tables/reactor-modifiers.json`, 416 names (154 on any element), every
  public extension method on an element in upstream's `src/Reactor`, written by `node tools/migration/reactor-modifiers.mjs`
  (`--check` compares). A node test checks it against `upstream/` at the `UPSTREAM.lock` baseline, so an upstream sync
  that changes Reactor's modifiers fails the samples job until the script is run again.
- **Measured** (`measure-samples.mjs --jobs 2 --write-baseline`, upstream 93ecabb7): ISOMIG013 237 → 265, all
  migration diagnostics 827 → 855; every other count unchanged. #172 had already made the input-event modifiers
  resolve, so the gain is smaller than the 3x the issue measured before it.
- **Tests:** migration 104 → 111, MCP 80 → 81, migration node tests 51 → 53; each new test shown to fail with its
  behaviour broken.

## Migration: Reactor's hooks and types Isotope lacks (issues #191, #194, #197, #202, 2026-12-01)

- **The gap** (found by the samples run, #203): a Reactor hook or type Isotope lacks got only a compile error.
- **A Reactor API table**, `src/Isotope.UI.Migration/Tables/reactor-api.json` (52 hooks, 536 public types, written from
  upstream's source by `node tools/migration/reactor-api.mjs`, `--check` compares; notes kept by hand, a test requiring
  one for each of the 18 hooks Isotope lacks). The analyzer reports an unbound Reactor hook in a component as ISOMIG013
  with what to use (`UseReducedMotion`, `UseIntl`…), and an unbound Reactor type that neither Isotope nor Avalonia has
  as a new **ISOMIG018** (plain, generic, qualified and attribute names; `StandardCommand`'s note points at #193).
- **Also:** `new SymbolIconData("X")` given as IconData becomes a `FontIcon` glyph, as `SymbolIcon("X")` does;
  `TabItemData.IsClosable` and TextBox's `header` parameter are removed entries with notes (ISOMIG010). The MCP's
  `map_reactor_name` answers all of these.
- **Measured** (`measure-samples.mjs --check`, then `--write-baseline`): diagnostics left 873 → 1,060 (ISOMIG018 175 over
  46 types; ISOMIG010 60 → 77; ISOMIG013 240 → 235), compile errors −1; with #188 merged (CI's samples job), 1,055
  left (ISOMIG018 170: the drag types now exist) and 2,726 compile errors; names that were only compile errors are now
  reported, so the counts rise by design.
- **Tests:** migration 118 → 128, MCP 100 → 112, migration node tests 53 → 58; each proven to fail with its behaviour
  broken.

## Drag and drop (issue #188, 2026-12-01)

- **What:** `OnDragStart`/`DraggableWhen` (Reactor's names: Avalonia has no drag-start event) and
  `OnDrop`/`OnDragEnter`/`OnDragOver`/`OnDragLeave` (Avalonia's event names), with Reactor's `DragData`,
  `DragOperations` and `DragTargetArgs` (`Seam/DragDrop.cs`, `Seam/Reconciler.DragDrop.cs`), over Avalonia's `DragDrop`.
- **How:** a press moved past the tap distance calls `DoDragDropAsync` with an `IDataTransfer`: the `DragData` in
  process, and its text for other apps, read lazily. The innermost element that can take a drag gets the drop, with
  the operation the deciding element chose on Over, negotiated as upstream does (move, then copy, then link). A press a
  control inside the element handled (a slider's) starts no drag. `onEnd` is the starting render's.
- **Leave:** Enter and Leave fire only for the element as a whole: Avalonia raises Leave then Enter when a drag moves
  between controls inside an element, so a Leave is decided after the dispatcher turn.
- **Headless:** the headless platform has no drag source (`DoDragDropAsync` returns `None` at once), so source tests
  use an internal seam; targets get raw drag events, Enter first. A real-window check is #209.
- **Not yet:** URIs, HTML, RTF, files, bitmaps and async providers in `DragData`.
- **Samples baseline:** compile errors after the fixes 2,733 → 2,727 (the gestures demo's `OnDragStart`/`OnDrop` now resolve;
  CI's samples job).
- **Tests:** library +23 per framework (1,751 after merging main); 35 deliberate breaks each turned their test red.

## Accelerators only while on screen (issue #196, 2026-12-01)

- **The bug** (found running the migrated CommandingDemo headless, #203): Avalonia 12 registers a `HotKey` with the
  window through the logical tree, so an unselected tab's content and a button in a hidden panel still took the key,
  and when two controls shared one the first registration won. WinUI fires an accelerator only while its element is
  in the live tree.
- **The fix:** `Seam/AcceleratorScope.cs` writes the shortcut a command, menu item or command bar button asks for as
  the control's `HotKey` only while the control is in a visual tree and visible all the way up (attach/detach and each
  ancestor's visibility watched through one shared handler). Menu bar items follow their bar, so a closed submenu's
  shortcuts still work; context menu and flyout items keep working only while open, as before; an app's own `HotKey`
  is left alone. The migrated CommandingDemo's Ctrl+S now reaches its tab.
- **Left as is:** a command bar's overflow buttons get no shortcut while the overflow is closed (measured: as before).
- **Tests:** 6 in `AcceleratorScopeTests`; library 1,722 → 1,728 per framework after merging main; each proven red.

## NavigationHost (issue #189, 2026-12-01)

- **What:** upstream's `NavigationHost(nav, route => page)` on Avalonia (found missing by migrating NavigationDemo), with
  upstream's names (`NavigationHostElement`, `Transition`, `CacheMode`, `CacheSize`); the factory provides the handle,
  so a page's parameterless `UseNavigation<T>()` works. Tier 3 (`Seam/NavigationHost.cs`, `Seam/Reconciler.Navigation.cs`),
  with upstream's page cache vendored as tier 2 (`Navigation/NavigationCache.cs`). Guide: `docs/guide/navigation.md`.
- **How:** pages overlap in a panel, each in a decorator that transitions animate. The lifecycle runs in upstream's
  order (`onNavigatingFrom`, `onNavigatingTo`, the transition, `onNavigatedTo`, `onNavigatedFrom`, then cache or
  unmount); a cached page keeps its controls and state and is updated with the current element when its route returns.
- **Transitions** are Avalonia's: Default, Entrance, Fade and DrillIn are `CrossFade`; Slide and Spring are
  `PageSlide` (reversed going back); None and Connected swap at once (no shared-element animation). Headless,
  Avalonia's animation clock doesn't advance, so tests drive an internal `PageTransition` to completion.
- **Samples baseline** (`measure-samples.mjs --check`): projects that build 2 → 3 (TransitionComparison.Reactor), files
  122 → 124, compile errors 2,739 → 2,734, ISOMIG012 78 → 73; with #192, compile errors 2,733 (CI's samples job).
- **Tests:** library +28 per framework (27 `NavigationHostTests`, a doc snippet), 1,722 after #192; every test fails
  under at least one of 27 deliberate breaks.

## WithKey(item) (issue #192, 2026-12-01)

- Reactor's `WithKey<T, TKey>(this T el, TKey item) where TKey : IReactorKeyed` keys an element by its item; Isotope
  had only the string overload, so `.WithKey(todo)` failed with CS1503 after the migration and no diagnostic fired
  (found migrating TodoApp, #203). Added with `IIsotopeKeyed` (upstream's code: the item's `Key`; a null item throws, a null `Key` is left to the keyed list's own check). Library
  tests 1,691 → 1,694 per framework; each new test proven red (key ignored; null check removed). Samples baseline: compile errors after the fixes 2,739 → 2,738 (TodoApp's `.WithKey(item)` now compiles; measured by CI's samples job).

## More of upstream's samples migrated end to end (issue #203, 2026-12-01)

- **Samples:** TodoApp, CommandingDemo, StylingGallery, validation-showcase and wordpuzzle (each references only
  Reactor's core), migrated by the guide's steps outside the repo (as minesweeper was, #177), then run headless through
  the devtools.
- **The fixes:** three `dotnet format analyzers` passes for each, the third changing nothing; they rewrote +14 to +27
  lines a file (single-file samples of 249 to 437 lines). Line counts are `git diff --shortstat` between the steps,
  each sample being a throwaway git repo (original, after the fixes, after the hand fixes); the counts left are
  `tools/migration/MigrationReport`'s.
- **Left after the fixes** (migration diagnostics / compile errors): TodoApp 7/6, CommandingDemo 13/26, StylingGallery
  20/19, validation-showcase 22/51, wordpuzzle 3/2.
- **By hand:** four samples built in Debug and Release with no errors or warnings of their own after +11 to +60 lines
  each (including a 4-line devtools start-up), and ran headless: adding, toggling and filtering todos; the command
  toolbar, menu and parameterized commands; StylingGallery's five tabs, two of them without what Isotope lacks (the
  RequestedTheme tab shows no dark areas; the resource overrides applied through a local stand-in that writes
  Avalonia's `Control.Resources`, except `ThemeRef` values); the word puzzle's tiles and timer.
- **validation-showcase wasn't ported:** it needs Reactor's forms and validation framework (`Validate`, `FormField`,
  `ValidationContext`, masks), which Isotope doesn't have (#201).
- **What most hand fixes were:** in each of the four ported samples, TitleBar's subtitle moved into the window title with `UseWindow()` and
  an effect, and `Backdrop` dropped. Then Reactor APIs Isotope lacks: `StandardCommand` (#193), `CommandHost` (#205), TextBox
  selection (#195), `.RequestedTheme` (#199), `.Resources` (#200), `UseReducedMotion` (#191), `WithKey(item)` (#192).
- **What the tools missed:** Reactor types and hooks Isotope lacks get only compile errors (#191, #194); `IsClosable`
  and TextBox's `header:` get no note (#197, #202). The MCP answered `CommandHost`, `WrapGrid`, `Resources` and
  `RequestedTheme` (as Reactor modifiers) well; `UseReducedMotion`, `StandardCommand`, `SymbolIconData` and `IsClosable`
  got "nothing by that name".
- **A bug the run found:** a command's accelerator fires from an unselected tab, because Avalonia's `HotKey` is
  window-wide (#196); it broke CommandingDemo's CommandHost demo.

## A reverse migration, Isotope to Reactor (issue #163, 2026-12-01)

- **Recommendation: not now.** If it is wanted, build the name-only half first: a separate analyzer over the same tables
  that renames back by binding where one Reactor name answers, and reports the rest. Report:
  `docs/spikes/K-reverse-migration.md`; measured with the program in `spikes/K-reverse-migration/` (untested spike
  code; its README gives the command behind each number).
- **Names:** 133 of the 147 applied renames in `renames.json` map back to one Reactor name. The 14 that don't are
  many-to-one names (`ProgressBar`, `ListBoxElement`, `IsVisible`…), rewrites with extra code (`ScrollView`'s `with`,
  `IsActive`'s default argument) and 4 input modifiers whose handler changed. Also no reverse: 30 shape-changed members
  and 21 removed names. Isotope adds 7 factories, 8 modifiers, 12 types and 17 record members that Reactor lacks.
- **Round trip of upstream's samples** (`measure-samples.mjs --out`, then a token diff against the originals): the
  forward migration made 1,160 substitutions: 438 reverse by name alone, 381 need binding, 341 came from several Reactor
  names. It also inserted 2,467 tokens (mostly `ScrollView`'s `with`) and changed 2,530 usings. A name-only reverse by
  syntax made 14 to 39 more of the 260 changed files identical to the original, and broke code where one name has two
  meanings (`HorizontalAlignment` 143 wrong, `Key` 98 wrong): a reverse needs binding.
- **Values:** 81 Avalonia types in Isotope's API; 34 map back to one WinUI type, 5 to several, 42 aren't in the table.
- **Isotope's own code** (sample app, tests, devtools test app): 95% of 5,774 factory, modifier and type uses are
  Reactor's names too or reverse one-to-one.
- **Checking it:** a reverse tool's output builds only on Windows (`UseWinUI`). **Estimate** (not measured): about a
  third more work on each migration change; the name-only half, a few days.
- **Kept reversible** (#215, the developer's yes, 2026-12-01): `RenameTableTests` fails when an entry maps a second
  Reactor name to an Isotope name without listing it, with why, or when a listed name comes from one Reactor name
  again. A Reactor type, factory or modifier with no entry keeps its name, so it counts too: Reactor has both `HAlign`
  and `HorizontalAlignment`. For that, `reactor-api.json` now lists Reactor's 152 factories as well (written by
  `tools/migration/reactor-api.mjs`, checked against upstream by its node tests; the analyzer doesn't read them).
  Listed today, 17: 3 types (`ProgressBarElement`, `ListBoxElement`, `ScrollViewerElement`), 4 factories
  (`ProgressBar`, `ProgressIndeterminate`, `ListBox`, `ScrollViewer`), 8 modifiers (`IsVisible`, the two alignments,
  `Header`, `HelpText`, `OnHolding`, `OnPointerCaptureLost`, `OnDoubleTapped`) and the two command bar buttons' `Icon`
  (members are keyed by Isotope's record, where Reactor's records merge); so
  spike K's "14 that don't map back" undercounted, as it compared the table's entries only. Not covered: record members
  and parameters that keep Reactor's name (no table here lists Reactor's), and member entries that are all shape
  changes (a hand fix either way). Checked: a second Reactor name on a parameter, a listed name gone to one, a shape
  merge turned into a rename, a rename onto a Reactor type that keeps its name, and a listed member turned all shape
  each turned the test red. Library tests 1,751 → 1,752 on each framework; migration node tests 58 → 59.

## Gestures and key preview (issue #180, 2026-12-01)

- **What:** `OnPan`, `OnPinch`, `OnRotate` with Reactor's shapes and types (`Isotope.UI.Input`, with Avalonia's
  `Point`); `OnPreviewKeyDown`/`OnPreviewKeyUp` as tunnelling `KeyDown`/`KeyUp`; `.IsHoldWithMouseEnabled()` (Avalonia's
  property name) for Reactor's `OnLongPress(enableMouseEmulation: true)`. Reactor's names stay where Avalonia has no
  event by them; `OnPinch` keeps Reactor's gesture shape (phases) over Avalonia's `Pinch` event.
- **How:** a pan is recognized from a pointer's own press, moves and release (mouse, touch or pen), beginning past
  Avalonia's tap distance along its axis, capturing the pointer and marking its moves handled (a scroll viewer around
  doesn't also scroll), its translation measured in the window. Pinch and rotate come from Avalonia's
  `PinchGestureRecognizer` (two touch or pen contacts). Measured: Avalonia's `AngleDelta` is negative for a clockwise
  turn, so the rotation is negated to WinUI's clockwise-positive. No inertia on Avalonia: `withInertia` is accepted and
  does nothing.
- **Mouse hold:** Avalonia reads `IsHoldWithMouseEnabled` on the pressed control only (it isn't inherited), so the
  element sets it on the pressed control for that press and gives it back after.
- **Not here:** drag and drop (#188).
- **Choices confirmed by the developer (2026-12-01), all as built:** `OnPinch` keeps Reactor's shape (noted in
  CLAUDE.md as the naming rule's exception); `withInertia` and a pinch's or rotation's `onCancelled` are accepted and
  ignored, not reported; a pan never begins before Avalonia's tap distance, even with `minimumDistance: 0`; pans work
  with the mouse's main button as well as touch and pen; the mouse hold sets Avalonia's property on the pressed
  control for one press and gives it back, unless that control sets it itself.
- **Samples baseline** (`measure-samples.mjs --jobs 2`, re-measured after #174 merged): ISOMIG013 245 → 240, all
  diagnostics 883 → 878, compile errors 2,735 → 2,739 (more WinUI-only calls show once the chains resolve, as #173
  expects); files that build unchanged (122).
- **Tests:** library 1,671 → 1,691 on each framework; 24 deliberate breaks each turned their test red.

## No build warnings (issue #176, 2026-12-01)

- A full build of the library, devtools and generators printed five warnings, which a project referencing Isotope's
  projects also saw (found by the minesweeper walkthrough, #177). Now none: `dotnet build src/Isotope.UI.Devtools -f
  <tfm> --no-incremental` gives 0 warnings on net9.0, net10.0 and net11.0.
- **Ours:** RS1032 (ISOTOPEGEN1002's advice strings dropped their trailing period; the format adds one, tested) and
  CS8601 (the headless platform's name is read only when the devtools flag is given, and throws if null).
- **Vendored, all from our own rules, fixed by transform rules (not `NoWarn`):** two fields whose only users we drop
  (`ControlDescriptor._referenceSlotCount`, `ControlRegistry.s_hasDecoratorRegistrations`, so the descriptor runtime has
  15 member drops), and `ContextScope.PassTheme`, which starts at `ElementTheme.Default` (upstream's default) now that
  our alias makes the type Avalonia's `ThemeVariant` class.
- Not done here (CI and `Directory.Build.props` are the developer's): `TreatWarningsAsErrors` for our own projects;
  since done in CI, #213 below.

## Either-side keys reported, not renamed to the left (issue #217, 2026-12-01)

- WinUI's `VirtualKey.Shift`, `Control` and `Menu` mean either side; the WinUI table renamed them to Avalonia's
  `LeftShift`, `LeftCtrl` and `LeftAlt`, so a migrated `e.Key == Key.LeftShift` silently missed the right-hand key
  (found by the minesweeper re-run). Now each is reported (ISOMIG005) with what to write: for the key pressed,
  `e.Key is Key.LeftShift or Key.RightShift`; for whether Shift is held (minesweeper's `GetKeyStateForCurrentThread`),
  `e.KeyModifiers.HasFlag(KeyModifiers.Shift)`, which is also true with another key pressed, so it is no stand-in for
  the first. The sided keys keep their exact renames.
- `map_reactor_name` answers `VirtualKey.Control` and a bare `Shift` with the note; a bare `Control` or `Menu` still
  doesn't answer with the key (it asks about the control).
- **Tests:** migration 128 → 129 (fails with the old table); the MCP test gains two asserts.
- **Samples baseline** (CI's samples job, `measure-samples.mjs --check`): minesweeper's two key checks are reported now
  and left for the hand fix, so ISOMIG005 116 → 118, all diagnostics 1,055 → 1,057, compile errors after the fixes
  2,726 → 2,728; files and projects that build unchanged.

## Two flaky CI tests (issue #211, 2026-12-01)

- **Upstream's `UseResourceThreadingTests.No_Dispatcher_Still_Updates_State_Via_Inline_Path`** (library, ubuntu; failed
  twice in a day with no related change): it waits 20 x 10 ms for a render that a thread-pool continuation runs, and on
  a busy runner (test classes run in parallel) 200 ms was sometimes too short. Read from the code, not reproduced
  locally. The vendored test now waits up to 5 s (transform rule `test-UseResourceThreading-inline-wait`; the file
  moves to tier 2), and the same wait in `UseResourceTests.Async_Completion_Transitions_Loading_To_Data_Across_Renders`
  too (`test-UseResource-async-wait`). The loop still ends at the first render. Left as upstream's: waits that check
  nothing happens (a slow runner makes them pass), and `PendingTests`' and `UseCommandTests`' short waits, which wait
  on other mechanisms and haven't failed. Checked: the two classes (25 tests) passed 20 runs of 20 on net9.0.
- **The checklist page's CSP test** (packages, Windows): not a Windows or line-ending problem. The page's nonce is 16
  random bytes in base64, and the failing run's (`ESh//Bykw…`) held "//" and a letter, which the "no address" check
  matched; about one run in 300, on any OS. The check now leaves the nonce out, and a new test renders the page with
  that nonce (it fails without the fix). Real-window tool tests 52 → 53; the CSP tests passed 20 runs of 20.

## Warnings fail CI (issue #213, 2026-12-01)

- **What:** CI treats warnings as errors in the library job (Debug builds of every project of ours: the sample app,
  and through the test projects the library, desktop, devtools, generators, migration tool and MCP server) and in the
  packages job's pack step (`tools/packaging/pack.mjs --warnings-as-errors`: the five packages, Release). NuGet's audit
  of dependencies (NU1900 to NU1904) stays a warning, as in the package smoke test, so a newly published advisory
  can't fail CI with no change here; NuGet's other restore and pack warnings (NU1603, NU5104 for a stable package on
  a prerelease dependency…) fail CI, as intended. Spikes, the vendored Yoga tests and the samples migration
  (upstream's code, migrated) are left as they were. Not checked: Release builds of the tests and sample app.
- **A release isn't strict:** release.yml runs pack.mjs without the flag. global.json rolls forward to the runner's
  latest SDK feature band, so a newer SDK can add a warning with no change in the repo: that fails CI, to be fixed in a
  PR, but can't stop a tagged release.
- **Fixed first** (measured: each of the five projects built `--no-incremental`, and each package packed in Release,
  warnings listed): four warnings, one migration-tool CS8604 (in the netstandard2.0 analyzer `string.IsNullOrEmpty`
  carries no null annotation) and three in the tests (two xUnit2017, one xUnit1051).
- **Checked:** with the setting, all five build with 0 warnings and the five packages pack; putting back one of the
  test warnings fails the test build (`error xUnit2017`), and putting back the CS8604 fails the pack.

## Devtools: menu items' text (issue #175, 2026-12-01)

- `MenuItem` derives from `HeaderedSelectingItemsControl`, not `HeaderedItemsControl`, so the devtools' tree gave it no
  text and `[name='Expert']` matched the header presenter inside it (found by the minesweeper walkthrough, #177). A
  string header is now its `text`, and since the outermost matching control claims everything inside it, a name
  selector gives one match: the item. Devtools tests 34 → 35 per framework; the new test proven red.
- Left as is: a header with an access key (`"_Game"`) reports its underscore, so `[name='Game']` misses (Isotope's menu
  records don't model access keys yet).

## Input-event modifiers (issue #172, 2026-12-01)

- **What:** 17 modifiers on every element, named after Avalonia's events, taking Avalonia's args with upstream's shape
  (`Action<object, TArgs>`, the sender being the element's control): pointer pressed, released, moved, entered, exited,
  capture lost and wheel; tapped, double-tapped, right-tapped and holding; key down and up; text input; got and lost
  focus; size changed. Found missing by the minesweeper migration (#177).
- **How:** upstream's trampoline. One subscription per event per control calls the latest render's handler, and
  handlers compare by reference, so a new closure updates rather than skips. Unlike upstream, a dropped handler is
  unsubscribed, and so is every handler on unmount (owned by the reconciler that applied them). Panels in a chrome
  border take input on their padding; a shape with a pointer handler and no fill gets a transparent fill, as upstream's.
- **Right taps:** Avalonia 12.1.6's recognizer measures a second click inside the double-click time against the first
  press, so a fast second right-click on a control the first click replaced raises nothing (a headless test shows
  Avalonia's raw `RightTapped` once for two clicks). `OnRightTapped` recognises each right-button press and release on
  its own, so it fires on every click, as WinUI's does. Since #181 (the developer's choice), `OnTapped` and
  `OnDoubleTapped` close the same gap: each mouse click is decided against its own press. A click is a double tap when
  the element saw the pair's first left press inside the double-click time (and then no tap); otherwise it is a tap.
  So a double-click is a tap and a double tap, as in WinUI and Avalonia, and a fast second click on a control the first
  click replaced is a tap on the new control's element, where Avalonia's own events raise nothing. Where Avalonia
  raises its own event for a click, that routed event is the one handlers get, so a control inside that handles it
  still stops the element; where it raises nothing, the click's own event goes out from the press's or release's
  `RouteFinished`, innermost element first. Touch and pen keep Avalonia's events; a mouse hold ends in `OnHolding`.
- **Holding:** touch and pen only by default, as WinUI's and Reactor's `OnLongPress`. Headless, a DispatcherTimer
  fires only inside `Dispatcher.UIThread.MainLoop(token)`, not `RunJobs()` (LESSONS).
- **Event semantics are Avalonia's CLR events** (bubbling, handled events not seen), except `OnTextInput`, which also
  gets text its own control handled, itself or a text box in its template (#181): it fires on a TextBox or a numeric
  box, as WinUI's `CharacterReceived` does, while the elements around still get only unhandled text. `OnKeyDown` on a
  TextBox gets letters and Enter but not the arrows.
- **Migration:** `OnLongPress`, `OnCharacterReceived`, `OnPointerCanceled` and `OnDoubleTap` are ISOMIG007 hand fixes
  (a new `shape` flag in `renames.json`: reported with a note, never renamed); key preview and access-key display are
  removed entries (ISOMIG010). The MCP's `map_reactor_name` answers them. Samples baseline (`measure-samples.mjs
  --jobs 2`): ISOMIG013 253 → 237, ISOMIG007 14 → 19, diagnostics 838 → 827, files that build 121 → 122, compile errors
  2,735 both (#173's chain undercount still hides most calls).
- **Tests:** library 1,632 → 1,655 on each framework (13 skipped), migration 97 → 104, MCP 77 → 80; 28 deliberate
  breaks each turned their test red. Left for later: drag and drop, pan/pinch/rotate, key preview (#180; since built, see "Gestures and key
  preview").
- **#181:** library tests 1,655 → 1,671 on each framework; 19 deliberate breaks of the final code each turned their
  test red; samples baseline unchanged.

## A Reactor sample migrated end to end: minesweeper (issue #177, 2026-11-30)

- **Why minesweeper:** of upstream's 36 sample projects (`measure-samples.mjs`, per project), it has the most files
  among those that reference only Reactor's core (no other upstream project or package dropped) and have fewer than 10
  compile errors left after the fixes: 14 files, 1,701 lines, 7 compile errors in 3 files and 9 migration diagnostics.
  (chat and regedit are larger, but chat's UI needs Reactor.Advanced and regedit has 27 errors left.) It is a real app: a reducer, a timer effect, pointer and gesture input,
  themes, a menu and modal overlays.
- **The guide's steps, as written** (`docs/guide/migrating-from-reactor.md`), on a copy outside the repo:
  1. The project file: `net10.0`, the WinUI properties removed, project references to the library, the desktop
     startup and the analyzer.
  2. `dotnet format analyzers … --diagnostics <the fixable eight>`: two passes changed the code (9 files, +79/−84
     lines; 5–6 s a pass, wall clock, timed around each run), a third changed nothing, as the guide says.
  3. The migration report: 9 diagnostics and 7 compile errors, the same as the samples run. With the usings resolved,
     the build showed the migration's warnings too.
  4. The analyzer removed once the app built.
- **By hand:** 3 files, +65/−41 lines. `App.cs`: WinUI's `TitleBar` dropped, its subtitle put in the window's title
  with `UseWindow()` and an effect; the Mica backdrop dropped. `ModalOverlay.cs` and `CellComponent.cs`: Reactor's
  input-event modifiers (`OnPointerPressed`, `OnTapped`, `OnRightTapped`, `OnLongPress`…) are written as a `UseRef`
  holding each render's handlers and Avalonia's events subscribed once in `.OnMount`. Also: Shift/Ctrl from the tap's
  `KeyModifiers` instead of WinUI's key-state query; `PointerPoint` is a struct in Avalonia; no `PointerCanceled` (it is
  `PointerCaptureLost`); no `LineStackingStrategy`. Debug and Release then built with no errors or warnings of the
  app's own.
- **The MCP server** (`isotope-mcp`, from a local build, over stdio) answered the API lookups (`OnMount`, `UseRef`,
  `UseWindow`, `LineHeight`, the `Set` modifiers). For the missing modifiers, `Backdrop` and `LineStackingStrategy`,
  `map_reactor_name` said only that Isotope has nothing by that name.
- **Run headless through the devtools** (`UseDevtools()` under `#if DEBUG`, `--isotope-devtools`, driven over stdio):
  the board, LEDs and menu render; a left click reveals with flood fill; a right click flags and the mine counter
  follows; the timer ticks in the LED and the window title; a lost game shows the mines, the wrong flag and the dead
  face; the High Scores overlay dims the board; Expert scales its 16×30 board into the window. The emoji glyphs
  (mine, flag) drew as empty boxes: the headless run had no emoji font. With Noto Color Emoji installed they draw in
  colour (Skia renders its COLRv1 glyphs; checked with a game played to the end), and the devtools guide now says so.
  Isotope ships no font (the decision on icons and fonts stands).
- **What it found** (filed):
  - #172 (P1): Isotope has none of upstream's 33 input-event modifiers; upstream's samples call them 63 times in 9
    folders. A fast second right-click doesn't raise Avalonia's `RightTapped` (measured through the devtools: lost
    back to back, delivered 800 ms apart); WinUI's documented behaviour is to raise it every time. A decision for #172.
  - #173 (P2): after one unresolved modifier, the rest of a chain has no type, so ISOMIG013 reports 20 of those 63
    calls: the samples baseline undercounts chained modifiers about 3x.
  - #174 (P2): table entries and MCP answers for the names above.
  - #175 (P3): the devtools' tree gives menu items no text.
  - #176 (P3): five build warnings that a project referencing Isotope's projects sees (also in the repo's own build).
- **Not in the repo:** the migrated app is upstream's code changed by hand, so it stays out (vendored files change
  only by transform rules). Re-running the steps above reproduces it.
- **Re-run on main after #172 to #210** (2026-12-01, the same steps, in another session): two fix passes (7.6 s and
  6.5 s; a third changed nothing), 9 files +79/−84. Left after the fixes: 11 diagnostics and 10 compile errors in 2
  files. By hand: 3 files +17/−27, down from +65/−41 (Isotope's input-event modifiers, #172, took most of it). Debug and
  Release build with 0 warnings. Played headless through the devtools: flood fill, flags and ?, the timer, a lost game,
  the overlays, the Custom board's validation and Expert's scaling work. It found #217 (VirtualKey.Shift, Control and
  Menu mean either side, now reported) and #218 (a null check on a PointerPoint, a struct in Avalonia, is a bare
  CS0173). Whether the port goes in the repo (a plain copy, or regenerated from upstream with a checked-in patch and a
  CI check) is the developer's call.

## Call sites on the devtools' tree (issue #155, 2026-11-30)

- **What it does:** the devtools' `tree` gives each node whose control a factory call built `source: { file, line }`,
  and a source selector (`{file:'Counter.cs',line:12}`, `{component:'Counter',line:12}`) names the control a line
  built. File and line only, no column (the developer's choice, 2026-11-30).
- **How:** upstream's source-map generator (C# interceptors) is vendored as tier 1 and compiled by a new analyzer
  project, `src/Isotope.UI.Avalonia.SourceMap.Generator`. `ReactorSourceMap.cs` is tier 2 (five `sourcemap-*` rules drop
  the diagnostics mode, the host registry's boundary tagging, and the Flyout and MenuFlyout records Isotope lacks).
  `ReactorSourceMap.RootMount.cs` and the source-transparent attribute are compiled; `ReactorSourceMap.StaticInfo.cs`
  isn't, since nothing reads its tables.
- **Isotope's names** (the naming rule of #161): the diagnostic `ISOTOPE_SOURCEMAP_001`, category `Isotope.SourceMap`,
  and the code the generator writes into a consumer's build says Isotope (four glob rules).
- **Gates, as upstream's:** the MSBuild property `IsotopeSourceMap` is on in Debug and off in Release, and sets
  `InterceptorsNamespaces` and the define `ISOTOPE_SOURCEMAP` with it. At run time `IsotopeSourceMap.Enabled` is off
  until `UseDevtools()` or `ISOTOPE_SOURCEMAP=1` turns it on.
- **Decided by the developer (2026-11-30):** the package ships the generator in `buildTransitive/sourcemap/`, not
  `analyzers/`, so a Release build never loads it (upstream's layout). `source.file` is the absolute path the build
  recorded, not project-relative. The root-mount interceptors stay compiled and inert (no host calls them yet; their
  `ReactorHost`/`ReactorAppContext` names are internal).
- **In the repo,** projects that build elements (samples, the library's tests, the devtools' test app and tests)
  import `src/Isotope.UI.Avalonia/build/Isotope.UI.Avalonia.SourceMap.InRepo.targets`.
- **Measured (net10.0, 2026-11-30):** render of a 1,101-element tree in Release with the generator on
  (`CallSiteMeasurements`, tiered compilation off): flag off +0.006 ms a build and the same bytes; flag on +208,128 B and
  about 0.03 ms a build. Debug compile time, each project alone after touching a file, 5 rounds: the library's test
  project (2,405 calls) 1.8–2.0 s → 4.6–5.1 s; the samples (229 calls) 0.07–0.10 s → 0.22–0.30 s.
- **Upstream's samples** (`measure-samples.mjs --jobs 1`, upstream 93ecabb7): 120 → 121 of 358 files build, errors
  2,750 → 2,735, diagnostics left 840 → 838, all in `apps/source-map-explorer` now that `Isotope.UI.Diagnostics` compiles.
- **Tests:** library 1,613 → 1,632 per framework (13 skipped), devtools 28 → 34 per framework, sync harness 156 → 158;
  migration 97, MCP 77, packaging 28 and spike J 39 unchanged. `sync --check`: 242 vendored files.
- **Waived in review:** CS9057 with an older Roslyn (interceptors need the .NET 10 SDK anyway); blank lines left by
  vendored member drops (by design).

## The remaining Reactor-named public names (issue #167, 2026-11-30)

- **Decided by the developer (2026-11-30):** `IReactorKeyed` is `IIsotopeKeyed` (upstream's name with Isotope for
  Reactor, keeping .NET's `I` for interfaces), and `GenerateReactorWrapper/DescriptorAttribute` are
  `GenerateIsotopeWrapper/DescriptorAttribute`. One name each, no aliases.
- **Diagnostic IDs, decided by the developer:** the vendored wrappers generator's diagnostics keep upstream's numbers
  under Isotope's prefix (`REACTORGEN009` is `ISOTOPEGEN009`; all of upstream's 001–011 and 013–016, since every one
  ships in the package's analyzer), in the category `Isotope.Wrappers`. Isotope's own generator diagnostics moved from
  `ISOTOPEGEN001`–`004` to `ISOTOPEGEN1001`–`1004` (nothing is published yet, so no aliases); new ones continue from
  there. The two ranges can't meet as either grows.
- **Vendored files, by four glob rules** in `tools/sync/transforms.json`: `keyed-name-isotope`,
  `wrapper-attributes-isotope`, `generator-ids-isotope` and `generator-category-isotope`. Vendored files keep
  upstream's file names (`Core/IReactorKeyed.cs`). Sync harness tests fail if a vendored file keeps a `REACTORGEN` ID,
  the Reactor category, `IReactorKeyed` or a `GenerateReactor*` attribute, and if Isotope's own IDs fall below 1001 or
  upstream's reach 1000.
- **Migration:** 5 `applied` type entries in `tools/naming/renames.json` (ISOMIG009 rewrites them; the MCP's
  `map_reactor_name` maps them). `map_reactor_name` also answers `REACTORGENnnn` with `ISOTOPEGENnnn`. IDs in
  suppressions (`#pragma`, `[SuppressMessage]`, `NoWarn`, `.editorconfig`) are changed by hand, as the migration guide
  says (the developer's choice: only control authors would have them).
- **Left as they were:** historical text (this file's older sections, `docs/spikes/*`) still names the old IDs, which
  now mean upstream's diagnostics. Upstream's keyed-list log messages still start with "Reactor:". The source map's
  switches and `IsotopeHostInfo.ReactorWindow` are #155's. Internal Reactor-named types are out of scope.
- **Measured (2026-11-30):** upstream's samples (`measure-samples.mjs --jobs 1 --check`) match the baseline: 120 of 358
  files build, 2,750 errors, 840 diagnostics left. Tests: migration 95 → 97, MCP 71 → 77, sync harness 153 → 156;
  library 1,613 per framework (net9.0, net10.0, net11.0) unchanged; spike J 39 per framework, its probes now expect
  `ISOTOPEGEN1001`–`1004`.

## Isotope's names for the types that named Reactor (issue #161, 2026-11-30)

- **Decided by the developer (2026-11-30):** Isotope isn't a Reactor library, so its 11 public types that still said
  Reactor take Isotope's prefix: `IsotopeApp`, `IsotopeAppDesktop`, `IsotopeHostControl`, `IsotopeWindow`,
  `IsotopeDiagnostics`, `IsotopeBinding` (and `IsotopeBinding<TElement>`), `IsotopeHostKind`, `IsotopeHostInfo`,
  `IsotopeSourceMap`, `IsotopeSourceTransparentAttribute` and `IsotopeStaticInfoBuilder`. One name each, no aliases.
  Members and hooks keep upstream's names (`Run`, `UseState`).
- **Vendored files, by three glob rules** in `tools/sync/transforms.json`, which run after every listed rule and before
  the event-provider and namespace renames, so the other rules still match upstream's text:
  - `type-names-isotope` renames the names as whole words, so `ReactorApplication`, `ReactorHost`,
    `ReactorEventSource` and a member such as `ReactorSourceMapMetadataName` stay.
  - `type-name-isotope-window` renames `ReactorWindow` where it names the type, not where it names upstream's members of
    the same name (`IContentOwner.ReactorWindow`, `ReactorHostInfo.ReactorWindow`): a declaration followed by `{` or an
    assignment, a member named in a pattern or an argument (`ReactorWindow:`), and any name after a dot other than
    `Microsoft.UI.Reactor.`, stay. So Isotope's host declares
    `IsotopeWindow? IContentOwner.ReactorWindow`. A text rule, not a Roslyn one, because it must also reach doc
    comments and tier 1 files.
  - `source-map-switch-isotope` renames `REACTOR_SOURCEMAP` to `ISOTOPE_SOURCEMAP` (not the diagnostic ID
    `REACTOR_SOURCEMAP_001`).
  - The sync maps upstream paths one to one, so vendored files keep upstream's file names (`ReactorDiagnostics.cs`).
    44 vendored files changed.
- **The source map's switches, for #155:** the MSBuild property is `IsotopeSourceMap` (the vendored wrappers generator
  now reads `build_property.IsotopeSourceMap`) and the define and environment variable are `ISOTOPE_SOURCEMAP` (the
  vendored `IsotopeSourceMap` reads that variable). Nothing makes the property visible to the compiler or sets the
  define yet: #155 wires them up, with these names. Upstream's other switches (`REACTOR_DIAGNOSTICS`, the
  `ReactorDiagnostics` MSBuild property) and the source-map generator's diagnostic IDs are left for #155 to decide.
- **Isotope's own files** are renamed in the code, file names too (`Hosting/IsotopeApp.cs`,
  `Hosting/IsotopeHostControl*.cs`, `IsotopeApp.Desktop.cs`, `Seam/V1Protocol/IsotopeBinding.cs`), with every use in
  the library, the desktop package, the devtools, the MCP server, the tests, the sample app, the package smoke apps,
  spike J and the guides. Text that describes upstream keeps upstream's names.
- **The migration** reads 12 new `types` entries in `tools/naming/renames.json`, all `applied` (the 11, and the
  attribute's short name, `[ReactorSourceTransparent]`). ISOMIG009 rewrites each old name, plain, generic
  (`ReactorBinding<T>`, a new case for the analyzer) or after a Reactor or Isotope namespace that Isotope has; a
  project's own type of that name is left alone. Under `Microsoft.UI.Reactor.Diagnostics`, the source map's namespace,
  which Isotope doesn't compile yet, a name is reported (ISOMIG002) rather than renamed. The startup checks (ISOMIG014,
  ISOMIG015) read `ReactorApp` before the fix and `IsotopeApp` after it, and ISOMIG015 names `IsotopeApp.Run<TRoot>`.
  The five types Isotope doesn't compile yet (the source map's and the host list's) are renamed too, so ported code is
  right once #155 compiles them; until then those names are what is left to build. `RenameTableTests` checks type
  entries against the desktop package as well as the library, and an applied rename against the vendored files'
  declarations too. The MCP server's `map_reactor_name` answers the old names from the same table.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`, upstream
  93ecabb7; before is main `5ed0825`, measured from a fresh clone, and it matched the baseline). Every gated count is
  the same, so `tools/migration/samples-baseline.json` and the guide's table don't change: 120 of 358 files build,
  2,762 compile errors, 868 migration diagnostics left, no file broken by the migration. What moved is the fixes'
  work: 343 ISOMIG009 renames found before the fixes, where main found 279 (64 more: the old type names, most of them
  `ReactorApp`), and 998 ISOMIG001, where main found 999 (one `Microsoft.UI.Reactor.ReactorApp` is now one edit, the
  namespace and the type together). Measured before #157 and #158 were merged in; with them, CI's samples job checks
  the branch against main's baseline (2,750 compile errors, 840 diagnostics left). The diagnostics left name Isotope's types (`'IsotopeApp' has no member
  'PrimaryWindow'`, 7; `IsotopeApp.OpenWindow`, 6), and so do the 11 CS0117 errors once on `ReactorApp`.
- **Tests:** migration 4 more (95 with #157 and #158 merged in), MCP 68 → 71, sync harness one more; library (1,613
  with #157) and devtools (28) unchanged in count.

## Element refs and mount callbacks (issue #157, 2026-11-30)

- **What landed:** Reactor's `ElementRef`, `ElementRef<T>` (`T : Control`), `TypedElementRef` and `FocusManager`
  (`Isotope.UI.Input`), the modifiers `.Ref`, `.OnMount`, `.OnMountAdd`, `.OnUnmount` and `.OnUnmountAdd`, and upstream's
  `UseElementRef<T>()` and `UseElementFocus()` (vendored, with three `FocusState` transform rules), all with Reactor's
  names (`kept` in `tools/naming/renames.json`). WinUI's `FocusState` is Avalonia's `NavigationMethod`: `Programmatic`
  is `Unspecified`, `Keyboard` is `Tab` (which shows `:focus-visible`), `Pointer` is `Pointer`. Upstream's internal
  `OnUpdateAction` is left out.
- **Order, as upstream's reconciler:** a control's `.OnMount` runs after its children's and after the effects of the
  component that rendered it, and before the control is put in its parent (no window, no focus, no size yet). On unmount
  its ref is cleared and its `.OnUnmount` runs before its component's cleanups and before its children. A replacement
  takes the ref before the old control unmounts; a keyed move keeps the control and runs neither callback. So a
  component's first-render effect sees its children's refs still null: `UseElementFocus` is the way to focus on
  appearance.
- **Equality:** `OnMountAction` takes no part (a new closure each render still skips); `Ref` and `OnUnmountAction`
  compare by reference, as upstream's.
- **Deliberate differences from upstream:** the ref is written before `.OnMount` runs, so the callback can read it (a
  throwing `.OnMount` leaves it empty); `.OnMount` runs only on a real mount, where upstream also runs it when a later
  render first adds modifiers; on a ref swap the old ref is cleared only while it still holds this control;
  `FocusAsync` completes synchronously, as Avalonia focuses synchronously.
- **Name clash:** `Isotope.UI.Input.FocusManager` and `Avalonia.Input.FocusManager` give CS0104 in a file that imports
  both namespaces, migrated code that imported `Microsoft.UI.Xaml.Input` included. Kept as Reactor's name; documented.
  Since #230, `Isotope.UI.Hooks.FocusManager` (`UseFocus`) is a third, as in Reactor: the sample app, the guide's
  examples and `ElementRefTests.cs` alias the one they name.
- **Not added:** the untyped `UseElementRef()` the issue lists, which upstream doesn't have; `UseElementRef<Control>()`
  covers it.
- **Also:** `Reconciler.CallSiteChangedOnSkip` compares with `!=` instead of the boxing `!Equals` (#156), with no
  behaviour change.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`, upstream
  93ecabb7): ISOMIG013 left 277 → 253 and compile errors after the fixes 2,762 → 2,754 against main `87f44ee`; with #158
  merged in, compile errors 2,750 and diagnostics left 840, which match the baseline. Files that build unchanged at 120.
- **Tests:** library 1,571 → 1,613 on each framework (30 ref tests, upstream's 10 `TypedElementRefTests`, 2 guide
  examples); migration, MCP and devtools unchanged. The sample's Basics page has a Refs row whose two checklist lines
  need a real-window run.

## The migration rewrites SymbolIcon and glyph-string icons (issue #158, 2026-11-30)

- **What landed:** ISOMIG017 now also rewrites Reactor's `SymbolIcon("Add")` (a known name, as in #150),
  `SymbolIcon(Symbol.Add)` and `SymbolIcon("\uE710")`, and a command bar item's icon string that is a glyph already, to
  `FontIcon("\uXXXX")`, as upstream's `ResolveIconString` draws any non-symbol string as a glyph in the same fonts. No
  new rule: the change is the same as #150's.
- **Where SymbolIcon is rewritten:** only where the semantic model says the code gives it as Isotope's `IconData` (an
  assigned member, field or local; an argument every overload takes as `IconData`; a typed declaration; a method, local
  function, get accessor or indexer return). Elsewhere it could be Reactor's `SymbolIconData` and stays ISOMIG011.
  Reactor's types bind only after the namespace fix, so this rewrite comes one run later.
- **Glyphs** are private-use code points (U+E000 to U+F8FF, planes 15 and 16), and the fix and the message always write
  them as escapes.
- **Left as hand fixes:** `SymbolIcon(cond ? "Stop" : "Play")` (the one left in the samples), and a `SymbolIcon` held in
  a `var` local, a lambda, a collection or a conditional. `Icon("Home")` and `Icon(Symbol.Home)` (#91's ISOMIG010 and
  ISOMIG005) are out of scope.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`, upstream
  93ecabb7; before is main `87f44ee`, which matched the baseline): compile errors 2,762 → 2,758, migration diagnostics
  left 868 → 864, ISOMIG011 121 → 117, files that build unchanged at 120, no file broken by the migration. Four command
  icons are rewritten (`Icon = SymbolIcon("X")` in the demo-script tool and the chat sample).
- **Tests:** migration 82 → 91; library (1,571) and MCP (68) unchanged.

## Call sites for the devtools' tree: how to stamp them, and what it costs (issue #155, research, 2026-11-30)

- **Recommendation: upstream's source-map generator, vendored as it is, behind upstream's two gates.** It compiled
  with only the namespace rename and bound to Isotope's factories with no other change. It reaches every factory,
  `params` containers included, and changes no public signature. It stays right under hot reload, and it costs nothing
  in a Release build. Switched on, the only real cost is the element copy each stamp makes: +0.04 to 0.07 ms and
  +208 KB a render of 1,101 elements. That is cheap enough for a devtools session. What it costs instead is build time
  in Debug: the test project compiles 2.7 times slower. Caller-info parameters are ruled out by `params` and by hot
  reload. The reconciler already maps every control to its element, so the tree needs no new mapping. One line has to
  change first: `CallSiteChangedOnSkip` boxes both values it compares.
- **What upstream does** (spec 010, as built; spec 024 §9):
  - **The generator** (`src/Reactor.SourceMap.Generator`, 4 files) runs in the consumer's compilation. For each call to
    a `Factories` method it emits a C# interceptor (`[InterceptsLocation]`) with the factory's own signature. The
    interceptor calls the factory and then, if the runtime flag is on and the element has no call site yet, returns
    `element with { CallSite = new SourceLocation(file, line, column) }`. It also stamps strings converted to elements
    in argument position, defers `[ReactorSourceTransparent]` helpers to their callers, brackets root mounts
    (`ReactorApp.Run`…) and emits a static-info table of declared names and hooks, gated on a type Isotope doesn't have.
  - **Build gate:** the MSBuild property `ReactorSourceMap` adds the generator and `InterceptorsNamespaces`. It is on by
    default in Debug and off in Release (`build/Reactor.targets`). Without the namespace opt-in an emitted interceptor
    is a CS9137 build error, so the two are set together. **Runtime gate:** `ReactorSourceMap.Enabled`, off even in
    Debug, set from `REACTOR_SOURCEMAP=1` or by the devtools. So a Release build doesn't stamp unless it opts in, and a
    Debug build stamps only while something inspects it.
  - **Control to element:** `ReactorSourceMap.GetSource(control)` reads the reconciler's existing back-pointer
    (`ReactorState.Element`) and unwraps flyout decorators to their target. Upstream tags only some controls, so a leaf
    is found only when stamping put a bucket on its element. Spec 024 leaves the `reactor` block out of template parts.
  - **Upstream measured caller-info and rejected it:** C# allows nothing after a `params` array, so 40 of its 189
    factories can't take the parameters. The workarounds either break every call site or are never chosen by overload
    resolution. It also measured the line going stale under hot reload.
- **In Isotope today:** `Element.CallSite` exists inline and nothing stamps it. Of the generator, only
  `SourceMapShared.cs` is vendored (tier 1, linked by the wrappers generator). `ReactorSourceMap.cs` (tier 2) and
  `ReactorSourceMap.RootMount.cs` and `.StaticInfo.cs` (tier 1) are vendored but not compiled. The wrappers generator's
  own source-map part (`WrapperGenerator.SourceMap.cs`) is compiled but inert: it waits for that type. With the type
  and the property both present, it still emitted nothing for the test project, which has no wrapper factories.
- **Per render, measured** (`CallSiteMeasurements.Render_cost`, a skipped measurement:
  `DOTNET_TieredCompilation=0 ISOTOPE_MEASURE=<file> dotnet test tests/Isotope.UI.Avalonia.Tests -c Release -f net10.0
  --filter FullyQualifiedName~CallSiteMeasurements`, net10.0, headless on Linux). The tree is a column of 100 rows, each
  with texts, a button, a check box, a progress bar and a border around a text, 1,101 elements in all. It renders through
  the reconciler into a detached root, with no layout. Each figure is a median of 101 after 20 warm-ups. The ranges are
  three interleaved rounds:

  | Way | Stamped | Build: time, bytes | Equal render (900 skips) | One text per row changed |
  |---|---|---|---|---|
  | None (today) | 0 | 0.031–0.034 ms, 308,952 B | 0.195–0.200 ms, 317,880 B | 0.274–0.285 ms, 328,280 B |
  | Interceptor, flag off | 0 | 0.036–0.037 ms, 308,952 B | 0.201–0.209 ms, 317,880 B | 0.276–0.280 ms, 328,280 B |
  | Interceptor, flag on (upstream's copy) | 1,101 | 0.069–0.070 ms, 517,080 B | 0.263–0.270 ms, 564,408 B | 0.339–0.346 ms, 568,408 B |
  | Interceptor, flag on, stamping in place | 1,101 | 0.037 ms, 308,952 B | 0.223–0.227 ms, 356,280 B | 0.302–0.309 ms, 360,280 B |
  | Caller-info parameters | 1,000 (no containers) | 0.030–0.032 ms, 308,952 B | 0.221–0.225 ms, 356,280 B | 0.295–0.303 ms, 360,280 B |

  - **The copy is the cost:** +208,128 B a build, 189 B per element (a `TextBlockElement` is 224 B, a
    `ProgressBarElement` 136 B), and about 0.035 ms. With the flag off, an interceptor costs 5 to 6 µs per 1,101 calls
    and nothing in bytes.
  - **Stamping makes the reconciler allocate today:** `Reconciler.CallSiteChangedOnSkip` is
    `!Equals(oldEl.CallSite, newEl.CallSite)`, and `object.Equals` boxes both `SourceLocation?` values. That is 64 B for
    each skipped child without callbacks, 600 per render here, or +38,400 B. Measured with upstream's form,
    `oldEl.CallSite != newEl.CallSite` (a local change, not committed): an in-place or caller-info stamp then costs
    nothing measurable: an equal render allocated the same bytes as with no stamp, in 0.193–0.205 ms against
    0.195–0.200. The copying interceptor still costs +208,128 B and about 0.04 ms (0.233–0.240 ms). That run came
    before the measurement stopped allocating a `Stopwatch` per call, so its absolute bytes are 40 B higher than the
    table's; the differences hold.
  - **The real generator gave the same numbers** as the hand-written interceptor bodies the measurement uses. In a
    console app over the same tree, built with the generator (upstream's 4 files with the namespace rename; a stub for
    the runtime flag), it measured 0.030–0.031 ms without the generator and 0.036–0.037 ms with the flag off. With the
    flag on it took 0.064–0.066 ms and +208,128 B (two runs of three rounds).
  - **First render (mount):** 2.8 to 5.7 ms for every way, with no pattern among them. The cost of creating controls
    hides the stamp.
  - **Reading the stack instead** (spec 010's approach 5, `new StackFrame(2, true)` per element): 36.1–36.5 ms and
    26.97 MB per build, about 1,000 times the copy. That rules it out except on demand.
- **The slot itself, stamped or not:** `CallSite` is an inline `SourceLocation?`, and it costs every element 24 B
  (`Slot_and_factories`: two records alike but for the property, 48 B against 24). That is 26,424 B of the 308,952 a
  1,101-element build allocates (8.6%). Upstream moved it into a side bucket for this reason, measuring +0.00 B
  unstamped. That change is independent of how stamping is done, and it is not needed for #155. (Done in #160: see
  "Elements' rarely set members in a side bucket".)
- **Control to element in Isotope: already there, for every control.** The reconciler records the element on each
  control it mounts (`ReactorState.Element`, refreshed on a skip). It doesn't tag sparsely as upstream does. Every one
  of the 1,101 mounted controls carried its element, so with stamping on all 1,101 carried a call site (1,000 with
  caller-info). The devtools read it with `Reconciler.GetMountedElement(control)?.CallSite`, which they can already see
  (`InternalsVisibleTo`). That read took 9.8–10.4 µs for the 1,101 controls, about 9 ns each. Gaps, as upstream's:
  - template parts (a button's presenter and text) carry no element, so they get no `{ file, line }`;
  - an element built with `new` is not stamped, nor is a string converted to a text block by the caller-info way.
    Upstream's interceptors stamp a converted string in argument position.
  - a chrome border and its panel both carry the panel's element.
- **Public API and pipeline, per way:**

  | | Upstream's generator, vendored | Caller-info parameters | In-place stamp (a variant of the generator) |
  |---|---|---|---|
  | Factories it reaches | all 108 public element factories (`Slot_and_factories`) | 76: not the 32 with `params` (21 of 77 names: `VStack`, `HStack`, `Flex`, `Grid`, `Group`, `Memo`…) | all |
  | Public API | no signature changes; a runtime flag class (`ReactorSourceMap`, or a rename) and an MSBuild property | two optional parameters on 76 factories, so they show in IntelliSense and the MCP server's API; a method-group use (`items.Select(TextBlock)`) stops compiling. A regex search found one in upstream's tests and none in Isotope's code, samples or docs. | as the generator, plus one public hidden stamp method the generated code calls |
  | Hot reload | right: inserting 10 lines above a render moved the interceptor's line from 11 to 21 (`dotnet watch`, applied in 536 ms) | stale: the caller-info line stayed 11 in the same run | as the generator (the same mechanism; not run) |
  | Release builds | nothing, unless the property is set | every call passes the file and line, and the absolute source paths are compiled into every consumer build, Release included | nothing |
  | Equality | stamped only while the flag is on | always stamped, so two equal elements from different lines are no longer `Equals` (the record compares `CallSite`) | as the generator |
  | Vendoring | the 4 generator files as tier 1 (namespace rename only), a new analyzer project, and a `buildTransitive` targets file (Isotope's package has none yet) with the property and `InterceptorsNamespaces`. `ReactorSourceMap.cs` compiled as tier 2: it needs drop rules for the flyout decorators, the host registry and the source publisher, which Isotope lacks. `ReactorSourceMap.RootMount.cs` linked for the root-mount interceptors. | tier 3 factories only; nothing vendored | as the generator, plus a transform rule on the emitted text (the `with` lines) |
  | Shared elements | a copy, so a shared element is never written | not applicable: the factory stamps the element it builds | writes into the element the factory returned. A factory that returns a shared instance would keep the first call site for every call. In Isotope that is `Empty()` (`EmptyElement.Instance`), which the generator already skips; the conditional factories return the caller's element and aren't intercepted. Any future factory that caches would need the same exclusion. |
  | Build time (below) | +3.1 to 4.2 s on the test project, +0.2 to 0.3 s on the samples, in Debug builds with the property on | none | as the generator |

- **Build time, measured:** each project was compiled alone (`dotnet build -c <Debug|Release> -f net10.0
  --no-dependencies`, `Csc` time from `-clp:PerformanceSummary`), after touching one of its files, alternating without
  and with the generator:

  | Project | Call sites | Debug `Csc` | Debug wall | Release `Csc` | Release wall |
  |---|---|---|---|---|---|
  | Samples (984 lines) | 221 | 99–160 → 348–499 ms | 0.93–1.00 → 1.17–1.32 s | 60–77 (one 138) → 214–236 (first 316) ms | 0.84–0.95 → 1.00–1.03 s |
  | Library's tests | 2,238 | 1,873–2,275 → 4,959–6,391 ms | 2.8–3.2 → 5.9–7.4 s | 1,654–1,718 → 4,785–4,825 ms | 2.5–2.6 → 5.6–5.7 s |

  (Debug: 5 and 4 runs; Release: 6 and 4.) In Release the assemblies grew from 82,432 B to 130,560 B (samples) and from
  1.63 MB to 2.17 MB (tests). The tests' generated interceptors, 1.6 MB of source, compiled on their own as plain files
  in 2,274–2,703 ms (Release). So about 0.6–1.0 s of the extra time is compiling them, and 2.1–2.5 s is the generator's
  analysis. Upstream measured +16–22% wall and +20–27% `Csc` on its own projects. Here it is 2.7 times the `Csc` time in
  Debug (2.9 in Release), paid in every Debug build while the property defaults to on.
- **With stamping on, the library's tests still pass:** the test project was built with the generator and run on
  net10.0 with the flag off and on. Both gave 1,559 passed and 10 skipped, and a probe test confirmed the flag stamped.
  Upstream needed three fixes for equality. Isotope's inline slot avoids the one that bit there: a bucket that exists
  on a stamped element and not on an unstamped one.
- **Not measured:** a tiered (cold-start) run, the effect on a real window's frame, and the `[ReactorSourceTransparent]`
  helper path. Nothing in Isotope uses that attribute yet.
- **For the developer to decide** (#155 stays open):
  1. Interceptors (recommended) or caller-info parameters.
  2. The build gate's default: on in Debug, as upstream (+3.1 to 4.2 s a test-project build here), or off until the
     devtools ask for it.
  3. Upstream's names (`ReactorSourceMap`, `REACTOR_SOURCEMAP`, `[ReactorSourceTransparent]`) or Isotope's, through a
     transform rule.
  4. Whether to stamp in place, which avoids the copy for a public hidden method and a transform rule, on the
     condition that no intercepted factory returns a shared element (see the table).
  5. Whether to move `CallSite` (and the other rarely set members) into a side bucket, a separate issue that saves 24 B
     per element.

  Whatever is chosen, the feature should change `CallSiteChangedOnSkip` to `!=`.
- **Tests:** library 1,569 → 1,571 on each framework, both of them skipped measurements (`CallSiteMeasurements`). The
  prototype generator, the console apps and the build-time script stayed outside the repo.

## The migration rewrites WinUI symbol-name icons (issue #150, 2026-11-30)

- **What landed (the developer's design, 2026-11-30):** a command bar item's icon given as a string literal that names a
  WinUI symbol, `icon: "Add"`, becomes `icon: FontIcon("\uE710")`. A new fixable rule, ISOMIG017, applies it named,
  positionally, in an initializer or in a record's constructor. The font is left out, so it is the factory's default,
  WinUI's own Segoe icon fonts. Any other value stays ISOMIG007's hand fix: an unknown name, a variable, a constant, an
  interpolated string, a number or a glyph string. Names match without regard to case or the white space around them,
  as upstream's `Enum.TryParse(..., ignoreCase: true)` reads them. An `Icon = "Save"` beside an `IconElement` in one
  initializer stays a hand fix with it: both are `Icon` in Isotope, and upstream draws the `IconElement`.
- **The table** is the migration's own (`src/Isotope.UI.Migration/Tables/winui-symbols.json`); the library ships no
  symbol table. It holds the 197 fields of the `Microsoft.UI.Xaml.Controls.Symbol` page on learn.microsoft.com
  (Windows App SDK 2.0 view; the 1.6 view gives the same rows), each with its enum value and its glyph.
  `node tools/migration/winui-symbols.mjs` writes it from the page, and `--check` compares the two.
- **A symbol's enum value isn't the glyph WinUI 3 draws.** `Add` is 57609, which is U+E109, the old Segoe UI Symbol
  code point that UWP's `SymbolIcon` draws. The page says Windows App SDK 1.5 and later remap these codes to the Segoe
  Fluent Icons ones it lists, so `Add` draws U+E710, the code point the issue gives. Upstream is on Windows App SDK 2.2,
  so the rewrite writes the page's glyph, and the table keeps both. 192 of the 197 symbols have a glyph other than
  their value (counted by the script).
- **`FontIcon` or its full name:** the short name is written only where a call by that name binds to Isotope's factory
  (checked by speculative binding); anywhere else it is `global::Isotope.UI.Factories.FontIcon`.
- **Not covered:** `Symbol.X` and `SymbolIcon(...)`. Reactor's item `Icon` is a string, so a `Symbol` can't be given to
  it, and Reactor's `SymbolIcon("X")` is IconData, which goes to `IconElement` or `Command.Icon`. Neither appears in a
  command bar in upstream's samples. `SymbolIcon` is still #91's ISOMIG011, and menu items' icons are still dropped.
  (#158 has since covered `SymbolIcon(...)` and glyph strings.)
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`, upstream
  93ecabb7; before is main `af44ad8`, measured from a fresh clone, and it matched the baseline):

  | | main | #150 |
  |---|---|---|
  | Files that build | 118 | 120 (the gallery's CommandBarPage and CommandBarFlyoutPage) |
  | Compile errors | 2,771 | 2,762 |
  | Migration diagnostics left | 877 | 868 |
  | ISOMIG007 (hand fixes) | 23 | 14 |

  No file broken by the migration.
- **Tests:** migration 75 → 82; library (1,565) and MCP (68) unchanged; the table's script has 4 node tests.

## Command bar flyout, and OnIsOpenChanged on CommandBar (issue #149, 2026-11-30)

- **What landed:** Reactor's `CommandBarFlyout(target, primaryCommands, secondaryCommands)` and `CommandBarFlyoutElement`,
  with Reactor's names and members (`kept` in `tools/naming/renames.json`). Avalonia 12.1 has no CommandBarFlyout, so it is
  an Avalonia `Flyout` whose content is an Avalonia `CommandBar` of #147's items, updated in place by position (icons
  owned and unmounted with them). `Placement` is Avalonia's `PlacementMode?` (null for Reactor's `Auto`), and
  `.Set(f => ...)` runs on the `Flyout`.
- **How it attaches:** the reconciler reads the record as a wrapper of its target, as it reads a `ModifiedElement`: the
  target is mounted and updated as itself, so its control keeps its own element (a button's click still reaches its
  callback), and the flyout goes on that control with the modifiers, as `.ContextFlyout(...)` writes its menu. Wrapping
  or unwrapping a target keeps its control; the flyout is taken off (closed, its icons unmounted) when the wrapper goes or
  the control is unmounted. Of nested flyouts the outermost is attached, as upstream's. Two flyouts are updated as one
  (`CanUpdate`) even when their targets can't be: the new target is mounted with the last render's flyout, so the one-shot
  `IsOpen` doesn't open again a flyout the user closed, as upstream's decorator doesn't (nor one that closed with the
  old target). A key on the target is the
  flyout's, since the child diff matches the flyout by its own key.
- **Slots, as upstream's:** on an Avalonia `Button` (or `SplitButton`) it is the button's `Flyout`, so a click opens it;
  on any other control it is `FlyoutBase.AttachedFlyout`, opened only by `IsOpen`. Avalonia's `Button` includes
  `ToggleButton` (so `CheckBox`, `RadioButton`, `ToggleSwitch`), `RepeatButton` and `HyperlinkButton` (checked by
  reflection on Avalonia 12.1.6), which WinUI's doesn't: a flyout on one of them opens on its click here.
- **`IsOpen` is one-shot**, as upstream's: shown on mount (once the target is loaded, unless a render in between set it
  back to false) and on a false to true edge; false doesn't close it.
- **Closing, as WinUI's** (its `CommandBarFlyout.cpp` hooks the secondary commands only): a secondary command chosen
  closes the flyout, a primary one leaves it open; a click outside or Escape (Avalonia's `FlyoutPresenter`) closes it.
- **`CommandBar.OnIsOpenChanged(bool)`**, Isotope's own: raised from Avalonia's `Opened` and `Closed` for the bar's own
  overflow menu, not inside the engine's `IsOpen` write (an echo-suppression scope, as `SplitView`'s
  `OnIsPaneOpenChanged`). With both in state, the app's value follows the user, and `IsOpen = true` opens the menu again
  after the user closed it. `IsOpen` is still written only when the app's value changes. Nothing is reported while the bar
  isn't in the logical tree: an open menu's popup closes when the bar leaves it (a shrinking list takes the bar out of
  its panel before unmounting it), and its two-way `IsOpen` writes the bar's.
- **Migration:** `CommandBarFlyout` is off the WinUI-only list; WinUI's `CommandBarFlyout` type is Avalonia's `Flyout`.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`, upstream
  93ecabb7; before is main `14598af`):

  | | main | #149 |
  |---|---|---|
  | Files that build | 118 | 118 |
  | Compile errors | 2,773 | 2,771 |
  | Migration diagnostics left | 879 | 877 |
  | ISOMIG011 (WinUI-only controls) | 123 | 121 (the gallery's two CommandBarFlyout cards) |

  No file broken by the migration. The gallery's CommandBarFlyout page still doesn't build: its 4 errors are the
  symbol-name icons (`icon: "Cut"`), reported as ISOMIG007 for a hand fix (#150).

- **Tests:** library 1,544 → 1,565 on each framework; migration 74 → 75; MCP 66 → 68.
- **Not yet checked:** a real window (the Commands checklist's new lines).

## ContentDialog: Reactor's dialog inside the window (issue #144, 2026-11-30)

- **What landed (the developer's design, 2026-11-29):** `ContentDialog(title, content, primaryButtonText)` and
  `ContentDialogElement` with all of Reactor's members, and Isotope's own `ContentDialogButton` and `ContentDialogResult`
  (WinUI's members). It is drawn on Avalonia's overlay layer: a dimmed panel that takes the pointer over the whole
  window, and a card in WinUI's sizes and tokens (`SolidBackgroundFillColorBase`, `SurfaceStrokeColorDefault`,
  `LayerFillColorAlt`, `CardStrokeColorDefault`, `TextFillColorPrimary`, `SmokeFillColorDefault`). The card follows the
  placeholder's theme variant and flow direction, and high contrast resolves through the placeholder's host.
- **Lifecycle:** as upstream's, the element mounts a hidden placeholder, and the body is a subtree owned off to the side.
  It is mounted in the render that opens the dialog, reconciled in place while open, and unmounted when the dialog
  closes or its owner goes. `IsOpen` follows upstream: a rising edge opens; a falling edge closes and reports `None`
  after the render; a dialog a button closed stays closed until the next rising edge; a teardown doesn't raise
  `OnClosed`.
- **Input:** Esc gives `None`, Enter presses the default button, focus moves in and back, and Tab cycles in the card.
  - Avalonia runs key bindings from the focused control up before `KeyDown`, so the window's bindings and hotkeys are
    copied onto the dialog as do-nothing bindings, once, when it opens. A bare Esc or Enter does the dialog's Esc or
    Enter instead.
  - A focus trap brings focus back if it lands on the page, and closes a menu that Alt opened.
  - Two dialogs stack in the order they opened (WinUI allows one per window).
- **Choices made in the build, open to change:** the default button takes Fluent's `accent` class, as `.AccentButton()`
  does (WinUI's own accent brushes only with `ReactorApp.AccentButtonLook = Brushes`). Initial focus goes to the first
  focusable control in the body, else the default button, else the first button. Fonts and resources from around the
  element aren't inherited by the card (the guide says so). There is no `.Set(...)`: no Avalonia dialog control exists
  for it to act on.
- **Found on the way:** the error-recovery rollback's parent walk looped forever in Avalonia 12 (Window → TopLevelHost →
  Window) for a control attached in the window but not under the ancestor. It now stops at the window, and the walk
  goes from a dialog's overlay to its placeholder.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1
  --write-baseline`, upstream 93ecabb7; before is main `47ec2a7`):

  | | main | #144 |
  |---|---|---|
  | Files that build | 115 | 118 |
  | Compile errors | 2,828 | 2,803 |
  | Migration diagnostics left | 931 | 903 |
  | ISOMIG005 (WinUI types with no counterpart) | 121 | 108 |
  | ISOMIG011 (WinUI-only controls) | 166 | 151 |

  No file broken by the migration.
- **Tests:** library 1,475 → 1,525 on each framework; migration 70 → 71; MCP 60 → 62. 36 deliberate breaks each turned
  tests red. Review: pass 1 (high, 157.6k tokens) 7 findings and pass 2 (medium, 133.2k tokens) 6 findings, all fixed
  except two, waived in part: with no overlay layer the dialog retries on the next attach but stays open in the app's
  state; and a key the window binds (Ctrl+C, or Enter in a multi-line text box) does nothing in the dialog's text
  boxes, as the window's binding pre-empts a text box on the page too.
- **Not yet checked:** how it looks in a real window (the sample app's Dialogs checklist).

## Command bar on Avalonia's CommandBar (issue #147, 2026-11-30)

- **What landed:** `CommandBar(primaryCommands, secondaryCommands)` on Avalonia 12.1's `CommandBar`, with Reactor's
  `DefaultLabelPosition`, `IsOpen` and `Content` (an element in the content slot). The items are `CommandBarButton`,
  `CommandBarToggleButton` and `CommandBarSeparator`: Reactor's `AppBar*` under Avalonia's control names, with records
  to match and `CommandBarItemBase` as their base. `CommandBarButton(Command)` is added, and other members are set
  through `.Set(b => ...)`.
- **Items are data, as menu items are:** Avalonia controls updated in place by position. A click reads the item's
  current data. A toggle's `IsChecked` is written when it changes, or when the label changes (a new item at that
  position). Null items and unknown kinds are refused before anything is written.
- **Icons:** an item's icon is `IconData`, not Reactor's WinUI symbol name. It is mounted as an `IconElement` the bar
  owns: reconciled in place, and unmounted with its item or the bar (bitmaps disposed).
- **Button members:** the first `KeyboardAccelerators` entry is the button's HotKey, and `Description` is the tooltip
  and help text. `AccessKey` is written only as `AutomationProperties.AccessKey`, because Avalonia's access keys need an
  AccessText, and its registration of them is internal.
- **Choices made in the build, open to change:**
  - `IsOpen` is written when the app's value changes, with no callback (Reactor's record has none), so the app doesn't
    hear that the user closed the overflow menu.
  - A command chosen in the overflow menu closes it unless `IsSticky` is set. WinUI does this; Avalonia 12.1.6 doesn't.
  - A secondary command's shortcut works only while the overflow menu is open.
  - The toggle has no `IsEnabled` (Reactor's has none), and `CommandBarButtonData` has no `.Command(...)` (menu items
    have none either).
- **Migration:** the `AppBar*` factories, records and `IconElement` are renamed. A value that no longer fits a retyped
  member's parameter (a known type only, and a parameter of the member's own type) is reported for a hand fix, as
  ISOMIG007: this catches `icon: "Add"`. `CommandBarFlyout` stays WinUI-only.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`, upstream
  93ecabb7; before is main `1b670d2`):

  | | main | #147 |
  |---|---|---|
  | Files that build | 118 | 118 |
  | Compile errors | 2,803 | 2,773 |
  | Migration diagnostics left | 903 | 879 |
  | ISOMIG011 (WinUI-only controls) | 151 | 123 |
  | ISOMIG007 (hand fixes) | 14 | 23 (the gallery's nine symbol-name icons) |

  No file broken by the migration.
- **Tests:** library 1,525 → 1,543 on each framework (1,544 with #139's measurement); migration 71 → 74; MCP 62 → 66. 27
  deliberate breaks each turned tests red. Review: pass 1 (high, 160.6k tokens) found 5 nits, and pass 2 (medium,
  133.2k tokens) 1 important finding and 2 nits; all were fixed.
- **Not yet checked:** a real window (the sample's Commands checklist).

## FlexPanel's cost per change, on optimised code (issue #139, 2026-11-30)

- **Most of #116's absolute cost was unoptimised code; FlexPanel still costs about 10 times StackPanel.**
  `FlexPanelMeasurements` runs for about 2 seconds, so much of it times methods that .NET's tiered JIT hasn't optimised
  yet, on both sides of the comparison. With `DOTNET_TieredCompilation=0`, which compiles every method optimised from
  its first call, one change costs about a tenth as much. The ratio to Avalonia's panels narrows, but stays near 10 in
  the flat column. Both columns come from the same build, `-c Release`; only the variable differs:

  | Shape, 1,000 children | FlexPanel, tiered | Avalonia's panel, tiered | FlexPanel, optimised | Avalonia's panel, optimised |
  |---|---|---|---|---|
  | Flat column | 24.5–49.7 ms | StackPanel 1.0–1.1 ms | 2.3 ms | StackPanel 0.2 ms |
  | Wrapped rows | 10.3–10.5 ms | WrapPanel 1.3 ms | 1.6–1.7 ms | WrapPanel 0.2–0.3 ms |
  | Nested 10×10×10 | 2.3–10.2 ms | StackPanel 0.4 ms | 0.5–0.6 ms (one run 4.6) | StackPanel 0.1 ms |
  | Wrapped text | 17.6–21.4 ms | WrapPanel 3.8–4.0 ms | 2.8–3.1 ms | WrapPanel 1.1–1.2 ms |

  (`[DOTNET_TieredCompilation=0] ISOTOPE_MEASURE=<file> dotnet test tests/Isotope.UI.Avalonia.Tests -c Release -f
  net10.0 --filter FullyQualifiedName~FlexPanelMeasurements`, main `1b670d2`, net10.0, headless on Linux; 3 runs each
  after a warm-up. The tiered run is from before the Yoga-alone measurement was added: the tiered timings move with the
  test order, and with that measurement running first the flat column took 5.6–5.7 ms tiered.) Optimised, FlexPanel
  costs about 2 µs per child per change in the flat column, so a 1,000-child panel takes about 2 ms of a 16 ms frame.
- **The vendored Yoga alone is fast** (the new `YogaAlone` measurement: a column of leaf nodes with a fixed-size measure
  function, the median of 21 layouts, optimised): with one leaf dirty, 0.05 ms for 100 leaves, 0.49 ms for 1,000 and
  5.6–6.1 ms for 10,000 (two runs), calling the measure function once. Tiered, it took 0.7 ms for 1,000.
- **Where FlexPanel's 2.3 ms goes** (Stopwatch probes in a local copy of the clean-node version below, not
  committed; optimised; flat column): the child sync about 0.4 ms, Yoga's measure-time layout about 0.7 ms, and a second layout in arrange about 0.9 ms. The
  second one runs because this shape measures at an unbounded width and is then arranged at the window's width. A panel
  measured at the width it is arranged at, as a stretched panel in a window is, skips it.
- **Tried and dropped: keeping Yoga's nodes clean.** The vendored Yoga marks a node dirty on every property write,
  even of an equal value, and FlexPanel writes every child's properties on every pass, so Yoga re-measures every node.
  A version that wrote only changed values left 999 of 1,000 nodes clean and cut the measure function's calls from
  1,000 to 2. On optimised code the change still took 2.3–2.5 ms (wrapped 1.3 ms against 1.6), since Yoga's pass over
  the root's children costs about the same either way. To keep the gain, the arrange-time layout would also have to stop
  caching answers taken from the children's last sizes. That puts #133's measure rules at risk for little, so the change
  isn't kept.
- **Not changed:** FlexPanel and the vendored Yoga. Options left, none needed now: skip the arrange-time layout when
  only the cross-axis size changed, or make the sync skip children with no change. The tiered numbers in #116's and
  #133's tables stand as measured, read as cold-start costs.

## The migration rewrites Reactor's ProgressRing (issue #142, 2026-11-29)

- **What landed (the developer's choice from #13's report: a mapping, not a control):** Avalonia's core has no ring,
  so the migration rewrites Reactor's `ProgressRing()` to `ProgressIndeterminate()` and `ProgressRing(value)` to
  `ProgressBar(value)` (the same 0 to 100 range), `ProgressRingElement` to `ProgressBarElement`, and the ring's
  `.IsActive(b)` and `.Active(b)` to `.IsVisible(b)`. Before, it reported the ring for a hand fix (ISOMIG011).
- **What changes for the user:** a bar where WinUI drew a ring, at the size the ring had (upstream's samples size it
  14 to 60 square), so the table's note says to give it a width. A hidden bar takes no space, where WinUI's inactive
  ring kept its place. WinUI draws a ring only when it is both visible and active, so `IsActive` beside `IsVisible` (or
  Reactor's obsolete `Visible`) in one chain is left for a hand fix (ISOMIG007, `.IsVisible(show && active)`): two
  `IsVisible` calls would let the last win. It is renamed only in a chain that starts at one of Isotope's factories,
  where every modifier is in sight; on a variable, a parameter, an app's own method, a `?.` call or a parenthesised
  part it is a hand fix too. A modifier the same pass renames to `IsVisible` counts as one. The ring's `IsActive` property (`with { IsActive = b }`) is reported with
  the modifier to use.
- **Review pass 1** (high) found two bugs. Code that compiled stopped compiling: Reactor's `IsActive(bool active =
  true)` has a default and names its parameter `active`, so `IsActive()` and `IsActive(active: b)` became calls
  `IsVisible` doesn't take. And the visible-and-active case above. The modifier entries gained `argument` (written
  when a call has none) and `conflicts` (modifiers that make the rename unsafe in the same chain), and a call naming
  its one argument loses the name. Also fixed: a ring call with an argument count the table doesn't cover is reported
  (ISOMIG010, with what each count becomes) rather than left to the compiler; the lookups of a factory's Reactor names
  (parameters, the MCP lookup) take all of them, not the first; the ring's `IsActive` property; the README's library
  count.
- **Review pass 2** (medium) found the chain check blind past a variable (`var r = ProgressRing().IsVisible(show);
  r.IsActive(busy)` still became two `IsVisible`s): fixed as above. Also fixed: a modifier renamed to `IsVisible` in
  the same pass wasn't seen as a conflict; an uncovered count read as "is gone" (now ISOMIG007, "with 2 arguments it
  has no counterpart", in the MCP lookup's wording); a named argument lost its name for any renamed modifier, not only
  those with an `argument`; a test copied the production wording; the count check didn't allow `params`.
- **The rename table gained `arguments`** on factory entries: an entry for calls with that many arguments only, so
  one Reactor factory can map to two Isotope ones. Entries sharing a Reactor name each need one (a `RenameTableTests`
  check, with one that each names an overload that takes that many). The MCP lookup says which count each entry is for.
- **A record two Reactor records became:** `ProgressElement` and `ProgressRingElement` are both `ProgressBarElement`,
  and the analyzer kept one Reactor name per Isotope record (the last read), so a modifier or member entry for the
  other record was missed. `ListViewElement` and `TemplatedListViewElement` (both `ListBoxElement`) already shared one,
  with no entry it hid. It is a list now.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1
  --write-baseline`, upstream 93ecabb7; before is main `c172a68`):

  | | main | #142 |
  |---|---|---|
  | Files that build | 113 | 115 |
  | Compile errors | 2,838 | 2,828 |
  | Migration diagnostics left | 943 | 931 |
  | ISOMIG011 (WinUI-only controls) | 176 | 166 |
  | ISOMIG013 (members Isotope lacks) | 279 | 277 |

  No file that built before the fixes fails after them. What mentions the ring afterwards is text: the gallery's code
  samples in strings.
- **Tests:** migration 63 → 70 (both counts and the modifiers; a count with no entry is reported and left alone; a
  modifier entry for either of two Reactor records is found on the record they became; `IsActive()` and
  `IsActive(active: b)` still compile; beside `IsVisible`, before or after it, a hand fix; on a variable, a parameter,
  in parentheses or after `?.`, a hand fix; the property), MCP 56 → 60 (the lookup's four answers),
  library 1,474 → 1,475 (the argument-count check). Four existing tests that used the ring as their WinUI-only example
  now use `PersonPicture`. Nine breaks each turned tests red: ignoring the count; the first Reactor name wins; the last
  wins; no argument rewrite; no conflict check; only the calls before it checked; no report of an uncovered count; any
  receiver allowed; conflicts by Reactor name only.

## What is left of the naming and migration research (issue #13, 2026-11-29)

- **Most of #13 was answered by later issues.** Its three questions, and where each was settled:
  - *Which names differ?* The rename table (`tools/naming/renames.json`, #31, #46) is the list: 91 record members
    (30 renamed, 28 changed shape, 23 kept, 8 removed, 2 Isotope's own), 49 factory parameters, 16 modifiers (13
    renamed), 31 types (17 renamed) and 43 factories (10 renamed; 33 kept, such as Reactor's text styles, stacks, flex
    and menu factories).
  - *Both name sets, or one switch?* One switch before 1.0, with no aliases (#27 answer 1, 2026-11-24). The public API
    takes Avalonia's names, and the migration tool (#33) rewrites Reactor's.
  - *What does a migration need beyond names?* The samples gate (#71) measures it on every push. Upstream's 36 sample
    projects (358 files) go from 13,699 compile errors to 2,838, and from 51 files that build to 113, with 943 migration
    diagnostics left. Those are API Isotope lacks (below), not naming work.
- **Shorthand names** (#27 answer 3: deferred) are the one question #13 still holds. Reactor's own code uses the
  explicit names (calls by name in `upstream/samples` at 93ecabb7,
  `grep -rhoE '(^|[^A-Za-z0-9_.])TextBlock\(' upstream/samples --include=*.cs | wc -l` and the same for each name): `TextBlock` 1,346, `Border` 490, `Button`
  487, `TextBox` 120. Its only short forms are ones Isotope already keeps: `VStack` 795, `HStack` 317, and the text
  styles (`Caption` 224, `Heading` 46, `Body` 13). A shorthand would shorten no ported code. A second name for each
  control would double what the guide, the MCP lookup and the migration's table must say.
- **What the migration leaves, by count** (`node tools/migration/measure-samples.mjs --out <empty folder> --jobs 1`,
  main `8cba12a`, upstream 93ecabb7; the counts equal the baseline's; ISOMIG013 totalled by member name from the run's
  `summary.json`, the others as its commonest messages):

  | Diagnostic | Left | Commonest |
  |---|---|---|
  | ISOMIG013, a member Isotope lacks | 279 | by name, over every receiver: `Backdrop` 18, `Resources` 15, `Header` 15, `Ref` 14, `OnMount` 14, `SubtleButton` 14, `IsClosable` 11 |
  | ISOMIG002, a Reactor namespace with no counterpart | 199 | `Charting` 159, `Advanced` 11, `Docking` 8 |
  | ISOMIG011, a WinUI-only control | 176 | `TitleBar` 24, `AppBarButton` 20, `ContentDialog` 15, `NavItem` 12, `ProgressRing` 10, `InfoBar` 9, `PersonPicture` 8 |
  | ISOMIG005, a WinUI type with no Avalonia counterpart | 121 | `DependencyProperty` 19, `Symbol` 18, `Application` 16, `ContentDialogButton` 11, `ScrollMode` 11 |
  | ISOMIG012, a Reactor control not ported | 78 | `CommandHost` 7 |
  | others (ISOMIG016, 010, 007, 015) | 90 | |

  The largest single gap is Reactor's charting library: 159 namespace uses, and its two charting samples have 203 of
  the diagnostics left between them.
  Next come window chrome and dialogs (`TitleBar`, `ContentDialog` with its button enum: 50), then a command bar
  (`AppBarButton` 20). The member gaps are spread thin: no name passes 18, and they are #115's list of what was left
  out (`Backdrop`, `Resources`, `Header`, element references and mount callbacks), unchanged since.
- **Recommendation:** close #13. Add no shorthand names unless someone asks for them. If someone does, an opt-in static
  class (`using static Isotope.UI.Shorthand;`) keeps the explicit names the default. Pick what remains of the
  migration by count, as #43 and #115 did. In order: a dialog (`ContentDialog`, 26 with its buttons; Avalonia has no
  core dialog, so it would be Isotope's own overlay or window), then a command bar (`AppBarButton` 20). `ProgressRing` (10)
  needs no control: a migration mapping to the kept `ProgressIndeterminate()`, which its diagnostic already suggests,
  would let the migration rewrite it (a bar where WinUI drew a ring). Charting is a library of its own, and belongs in a decision about scope rather than in a batch.

## FlexPanel's layout cost (issue #116, 2026-11-29)

- **Method:** `FlexPanelMeasurements` (skipped unless `ISOTOPE_MEASURE` names an output file), net10.0 on Linux, headless,
  1,000 fixed-size leaves (40 by 20) that count their own `Measure` calls, in a scroll viewer with unbounded height (and
  unbounded width, except the wrapped shape, which wraps in the window's 400 DIPs: 100 rows of 10), so no panel shrinks
  or stretches them. For each panel kind an untimed warm-up, then 3 runs: the panel's first layout (in a window already
  shown), then one leaf's size change. Against Avalonia's panels doing the same job.

  | Shape | First layout | Measures per leaf | One leaf changes | Leaves measured again |
  |---|---|---|---|---|
  | Flat column, FlexPanel | 31–41 ms | 1 | 20–30 ms | 1 |
  | Flat column, StackPanel | 9–19 ms | 1 | 1.0–1.1 ms | 1 |
  | Wrapped rows, FlexPanel | 25–30 ms | 3 | 14.2–14.5 ms | 3,001 |
  | Wrapped rows, WrapPanel | 11–19 ms | 1 | 1.3 ms | 1 |
  | Nested 10×10×10, FlexPanel | 28–45 ms | 1 | 2.4–11.2 ms | 1 |
  | Nested 10×10×10, StackPanel | 16–29 ms | 1 | 0.3–0.4 ms | 1 |

- **Nesting doesn't multiply the work:** three levels of FlexPanel measure each leaf once, and a change costs a few ms.
- **A change in a flat panel** measures only the leaf that changed, but Yoga lays out all 1,000 nodes again (20–30 ms).
- **Wrapping costs most:** each leaf is measured three times per layout, and one leaf's change measures every leaf three
  times again. The likely cause is that Yoga asks a wrapped child with different constraints in one layout, while
  Avalonia keeps only the last constraint's result, so none is reused; not confirmed (a probe of the bridge's
  measure-function calls would tell). Filed as #133 rather than fixed here: the bridge is spike D's, and 1,000 wrapped
  children is a long list, which a lazy stack or a list box suits better. Confirmed and fixed in #133 (below).
- **Review pass 1 caught** that the first run of this measurement gave the wrapped panels an unbounded width (a scroll
  viewer's horizontal Auto), so they never wrapped; the numbers above are from the corrected run.

## A wrapped FlexPanel measures each child once (issue #133, 2026-11-29)

- **Cause, probed:** a scratch test recorded each constraint a child of a wrapped row (400 DIPs) was measured at:
  unconstrained (the min-content probe, #15), at most 400 (Yoga's basis), then exactly its own width (the line). Avalonia
  keeps one measure per control, at the last constraint, so all three were full measures, every pass, and any change
  re-measured every child three times. A no-wrap row measured twice (unconstrained, at most 400).
- **A bug the probe found:** a child left measured at exactly its own width hid its growth. A text that grew was
  re-measured on its own at that width, Avalonia clamped its size to it, the size didn't change, and the panel never
  heard: in a wrapped FlexPanel the longer text stayed cut off at its old width (32 DIPs before and after, headless),
  where a no-wrap row and a `WrapPanel` grew it (to 163). WinUI doesn't clamp, so upstream's panel isn't affected.
- **What landed:** for a child whose content can't get narrower and holds no FlexPanel (the probe's test, #15; a
  nested panel's size depends on the outer's mode, #9), a measure the panel made answers again while the child shows no
  change (Avalonia's previous constraint, `LayoutInformation.GetPreviousMeasureConstraint`, and its size are still the
  ones the panel recorded), and only where little is assumed about how it answers other offers:
  - the probe's fully open offer: the size from the last unconstrained measure, while the last measure wasn't clamped
    (a clamped size can't show that the unconstrained one moved);
  - a bounded offer: from a bounded measure, at its bound, or, when Yoga asks for exactly that size, at the size it gave
    below the bound (Yoga's "exactly the width you asked for", or up to a step of the pixel grid above it; less is a
    shrink, measured again);
  - an open axis: from a measure that left it open, or, when the other axis is asked for exactly, from a bounded one
    whose size stayed below the bound (Yoga's "exactly this wide, as tall as you like"). This is the one guess left: a
    control whose height takes a share of a bounded height, below it, would keep that height here.

  Otherwise the child is measured, as before. A wrapped child is measured unconstrained and at the row; exactly its
  own width reuses the second, so it stays measured at the row and its growth reaches the panel.
- **Reviews changed the rule five times.** Pass 1: a bounded offer answered from the unconstrained measure gave a
  control that takes a bounded space whole and reports 0 unconstrained (a chart may) 0 by 0. Pass 2: larger offers and
  the probe answered from a bounded measure kept a stale size for a control that grows with its offer, and gave one
  that reports 0 unconstrained its bounded size as min-content on a later pass. Pass 3: any offer between the size and
  the bound kept a stale size for a control that takes a share of its offer when the row narrowed, and the probe's
  unconstrained size could go stale behind a clamped measure. Pass 4: an "at most" offer equal to the old size, and an
  open width beside a bounded height, still answered from a bounded measure; now the size match needs Yoga's
  "exactly", and an open axis from a bounded measure needs the other axis exact. Pass 5 (medium, after the
  developer asked for one more): an exact offer up to a pixel *below* the size was reused too, so a control shrunk
  by a pixel stayed measured at the row's bound (400) and was arranged in less than it asked for; now only an offer at
  or above the size is. Pass 5 also found pass 4's open-axis case still a guess (kept, as above: it is what makes the
  row's last request free). Each case has a test.
- **A case main gets wrong too, fixed here:** a text wider than the row that grows, then a sibling's change. On main the
  text keeps its slot (661 DIPs before and after, headless); here it is measured unconstrained again and the slot
  follows.
- **Known limits, as before:** a child offered less than its size (a basis below it, a stretch to a shorter line) is
  measured at that size and clamped to it, and a child the probe skips (an explicit `FlexMinWidth` or `FlexMinHeight`,
  a basis of 0 or less, a scroll viewer) is measured as before; their growth stays hidden until something else lays
  the panel out.
- **Measured** (`FlexPanelMeasurements`, net10.0, Linux, headless, 3 runs after a warm-up; before is main's FlexPanel
  under the same harness):

  | Shape | First layout | Measures per child | One child changes | Measures on the change |
  |---|---|---|---|---|
  | Wrapped leaves, FlexPanel before | 29–41 ms | 3 | 13.5–13.8 ms | 3,001 |
  | Wrapped leaves, FlexPanel after | 36–39 ms | 2 | 12.8–13.9 ms | 3, all of the changed leaf |
  | Wrapped leaves, WrapPanel | 11–23 ms | 1 | 1.2 ms | 1 |
  | Wrapped texts, FlexPanel before | 75–102 ms | 3 | 0.2–0.3 ms, slot stays 58 | 1 |
  | Wrapped texts, FlexPanel after | 74–90 ms | 2 | 17–19 ms, slot 58 → 140 | 3, all of the changed text |
  | Wrapped texts, WrapPanel | 42–74 ms | 1 | 4.5–17 ms, slot 58 → 140 | 1 |

  The texts are 1,000 `TextBlock`s ("item 0" to "item 999") with a gap of 8; the change appends ", now longer" to one.
  The changed child is measured by Avalonia at the row, then by the panel unconstrained and at the row (its size
  changed, so nothing is reused). The flat and nested shapes are unchanged (one measure per leaf before and after).
- **What's left:** a change still costs the panel a pass over every Yoga node (13 ms for 1,000 leaves wrapped, 20 ms
  flat, against 1.2 ms for Avalonia's panels), with no other child measured. Not part of #133: filed as #139.
- **Tests:** library 1,452 → 1,470 (17 tests and the `WrappedText` measurement, skipped unless measuring;
  `FlexPanelMeasureTests`). Main's panel fails 6 of the 17 (it passes pass 5's, as it measures at the slot; this branch failed it before the fix). Pass 4's two: the size match in any mode failed 1, an open
  axis from any unclamped bounded measure failed 1. Deliberate breaks against the FlexPanel tests: never
  reusing failed 6; any offer between size and bound failed 2; no answer at the size failed 5; none at the bound
  failed 3; a bounded offer from an open measure failed 6 or more; an open axis only from an open measure failed 5; no
  check that the child is unchanged failed 3; the final sweep measuring failed 1; the unconstrained size kept behind
  a clamp, in both places it is checked, failed 1 (either check alone covers it). No test tells apart answering at the
  size even at a filled bound (the offer is the bound there), nor letting nested FlexPanels reuse (#9's bookkeeping).

## A contrast switch re-renders (issue #125, 2026-11-29)

- **What landed (upstream's #1755):** while a host is in a visual tree it watches its colour values (the platform's, or a
  test's stand-in) and, when the contrast preference switches, clears `ThemeRef`'s cache and renders its whole tree once,
  past memoized components, as `Theme.NotifyResourcesChanged()` does. A component that pairs `UseIsDarkTheme()` with
  `ThemeRef.Resolve(key, dark)` then shows the high-contrast brush; before, only the bound tokens followed. A change of
  the platform's variant alone renders nothing, as `UseIsDarkTheme` and the bindings see it. (An accent change renders
  too since the follow-up below.)
  The host records the contrast its passes render under (each pass when this landed; only a whole-tree pass since the
  follow-up below) and keeps it while it is out of the tree, so a switch then, or before it is first shown, is caught
  when it comes in, and it reads the values when it compares them, not those an event carried (a call posted from another
  thread can outlive them).
- **Tests only:** during a render of a host with a test's colour values, `ThemeRef.Resolve(key, isDark)` takes the
  contrast from them, uncached, as the host's bound tokens already did; outside tests nothing changes.
- **Five existing tests changed, each with its reason in a comment:** two count the stand-in's subscriptions and now
  count the host's own as well (one more each); the high-contrast token test counts it too (3, not 2) and 3 renders, not
  1 (one per contrast switch), and checks that the bound tokens follow before the host's render runs; the test of a change between a render
  and a hook's subscription lets the host's first read pass before the change; and the test that `UseHighContrast`
  follows the preference turns the host's watch off (`WatchesContrast`, tests only; `WatchesColorValues` since the follow-up below), so the hook must do it alone.
- **Not followed (the developer confirmed, 2026-11-29):** upstream's #660 renders every host on every theme change and every
  change of the colour values. Here the hooks (`UseIsDarkTheme`, `UseHighContrast`…) re-render what reads them and the
  bound tokens follow on their own; only a contrast switch (and, since the follow-up below, an accent change), which
  no hook covers for `ThemeRef.Resolve`, renders all.
- **Tests:** library 1,440 → 1,446 (a switch before a host that rendered is first shown; a switch while out of the tree; an event's stale values; a memoized component's resolved brush follows a switch both ways, with one render each; a change
  that keeps the contrast renders nothing; the host watches only while in a visual tree and stops when disposed); 7
  deliberate breaks each turned tests red.
- **In the sample app (2026-11-29, at the developer's request):** a Theme page shows the three ways a page follows the
  theme (the hooks' readout, a card of bound tokens, and a memoized component's accent resolved in its render), and the
  View menu switches the app between the system's theme, light and dark (`Application.RequestedThemeVariant`, set in an
  effect of the chosen state). Headless tests choose each theme from the menu and fake a contrast switch on the app's
  own host; high contrast and the accent colour in a real window are checklist lines.
- **Follow-up: an accent change renders too (the developer's answer, 2026-11-29).** The sample's Theme page showed the
  gap: a bound token (Publish, Send, the card) follows a new system accent, but a colour a component resolves in its
  render kept the old one until something else rendered it. The host now compares the accent colours (`AccentColor1`
  to `3`) with the contrast, and a change of any renders its whole tree once, the same way. An accent change is
  usually a settings change, but Windows can also pick the accent from the wallpaper, so a slideshow changes it each
  time the picture changes: one whole-tree render of each host per change (minutes apart), not measured. A change of
  the platform's variant alone still renders nothing, as `UseIsDarkTheme` re-renders what reads it. The Fluent theme
  takes the new accent in the same event, before the host's render: its `SystemAccentColors` subscribes to
  `ColorValuesChanged` and its assembly (Avalonia.Themes.Fluent 12.1.6) references no `Dispatcher`, read from its
  metadata. Avalonia's `AccentColor2` and `3` default to `AccentColor1`,
  so a test of them sets them to other colours.
  - **Review pass 2** (medium): five nits. Fixed: this section's older sentence on recording; the wallpaper case above;
    the host's compare no longer stores the new values before the refresh pass renders under them (it did, and relied
    on a refresh that doesn't reconcile being asked for again); the Fluent theme's order, checked as above. Not done: a
    test of a host that follows the system's variant, as a test's colour values don't reach `UseIsDarkTheme` (it reads
    Avalonia's own variant).
  - **Review pass 1 found a bug from #125 itself:** every render pass recorded the values it rendered under, the
    ordinary passes too, which skip memoized components. A change while the host was out of the tree (or while a
    compare posted from another thread waited), then a state change's pass, recorded the new values, so the compare
    found nothing and a memoized component kept the old colour for good. Now only a pass that renders the whole tree
    records them: the first, or a resource refresh.
  - **Tests:** library 1,470 → 1,474, after #133 (an accent change renders a memoized component once per colour that changes and
    not for the same values again; one while the host is out of the tree is caught when it comes back; a change while
    out of the tree is still caught after an ordinary pass, for the accent and the contrast; the old "a change that
    keeps the contrast renders nothing" is now "the platform's variant alone renders nothing"). Three breaks (comparing
    only the contrast; only `AccentColor1`; recording on every pass) each turned tests red. Headless tests can't change
    the Fluent theme's accent, so the strip taking the new colour is a checklist line.

## A list box that mounts every item (issue #120, 2026-11-29)

- **What landed:** `.MountAllItems()` (the record's `MountAllItems`) mounts every element item of a list box once its
  render is over, before it is shown, and each new item after the render that adds it; lazy stays the default (the
  developer's decision, 2026-11-28). A container Avalonia realises later shows the control mounted for its item; an item
  already shown keeps its control when the setting is turned on. Turning it off mounts nothing more and unmounts nothing.
- **For:** items that must exist before they are shown, such as a component whose effect starts work or registers
  something. Each item then costs its controls and its render up front (before #102, 10,000 rows took 0.33 to 0.52 s
  headless), so the guide says to keep the default for long lists.
- **Mounted as a realised item is, after the pass:** a dispatcher job, queued once per render, mounts the items in a
  realization frame from the providers the list was rendered under, if the list still holds them. Mounting them inside
  the pass was tried and reviewed twice: as the pass's children, a failed pass's rollback might reach them (read, not
  reproduced); in a realization frame inside the pass, a propagated exception could lose its marker when the frame
  closed, and items could leak if the list box's own mount failed after them (measured: mounted in the pass, the items
  a render added were mounted, their effects running, though that render failed its boundary and the list was gone).
  After the pass, the list box is mounted
  and no boundary is on the stack, as for a lazy item: one that throws gets the in-tree fallback; once mounted, its
  errors go to the nearest boundary. A flag skips the walk until a new item arrives.
- **Name:** `MountAllItems` is Isotope's own; Avalonia's list box has no such member. The developer kept the name
  (2026-11-29), and the rename table gained an `isotope-only` kind for a member Reactor never had (`reactor` null),
  which the migration leaves alone; it was a "kept" entry until then.
- **Tests:** library 1,435 → 1,440: every item's effect runs before any is shown and a container shows the control mounted
  for it; items that arrive later are mounted, turning it on mounts the rest and off unmounts nothing; turned on with the
  same items array; an item that throws shows the fallback; a failed boundary tears each item down once. Each was turned
  red by a deliberate break (6 breaks).

## AccentButton's look under any theme (issue #119, 2026-11-29)

- **What landed:** `.AccentButton(AccentButtonLook.Brushes)` sets the accent look on the button itself, for any theme;
  `.AccentButton()` and `AccentButtonLook.ThemeClass` keep #115's Fluent `accent` class. `ReactorApp.AccentButtonLook`
  is the look `.AccentButton()` gives when none is named before it (the class by default); changing it renders every
  host's whole tree once (as `Theme.NotifyResourcesChanged()`), so memoized components follow.
- **How:** each state's brush is a theme token (WinUI's AccentButtonStyle resources: `Theme.Accent`, `AccentSecondary`
  on pointer-over, `AccentTertiary` pressed, `AccentDisabled`, and the text-on-accent foregrounds), bound on a holder
  object with the reconciler's theme bindings, so it follows the button's theme variant, resources and contrast, and a
  resource-refresh pass. Styles added to the button (marked by a class of its own, so no button inside it is reached)
  set the template's `PART_ContentPresenter` at rest and for `:pointerover`, `:pressed` and `:disabled`, as the Fluent
  accent class does with its resources. So, like the class, they cover a background, foreground or border the element
  sets itself (a brush or a token) in every state (measured: both looks). A token that resolves to nothing leaves the
  theme's brush. The border is clear in every state: WinUI's elevation border is a gradient, which the colour tokens
  can't give. A template whose presenter has another name doesn't show them.
- **Cost, measured:** 500 shown buttons (headless, mount, layout and render, 3 rounds of each): the brushes 265–351 ms,
  the class 193–245 ms, plain buttons 217–243 ms (leaving out plain's first round, 618 ms, the JIT warm-up). Each brushes button has its own small `Styles`.
- **Decided (the developer confirmed, 2026-11-29):** the setting lives both per button and app-wide, and the default
  stays the class (current behaviour). The app-wide setting can go if no other app-wide setting joins it, or if it
  later looks out of place.
- **Tests:** library 1,427 → 1,435 (headless, under the Fluent theme: each state's brush, the theme variant, swapping the
  looks, a resource refresh, an element's own background under both looks, a look named before, the app-wide default
  and changing it under a memoized component); 9 deliberate breaks each turned a test red. Not run under another theme:
  the tests' app has only the Fluent theme.
- **In the sample app (2026-11-29):** the Buttons page's **Send** is the brushes look beside **Publish**, the class.
  They aren't one colour: the brushes are the accent tokens, WinUI's accent fill (Reactor's look), which follows the
  theme, and the Fluent class keeps its own accent. Measured headless with the default accent: the class `#0078D7`
  with white text in both themes; the brushes `#00589E` with white text in light, `#64BBFF` with black text in dark.

## The two one-off test failures (issues #85 and #89, 2026-11-29)

- **Probable cause: #105's race, fixed by #111.** Both failures came before #111 (merged 2026-11-26 18:54 UTC) made
  the library tests run one at a time: the Flex skip test once in 4 local net11.0 runs on 2026-11-25 (#85), and the two
  async command tests on Windows CI on 2026-11-26, once each (#89). #105 found that plain tests registering Avalonia
  properties beside the headless session gave two properties one id and then failures in unrelated tests; its amplifier
  failed 16 of 16 full runs that way. Neither failure has come back.
- **Since #111:** 16 CI runs passed (4 more were cancelled), each running the library on ubuntu and Windows on net9.0,
  net10.0 and net11.0: 96 full runs, 48 on Windows, none needing a rerun. On Linux, 30 full net11.0 runs and 30 full
  net9.0 runs of main (`36c5af6`) all passed.
- **Still made sturdier (#89):** the two async command tests gave the command's thread-pool work 5 s of wall-clock time
  from the moment they released it. The hook (upstream's) starts the action with `Task.Run`, so a slow pool counted
  against the test. Each now waits for the action to start, then ends it from the pool, as a real action's await ends
  (ended from the test's thread, the hook's continuation ran inline there), then waits for the render it asks for, with
  30 s each only as a guard against a hang. The hook clears IsExecuting with a thread-safe `UseState` setter, a locked
  write and a render request, the same code on any thread. With these changes (`62e7acd`), 30 full net10.0 runs on Linux all
  passed. #85's test has no timer or thread in it; it is left as it is.

## The monochrome bitmap icon's edges (issue #98, 2026-11-29)

- **Cause: the sample's bitmap, not the mask.** The Icons page's ring was 24 by 24 with only clear and opaque pixels (alpha
  0 or 255). A monochrome icon masks the foreground with the bitmap's opacity, so it showed those steps: at 24 by 24 no
  edge pixel was partly covered, and scaled to 32 or 48 bilinear scaling blurred the steps (the "a little blurry" of the
  Linux run). The mask keeps partial opacity: a bitmap scaled through it gave the same edge pixels as the same bitmap
  drawn in its colours (headless renders, 4 by 4 at 24, 32 and 40).
- **Fix:** the ring is drawn again, 48 by 48 with antialiased edges (each pixel the average of 8 by 8 samples), by
  `tools/samples/draw-ring.mjs`. Headless, a monochrome icon of it in blue on white has a one-pixel soft edge: 104 partly
  covered pixels at 24, 144 at 32 and 176 at 48, against 0, 192 and 480 for the old ring (the old ring's 480 at 48 were
  its blur). Counted by a temporary headless test that showed `Icon(BitmapIcon(ring))` at each size in blue
  in a white window and counted the pixels of the icon's square whose green channel (255 minus the blue's coverage) was
  between 9 and 246; the committed test counts the bitmap's own partly opaque pixels instead (alpha 17 to 238). The
  Icons checklist's bitmap line is unticked until a real-window run sees it.
- **Tests:** library 1,425 → 1,427: a monochrome icon keeps its bitmap's partial opacity (blue at half over white), and
  the sample's ring is 48 by 48 with 120 to 260 partly opaque pixels. A node test (in CI's packages job) checks that the
  committed ring is what the script draws.

## Elements made off the UI thread (issue #112, 2026-11-29)

- **It could happen:** making the first element record of a type built its generated descriptor (a static field of
  the record), which reads its control's Avalonia properties and so registers them: 232 properties for the 35
  generated descriptors. Avalonia 12 registers from an unlocked id counter and expects one thread (#105), so an app that
  builds elements in a task while the UI thread registers could give two properties one id. Upstream's perf notes name
  rendering off the UI thread as their largest pending gain, so elements should stay safe to make on any thread.
- **Fix:** the descriptor is built at its first read, the handler factory at the first mount (on the UI thread): two
  transform rules (`gen-lazy-descriptor-open`/`-close`) put it in a nested holder class with a static constructor,
  read through a `Descriptor` property. `.Underline()` and `.Strikethrough()` made Avalonia `TextDecoration`s (9 more
  properties); they now record what they add (`AddedDecorations`), and the reconciler builds the decorations at mount.
  Setting `TextDecorations` after them (the modifier or a `with`) replaces what they added, as before; the element's
  `TextDecorations` member no longer shows what they added.
- **Measured:** in a fresh load context, on a plain thread, every public factory (105 elements, made-up
  arguments) and every element modifier, on one element of each type it takes, registered 232 properties before and 0
  after; the test fails on any call the sweep can't make. It passes null for an argument of an Avalonia type (making
  one would register that type itself), so a branch that runs only with one isn't covered. Registering every wrapped control at
  start-up instead (the issue's other option) cost 190–200 ms (35 descriptors, 7 fresh contexts on Linux, JIT
  included); the lazy descriptor moves the same work to each control's first mount, so it adds nothing.
- **Not covered:** Avalonia objects an app makes itself (a brush, a decoration collection, a control) follow Avalonia's
  rule: the first of a type registers its properties. Avalonia 12 lets an unattached one be made off the UI thread (a
  `SolidColorBrush` and a decoration made in a task didn't throw). The guide says so. The library tests still run one
  at a time (#105): a plain test that makes a control still binds a dispatcher.
- **Tests:** library 1,422 → 1,425 (2 in `OffThreadElementTests`, which load Avalonia afresh in a collectible load context,
  and 1 rich text); 7 deliberate breaks each turned a new test red.

## Upstream sync 561c5573 → 93ecabb7 (issue #124, 2026-11-28)

- **Range:** 56 first-parent commits (2026-11-23 to 2026-11-27); 12 vendored files changed and one added
  (`AppliedModifierMap.Generated.cs`); 238 vendored files; upstream's Yoga tests 780 of 780. Report:
  `docs/sync/561c5573-93ecabb7.md`.
- **What failed loudly, and the fixes:**
  - **The sync:** transform `winui-alias-panel` no longer matched `AppliedModifierMap.cs`. Upstream's #1738 moved the
    map's table into a generated file; that file is vendored in tier 2, with two new rules that map its
    `global::`-qualified WinUI controls to Avalonia's (no using alias reaches a `global::` name). Found by the
    upstream-sync workflow's `prepare` job on #123.
  - **The library build:** upstream moved its Reconciler's statics into static classes (#1712, #1725). Our
    `Seam/ModifierStatics.cs` gives `GestureDispatch` and `ModifierEvents` upstream's names and forwards to our
    Reconciler. `KeyframesRebuiltOnSkip` was added (keyframes are tier 3: never), and so was the owner argument of
    `ApplyAmbientEnterAnimation`.
  - **Spike A:** five of its Roslyn rules no longer match `AppliedModifierMap.cs` and were dropped. At the new baseline,
    step 3 goes 569 → 484 and step 4 502 → 436. Per file: `AppliedModifierMap.cs` has 88 fewer errors (its table moved
    to the generated file, which the spike doesn't compile) and `ChildReconciler.cs` 3 more.
- **Classified:** the 73 new or renamed upstream paths. Files upstream split out of its Reconciler (`ModifierEvents`,
  `GestureDispatch`, `DragDropDispatch`, `AccessibilityApplier`, `ThemeBindingApplier`, …) are tier 3; analyzer,
  devtools, CLI and test files are left out.
- **Tier 3 PRs:** 32 were read (an Opus agent, 173,882 tokens and 5.7 minutes, by its usage report; each verdict
  checked against our code).
  - **Ported:** #1742. A replace after an unmount that took its own control out of the panel (as a Win2D canvas does)
    now goes into the gap, through the vendored `ChildCollection.ReplaceUnmounted`, instead of replacing the next
    sibling or throwing. Three tests (first, last and keyed), red with the fix removed. They reach our own replace;
    upstream's vendored sites run only when an in-place update returns a new control, which no element of ours does,
    as far as I found.
  - **Filed as #125:** #1755, a contrast switch rendering every host past memoized components. It is real here too (a
    brush read with `ThemeRef.Resolve` in a render keeps its old value), but it changes what five existing tests pin
    about subscriptions and renders, so it is its own change.
  - **Not applicable:** the other 30. Pooling, transitions, keyframes, composition, interaction states and window levels
    aren't ported here. Upstream's Reconciler split (#1706), static classes (#1712) and generated modifier code
    (Spec 067: #1737, #1744 to #1752) are code motion: their Merge assignments and apply arms are identical, which the
    agent checked by extracting them. #1686 (stale ItemsRepeater rows) can't happen in our lazy stacks, which track
    rows by identity, not by index.
- **Samples migration:** the same counts at the new upstream commit (the baseline records it).
- **Tests:** library 1,418 → 1,422 (one new upstream `ReactorListState` test, three of ours).

## Lazy stacks and VirtualList (issue #121, 2026-11-28)

- **What landed:** `LazyVStack`, `LazyHStack` and `VirtualList` (`LazyStackElementBase`, `LazyStackItemsHost`), as an
  Avalonia `ItemsControl` whose template is a `ScrollViewer` over a `VirtualizingStackPanel`. A row's element is built
  and mounted when Avalonia prepares a container for it (`PreparingContainer`, in the realisation frame #102 built:
  providers replayed, a row that throws gets the in-tree fallback), reconciled in place on each render while it is shown,
  and reached by the dirty path and the context check while the list's element is unchanged. `VirtualList` is the lazy
  stack itself, not upstream's component over a `LazyVStack`; its `VirtualListRef` scrolls the `ItemsControl`
  (`ScrollIntoView`, the scroll viewer's offset), and `OnVisibleRangeChanged` reports the first and last realised row at
  least partly in the viewport ((-1, -1) when none is), after a scroll and after the layout that follows a render; with a
  fixed `ItemHeight`, `ScrollToIndex` scrolls the item to the top (index × (height + spacing)), as upstream's, and a
  scroll asked from the first render's `Ref` happens once the list is laid out. A
  template that throws while a row is shown gets the in-tree fallback in that row, as a row whose mount throws does.
  Spacing is a margin before every row but the first (Avalonia's virtualizing panel has
  no `Spacing`); `ItemHeight` is a `Height` on each row, as upstream's.
- **Recycle policy (chosen: unmount, as upstream's):** a row whose container Avalonia recycles is unmounted after the
  layout pass, unless the pass showed it again (and at once when the list leaves the window). Avalonia recycles a moved
  row's container too and prepares one for it in the next measure, so waiting for the end of the pass is what lets a
  shown row that moves by key keep its controls and state. Measured (`LazyStackMeasurements.Scrolling`: 10,000 component
  rows scrolled to the end a page at a time, headless, net10.0, three invocations of three runs): the lazy stack takes
  1.49 to 3.23 ms a step (666 steps of 15 rows) and ends with 15 rows mounted, 10,000 cleanups run and 3.3 to 5 MiB more
  managed memory; a list box of the same rows, which keeps every row it has shown (#102), takes 1.24 to 1.29 ms a step
  (1,249 steps of 8) and ends with 10,000 mounted and 114.7 to 115.9 MiB. Unmounting keeps memory flat at about the same
  scrolling cost, and matches upstream's lazy stack (it reuses a recycled row's controls for the next row, so the row's
  state goes with it too); state that must outlive scrolling belongs above the list, as the guide says.
- **Keyed reorders:** the rows are upstream's `ReactorRow`s, but in our own collection (`LazyStackRows`). Upstream's
  `KeyedListDiff` moves rows one at a time, each `Move` shifting the rows between: a keyed reverse of 100,000 rows took
  29.6 to 49.7 s (10,000: 0.31 to 0.44 s). `LazyStackRows` raises up to 64 edits one at a time (Avalonia then recycles
  only the containers they touch) and more as one `Reset` with the same row objects, so a row still shown finds its
  mounted control and keeps its state; the reverse is now 23.1 to 48 ms (10,000: 2.1 to 9.4 ms). A repeated key is
  made distinct by its occurrence, so the second "a" is matched with the last render's second "a"; null and repeated
  keys are still reported as upstream reports them (`KeyedListDiff.SeedKeys`). A positional `VirtualList` (no key
  function) whose count changes adds or takes rows at the end with no keys to build.
- **Measured** (`LazyStackMeasurements.Long_list`: rows of two text blocks, 300-high list, headless, net10.0, three
  invocations of three runs): 100,000 rows of a `LazyVStack` mount in 25.3 to 64.6 ms, show in 6.6 to 27.7 ms (15 rows
  built and mounted), re-render with the same keys in 2.5 to 3.7 ms, update every shown row in 2.6 to 3.5 ms, reverse by
  key in 31.5 to 48 ms and take an item at the end in 8.9 to 20.5 ms. A keyed `VirtualList` is about the same (mount 14
  to 65.3 ms, show 6.2 to 48.3 ms, reverse 23.1 to 44.7 ms); a positional one re-renders in 0.1 to 0.2 ms and grows by
  one in 0.5 to 1.1 ms (12 to 41.6 ms before it took the end directly). 10,000 rows mount in 1.5 to 13.2 ms and show in
  5.8 to 9.6 ms, except a `LazyVStack`'s first run in each invocation (JIT): mount 63.4 to 63.8 ms, show 422 to 431 ms.
- **Unlike upstream:** `VirtualList` returns a `VirtualListElement` (upstream: a `ComponentElement<VirtualListElement>`
  keyed by its count, so a new count remounted the list); `VirtualListRef.Repeater` is `ItemsControl`; `EstimatedItemSize` and
  `estimatedItemHeight` are kept but unused (Avalonia estimates from the rows it has measured), so Reactor's positional
  `VirtualList` arguments after it keep their meaning; `viewBuilder` is `itemTemplate` and the records' `Items` and `ViewBuilder` are `ItemsSource` and
  `ItemTemplate`, as `ListBox<T>`'s. Upstream's `VirtualListElement.cs` and `VirtualListFactories.cs` are tier 3 now.
- **Samples migration** (`node tools/migration/measure-samples.mjs --out <empty folder> --write-baseline`, upstream
  561c5573; before is main `8406fe8`): ISOMIG012 87 → 78 (`VirtualList` 7, `LazyVStack` 2), compile errors after the
  fixes 2,847 → 2,838 and diagnostics left 952 → 943. Files that build stay 113.
- **Tests:** library 1,388 → 1,418 on each framework (28 new, 2 measurements); 37 deliberate breaks each turned a new
  test red, and one didn't (taking a row out of its container when the list is unmounted: Avalonia clears the containers
  itself when the items go; kept anyway). Four tests had to be made stronger first: a row that throws in a component's render is that component's
  error, so the row throws in a setter; a reorder's shown rows were all in the unchanged prefix; repeats that didn't
  move matched anyway; upstream's diagnostics report a repeated key once whatever the render does, so the test counts the
  key reads instead). The sample app has a Long lists page, with checklist lines not yet run in a real window.
- **Decisions** (developer, 2026-11-28, after the merge): all four kept as built. Rows unmount on recycle; a reorder
  past 64 edits is one Reset; `VirtualList` returns its element, not a component; `estimatedItemHeight` and
  `EstimatedItemSize` are kept but unused.
- **Not done:** focus in a row is lost when its container is recycled, by a scroll or a keyed move, as in a list box
  (#102); no enter or move animations (upstream's `Animate` transactions); no `ItemsRepeater` with a custom layout.

## Next controls and members by migration count (issue #115, 2026-11-28)

- **Picked by count** (`node tools/migration/measure-samples.mjs` on main `7768e7c`): the ISOMIG013 names with an
  Avalonia 12 counterpart, `FullDescription` 46, `Set` 30, `AutomationId` 19, `Landmark` 6, `AccentButton` 5,
  `AccessibilityHidden` 4, `LiveRegion` 4 and `PlaceholderText` 4, and the ISOMIG012 shapes `Rectangle` 6 and `Ellipse` 1.
- **What landed:**
  - Accessibility modifiers on Avalonia's `AutomationProperties`: `AutomationId`, `HelpText`, `LandmarkType`,
    `LiveSetting` (polite by default) and `AccessibilityView`, with Reactor's `AccessibilityHidden()` kept as its
    shortcut. Reactor's `FullDescription`, `Landmark` and `LiveRegion` are `applied` renames, and WinUI's
    `AutomationLandmarkType`, `AutomationLiveSetting` and `AccessibilityView` map to Avalonia's. On a button with a
    command, `HelpText` wins over the command's description, which comes back when it goes.
  - `.Set(Action<TControl>)` on the 31 built-in records that carry `Setters`, the two shapes, and a list box (typed too):
    each runs after the mount and every update, after the record's members, inside the echo-suppression scope. As
    upstream's, the modifiers are written after it: all on the mount, a changed one on an update.
  - `AccentButton()`: the Fluent theme's `accent` style class (Avalonia.Themes.Fluent 12.1.6 has it; it has no subtle
    class, measured by the strings in its assembly).
  - `Rectangle()` and `Ellipse()` (Avalonia's `Shapes`) with `Fill`, `Stroke`, `StrokeThickness` and a rectangle's
    `RadiusX` and `RadiusY`, generated descriptors, and skip arms over their members. A stroke is 1 wide unless set, as
    WinUI's (Avalonia's default is 0); with no stroke the width stays 0, since Avalonia's shapes shrink their geometry
    by half the width either way (a filled 32 by 32 rectangle 1 wide is drawn 31 by 31, measured headless).
  - `PlaceholderText` modifiers on a text box, a combo box and a numeric box.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty folder> --write-baseline`,
  upstream 561c5573; before is main `7768e7c`, after this branch, both measured in the worktree; `--check` passes):

  | | main | #115 |
  |---|---|---|
  | Files that build | 108 | 113 |
  | Compile errors | 2,896 | 2,847 |
  | Projects that build | 2 | 2 |
  | Migration diagnostics left | 1,090 | 952 |
  | ISOMIG012 (controls not ported) | 94 | 87 |
  | ISOMIG013 (members and modifiers Isotope lacks) | 402 | 279 |
  | ISOMIG016 (WinUI names not in the table) | 55 | 47 |

  - ISOMIG013 lost 125 to these names and gained 3 that code compiling further now shows (`OnMount` +2, `IsTabStop` +1);
    `Fill` 2 and `PlaceholderText` 1 are left on receivers that aren't shapes or inputs. ISOMIG016 lost the 8 WinUI
    automation enum members. No file that built before the fixes fails after them.
- **Left out, with their ISOMIG013 counts after:** `Backdrop` 18 (WinUI's Mica and acrylic; Avalonia's is the window's
  `TransparencyLevelHint`), `Resources` 15 and `ApplyStyle` beyond text blocks (per-control resource overrides and
  keyed styles need a design decision), `Header` 15 (Avalonia's TextBox, ComboBox and Slider have none), `Ref` 14 and
  `OnMount` 14 (element references and mount callbacks), `SubtleButton` 14 (no Fluent counterpart), `IsClosable` 11
  (Avalonia's TabItem has none), `Click` 9 (Reactor's callback modifier without `On`), `StepFrequency` 7 (Avalonia's
  Slider has `TickFrequency` with `IsSnapToTickEnabled`, not a step), and the WinUI-only animation and layout names
  (`ConnectedAnimation` 6, `LayoutAnimation` 5, `RelativePanel` 5, `HorizontalScrollMode` 5). Next in ISOMIG012:
  `CommandHost` 7, `VirtualList` 7, `GridView` 6, `NavigationHost` 5, `PivotItem` 5 and `PasswordBox` 4.
- **Tests:** library 1,327 → 1,388 on each framework, migration 57 → 60; each new one proven to fail with its behaviour
  broken.

## Lazy list box items (issue #102, 2026-11-28)

- **What landed:** a list box's element items are mounted as Avalonia realises their containers (`ListBoxItemsHost`): the
  list box's `Items` hold one slot per item, and `ItemsControl.PreparingContainer` mounts the slot's latest element and
  makes its control the container's content. Mounted items are reconciled by key as before (#94); unmounted ones only take
  their new element. A layout-time mount replays the providers the list box was reconciled under and sets aside the pass's
  error-boundary state (`Reconciler.EnterRealization`, as upstream's); one that throws, even part-way, is torn down and
  gets the in-tree fallback. Strings keep upstream's items host.
- **Scrolled out of view (chosen, conservative):** a mounted item stays mounted, with its state, until it leaves the items
  or the list box is unmounted, so scrolling never loses state; mounted items grow with what the user has seen, up to
  every item, as before #102. Upstream unmounts a recycled row.
- **Measured** (`ListBoxMeasurements`, 300-high list, headless, net10.0, three invocations of three runs; before is main
  `0b3bbbe`): 10,000 element rows mount in 14 to 36 ms (before 330 to 525 ms), show in 5 to 9 ms (68 to 154 ms), re-render
  equal in 5 to 23 ms (24 to 80 ms) and reverse by key in 48 to 80 ms (311 to 536 ms; the slot search now looks from both
  ends). 10,000 component rows mount 8 when shown (before 10,000); a keyed reverse and a scroll away and back keep a
  row's state and control, mounting only the rows that come into view (25 after both). 10,000 strings: 4 to 23 ms
  (before 2 to 38 ms; the same code).
- **Focus** (a text box in a row, the same before and after): kept across an equal render; lost when the row scrolls out of
  view and when it moves by key, because Avalonia recycles its container (the text box itself is kept).
- **Unlike before:** an item that throws when first shown gets the in-tree fallback, not an error boundary around the list
  (once mounted, its errors go to the nearest boundary); the Avalonia list box's `Items` and `SelectedItem` hold slots,
  not the item controls.
- **Tests:** library 1,311 → 1,327 (14 new, 2 measurements); 19 deliberate breaks each turned a new test red.
- **Not done:** `VirtualList` and `LazyVStack`; the realisation hook and frame are what they need.

## Library tests one at a time (issue #105, 2026-11-26)

- **Cause:** Avalonia 12's property registration and UI-dispatcher binding aren't thread-safe. Plain `[Fact]`s on xUnit
  worker threads made element records (whose descriptors register their controls' properties: `TextBlock("a")` alone
  registered 73) and controls (which bind a dispatcher), beside the headless session. Two properties then shared an id
  (`InvalidCastException` bursts on ubuntu), and a dispatcher was stolen (`VerifyAccess` in the headless setup). 131 of
  706 plain test cases registered properties, in 16 classes, 11 of them vendored upstream tests.
- **Fix:** the library test assembly runs one test at a time (`DisableTestParallelization`), and the one test that made a
  control off the session is an `[AvaloniaFact]`. An amplifier (a temporary plain test making controls on new threads)
  failed 16 of 16 full runs before and 0 of 16 after; plain net11.0 runs, 1 failure in 256 before and 0 in 128 after.
  Cost on ubuntu CI: 22–29 s per framework before, 24–49 s after. #85 and #89 stay open: they didn't reproduce.

## Real-window checklist tool (issue #106, 2026-11-26)

- `node tools/real-window/checklist.mjs <checklist.md> [--clear] [--port N]` serves a `- [ ]` checklist as a local page
  (127.0.0.1): Pass, Fail or Skip and a note per line, the system once, free notes. Answers are saved as given (a
  git-ignored `*.results.json` beside the checklist; a second run resumes) and streamed to stdout as JSON lines, so an
  agent can follow a run. Finish ticks passed lines, appends a dated note to failed ones (with the system), leaves
  skipped ones, prints a summary and a suggested "Last run" sentence, and deletes the results file.
- Local only: Host and Origin checked, a per-run token on every POST, JSON bodies capped at 64 KiB, everything escaped
  (and a CSP), lines named by parsed key only. Line endings are kept; everything that isn't a checklist line is kept
  byte for byte. 52 node tests (in the packages job), 51 deliberate breaks each turning the suite red. It replaced the
  throwaway page the developer used for #100's run.
- The page has a static shadcn/ui-style look (#109): one hand-written stylesheet (`tools/real-window/lib/checklist.css`;
  our own palette, light and dark by `prefers-color-scheme`, so no third-party notice: developer, 2026-11-26), inlined by the
  request's nonce so the CSP is unchanged. A sticky header holds the system field and the progress, there is a card per
  section with its count, and P, F and S answer the focused line (focus moves on at once). Once Finish is confirmed the
  page locks; a lost reply keeps it locked. 9 new node tests, each turned red by deliberate breaks.

## ListView on a ListBox (issue #94, 2026-11-26)

- **What landed:** Reactor's ListView is Avalonia's ListBox. `ListBoxElement.Items` is Avalonia's: strings, or elements
  reconciled as a panel's children (keyed, in place, moved, a component's state kept) through upstream's items host.
  Factories `ListBox(params Element?[])`, `ListBox(selectedIndex, onSelectedIndexChanged, items...)` (int, int?,
  Optional<int>), typed `ListBox<T>(items, keySelector, itemTemplate)` (and the IReactorKeyed form) as `ListBoxElement<T>`
  with typed OnItemClick and OnSelectionChanged, and `.SelectionMode(...)`.
- **Selection:** a controlled SelectedIndex as upstream's (written when the control differs); only the list's own
  SelectionChanged is reported (it bubbles); a keyed move keeps its items selected and reports their new indexes once the
  items are in place; a removed selected item is reported as -1. OnItemClick (kept: Avalonia has no item-click event)
  fires on a tap or double tap on an item (not a focusable control in it) and Enter or Space on a focused item, after the
  tap's selection.
- **Selection modes, measured with headless clicks:** Reactor's Single is Single, Extended is Multiple (Ctrl and Shift
  add), Multiple is Multiple | Toggle (each tap toggles); None has no counterpart (ISOMIG005 with what to do). The
  migration writes flag combinations in parentheses, in patterns too, and the first flag in nameof.
- **Measured** (`ListBoxMeasurements`, 300-high list, headless, net10.0, three invocations of three runs): 10,000 element
  rows realise 8 containers, mount in 256 to 568 ms (10,000 strings: 2.4 to 44 ms), re-render equal in 23 to 69 ms, and
  reverse by key in 283 to 429 ms keeping every row control. Each move is one `AvaloniaList.Move` (ListBoxItemsCollection);
  upstream's RemoveAt + Insert took 2.2 to 2.5 s, from a logical-children scan per edit. A moved row in view is detached
  and attached again (Avalonia's VirtualizingStackPanel recycles on Move), so focus in it is lost.
- **Unlike upstream's:** every element item is mounted (upstream mounts only the realised ones and rebuilds them when the
  items array changes, losing their state).
- **Samples** (`--write-baseline`): ISOMIG012 106 → 94, compile errors 2,912 → 2,896, diagnostics left 1,099 → 1,090
  (ISOMIG005 +3 for None, ISOMIG010 +1 for Header).
- **Tests:** 21 library tests and 3 migration tests, each proven to fail (31 deliberate breaks).
- **Not done:** lazy mounting for long element lists; GridView (a WrapPanel items panel), ItemsView, VirtualList and
  LazyVStack.

## Icons (issue #91, 2026-11-26)

- **What landed:** upstream's `IconData` union with Avalonia's value types (`PathIconData`, `FontIconData`, `BitmapIconData`,
  `ImageIconData`) and `IconElement(IconData Data)`, with Reactor's factories `Icon`, `PathIcon`, `FontIcon`, `BitmapIcon` and
  `ImageIcon` (kept entries in `renames.json`: Avalonia's core has no glyph, bitmap or image icon). A hand-written
  `IElementHandler` (`[WrapPolymorphic]` is ISOTOPEGEN004) chooses the control from the data's kind: Avalonia's `PathIcon`
  (markup parsed by `Geometry.Parse`), a text block centring the glyph, an internal bitmap icon (an Avalonia `IconElement`
  that draws the bitmap, or with `ShowAsMonochrome` masks the foreground with its opacity) and Avalonia's `Image`. The same
  kind is patched in place; another kind mounts a new control (`Reconciler.CanUpdate` declines it).
- **Avalonia 12.1.6, measured:** its core's only icon controls are `IconElement` and `PathIcon`. In the Fluent theme a
  `PathIcon` is 20 by 20 and scales its shape to its size. A glyph keeps WinUI's defaults (Segoe Fluent Icons, then Segoe
  MDL2 Assets, at 20) under its own font and size and the modifiers'; the Segoe fonts exist on Windows only. Avalonia's
  string-to-`FontFamily` conversion throws on null, so `FontIcon` and `FontIconData` also take a font name, where null is
  the default.
- **Unlike upstream's:** no `SymbolIconData`, `SymbolIcon`, `Icon(Symbol)` or `Icon(string)`: WinUI's symbols are Segoe
  glyphs, which can't be redistributed. The migration reports them (ISOMIG005, ISOMIG011, ISOMIG010) with what to use
  instead. **Decided** (developer, 2026-11-26): Isotope ships no symbol set or font, Fluent UI System Icons included;
  the guide ("WinUI symbols") says how to use Segoe Fluent Icons on Windows (`FontIcon(glyph, "Segoe Fluent Icons")`)
  or an app's own icons, and the migration's notes point there. The sample's tabs became a page list (#96), so the tab row no longer sets the window's width. A bitmap or image URI is a file or `avares://` resource;
  a command's `Icon` takes the new records but nothing draws it yet. `IconElement` clashes with
  `Avalonia.Controls.IconElement` where both namespaces are imported (CS0104).
- **Measured on upstream's samples** (`measure-samples.mjs`, 36 projects, 358 files, upstream 561c5573), main `c0b2e19`
  against #91: files that build 108 and 108; compile errors 2,936 → 2,912; diagnostics left 1,122 → 1,099; ISOMIG012
  136 → 106 (`Icon` 14, `FontIcon` 10, `PathIcon` 1, and `SymbolIcon` 5 now ISOMIG011); ISOMIG005 116 → 118 and ISOMIG016
  57 → 56 (WinUI's `SymbolIcon` type is listed); ISOMIG013 401 → 402 (`IconElement.AccessibilityHidden`).
- **Tests:** library 1,259 → 1,288 on each of net9.0, net10.0 and net11.0, migration 52 → 54; every new test proven to
  fail with its behaviour broken (31 library breaks, 14 others), on the final head.

## Writing controls guide (issue #80, 2026-11-26)

- `docs/guide/writing-controls.md`, with spike J as its worked example. Its 12 C# blocks are regions of spike J's code
  (`controls-*`): `DocSnippetTests` also reads regions from `spikes/J-third-party/` (`bin` and `obj` left out; a region
  name used twice fails), and `run.mjs` builds and tests that code against the packed packages on each framework.
- Spike J: `RatingBar` gained a plain .NET event (`Cleared`, `[WrapEvent("Cleared", Arg = "OldValue")]`), its record a
  `[WrapManual]` member (`IsReadOnly`, written in `Customize`), and `GuideExamples.cs` 5 tests of the guide's examples:
  39 of 39 tests and 8 of 8 probes on each framework (`run.mjs`, packed `0.1.0-preview.0.82`).
- Read from the generated source: the descriptor adds `Customize`'s entries before the generated ones.
- MCP: the tool serves the guide (the pack smoke now checks the resources equal `docs/guide`'s 7 pages); `get_api` leaves
  its snippets out of examples, since they use a made-up library.
- Measured: library 1259 on each of net9.0, net10.0 and net11.0, MCP 53, migration 52, from a fresh clone.

## Generator diagnostics for library records (issue #78, 2026-11-25)

Spike J's gaps 2 and 3 are closed in our generator partial (`WrapperGenerator.Avalonia.cs`, five `gen-*` transform rules).
In descriptor-only mode:
- `ISOTOPEGEN002` (error, at the member): an `On{X}` callback the descriptor never wires (no routed event, `[WrapEvent]`
  event or controlled value). A callback the author wires isn't reported: `[WrapManual]` on it, or its event or value
  `[WrapManual]` or `Exclude`d, as Isotope's own records do (`AutoCompleteBoxElement` marks its two Reactor-named callbacks).
  The record's own members are checked as the generator's event filter matches them (any accessibility, property or
  field); a delegate callback a base record declares, which the descriptor never wires, is reported too.
- `ISOTOPEGEN003` (error, at the member): a wired callback whose delegate can't take what the event passes (nothing for a
  routed event; the args or the `[WrapEvent]` Arg/Args). The event is then left unwired, so no error lands in the `.g.cs`.
- `ISOTOPEGEN004` (error, at the attribute): `[WrapDecorator]` and `[WrapPolymorphic]` aren't supported on Isotope yet
  (their handler needs engine members left out in Spike F); nothing is generated.
- A record without a `Setters` it can reach (a property or field, not another assembly's internal or a base's private one)
  of a type that converts to `Action<TControl>[]` gets a descriptor that doesn't read them, as upstream's polymorphic
  path already checks for the member; no diagnostic.
Not covered: a controlled value's `On{P}Changed` with the wrong delegate type still errors inside the generated file.
Measured: 1258 library tests on each of net9.0, net10.0 and net11.0; spike J's probes as expected on each framework.

## Samples migration gate (issue #71, 2026-11-25)

- **CI's `samples migration` job** (ubuntu-latest) runs `measure-samples.mjs --check` against
  `tools/migration/samples-baseline.json` on every push. It fails when any count differs: worse, better, or measured on
  another sample set or upstream commit. A better count fails too, so the same PR updates the baseline
  (`--write-baseline`, which writes the file and the guide's table and still fails), as `expected-total.txt` works.
- **Measured** on main `bfa57e1`: 108 of 358 files build, 2,936 compile errors, 2 of 36 projects build, 1,122 migration
  diagnostics left. These are identical on Windows (local and `windows-latest`) and `ubuntu-latest`; the "before" build
  needs no Windows (the converted projects drop `UseWinUI`).
- **Run time:** 3.2 to 5.0 min on `ubuntu-latest` (runs 304, 305, 306 on one commit; 3.6 min in run 303), from 8.1 to
  14.7 min with `dotnet format` (runs 274, 275, 278, 283, 289) and 15.6 to 17.0 min one project at a time before that.
  Since #87 the fixes run in MigrationReport's workers (`--serve`: MSBuildWorkspace, what one `dotnet format analyzers`
  run does), every sample is restored once, and `--jobs` defaults to half the processors (on 4 processors locally, 2 at
  once took 207 s, 3 took 237 s, 4 took 306 s). Locally one at a time, the before phase took 66 s (was 148 s) and the
  migrate phase 147 s (was 588 s; 94 passes of the fixes took 85 s against 456 s for 97 `dotnet format` runs); most of
  the fix time is each project's first pass, which loads the workspace. `--fixer dotnet-format` still runs `dotnet
  format`, with the baseline's counts. dotnet format fixes the rules in a hash set's order, which changes per run:
  against one of its runs, 8 files had their added usings in another order and 3 projects took one pass fewer, nothing
  else.
- **Docs-only skip:** a branch push whose changes since its merge base with main are all under `docs/` or `*.md` skips
  the measurement; the job still reports and its tests still run (run 276 skipped, run 278 measured).
- **Not gated:** per-message counts and compile errors per ID: each names a member or type, so they move with every
  rename or control. The run still prints the commonest.
- **Proven:** a commit dropping `Thickness` from `winui-types.json` failed the job (+3 compile errors), and its revert
  passed. 34 node tests for the comparison, the guide's generated table and the docs-only skip.

## Vendor elements skip like built-ins (issue #77, 2026-11-25)

- **Decided by the developer:** a library's element follows the built-ins' skip rule (upstream's, decisions after Spike F, 3).
- **Surface:** two members on `Element`. `protected virtual bool ShallowEqualsCore(Element other)`, false by default, is
  called by `ShallowEquals` for a type with no built-in arm, after the shared checks. `HasCallbacks` is
  `protected internal` (was internal); the built-ins' overrides are unchanged in behaviour.
- **Generator (rule `gen-skip-members`, our partial):** in descriptor-only mode, a record outside the library gets both
  members, over its auto-properties and fields. Callbacks (`On{X}`) are compared by presence; other delegates, elements,
  arrays, collections and records by reference; the rest by value. It writes nothing, so the element updates on every
  render, for an unreachable or hidden member, a struct holding an element, a base from another assembly, or a base that
  declares either member. The library's own records get nothing, so those with no arm (ListBox, Expander, the pickers)
  still update on every render.
- **Gap 6:** no new API. A library binds tokens through `Element.ThemeBindings`, which follows a theme switch with no
  render; `ThemeRef.Resolve(key, isDark)` covers a one-off value.
- **For the guide (#80):** a hand-written `ShallowEqualsCore` must compare every member: a member it ignores is lost when
  the element is skipped, because the next update diffs against the last render's element.
- **Measured:** library tests 1245 on net9.0, net10.0 and net11.0 (1234 before, plus 11 new; each new behaviour shown to
  fail when broken). Spike J: 34 of 34 tests and 8 of 8 probes on each framework (`node spikes/J-third-party/run.mjs`).

## Groups in a vendor's panel (issue #79, 2026-11-26)

- **A `Group` in a library's panel now mounts its children,** as in Isotope's own panels (spike J's gap 4). The generated
  `Panel` children strategy reads its children through `PanelChildren.Of` (public, beside `ItemsList` in
  `Isotope.UI.Core.V1Protocol`), which flattens with the internal `Reconciler.Flatten`, child slots included, so a group
  that grows or shrinks keeps its siblings' controls. One transform rule (`gen-panel-children-flatten`); the generator
  partial is unchanged and `Reconciler.Flatten` stays internal.
- **Isotope's own panels are unchanged:** their records already flatten, so `Of` returns the same array. The library suite
  passes 1234 of 1234 on net9.0, net10.0 and net11.0 (1227 before; 7 new in `GeneratedPanelTests`, which run the
  generator on a test record as a library's build does).
- **Spike J:** `run.mjs`, 34 of 34 tests and 8 of 8 probes on each framework (packed `0.1.0-preview.0.78`, 63 s); its
  group test now asserts the children mount, keyed and unkeyed.
- **Proven to fail** (net10.0): with the strategy not flattening, 5 of the 6 mount and flatten tests and spike J's group
  test on each framework; with a flatten that drops child slots, or one that copies the array, the nested-group, resize
  and pass-through tests (3 each); with the list branch unflattened, the list test.

## Spike J: third-party controls (issue #75, 2026-11-25)

- **A third party can wrap its own controls using only Isotope's packages.** A library built outside the repo against the
  packed packages (a plain control, a templated one and a panel; `spikes/J-third-party`) passes 34 of 34 headless tests
  on each of net9.0, net10.0 and net11.0 (`run.mjs`, 3 invocations, 55 to 56 s each). The bundled generator runs in its
  build on every framework, and the generated code uses only public API: no `InternalsVisibleTo`.
- **Like a built-in:** mount and update in place, controlled values with no echo, routed-event callbacks, keyed moves
  (0 detaches, focus kept) in Isotope's panels and its own, a component in a content slot keeping its state, error
  boundaries (the control's own throw too), and theme tokens, on its own brush properties too.
- **One difference, closed by #77:** a library's element is now skipped as a built-in one is:
  `Element.ShallowEqualsCore` (protected) and `HasCallbacks` (protected internal) are written by the bundled generator for
  a record outside the library. Measured by spike J: an unchanged element reaches its control on 1 of 11 renders (11 of
  11 before), and a rejected edit stays as on the built-in slider.
- **Traps:** an `On{Event}` for a plain `EventHandler` is silently never wired; a missing `Setters`, a `[WrapEvent]`
  type mismatch and `[WrapDecorator]` fail inside generated files; a `Group` in a library's panel threw (closed by #79); factory names
  can clash (CS0121, CS0119). 8 probes pin them (`Probes/probes.json`).
- **Recommendation:** public-surface and generator changes first, then a "Writing controls for Isotope" guide. The
  migration tool takes no library rename table; that can wait.
- **In CI:** the `packages` job runs it on the packages it just packed, on Ubuntu and Windows. Follow-ups, all closed: #77 (skip
  parity), #79 (groups in a vendor's panel) and #78 (generator diagnostics); next, the guide (#80).
- Report: `docs/spikes/J-third-party-controls.md`.

## Rich text (issue #65, 2026-11-25)

- **What landed** (the rich text family, the top of ISOMIG012 after #43), with Avalonia's names (#46):
  - Avalonia's inlines as element records: `RunElement`, `SpanElement`, `BoldElement`, `ItalicElement`,
    `UnderlineElement`, `LineBreakElement` and `InlineUIContainerElement`, under `InlineElement` (Reactor's
    `RichTextInline`, `RichTextRun`, `RichTextLineBreak`, `RichTextInlineUIContainer`). Factories `Run`, `Span`, `Bold`,
    `Italic`, `Underline`, `LineBreak` and `InlineUIContainer` (Reactor's `InlineUI`); a string is a run.
  - `TextBlockElement.Inlines` (Avalonia's member) and `TextBlock(inlines)`.
  - Reactor's `RichTextBlock` is `SelectableTextBlockElement` and `SelectableTextBlock(...)`, with `Inlines`, Reactor's
    `Paragraphs` (kept) and `SelectionBrush` (Reactor's `SelectionHighlightColor`).
  - `Paragraph(...)` keeps Reactor's name (`RichTextParagraph`): Avalonia's text has no blocks, so a paragraph is a
    `Span`, and `Paragraphs` puts a `LineBreak` between them.
- **Unlike upstream's:**
  - Inlines are elements: they take a key and the text modifiers (`.FontSize`, `.Foreground`, `.Bold()`, `.Italic()`,
    `.Underline()`, `.Strikethrough()`, `.LetterSpacing`, theme tokens, which follow the text block's theme). Upstream's
    are plain records with `IsBold`, `IsItalic` and `IsStrikethrough`; a modifier an inline doesn't take is reported once
    per inline type on the Isotope-UI event source.
  - Each inline list is diffed as a panel's children: by key, else by position among the unkeyed; a matched inline is
    updated in place (only changed values are written), a keyed one moved. Upstream rebuilds a RichTextBlock's blocks
    unless their shape is unchanged, and keeps only inline UI across renders.
  - An inline UI container's child is a child slot. The dirty path, the context check, unmount and the error boundary's
    attachment check go through inlines to their text block.
- **Avalonia, measured headless (12.1.6):**
  - Writing `TextBlock.Text`, even `""`, clears its inlines; adding an inline to a text block with text turns the text
    into a run. The reconciler writes one or the other.
  - Any change to a text block's inlines (a run's text, a brush, a move) lays the text out again and takes each inline
    UI child out of the visual tree and back: the control and its state survive, its keyboard focus doesn't. Upstream's
    demo of a slider dragged inside text whose numbers change may lose the drag on Avalonia (not checked in #73's real-window run: #99).
  - `TextDecorations.Underline` and `.Strikethrough` are shared static collections; the `Underline` span is underlined
    by default.
- **Not done:** `Hyperlink` (no hyperlink inline in Avalonia; the migration points to `InlineUIContainer(HyperlinkButton(...))`),
  `InlineUI(Func<FrameworkElement>)`, a paragraph's `Margin`, `TextIndent`, `TextAlignment` and `LineHeight`,
  `LineStackingStrategy`, and `CharacterSpacing` (reported with the conversion to `LetterSpacing`).
- **Decided** (developer, 2026-11-25):
  - `IsTextSelectionEnabled` isn't added. Avalonia's `TextBlock` can't be selected and its `SelectableTextBlock` always
    is, so the migration reports it (ISOMIG010) with what to do: on a text block, drop it if false or use a
    `SelectableTextBlock`; on a rich text block, drop it. Upstream's obsolete `Selectable()` gets the same note. A new
    `removed` kind of member entry in `tools/naming/renames.json` carries the member.
  - Inlines stay `Element`s, and paragraphs stay spans in one selectable text block: a selection can cross paragraphs,
    and a paragraph has no margin or alignment of its own.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty temp folder>`: 36 projects,
  358 files, upstream 561c5573; after the fixes, on main at a2dd42d and on this branch):

  | | main | #65 |
  |---|---|---|
  | Files that build | 107 | 108 |
  | Compile errors | 3,001 | 2,936 |
  | Projects that build | 2 | 2 |
  | Migration diagnostics left | 1,176 | 1,122 |
  | ISOMIG012 (controls not ported) | 206 | 136 |

  - ISOMIG012 lost 70: `Run` 39, `Paragraph` 14, `RichTextBlock` 9, `InlineUI` 8.
  - Rich text left: `IsBold` 9 and `IsItalic` 2 (ISOMIG007, a hand fix with a note), `Hyperlink` 2 (ISOMIG012), and
    `LineStackingStrategy` 2 on a selectable text block (ISOMIG013). `IsTextSelectionEnabled` (9) is reported with what
    to do (ISOMIG010).
  - No file that built before the fixes fails after them, and no `dotnet format` run failed.
- **Tests:** 35 library tests and 4 migration tests, each proven to fail (30 deliberate breaks, and 7 for
  `IsTextSelectionEnabled`).

## MCP tool ready to publish (issue #68, 2026-11-25)

- **The tool ships in the first release** (developer, 2026-11-25). `release.yml` now publishes all four packages.
- **An MCP server package,** as the `dotnet new mcpserver` template packs one. It has the package types `DotnetTool` and
  `McpServer`, and an `.mcp/server.json` written at pack time: its name (`io.github.<owner>/<repo>`) and repository
  come from the git remote (SourceLink's), and its version from MinVer. So no file in the repository names the owner,
  just as with the nuspec's repository URL. `tools/packaging` checks it against the package, and checks that the owner's
  name appears in it only there.
- **Third-party notices:** `src/Isotope.UI.Mcp/THIRD-PARTY-NOTICES.md` lists 50 packages and 61 assemblies (counted from its table: rows, and backticked DLL names), each with its
  licence and copyright, plus the licence texts: MIT, and the MCP C# SDK's own LICENSE (an Apache-2.0 transition with an
  MIT part, held in `tools/packaging/licenses/` as at the commit the bundled 2.4.0 was built from).
  `tools/packaging/lib/notices.mjs` generates the file from the tool's restore and each package's nuspec. `pack.mjs`
  fails when the file differs from what the packed tool carries, and `--write-notices` rewrites it.
- **The tool no longer carries the desktop backends or renderers** (Win32, X11, macOS, FreeDesktop, Skia, HarfBuzz). It
  reflects over signatures that name none of them. The package went from 11.9 MB and 94 files to 10.6 MB and 84 files,
  and it lost the only two bundled packages whose copyright line names a person rather than an organisation. The packed
  tool is what runs without them: the package smoke test (its `migrate_code`, `map_reactor_name` and `get_api` for the
  desktop startup) and the three fresh-agent runs below. The 51 MCP tests run from the test project's own output, which
  still has them.
- **Tested by a fresh agent before publishing:** a `claude -p` session (Sonnet) in an empty scratch folder.
  - Its setup:
    - `--setting-sources project`, so none of the user's settings, hooks or memory;
    - `--strict-mcp-config`, so its only MCP server is the tool, installed from the locally packed package into a
      scratch tool path;
    - an allow-list of `dotnet`, file tools and the tool;
    - a `nuget.config` that takes `Isotope.*` from the scratch packages only, and a fresh `NUGET_PACKAGES`.
  - Its tasks: a counter app, and a port of a trimmed version of upstream's NumberBox sample page. Each run's build was
    checked again afterwards. Turns and cost are the CLI's own report.

  | Run | Turns | Cost (USD) | Build | What it found |
  |---|---|---|---|---|
  | 1 | 16 | 0.18 | 0 errors | `map_reactor_name("NumberBoxElement.Header")` gave other records' `Header` (Expander, ToggleSwitch); `SpinButtons` unknown; `.Range` unexplained; the header argument left as CS1501; no project file in the guide |
  | 2 | 14 | 0.18 | 0 errors | `Range` and `SpinButtons` now explained; the header argument still left as CS1501 only; the guide's project file unclear (one package or two, which version) |
  | 3 | 15 | 0.18 | 0 errors | Every error and warning the migration left came with what to do; nothing wrong or misleading. It asks for enhancements only (below) |

  - The fixes:
    - `map_reactor_name` answers `Record.Member` only from that record. When the member is missing, it says which
      Isotope record it is and that the member isn't on it.
    - The rename table has `Range` and `SpinButtons` on `NumberBoxElement`: no modifier, set the record's `Minimum`
      and `Maximum` and `ShowButtonSpinner` instead.
    - A factory parameter can now have no counterpart (`avalonia` null, with a `note` and a `position`).
      `NumberBox`'s header is the first. The migration reports it whether it's passed by name or by position.
    - The migration looks a modifier up past an unresolved link in its chain (`.Range(...).SpinButtons()`), for the
      table's modifiers only.
    - The guide has a project file.
- **Measured on upstream's samples** (`node tools/migration/measure-samples.mjs --out <empty temp folder>`, 36 projects,
  358 files, upstream 561c5573, on main after this issue): 107 files build and 3,001 compile errors are left, as after
  #46. The diagnostics left went from 1,172 to 1,176: 6 new ISOMIG010 for NumberBox's `Range`, `SpinButtons` and header
  argument, and 2 fewer ISOMIG013. The migration guide has the new counts; #71 is to make CI check them.
- **Not done** (run 3's asks): rewriting `Range`, `SpinButtons` and the header automatically, rather than reporting them; a
  `using` for the types the migration writes (it writes them in full, on purpose); one complete app example in one place.

## Target frameworks (issue #67, 2026-11-25)

- **The library and desktop packages ship for `net9.0`, `net10.0` and `net11.0`** (developer, 2026-11-25: 10 is the
  LTS, 11 the STS, and 9 stays for a few months). .NET 9 itself went out of support on 2026-11-10, as .NET 8 did:
  `net9.0` is kept for apps still moving off it, not because it is supported. So do their tests and the package smoke app. The generator and the
  migration stay `netstandard2.0`, and the MCP tool stays a `net10.0` tool with `RollForward=Major`. The sample app and
  the other projects stay `net10.0`.
- **Measured** (spike: `TargetFrameworks` `net8.0` to `net11.0`, the 11.0.100 SDK, Windows, every runtime installed):

  | | Library build errors | Library tests | Smoke app at the framework's default C# |
  |---|---|---|---|
  | `net11.0` | 0 | 1,192 of 1,192 | builds, 4 of 4 checks |
  | `net10.0` | 0 | 1,192 of 1,192 | builds, 4 of 4 checks |
  | `net9.0` | 0 | 1,192 of 1,192 (after the `Reverse` fix below) | 2 errors at C# 13; 4 of 4 at C# 14 |
  | `net8.0` | 32; 14 with a `Lock` polyfill | not run | not run |

  - `net8.0`: 18 uses of `System.Threading.Lock` (.NET 9 and later), and 14 CS9244 in three vendored descriptor-runtime
    files, which pass ref-struct contexts to `Action<…>` (`allows ref struct` came in .NET 9). Both went out of support
    on 2026-11-10. `net8.0` was left out, since those gaps need edits to vendored files.
- **On `net9.0`:**
  - The desktop startup's `ReactorApp.Run` and `CreateDefaultAppBuilder` are C# 14 extension members, which an app's
    default C# 13 can't call (CS9260). The app sets `LangVersion 14`, which needs the .NET 10 SDK or later (the desktop
    README says so). The Desktop project itself now sets `LangVersion 15`, as the library does.
  - **The .NET 10 SDK is enough** (measured): the smoke app, built outside the repo with SDK 10.0.402 (`rollForward`
    disabled) against the packed packages, builds and passes 4 of 4 checks on `net10.0` (C# 14, its default) and on
    `net9.0` (`LangVersion 14`). SDK 10 can't target `net11.0`.
  - C# 14 binds `array.Reverse()` to `MemoryExtensions.Reverse(Span<T>)`, which returns `void` (.NET 10 added an
    `Enumerable.Reverse(T[])` overload that wins). The sample's todo list now uses `Enumerable.Reverse(items)`, and the
    library README warns about it.
  - `Microsoft.Extensions.Logging.Abstractions` 11.0 supports `net10.0` and later only, so `net9.0` takes 10.0.14.
- **Packages and CI:** `tools/packaging` checks `lib/<framework>/` and a dependency group for each framework (4 new
  test cases), and runs the smoke app on each. The generator goes into `analyzers/` from one framework only (each gave
  NU5118 otherwise). CI's library job and the package jobs install the .NET 9 and 10 runtimes (11 comes with the SDK),
  and the library tests' count is checked on each framework.
- **Dropping `net9.0` later:**
  - `TargetFrameworks` in the library, desktop, library tests and smoke app, and the smoke app's `net9.0` `LangVersion 14`;
  - the library's 10.0 `Microsoft.Extensions.Logging.Abstractions` reference;
  - (if `net10.0` ever goes) the framework the library packs its generator from (`_IsotopePackGenerator`);
  - `FRAMEWORKS` in `tools/packaging/lib/checks.mjs`;
  - in `ci.yml`, the library test count check (`-eq 3` and "each of 3 frameworks"), and the `9.0.x` runtime there and in
    `release.yml`;
  - CLAUDE.md's toolchain line, `docs/releasing.md`'s `lib/net9.0`, the `net9.0` notes in the READMEs (library,
    desktop, migration) and the migration guide, and the `.NET 9 | 10 | 11` badge at the top of the root README.

## MCP server, phase 1 (#60, 2026-11-25)

- `isotope-mcp` (package `Isotope.UI.Mcp`, a `net10.0` dotnet tool, ModelContextProtocol 2.4.0, stdio) reads the API by
  reflection over the library and desktop DLLs it ships with and their XML docs. Doc IDs computed from reflection equal
  Roslyn's for every public method, constructor and property of both assemblies (`ApiTests.Doc_ids_from_reflection_are_the_compilers`).
- C# 14 extension blocks: reflection shows the declared members on compiler-made `<G>$…` nested types, which carry the
  docs, and the implementations on the static class, whose XML doc is an `<inheritdoc cref>` to them.
- Referencing the desktop project brings Skia, HarfBuzz and ANGLE native libraries for every RID: the Debug output
  was 592 MB with them and 33 MB without (`du -sh`). The tool drops them (it never runs Avalonia); its package is
  11,938,998 bytes, 94 files (`pack.mjs`).
- The SDK's stdio client skips lines on stdout that aren't JSON-RPC: with every log sent to stdout, 1 of the stdio tests
  failed (a proof run). The pack smoke test's own client fails on such a line.
- **Not published yet:** `release.yml` leaves the tool package out (the developer decides; it would also need a
  third-party notices file for the Apache-2.0 MCP SDK it bundles).

## Spike E: wrappers generator (issue #8, 2026-11-23)

- **Upstream's generator ports to Avalonia** in descriptor-only mode, which upstream itself uses for 74 built-in elements. A patched copy (36 added and 33 removed lines, after the rename) generated descriptors for Button, TextBox and Slider from Avalonia 12.1.6 metadata.
- **Its WinUI coupling is small:** 52 code lines in 3,920, and 45 of them are inside string literals.
- **Coverage [J]:** 45 of upstream's 69 generated WinUI controls have an Avalonia counterpart. About 17 to 20 of those would be fully generated, and about 25 to 28 generated with a hand-written `Customize`.
- **The runtime it targets** (6 files, 3,522 lines) was ported in #12; see Spike F below.
- **Report and decisions:** `docs/spikes/E-wrappers-generator.md`.

## Sync follow-ups (issues #21, #22, 2026-11-24)

- **Class components have the platform hooks** (a partial-component rule).
- **Upstream's `ColorScheme`, `GridSize` and `GridSizeExtensions` are compiled,** and our copies are gone. The first Roslyn
  rules in `transforms.json` remove the WinUI-only `ColorSchemeContext`.
- **9 more upstream tests run** (614).
- **The generator wraps a reference member on the ClearValue channel with `Optional.Of`,** so Border's `BorderBrush` is
  generated.
- **`GridSize` now behaves as upstream's:** an Auto value is checked only when Avalonia converts it, and an infinite size in
  `Parse` throws ArgumentOutOfRangeException. Kept for parity; the grid keeps its tracks if it throws.
- **Tests:** 881, 13 of them new, all proven to fail.

## Spike I: pooling and keyed moves (issue #14, 2026-11-24)

- **No control pooling.**
  - Creating 4,000 controls takes 4.0 to 4.9 ms.
  - A 1,000-row re-key in a headless window takes 249 to 273 ms through the engine, nearly all of it Avalonia's attach,
    styling, templates and layout.
  - Upstream's 32-per-type pool saves nothing. Only an unbounded pool helps (about 17% on a re-key, 50% on a mount,
    from reused templates).
  - #14 is closed without a port.
- **Keyed moves use `Controls.Move`** (#23, `Seam/MovingPanelChildCollection.cs`).
  - Upstream's RemoveAt + Insert detached every moved row and lost focus: a reverse of 1,000 rows took 136 to 137 ms in
    a headless window (measured before #23).
  - With `Controls.Move` it takes 6.7 to 7.1 ms, nothing is detached, and focus is kept (3 invocations of
    `spikes/I-pooling/Measure`).
  - A guard test fails when a sync changes upstream's `PanelChildCollection`, since our copy is invisible to `tools/sync`.
  - Report: `docs/spikes/I-pooling-and-moves.md`.

## More controls (issue #19, 2026-11-24)

- **14 more controls** with records, generated descriptors, factories and headless tests: CheckBox (plus three-state),
  ToggleSwitch, RadioButton, ComboBox, ListBox, ProgressBar (`Progress`, `ProgressIndeterminate`), Image, Border,
  ScrollViewer, Expander, Grid, WrapPanel, DatePicker, TimePicker.
- **ComboBox and ListBox are the first items controls that run;** the items-host fix needed no generator change.
- **Tests:** 45 new, all proven to fail; 856 library tests in all after merging #20.
- **Avalonia differences found:**
  - one event payload per control (a ComboBox lost its selection callback);
  - DatePicker's year bounds are set in its constructor;
  - Expander's events arrive late, so its controlled entry listens to `IsExpanded` instead.
- **Follow-ups:** vendoring upstream's `GridSize`, and a generator fix for interface-typed members (#22).

## Weekly sync job and the first real sync (issue #5, 2026-11-24)

- **The job:** `.github/workflows/upstream-sync.yml` runs weekly (Monday 05:17 UTC), and on `workflow_dispatch` with a
  `dry_run` input. A push touching the workflow or `tools/sync/**` gets a dry run.
  - **Runner:** GitHub-hosted. The `vars.SYNC_RUNNER` option was removed in #36 (public repo: no self-hosted runners).
    CI's `vars.LINUX_RUNNER` fallback was removed in #52 too: every job is GitHub-hosted.
  - **When upstream changed:** it pushes `sync/<old>-<new>` with the regenerated files, starts CI on it, and opens an issue
    with the report (upstream references are put in code spans, so nobody upstream is pinged). Duplicate ranges are skipped.
  - **The glue:** `tools/sync/ci/upstream-sync.mjs`, with 63 tests (#36).
- **The first sync that changed vendored files** (`14172dce` → `1f078436`): 7 upstream commits, 5 vendored files changed, no
  transform broke.
  - The library build broke on one new tier 3 type (2 errors), fixed with a placeholder.
  - 3 tier 3 PRs were read; none needs porting.
  - Spike A moved 567 → 569 and step 4 500 → 502, both because of that type.
  - About 4.5 minutes of agent time. It's a first data point for #5's cost question, not the developer's time.

## Avalonia type, factory and modifier names (issue #46, 2026-11-24)

- **Types, factories and modifiers take Avalonia's names** where Reactor's differ (#27 answer 1a). Callbacks keep `On` (1b).
  - Applied in `tools/naming/renames.json`: 7 types (`TabControlElement`, `TabItemData`, `NumericUpDownElement`,
    `AutoCompleteBoxElement`, `ProgressBarElement`, `StackPanelElement`, `MenuElement`), 5 factories (`TabControl`,
    `TabItem`, `NumericUpDown`, `AutoCompleteBox`, `ProgressBar`) and 3 modifiers (`HorizontalAlignment`,
    `VerticalAlignment`, `ContextFlyout`).
  - Kept with a reason: `VStack` and `HStack` (the decision's exception). Two proposed entries were kept rather than
    applied, because Avalonia's name would give another Reactor name a different meaning:
    - `MenuBarItemData`: Avalonia's `MenuItem` covers five Reactor item records, and `MenuItem(...)` builds another one.
    - `MenuFlyoutContentElement`: `MenuFlyoutElement` is Reactor's record for `MenuFlyout(target, items)`.
  - Also kept: the rest of the menu factories (`MenuBar`, `Menu`, `MenuItems`…), `ThreeState*`, `ProgressIndeterminate`
    and the flex family. That is 5 type and 14 factory entries.
- **Clashes:** the new factories hide Avalonia's types of the same name in expressions where the factories are imported
  (`TabControl.SelectedIndexProperty` is CS0119), as `Button` and `Grid` already did. A type position still names
  Avalonia's control. The modifiers don't clash, because extension methods aren't found by simple names. A test compiles
  both cases.
- **Migration:** a Reactor factory call that names only a type in the migrated project is now handled as a factory call.
  Reactor's `Progress(0.5)` with `using System;` names `System.Progress<T>`.
- **Measured** with `node tools/migration/measure-samples.mjs --out <empty temp folder> --samples <copy of upstream's
  samples>` (36 projects, 358 files, upstream 561c5573). Main (f3c3ea5) and the branch, after the fixes:

  | | main | #46 |
  |---|---|---|
  | Files that build | 107 | 107 |
  | Compile errors | 3,001 | 3,001 |
  | Projects that build | 2 | 2 |
  | Renames fixed (ISOMIG009) | 169 | 206 |
  | Migration diagnostics left | 1,169 | 1,172 |

  - The renamed names compiled before too, under Reactor's names, so the build counts don't move. The migration now
    rewrites 37 more names to Avalonia's.
  - The +3 left are `ItemsView` calls that name a type, now reported as a control not ported (ISOMIG012).
- **Tests:** `RenameTableTests` checks that every record is named after its control and every factory after its record's
  control, unless kept, and that applied modifier renames are properties of their control. With a clash test and 2
  migration tests, that is 6 new tests, all proven to fail.
- **Sync cost:** one transform rule, `test-stack-panel-element`, for upstream's `ChildReconcilerTests`.

## Packaging (issue #52, 2026-11-24)

- **Three packages:** `Isotope.UI.Avalonia` (the library, with the wrappers generator bundled as an analyzer, as
  upstream's package bundles its own), `Isotope.UI.Avalonia.Desktop` (depends on the library at the same version) and
  `Isotope.UI.Migration` (analyzer only). Each carries its README, our LICENSE, and upstream's LICENSE and
  ThirdPartyNoticeText. Authors is "The Isotope.UI.Avalonia authors".
- **Build:** `src/Directory.Build.props`/`.targets`; versions from git tags by MinVer (prefix `v`); SourceLink from the
  SDK; deterministic (8 of 8 DLLs, PDBs and XML docs byte-identical between two checkouts at different paths, by
  sha256). A plain `dotnet pack` fails on purpose, so no local path reaches a package.
- **Checks:** `tools/packaging/pack.mjs` packs and checks layout, metadata, dependencies, SourceLink, personal data and
  local paths (PDB document names decoded, all under `/_/`), then builds and runs `tests/Isotope.UI.PackageSmoke`
  against the packed packages only (a headless counter, a consumer `[GenerateReactorDescriptor]` element that only
  compiles if the bundled generator ran, the desktop default builder headless, and the migration's ISOMIG001). CI's
  `packages` job runs it on Ubuntu (61 s) and Windows (99 s).
- **Release:** `release.yml` runs only on a pushed `v*` tag; `pack` (read-only) refuses a tag that isn't `v<semver>`, isn't
  on `main` or doesn't match MinVer's version; `publish` (`id-token: write` only, environment `nuget`) uses NuGet trusted
  publishing with plain `curl`, since only `actions/*` are allowed: no API key secret. Not run yet; the setup is the
  developer's (`docs/releasing.md`).
- **Sizes:** library 567,254 bytes (symbols 138,792), desktop 10,847, migration 56,797.
- **Learned:** NuGet restores a dependency's analyzers even with `exclude="Analyzers"`; PDB document names are stored in
  parts and need decoding before a path search.
- **Also:** CI's last runner variable (`vars.LINUX_RUNNER`) was removed; every job is GitHub-hosted.

## Named text styles (issue #44, 2026-11-24)

- **Upstream's two families, with upstream's names** (kept: Avalonia has no counterparts; a new `kept` status in
  `tools/naming/renames.json`):
  - `Heading` (28, Bold, heading level 1), `SubHeading` (20, SemiBold, level 2) and `Caption` (12) set the text
    block's members, as upstream's `Dsl.cs` does; the level is Avalonia's `AutomationProperties.HeadingLevel`.
  - `Title`, `Subtitle`, `Body`, `BodyStrong`, `BodyLarge`, `TitleLarge` and `Display` are
    `TextBlock(text).ApplyStyle(key)` with WinUI's style key, as upstream's are. `Card(child)` comes from the same file.
- **WinUI's keyed Style is Avalonia's keyed ControlTheme.** `ApplyStyle(key)`, on text blocks only, binds the text
  block's `Theme` to the key's resource; a theme in the resources the control sees wins and is followed without a
  re-render. Otherwise Isotope's theme for that WinUI style applies, with WinUI's values from its `generic.xaml`
  (Windows App SDK 1.8). Avalonia.Themes.Fluent 12.1.6 defines none of these keys (measured headless).
  - Avalonia's styles outrank a control theme, so an app `Style` for every `TextBlock` that sets `FontSize` wins over
    the ramp (a test pins it; the guide says so).
- **Measured on upstream's samples:** ISOMIG012 lost 442 diagnostics (Caption 221, SubHeading 149, Heading 45, …). With
  #41–#44 and #49 together, after the migration's fixes: 107 of 358 files build (51 before the fixes) and 3,001 compile
  errors are left (13,699 before) — see `docs/guide/migrating-from-reactor.md`.
- **Tests:** 27 new library test cases and 1 migration test, each proven to fail. Guide: `docs/guide/text-styles.md`.

## Layout modifiers (issue #49, 2026-11-24)

- **Upstream's layout modifiers, with Avalonia's value types:** `Padding` (4 overloads), `WithBorder`, `BorderBrush`,
  `BorderThickness`, `CornerRadius`, `MinWidth`/`MinHeight`/`MaxWidth`/`MaxHeight`, `Center`,
  `HorizontalContentAlignment`/`VerticalContentAlignment`, `IsVisible`, and the `Spacing` and `FlexPadding` sugar.
  Upstream's names are already Avalonia's.
  - They are written where Avalonia has the property: a templated control, a `Border`, a `TextBlock` (padding only),
    and content alignment where the control declares it.
  - On a `BorderElement`, its own members and the modifiers of the same name are written as one value, the member's
    first.
- **A padded panel:** Avalonia 12's `StackPanel` and `Grid` have no `Padding`, `BorderBrush`, `BorderThickness` or
  `CornerRadius`, while WinUI's have all four.
  - A stack, grid or wrap panel with padding, a border width or rounded corners is mounted inside a `Border`
    (`PanelChrome`), which is how Avalonia pads a panel. The border holds the element's margin, size, alignment,
    background and theme tokens; the panel keeps its own members and children.
  - When that need comes or goes between renders, the panel is mounted again and components inside lose their state.
  - A flex panel ignores them, as upstream's (`FlexPadding` is Yoga's padding).
- **Not done:** the BiDi `MarginInlineStart` family. (Upstream's `HorizontalAlignment`/`VerticalAlignment` aliases of
  `HAlign`/`VAlign` are the modifiers' names since #46.)
- **Measured on upstream's samples** (`tools/migration/measure-samples.mjs`, 561c5573; before is main at e4e290f, after is
  this branch; both from fresh clones):

  | | Before | After |
  |---|---|---|
  | Compile errors | 3,727 | 3,442 |
  | Migration diagnostics | 1,885 | 1,630 |
  | ISOMIG013 (members and modifiers Isotope lacks) | 681 | 426 |
  | Files that build | 74 | 82 |
  | Projects that build | 2 | 2 |

  The ISOMIG013 groups now largest are `FullDescription` (39), `ApplyStyle` (27), `Resources` (14) and `SubtleButton` (14).
- **Tests:** 35 new, each proven to fail.

## Theme tokens (issue #41, 2026-11-24)

- **Upstream's `Theme` is brush tokens only:** `ThemeRef` and `Theme`'s 36 tokens, `Theme.Ref(key)` and
  `NotifyResourcesChanged()`. It has no spacing, corner-radius or type-ramp tokens.
  - The corner radii are `ThemeResource.CornerRadius("ControlCornerRadius")` (57 uses in the samples).
  - The type ramp is the named-style factories (#44).
- **Tier 2 for `Theme.cs`:** `ThemeRef` is `partial`, and its WinUI resolution is dropped (7 Roslyn `drop-member` rules, 2
  text rules). The tokens and the resolution cache compile as upstream's. `ThemeResourceListeners.cs` (tier 1) is
  compiled, and upstream's `ChildDiffHints` theme-bindings test runs again.
- **Tier 3 for the resolution, the bindings and `ThemeResource`.** Avalonia's Fluent theme defines none of the 36 keys
  (Avalonia.Themes.Fluent 12.1.6). So a key resolves from the resources the control sees, else from WinUI's Fluent values:
  light, dark, Windows' high-contrast colours when the platform asks for high contrast, and accent tokens from the Fluent
  theme's `SystemAccentColor` shades.
  - `Element.ThemeBindings` binds at style priority, so a brush the element sets wins.
  - A bound token follows the theme variant, resource changes and the contrast preference without a re-render.
  - `Theme.NotifyResourcesChanged()` renders each host's whole tree once, past memoization.
  - The built-in colours are WinUI's Fluent values from memory, not checked against WinUI's source; app resources win.
- **Measured on upstream's samples** (`tools/migration/measure-samples.mjs`, 561c5573, after the fixes; before is main at
  00692f0, before #42 merged):

  | | Before #41 | After #41 |
  |---|---|---|
  | Compile errors | 5,544 | 4,202 |
  | Files that build | 62 of 358 | 64 of 358 |
  | Projects that build | 2 of 36 | 2 of 36 |
  | Migration diagnostics left | 2,948 | 2,624 |
  | ISOMIG002 | 249 | 199 (no `Theme`) |
  | ISOMIG013 | 1,466 | 1,192 |

  CS0103 `Theme` (830) and `ThemeResource` (47) are gone. Chains that now bind show what follows them, e.g. 61 CS1955
  `BorderElement.CornerRadius`.
- **Tests:** 26 new, all proven to fail. Guide: `docs/guide/theme-tokens.md`.

## Text styling (issue #42, 2026-11-24)

- **Upstream's text members and modifiers, with Avalonia's names and types** (#31):
  - TextBlockElement has `FontSize`, `FontWeight` (upstream's `Weight`, renamed in `renames.json`), `FontStyle`,
    `FontFamily`, `TextWrapping`, `TextAlignment`, `TextTrimming`, `LineHeight` and `MaxLines`. Upstream's modifiers
    set them (`.Bold()`, `.SemiBold()`, `.FontSize(20)`, `.TextWrapping()`…).
  - Element-wide modifiers: `Foreground` (a colour string or an `IBrush`), `FontSize`, `FontWeight` and `FontFamily`,
    written on a TextBlock or a TemplatedControl; they do nothing on a panel, as upstream's.
- **Unlike upstream's:**
  - On a text block, a member and the modifier of the same name are written as one value, member first.
  - The element-wide font modifiers set the member when the element is a text block, so the last call wins.
  - `MaxLines` is `int?`, so a text block that doesn't set it leaves a style's value alone.
- **Not done:** `IsTextSelectionEnabled` (Avalonia's TextBlock has no selection; `SelectableTextBlock` is another
  control), `CharacterSpacing` and `TextDecorations` (shape changes; unused in the samples), `Foreground(ThemeRef)` (#41).
- **Measured on upstream's samples** (`tools/migration/measure-samples.mjs`: 36 projects, 358 files, upstream 561c5573;
  before is main at 00692f0, after is this branch; both after the migration's fixes):

  | | Before | After |
  |---|---|---|
  | Compile errors | 5,544 | 4,988 |
  | Migration diagnostics | 2,948 | 2,227 |
  | ISOMIG013 (members and modifiers Isotope lacks) | 1,466 | 745 |
  | Files that build | 62 | 62 |
  | Projects that build | 2 | 2 |

  - Every text diagnostic is gone except `IsTextSelectionEnabled` (3 → 6: more code is now analysed).
  - The ISOMIG013 group next by count is layout: `Padding` (144 across Stack, TextBlock and Flex), `WithBorder` (82),
    `Center` (50).
- **Tests:** 24 new, each proven to fail.

## Upstream sync hardening (issue #36, 2026-11-24)

- **Upstream's code runs only in a read-only job.** `upstream-sync.yml` has four jobs:
  - `plan` (contents and issues: read) reads upstream main with `git ls-remote` and decides what to do;
  - `prepare` (contents: read) syncs to that commit and uploads a git bundle and its metadata;
  - `publish` (holds the write grants; real runs only; runs no upstream code and no dotnet) checks the bundle, then pushes,
    dispatches ci and opens the issue;
  - `publish-dry-run` (read-only) runs the same check on dry runs.
- **The check:**
  - one commit on the checkout's HEAD, by the Actions bot, with the sync's message;
  - only `src/Upstream/`, `UPSTREAM.lock` (exactly as tools/sync writes it) and the range's report change, all as regular
    files;
  - fsck on the fetch, and no `.git`, `.` or `..` path parts;
  - no personal data in the report.

  ci's `--check` on the branch checks the vendored bytes themselves.
- **The glue:** 63 tests (was 22); 41 deliberate breaks each turned their tests red. A full dry run on a probe branch:
  plan 18 s, prepare 47 s, publish-dry-run 11 s.

## Next controls by migration count (issue #43, 2026-11-24)

- **What landed** (the top of ISOMIG012 without the text styles, #44), with Avalonia's names for what is new (the
  developer's naming decision of 2026-11-24, recorded `applied` in `tools/naming/renames.json`):
  - Reactor's `ScrollView` is Avalonia's `ScrollViewer`. The migration writes `(ScrollViewer(x) with {
    HorizontalScrollBarVisibility = Disabled })`, which keeps WinUI ScrollView's layout (content as wide as the view), from
    a new `with` field on a factory entry. `ScrollViewElement` is `ScrollViewerElement`; its `ContentOrientation` is
    left for a hand fix (ISOMIG007, with a note).
  - `TreeView` as Avalonia's TreeView. A node is `TreeViewItemData` (Reactor's `TreeViewNodeData`) with `Header`,
    `Items` and `IsExpanded`, built by `TreeViewItem(...)` (Reactor's `TreeNode`).
    - Nodes keep their items by header, so the user's expansions survive sorts, inserts and removals. Upstream
      rebuilds the tree on any change.
    - `OnItemInvoked` fires on a tap, or on an unmodified Enter or Space. `OnExpanding` fires on the user's
      expansions only.
  - `Viewbox`, as Avalonia's.
  - Upstream's `When`, `If`, `Expr` and `ForEach` helpers, and `Accelerator(key, modifiers)` for the existing
    `KeyboardAcceleratorData`.
- **Measured** with `node tools/migration/measure-samples.mjs --out <empty temp folder>` (upstream's 36 samples, 358
  files, upstream 561c5573). Columns are after the fixes, on main before this branch and on the branch:

  | | main | #43 |
  |---|---|---|
  | Files that build | 62 | 63 |
  | Compile errors | 5,544 | 5,394 |
  | Projects that build | 2 | 2 |
  | Migration diagnostics left | 2,948 | 2,724 |
  | ISOMIG012 (controls not ported) | 877 | 645 |

  - ISOMIG012 lost 232 diagnostics: ScrollView 139, When 31, Accelerator 22, TreeNode 20, Viewbox 9, TreeView 4,
    Expr 4 and ForEach 3.
  - Some code that compiles further now shows errors that were hidden (`TextBlockElement` members +30, `Theme` +19).
  - No file that built before the fixes fails after them, and no `dotnet format` run failed.
- **Next by count** (not in this issue): the rich text family (`Run` 39, `Paragraph` 14, `RichTextBlock` 9,
  `InlineUI` 8), icons (`Icon` 14, `FontIcon` 10), `ListView` with element items (12), and the typed
  `TreeView<T>`.
- **Measured** (headless, Avalonia 12.1.6):
  - Enter on a TreeViewItem with children expands it.
  - A TreeViewItem's `Expanded` routes Tunnel and Bubble, raised inside the `IsExpanded` write.
  - The migration fix must not add `using Avalonia.Controls.Primitives`. It makes Reactor's `Popup` and
    `UniformGrid` name Avalonia types, which hid 4 ISOMIG012 diagnostics.
- **Tests:** 16 library tests and 3 migration tests, all proven to fail.

## Migration tool (issue #33, 2026-11-24)

- **An analyzer with 16 rules (ISOMIG001–016) and code fixes,** run with `dotnet format analyzers` after the project file
  is switched to Isotope (`docs/guide/migrating-from-reactor.md`).
  - It reads `tools/naming/renames.json` (#31): entries marked `proposed` stay off until the table marks them `applied`.
  - It has two tables of its own, `winui-types.json` (71 types) and `reactor-controls.json` (103 factories Isotope lacks).
- **Measured on upstream's samples** (`tools/migration/measure-samples.mjs`: 36 projects, 358 files, upstream 561c5573;
  fixes applied until nothing changed):

  | | Before | After |
  |---|---|---|
  | Files that build | 51 | 62 |
  | Compile errors | 13,699 | 5,544 |
  | Projects that build | 1 | 2 |

- **The issue's "done when" is not met:** what is left is mostly Isotope API that doesn't exist yet, not migration work.
  Of the 2,948 migration diagnostics left:
  - 1,466 are members and modifiers (`Foreground` 375, `FontSize` 157);
  - 877 are controls not ported (`Caption` 221, `ScrollView` 139);
  - 249 are Reactor namespaces (Charting 159, `Theme` 50).

  The largest group of compile errors left is 830 uses of Reactor's `Theme` tokens.
- **Tests:** 38, all proven to fail; CI runs them in the library job.

## Avalonia member names (issue #31, 2026-11-24)

- **The public API takes Avalonia's member names** (#27 answer 1; Spike H option A). A record member is Avalonia-named
  when it is a property or event of its control, `On{Event}` (`OnClick`) or `On{Property}Changed`
  (`OnSelectedIndexChanged`). These are the names the generator already maps, so no `[WrapAlias]` is left.
- **The rename table is data:** `tools/naming/renames.json`, in the format given in `tools/naming/README.md`.
  - 36 records with their controls, and 47 member entries: 25 renames, 18 shape changes and 4 kept.
  - 32 factory parameter renames.
  - Proposed, not applied: 9 type, 5 factory and 3 modifier renames, waiting on #27's follow-up.
- **Shape changes:**
  - The button family's `Label`/`ContentElement` become one `object? Content`, as Avalonia's.
  - Expander's `Header`/`HeaderContent` become one `object? Header`.
  - CheckBox and ToggleButton have one `bool? IsChecked` and one `Action<bool?>` callback; the two-state factories
    still take an `Action<bool>`.
  - Grid's `Definition` becomes `ColumnDefinitions` + `RowDefinitions`.
- **Kept, with no Avalonia counterpart:** AutoSuggestBox's `OnQuerySubmitted` and `OnSuggestionChosen`, and a menu item's
  `KeyboardAccelerators` and `Description`.
- **Migrating our own code with the table:** the first build after the renames had 62 compile errors in the tests and
  the sample. A script that looks each error's name up in the table fixed 50; the 12 Grid ones were fixed by hand.
- **Sync cost:**
  - Two transform rules: `gen-manual-content-slot` and `test-textblock-text` (3 vendored test files move to tier 2).
  - A tier 3 port maps names through the table (`docs/sync/README.md`, and a line in each sync report's tier 3 section).
- **Tests:** 8 new, all proven to fail. `RenameTableTests` checks every record against its control, the rule and the
  table.

## Controls batch 2 leftovers (issue #29, 2026-11-24)

- **What landed:**
  - AutoSuggestBox, as Avalonia's `AutoCompleteBox`;
  - element tooltips (`.WithToolTip(element)`);
  - upstream's `Command` on the four buttons and on menu items, as Avalonia's `ICommand`;
  - menu item shortcuts and descriptions.
- **Measured** (headless probe, Avalonia 12.1.6):
  - a `Text` write raises `TextChanged` inside the write in a window, and none outside one;
  - showing a box with text raises one;
  - suggestions set after a keystroke don't open the list until `PopulateComplete()`.
- **Tests:** 47 new, all proven to fail.
- **Not done:** menu icons, access keys, the `MenuFlyout(target, items)` decorator.

## Component errors outside every boundary (issue #28, 2026-11-24)

- **In-slot fallback, as upstream's:** when a component's render or effects throw outside every boundary, that component's
  slot shows a fallback, and the rest of the tree keeps its state. Each later render retries it.
  - The fallback is the handler's element (guarded), or the exception text, or a neutral text.
- **A failed pass rolls back:** what a failing root pass mounted but never attached is torn down, and the cleanups of
  components whose mount failed run once.
- **Isolated control teardown:** a control's unmount hook that throws during the host's or a boundary's teardown is
  reported once, and the rest still runs.
- **Cost:** none measured. Spike G's 1,000-row mount, 15 runs each, alternating: median 47.26 ms on main and 45.83 ms on
  the branch.
- **Tests:** 16 new, all proven to fail.

## More controls, batch 2 (issue #26, 2026-11-24)

- **Element content** for the button family (our tier 3 `WithContent`): `Button(element, onClick)` and Expander's
  `.HeaderContent(...)`. A component inside keeps its state.
- **ToggleButton, RepeatButton, HyperlinkButton.**
- **Navigation:** TabView as Avalonia's TabControl (the vendored `TabItemsHost`, with a controlled `SelectedIndex`), and
  SplitView.
- **Menus:** `MenuBar`/`Menu`/`MenuItem` and toggle, radio and sub items; context menus via `.WithContextFlyout(...)` (`.ContextFlyout(...)` since #46).
- **Input and decoration:** the ToolTip modifier, NumberBox as NumericUpDown (upstream's `double` values, converted), and
  Separator.
- **Tests:** 49 new, all proven to fail.
- **Not done:** AutoSuggestBox, element tooltips, upstream's `MenuFlyout(target)` decorator, `Command` overloads, and menu
  icons and shortcuts.

## Error boundaries (issue #25, 2026-11-24)

- **`ErrorBoundary(child, fallback)`:** when a subtree throws (in a render, an effect, a mount or an update), the boundary
  shows `fallback(ex)` in its place, and the rest of the tree keeps its controls and state.
  - The nearest boundary catches, and a fallback that throws goes to the next boundary out.
  - Outside every boundary, a failing component is replaced in its own slot, as upstream's, and the host's handler is
    told with `IsHostLevel` false; other errors (the root's render, a control's mount) replace the host's content (#16, #28).
  - Every re-render with a new boundary element retries the child; a new key remounts it.
- **Differences from upstream** (guide, "What differs from Reactor"):
  - a retry mounts the child afresh;
  - a fallback shown again keeps its state;
  - an unchanged boundary element doesn't retry;
  - a cleanup that throws while the old child is unmounted is logged;
  - out-of-memory and stack-overflow exceptions pass through.
- **Tests:** 28 new, all proven to fail. Upstream's `ErrorBoundaryTests.cs` is vendored and 8 of its 9 tests run.
- **Cost:** about +7 ms per 1,000 rows on mount, each row in its own boundary.
- **Guide:** `docs/guide/error-boundaries.md`.

## First automated weekly sync (issue #24, 2026-11-24)

- **The `upstream-sync` job's first real run** (`1f078436` → `561c5573`, 11 upstream commits) worked as designed: it pushed
  `sync/1f078436-561c5573`, started CI on it and opened #24 with the report.
- **3 vendored files changed,** no transform rule broke, and Yoga stayed at 780.
- **9 new upstream paths,** all classified by the tier map.
- **The compiler caught one break:** upstream's `ChildReconciler` now passes a new `childIndex:` argument to our seam's
  `Reconciler.UpdateChildTracked` (4 errors). The fix was to mirror the parameter in our seam (unused: it serves staggered
  animations, which Avalonia doesn't have yet).
- **Tier 3 PRs** (compositor implicit transitions, transforms on the composition visual, assembly names): none needs porting
  yet.
- **Coordinator time:** about 5 minutes from reading the issue to a green branch (session timestamps).

## Roslyn transforms (issue #4, 2026-11-24)

- **Decision: Roslyn complements the text-based drops; it doesn't replace them.** All 88 text drops convert to Roslyn drops
  with byte-identical output, and both forms survive the same 93 upstream commits. Roslyn regeneration is slower
  (1.39–1.51 s against 0.61–0.67 s).
- **Spike A step 4 (31 Roslyn rules):** edit lines fall from 89 to 53 (18 files to 15), and errors from 567 to 500. The
  same changes written as text rules give the same numbers. The 53 lines left need the seam or tier 3, not a better engine.
- **What does pay is `syntaxCheck`:** every C# file a rule changes must still parse. 15 of the 51 changed tier 2 files are
  compiled by no project, so this is their only check. It adds about 1.25 s to `--check`.
- **Element records stay hand-written:** the three Roslyn operations can't project upstream's 166 records.
- Details: `docs/spikes/A-engine-compile.md`, "Update: Roslyn transforms".

## Platform hooks (issue #20, 2026-11-24)

- **12 hooks on Avalonia, with Reactor's names,** in our partial `RenderContext`:
  - theme: `UseColorScheme`, `UseIsDarkTheme`, `UseHighContrast`;
  - window: `UseWindow`, `UseWindowSize`, `UseBreakpoint`, `UseWindowState`, `UseIsActive`, `UseWindowPosition`, `UseDpi`,
    `UseClosingGuard`;
  - displays: `UseDisplays`.
- **Behaviour:** each reads its value during the render, re-renders only on a real change, unsubscribes on unmount, and
  follows a host moved to another window. Guide: `docs/guide/platform-hooks.md`.
- **Tests:** 52 new, all proven to fail; 811 in all.
- **Not built:**
  - `UseReducedMotion` and `UseHighContrastScheme`: Avalonia 12 exposes neither.
  - `UseIntl`: upstream's `IntlAccessor` isn't vendored.
  - Aspect ratio, covered, drag-move: no matching Avalonia API.
  - Tray, pickers and the back button: later.
- **Differences from upstream:** the theme hooks read the host's own theme (a window's theme counts), and `UseWindow` takes
  hook slots so it can follow the host.

## App host (issue #16, 2026-11-23)

- **`ReactorHostControl`** (`Isotope.UI.Hosting`) renders a root component into any Avalonia layout, coalescing re-renders
  per dispatcher pass and surfacing render errors. `ReactorApp.Run(AppBuilder, …)` runs one window. Isotope.UI.Avalonia.Desktop adds upstream's `Run<TRoot>(title, width, height)` and `Run(title, render, …)` over a default builder (#32).
- **Sample app:** `samples/Isotope.UI.Samples` (a page per area, #16 and #30, chosen from a list in an inline split view beside it, #96; every page stays mounted
  and only the selected one is shown, so each keeps its state; the window is 860 wide, since beside the list the Icons page
  wants 727 with ubuntu-latest's default font and 641 on Windows, measured headless, and the Lists page's first line
  wraps; `SampleAppTests` drive each page headless; the real-window checklist is in its README); CI builds it. Every line of the
  checklist passed in a real window on Windows (#34, 2026-11-24; the Rich text and Icons pages and the window's lines (then tabs) on
  2026-11-26 at `cf10271`, #73 and #92: a button inside text loses focus after each press, as measured headless; the
  single-colour bitmap icon's edges aren't smooth, #98). The window and menu lines were rewritten for the list; they and the Lists
  page passed in a real window on Windows on 2026-11-26 at `512633f` (#100). #117's two lines (#115: Publish's accent
  look, the Icons shapes row) came later and haven't been run on Windows. On Linux, all 54 lines passed in a real
  window on 2026-11-28 at `0a65016` (#61: Fedora 44, Wayland (XWayland), KDE Plasma 6.8.2), #117's included; macOS
  hasn't been run in a real window.
- **Tests:** 756 (16 new, all proven to fail). A flaky test, caused by an unobserved task exception after a dispatcher
  error, was found and fixed.

## Spike G: the vertical slice (issue #2, 2026-11-23)

- **The premise works on Avalonia.** `UseState`, `UseReducer` (both forms), `UseEffect`, `UseMemo`, `UseCallback`, `UseRef`
  and `UseContext` behave as upstream's engine defines them (14 tests).
  - One difference from React: upstream runs a parent's effects before its child mounts. The tests pin upstream's order.
- **605 of upstream's engine tests run against the library:** 40 vendored test files; 35 unchanged (548 tests), 5 through
  rules (57 tests, 8 tier 3 tests dropped).
- **Controls and layout:**
  - The controlled TextBox is tested (2 tests).
  - The keyed list keeps each row's controls, state and typed text through insert, remove, reorder and reverse (5 tests).
  - FlexPanel is library code over the vendored Yoga (21 tests).
- **Examples:** a counter and a todo app, driven by headless input and rendered to `docs/spikes/img/G-counter.png` and
  `G-todo.png`.
- **Total:** 711 tests; the 45 new ones were all proven to fail when broken.
- **Timings** (1,000 keyed rows, headless, medians over 3 runs): mount 37.5–40.2 ms; same-key re-render 1.2–1.6 ms;
  reverse 47.6–78.0 ms; one row's state change 0.34–0.45 ms.
- **Leaks:**
  - Avalonia 12 binds `Dispatcher.UIThread` to the first thread that reads it (fixed in the seam).
  - Avalonia clamps `DesiredSize`, so FlexPanel's CSS minimum size is lost (#15).
  - A keyed move detaches the control; Avalonia's `Controls.Move` doesn't, and is about 20 times faster (#14, Spike I; #23).
- **Next:** an app host (#16). Report: `docs/spikes/G-vertical-slice.md`.

## Decisions after Spike F (2026-11-23)

1. **`ISOTOPEGEN001`** (a record member with no Avalonia counterpart) **is a build error.** A silent drop is what it exists
   to catch.
2. **Control pooling is ported later,** and only if a measurement shows it pays (#14).
3. **Controlled values keep upstream's rule:** a TextBox element equal to the last render's is skipped, so a rejected edit
   stays in the box until the element changes; when it changes for any reason, the controlled value is written back if
   the box has drifted from it (upstream spec 047 §8). #2 pins both halves.
4. **Element factories (#17):** `Component(render)` stays as an Isotope addition (upstream only has `RenderEachTime`), and
   the guide says so. Factory names are **explicit**: `TextBlock`, not `Text`, because `Text` could mean many things. Shorthand names may be
   added later as an option (#13).
5. **Also kept as recommended:** TextBox's first-write suppression token, recording the element on every mounted
   control, and the generator project's `netstandard2.0` target (Roslyn requires it).

## Spike F: descriptor runtime and generated controls (issue #12, 2026-11-23)

- **The runtime compiles on Avalonia through transform rules only.** Upstream's 6 descriptor-runtime files (3,522 lines) are
  all tier 2: 13 member drops, 633 lines blanked and 18 rewritten. None is tier 3.
  - 7 files they depend on are vendored too (1,354 lines).
  - Two are rewritten for Avalonia in 67 lines (`ReactorBindingT.cs`, `ControlEventPayloads.cs`).
  - The reconciler gains 17 members under upstream's names.
- **Declaration errors** before the port: 75 at step 0, 72 at step 1 (`spikes/F-descriptors/run-spike.mjs`).
- **The generator is vendored:** 15 files, 4,411 lines. Our 20 `gen-*` rules (36 lines added, 41 removed, in 3 files) sit on
  top of the rename.
- **Button, TextBlock, StackPanel, TextBox and Slider now mount through generated descriptors:** 219 generated lines in 5
  files, against 35 hand-written `Customize` lines.
- **Tests:** the seam's 48 tests pass unchanged, plus 14 new: TextBox echo suppression, Slider pairing and bounds, records,
  and the generator diagnostic `ISOTOPEGEN001` for a member with no Avalonia counterpart. 62 in all.
- **Avalonia difference:** `TextBox` raises `TextChanged` after a write, even outside a window. The first controlled write
  therefore carries a suppression token too.
- **Report:** `docs/spikes/F-descriptor-runtime.md`.

## Decisions after the seam (2026-11-23)

1. **Namespaces are `Isotope.UI.*`.** One transform rule renames upstream's `Microsoft.UI.Reactor.*`, so the package ID and the
   namespaces match. `Avalonia.UI.Isotope` was considered but rejected, because the package ID can't start with `Avalonia.`.
2. **`RenderContext` is made `partial` by a rule**, for our implementation of the tier 3 hooks.
3. **Text-based member drops stay** until #4.
4. **Merged branches are deleted from the remote**; only `main` remains.
5. **Control layer (from Spike E):**
   - Descriptors are **generated** by a vendored copy of upstream's wrappers generator, and our changes to it are carried as **transform rules**.
   - Element records are **hand-written** for now; projecting them from upstream's `Element.cs` is decided with #4.
   - Records that mirror upstream's use **Reactor's member names** (mapped with `[WrapAlias]`), and Avalonia-only controls use Avalonia's. Avalonia's names everywhere, with a migration tool from Reactor, may come later (#13). *Superseded 2026-11-24 (#27 answer 1, #31): Avalonia's member names.*

## Seam (issue #1, 2026-11-23)

- **Upstream's `ChildReconciler.cs`, `Internal/KeyedListDiff.cs` and `RenderContext.cs` compile against our Avalonia
  seam with transforms only:**
  - Spike A's edit lines for them went from 12 + 5 + 0 to **0 + 0 + 0**.
  - `KeyedListDiff` needs no rule.
  - `ChildReconciler` needs one rule (two `using` lines).
  - `RenderContext` needs 37 member drops: 889 lines of tier 3 hooks, while the hooks core is untouched.
- **Tests:** 48 headless tests of the seam and the hooks core (render, state, effects, context, memo, keyed reorder, the
  render-loop guard, off-thread re-renders) and 12 tests of the rewrite tool. All 60 were proven to fail with their
  behaviour broken.
- **Library on vendored upstream (#11, 2026-11-23):**
  - `tools/sync` is the only transform engine. `transforms.json` has 78 rules: the library's 74 (7 find/replace, 67 member
    drops), the WinUIEx notice, `partial-render-context`, `event-provider-isotope` and `namespace-isotope`.
  - 167 files are vendored (116 tier 1, 51 tier 2). The library compiles 65 of them (16,062 lines): 64 transformed, 140
    lines rewritten, 1,023 blanked (`node tools/measure-transforms.mjs src/Isotope.UI.Avalonia/UpstreamFiles.props`).
  - It builds and passes its 48 tests without `upstream/`. Spike A stays at 567 and Yoga at 780.

## Tracking

Open work is tracked in GitHub Issues (since 2026-11-23): #1 seam types (done 2026-11-23), #2 vertical slice, #3 `tools/sync` (done 2026-11-23: 155 files vendored, first sync to `14172dce`), #4 Roslyn transforms, #5 first real sync, #6 CI, #7 PR process (hands-on), #8 wrappers-generator research, #9 FlexPanel ambient-mode divergence, #10 personal-data check in `tools/sync` (done 2026-11-23).

## Not done

- The engine half of Spike D (see above).
- No real merge conflicts were measured: nothing has been synced yet. Spike B used a proximity proxy.
- The wrappers generator is unexamined.

## Token use

| Work | Tokens |
|---|---|
| Spike B agent | 164k |
| Spike C agent | 204k |
| Spike A review | about 80k |
| Spike D reviews | pass 1 about 79k, pass 2 about 71k |
| SDK-switch review | about 54k |
| FINDINGS review | about 67k |
| This session's own work | not measured |

## Sources

- https://github.com/microsoft/microsoft-ui-reactor (clone at `upstream/`)
- https://platform.uno/blog/uno-platform-7-0/ and https://platform.uno/docs/articles/features/using-reactor.html
- https://github.com/unoplatform/Uno.microsoft-ui-reactor
- https://infoq.com/news/2026/11/uno-platform-6-7-targets
- https://docs.avaloniaui.net/docs/avalonia12-breaking-changes, https://avaloniaui.net/blog/avalonia-12, https://avaloniaui.net/blog/release-12-1
