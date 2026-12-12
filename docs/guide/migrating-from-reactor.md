# Migrating from Reactor

Isotope keeps Reactor's model and hooks, and takes Avalonia's names where Reactor's differ, so a Reactor app moves over
mostly mechanically. The
migration tool (`src/Isotope.UI.Migration`, #33) is a Roslyn analyzer with code fixes. It renames what has a
counterpart, and reports what has none, saying what to use instead.

What it changes:

- `Microsoft.UI.Reactor.*` namespaces become `Isotope.UI.*`, where Isotope has the namespace or type.
- Reactor's types that name Reactor take Isotope's prefix (#161): `ReactorApp` is `IsotopeApp` (so
  `ReactorApp.Run<App>(...)` is `IsotopeApp.Run<App>(...)`), `ReactorHostControl` is `IsotopeHostControl`, and
  `ReactorWindow`, `ReactorDiagnostics`, `ReactorBinding`, `ReactorHostKind`, `ReactorHostInfo`, `ReactorSourceMap`,
  `ReactorSourceTransparentAttribute` and `ReactorStaticInfoBuilder` take `Isotope` in place of `Reactor` too. Their
  members keep Reactor's names. Isotope doesn't compile the source map's types yet (#155). The keyed interface and
  the wrappers generator's attributes take Isotope's prefix too (#167): `IReactorKeyed` is `IIsotopeKeyed`, and
  `[GenerateReactorDescriptor(...)]` and `[GenerateReactorWrapper(...)]` are `[GenerateIsotopeDescriptor(...)]` and
  `[GenerateIsotopeWrapper(...)]`.
  - Isotope's windows are Avalonia's `Window` (#224): `IsotopeApp.PrimaryWindow`, `IsotopeApp.Windows`,
    `IsotopeApp.OpenWindow`, `IsotopeApp.FindWindow`, `UseOpenWindow` and `UseWindow()` return one, and nothing creates an `IsotopeWindow`. So Reactor's
    `PrimaryWindow.NativeWindow` and `PrimaryWindow.Host.Window` are the window itself, and a window's `Closed`,
    `Activate()` and `Close()` are Avalonia's. The tool doesn't rewrite these; the compiler reports what is left.
    `IsotopeHostControl.Reconciler` is there, as `configure: host => ...(host.Reconciler)` needs, but takes no
    registrations (Reactor's `RegisterType`): a control is registered by its descriptor
    ([Writing controls](writing-controls.md)).
  - The generator's diagnostic IDs change prefix and keep their number: `REACTORGEN009` is `ISOTOPEGEN009`.
    The tool doesn't rewrite IDs: change them by hand where you suppress or configure one
    (`#pragma warning`, `[SuppressMessage]`, `NoWarn`, `.editorconfig`).
- WinUI usings become the Avalonia namespaces the file needs.
- WinUI types become Avalonia's: `Thickness`, `HorizontalAlignment`, `Colors`, `FontWeights` (Avalonia's
  `FontWeight`), `VirtualKey` (`Key`, with `Number1` as `D1`; `Shift`, `Control` and `Menu`, which mean either side,
  are reported, since Avalonia's `Key` has only the left and right keys (`LeftShift`/`RightShift`, `LeftCtrl`/
  `RightCtrl`, `LeftAlt`/`RightAlt`): for the key pressed test both, and for whether it is held read `e.KeyModifiers`)…
  - The table is `src/Isotope.UI.Migration/Tables/winui-types.json`.
  - A WinUI member used on the Avalonia type it became is renamed too, where Avalonia has it under another name: in a
    handler, `e.OriginalSource` is `e.Source` and `e.Pointer.PointerDeviceType` is `e.Pointer.Type` (#174).
  - A handler's parameter typed with WinUI's event args takes the args of the modifier or event it is given to:
    `.OnPointerPressed((object s, PointerRoutedEventArgs e) => ...)` gets `PointerPressedEventArgs`, and
    `b.PointerWheelChanged += (object s, PointerRoutedEventArgs e) => ...` gets `PointerWheelEventArgs`. Where nothing
    says which (a method's parameter), it is the table's `PointerEventArgs`.
- Element members and factory parameters take Avalonia's names: `Value` is `Text`, `label:` is `content:`.
  - The table is `tools/naming/renames.json`.
- Factories, element types and modifiers take Avalonia's names: `TabView(Tab(...))` is `TabControl(TabItem(...))`,
  `NumberBox` is `NumericUpDown`, `StackElement` is `StackPanelElement`, `.HAlign(...)` is `.HorizontalAlignment(...)`,
  `.FullDescription(...)` is `.HelpText(...)` (Avalonia has no full description; an element that sets both keeps the last).
  - The same table; it applies the entries marked `applied`, and leaves the `kept` ones (`VStack`, `HStack`, `MenuBar`)
    alone.
- Reactor's `icon: WindowIcon.FromPath(path)` becomes Isotope's icon factory.
- Reactor's `ScrollView(x)` becomes `(ScrollViewer(x) with { HorizontalScrollBarVisibility = ... Disabled })`. That is a
  ScrollViewer whose content is as wide as the view, as WinUI's ScrollView is. Its `ContentOrientation` is left for you
  to set as scroll bar visibilities. WinUI's `ScrollMode` and `ScrollingScrollMode` become Isotope's `ScrollMode`, whose
  `Disabled` turns that axis's scrolling off as a `Disabled` scroll bar does (#223).
- A Reactor slider's value moves in whole steps of 1 by default; Isotope's moves freely, as Avalonia's does, unless it
  has a `.StepFrequency(...)`: add `.StepFrequency(1)` where the whole numbers matter. The migration doesn't add it.
- Reactor's `ProgressRing()` becomes `ProgressIndeterminate()`, and `ProgressRing(value)` becomes `ProgressBar(value)`:
  Avalonia's core has no ring. Its `.IsActive(b)` becomes `.IsVisible(b)`. The bar keeps the size the ring had, usually
  small and square, so give it a width; a hidden bar takes no space, where an inactive ring kept its place.
  A ring with both `.IsVisible(show)` and `.IsActive(active)` is left for you: WinUI drew it only when both were true,
  so write `.IsVisible(show && active)`.
- Reactor's `AppBarButton`, `AppBarToggleButton` and `AppBarSeparator` become `CommandBarButton`,
  `CommandBarToggleButton` and `CommandBarSeparator`, after Avalonia's controls, and their records and their base
  (`AppBarItemBase`) follow; an item's `IconElement` becomes `Icon`. `CommandBar` keeps its name.
- An item's icon given as a WinUI symbol name, `icon: "Add"`, becomes `icon: FontIcon("\uE710")`, the glyph WinUI draws
  for that symbol, in WinUI's own icon fonts (#150). It looks the same on Windows; on other systems the app brings a font
  with those glyphs, as with every `FontIcon`. Isotope's icon is icon data, and Isotope ships no symbol set: the names
  are in the migration's own table (`src/Isotope.UI.Migration/Tables/winui-symbols.json`, from Microsoft's documentation
  of WinUI's `Symbol`). Only a string literal naming a known symbol is rewritten; any other value (a variable, an unknown
  name) is reported for a hand fix, `PathIcon(...)` or `FontIcon(...)`.
- Reactor's `StandardCommand` keeps its name and members (#193); its shortcuts take the platform's command modifier
  (Cmd on macOS) and its icons are `FontIcon` glyphs (see the guide's commands).
- Reactor's `CommandBarFlyout` keeps its name and members (#149). WinUI's `CommandBarFlyout` type, in a `.Set(...)`, becomes
  Avalonia's `Flyout`, whose `Content` is the flyout's `CommandBar`.

What it reports, with no fix:

- WinUI-only controls (`TitleBar`, `NavigationView`, `InfoBar`…), with an alternative.
- A null check on a pointer point or its properties (ISOMIG019): classes in WinUI, structs in Avalonia, so the check is
  a compile error (or, for `== null`, always false); the point is always there, so the check can go (#218).
- Reactor controls Isotope doesn't have yet (`src/Isotope.UI.Migration/Tables/reactor-controls.json`).
- Reactor's hooks and types Isotope doesn't have (#191, #194): an unbound `ctx.UseSystemBackButton()`, or `UseIntl()`
  in a class component (ISOMIG013), and an unbound `SymbolIconData` or `InfoBarElement` (ISOMIG018), each with what to use
  instead where there is something. A name Isotope (or Avalonia) has a type of only misses a using, which the compiler
  says. The names come from upstream's source (`src/Isotope.UI.Migration/Tables/reactor-api.json`, written by
  `node tools/migration/reactor-api.mjs`; when an upstream sync changes them, the samples job's node tests fail until it
  is run again), and the notes are kept by hand: every hook Isotope lacks has one.
- Members and modifiers Isotope lacks. In a fluent chain, the links after the first missing modifier mostly don't
  bind either, so the compiler reports only that one; the analyzer goes on by name (#173), until a link binds again
  (then the bound rules take over) or may give another record. Each later link that is one of Reactor's
  modifiers for the element (`src/Isotope.UI.Migration/Tables/reactor-modifiers.json`, written from upstream's source by
  `node tools/migration/reactor-modifiers.mjs`; when an upstream sync changes upstream's modifiers, the samples job's
  node tests fail until it is run again) and that nothing in scope answers is reported too, and its message says
  it was found by name, not by binding. Any other name is left to the compiler, since it could be the app's own method;
  a renamed modifier is still renamed there.
- Shape changes the table can't apply mechanically (`GridElement.Definition`), and the input-event modifiers whose Isotope
  counterpart takes another handler (#172): `OnLongPress` is `.OnHolding`, `OnCharacterReceived` is `.OnTextInput`,
  `OnPointerCanceled` is `.OnPointerCaptureLost` and `OnDoubleTap` is `.OnDoubleTapped`, each with the table's note.
  Reactor's other input modifiers (`OnPointerPressed`, `OnTapped`, `OnRightTapped`, `OnKeyDown`, …) have Avalonia's event
  names already, so they stay; their handlers get Avalonia's event args, so a handler that reads a WinUI-only member of
  the args is a compile error to fix by hand. `OnPreviewKeyDown`, `OnPreviewKeyUp`, `OnPan`, `OnPinch` and `OnRotate`
  stay too (#180): they keep Reactor's names and shapes, with Avalonia's key args and Reactor's gesture types; `OnAccessKeyDisplayRequested` has no modifier,
  and is reported with what to use. Drag and drop (`OnDragStart`, `DraggableWhen`, `OnDrop`, `OnDragEnter`,
  `OnDragOver`, `OnDragLeave`, #188) stay too, with Reactor's `DragData`, `DragOperations` and `DragTargetArgs` (its
  `Modifiers` are Avalonia's `KeyModifiers`, and it has no `UIOverride`); `DragData` has typed payloads, text and custom
  formats, not yet URIs, HTML, RTF, files, bitmaps or async providers.
- WinUI startup (an `Application` with `OnLaunched`, `ReactorApp.OpenWindow`, `WindowSpec`).
- WinUI names Avalonia has no counterpart for, with what to use (#174): the keyboard's state
  (`InputKeyboardSource.GetKeyStateForCurrentThread(...)`, `CoreVirtualKeyStates`: read `e.KeyModifiers` in the
  handler), `LineStackingStrategy` (`LineHeight` alone), a control's `PointerCanceled` (`PointerCaptureLost`), the
  window backdrops (`MicaBackdrop`, and Reactor's `.Backdrop(BackdropKind...)`: the window's `TransparencyLevelHint`),
  and the members of WinUI's event args that Avalonia's lack (`e.KeyStatus`, `e.OriginalKey`, a tap's
  `e.PointerDeviceType`, a character's `e.Character`, a point's `PointerId`). `PointerPoint` is a struct in Avalonia, so
  a null check on one doesn't compile; the MCP's `map_reactor_name` says so, and the analyzer doesn't report it.

The analyzer binds to Isotope's types, so it runs in the project *after* its references are switched to Isotope.

## Behaviour that differs from Reactor

The migration rewrites names; these are differences in what an app does, which it can't rewrite.

- **A setter (`.Set(...)`) has the last word** (#304). Reactor runs an element's setters after its members and before its
  children and modifiers, so a modifier won on the mount and a setter after it; Isotope runs them after everything else
  it writes, on every render. A setter now wins over a modifier, a declared child (`Content`), a flyout wrapper's flyout
  and `.ContextFlyout(...)`. A setter that writes `Transitions` on every render replaces Isotope's opacity transition:
  write them once in `.OnMount(...)`. [What wins](what-wins.md#setters-set) lists every case.
- **A modifier wins over the record's own member of the same name** (#306). Reactor puts a border's `.Background(brush)`
  and `.BorderBrush(brush)` modifiers above the record's; Isotope lets the modifier win for each of a border's
  `Background`, `BorderBrush`, `BorderThickness`, `CornerRadius` and `Padding` (so `.WithBorder(token, thickness)`'s
  width wins over the border's own `BorderThickness`), a font icon's font and size, and the fonts of a text block, a
  selectable text block or an inline (and an inline's brushes) where a modifier is set as such. A theme token modifier
  (`.Background(Theme.X)`) still yields to the record's member, as in Reactor.
  [What wins](what-wins.md#brushes-borders-and-themes) lists every case.
- **A flyout wrapper's modifier yields to its target's** (#327). In `Flyout(TextBlock(t).Width(100), menu).Width(50)`
  Reactor shows the wrapper's 50, at mount and, since upstream's #1787, on every update; Isotope merges the wrapper's
  modifiers under the target's, so it shows 100, and 50 only while the target has no width of its own. Either way an
  update shows what a mount of the same render shows. Set the value on one of the two.
  [What wins](what-wins.md#wrappers-flyouts-around-an-element).
- **Forms** (#320). A form field's error border comes off when the error goes and the editor's own border comes back
  (Reactor clears both); a visualizer keeps its content's control across renders (Reactor's builds it again); the
  `InfoBar` visualizer is a card, as Avalonia has no InfoBar; and `.Immediate()` changes nothing, as Avalonia's
  `NumericUpDown` already reports each keystroke. `ValidationDisplay.UseDataValidationErrors` (Isotope's, #321) shows
  the messages through Avalonia's `DataValidationErrors` instead. [Forms and validation](forms-and-validation.md#what-differs-from-reactor).

## Steps

1. **The project file.**
   - Set the target framework to `net10.0` or `net11.0` (`net9.0` works too, with `<LangVersion>14</LangVersion>`).
   - Remove `UseWinUI`, `WindowsPackageType`, `Platforms`, `TargetPlatformMinVersion` and
     `SupportedOSPlatformVersion`, and the WinUI packages (`Microsoft.WindowsAppSDK`, `CommunityToolkit.WinUI.*`).
   - Remove `App.xaml` and any XAML pages.
   - Reference Isotope instead of Reactor: `src/Isotope.UI.Avalonia`, and `src/Isotope.UI.Avalonia.Desktop` for
     `IsotopeApp.Run<TRoot>(title, width, height)`. No packages are published yet, so these are project references.
   - Add the analyzer:

     ```xml
     <ProjectReference Include="path/to/src/Isotope.UI.Migration/Isotope.UI.Migration.csproj"
                       OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
     ```

2. **Apply the fixes.** Run this until it changes nothing:

   ```sh
   dotnet format analyzers MyApp.csproj --severity warn --diagnostics ISOMIG001 ISOMIG003 ISOMIG004 ISOMIG006 ISOMIG008 ISOMIG009 ISOMIG014 ISOMIG017
   ```

   It usually takes two runs. The member and parameter renames only bind once the namespaces are Isotope's.

3. **See what is left.** A build stops before analyzers while a file has an unresolved `using`, so the build shows
   compile errors only. To list the migration's diagnostics too, run:

   ```sh
   dotnet run --project tools/migration/MigrationReport -- MyApp.csproj
   ```

   An IDE shows them as you edit.

4. **Remove the analyzer** once the app builds.

## Rules

| ID | Fix | What |
|---|---|---|
| ISOMIG001 | yes | A Reactor namespace: `Isotope.UI.*` |
| ISOMIG002 | no | A Reactor namespace or type Isotope doesn't have (Charting, Docking, Advanced) |
| ISOMIG003 | yes | A WinUI using: removed, with the Avalonia namespaces the file's WinUI types need |
| ISOMIG004 | yes | A WinUI type or member with an Avalonia counterpart |
| ISOMIG005 | no | A WinUI type or member with no Avalonia counterpart, with what to use where there is one |
| ISOMIG006 | yes | An element member renamed (`renames.json`), or a shape change where the value fits the new member |
| ISOMIG007 | no | An element member whose shape changed, with the table's note |
| ISOMIG008 | yes | A factory parameter renamed (`renames.json`) |
| ISOMIG009 | yes | A type, factory or modifier renamed, when `renames.json` marks it applied |
| ISOMIG010 | no | A type, factory or modifier Isotope removed, with the table's note |
| ISOMIG011 | no | A WinUI-only control, with an alternative |
| ISOMIG012 | no | A Reactor control Isotope doesn't have yet |
| ISOMIG013 | no | A member or modifier Isotope doesn't have; past a missing modifier in a chain, each later one of Reactor's modifiers, found by name; a Reactor hook Isotope doesn't have (`ctx.UseSystemBackButton()`, or `UseIntl()` in a class component), with what to use instead |
| ISOMIG014 | yes | `icon: WindowIcon.FromPath(path)` is `icon: () => new Avalonia.Controls.WindowIcon(path)` |
| ISOMIG015 | no | WinUI startup, or a Reactor startup Isotope doesn't have (several windows, `WindowSpec`) |
| ISOMIG016 | no | A WinUI name the migration's table doesn't list: Avalonia may still have it |
| ISOMIG017 | yes | A WinUI symbol is the glyph WinUI draws: a command bar item's icon given as a symbol name, `icon: "Add"`, is `icon: FontIcon("\uE710")`, and one that is a glyph already, `icon: "\uE710"`, is `FontIcon("\uE710")`; so is Reactor's `SymbolIcon("Add")` or `SymbolIcon("\uE710")`, and `SymbolIcon(Symbol.Add)`, which Reactor's factory doesn't take, and the record form `new SymbolIconData("Add")`, where the code gives them as `IconData` (a member, an argument, a typed variable or return) |
| ISOMIG018 | no | A Reactor type Isotope doesn't have (`SymbolIconData`, `InfoBarElement`), with what to use instead where there is something |
| ISOMIG019 | no | A null check on a value that is a class in WinUI and a struct in Avalonia (`PointerPoint`, `PointerPointProperties`): `p is null`, `p == null`, `p?.`, `p ?? q`, or a conditional with a null branch (`fe is null ? null : e.GetCurrentPoint(fe)`). It never holds null, so the check can go |

## On upstream's samples

`node tools/migration/measure-samples.mjs --out <empty folder>` measures the migration on upstream's sample projects, at
the commit in `UPSTREAM.lock`.

- It copies each sample out of the upstream cache and writes an Isotope project file.
- It compiles every project first, with the project's source generators, as a build does.
- It runs the fixes until nothing changes, then compiles each project again. The fixes run in process: what
  `dotnet format analyzers` does with the command above, without starting it for each pass (#87).
  `--fixer dotnet-format` runs `dotnet format` itself instead. The gated counts are the same; dotnet format fixes the rules
  in an order that changes from run to run, so it can put added usings in another order and take another number of passes.
- A file counts as building when the compiler reports no error in it.
- It also prints the commonest diagnostics and errors left.

### The baseline

The counts below are `tools/migration/samples-baseline.json`. CI's `samples migration` job measures again on every push,
and fails when a count differs from it (#71):

- A count that got worse fails the job, and the job names it. Fix the change; if it is intended (a new control can
  bring diagnostics for the members Isotope lacks on it), update the baseline and say why in the PR.
- A count that got better fails the job too, so the same PR updates the baseline, and the next change is measured
  against the new counts.
- Moving `UPSTREAM.lock` changes the samples, so the same PR updates the baseline.
- A branch push whose changes since its merge base with `main` are all docs skips the measurement: every changed
  file is under `docs/` or is a `*.md` file anywhere, and nothing else. The job still runs and reports, and its tests,
  this page's table check among them, still run. `main`, a manual run, and any push the comparison can't be made for
  are always measured.

To update it, measure with `--write-baseline`:

```sh
node tools/migration/measure-samples.mjs --out <empty folder> --write-baseline
```

- It writes the baseline and this page's table, and fails even then, so an update is a deliberate commit: review the
  diff and commit both files.
- `--check` instead runs CI's comparison.
- `--summary <folder>/summary.json` instead of `--out <folder>` checks or writes from an earlier run, without measuring
  again.
- Per-message counts (each message names a member or type) and compile errors per ID aren't checked: they move whenever
  a rename or a control lands, often while the totals get better. The run still prints the commonest.

<!-- samples-baseline: generated from tools/migration/samples-baseline.json by measure-samples.mjs --write-baseline -->
| | Before the fixes | After |
|---|---|---|
| Files that build | 51 of 358 | 141 of 358 |
| Compile errors | 13,697 | 2,518 |
| Projects that build | 1 of 36 | 3 of 36 |
| Files that built before the fixes and not after | | 0 |
| Failed `dotnet format` runs | | 0 |

| Migration diagnostics left | Count |
|---|---|
| ISOMIG002 | 189 |
| ISOMIG005 | 107 |
| ISOMIG007 | 24 |
| ISOMIG010 | 90 |
| ISOMIG011 | 120 |
| ISOMIG012 | 13 |
| ISOMIG013 | 113 |
| ISOMIG015 | 13 |
| ISOMIG016 | 38 |
| ISOMIG018 | 110 |
| ISOMIG019 | 1 |
| All | 818 |
<!-- end samples-baseline -->

- The files that build before the fixes use no Reactor or WinUI names (the chat sample's model, for one).
- What is left is mostly what Isotope doesn't have yet: members and modifiers (ISOMIG013), controls (ISOMIG012), and
  upstream's other libraries, Charting most of all (ISOMIG002). Then come WinUI-only controls and types (ISOMIG011,
  ISOMIG005). The run prints the commonest names for each, and most compile errors left are the same names, unresolved.
- The samples' other upstream projects (Charting, Advanced, Devtools…) and their NuGet packages are dropped, and the
  script lists them.
