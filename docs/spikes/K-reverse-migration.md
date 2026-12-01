# Spike K: a reverse migration, Isotope to Reactor

Issue #163. Research only: nothing is built into the product. Measured 2026-12-01 by an agent (Opus) on Linux, at main
`4a1cdce` (after #174), upstream `93ecabb7` (UPSTREAM.lock), Avalonia 12.1.6. Measured numbers say how they were
measured; judgements are marked [J]; estimates are marked as estimates.

**How it was measured.** A throwaway program (not committed; Roslyn 5.12 and the library by project reference) read:

- `tools/naming/renames.json`, `src/Isotope.UI.Migration/Tables/winui-types.json` and `reactor-modifiers.json` (#173);
- upstream's `src/Reactor` and `src/Reactor.Wrappers.Abstractions` by syntax: its public type names, `Factories`
  methods and element records' members (positional parameters and public properties);
- Isotope's public API by reflection over `Isotope.UI.Avalonia` (net10.0): `Factories` methods, extension methods on
  `Element`, and the element and data records' own public properties;
- for name counts, the identifiers in Isotope's own code (syntax only, matched by name);
- for the round trip, upstream's samples before and after the forward migration, token by token (section 1).

## Answer

**Recommendation: not now; if it is ever wanted, build the name-only half first, as a direction of the same tables
with its own small rule set, and say in its output what it leaves.** [J] Reasons, measured below:

- **Names reverse well.** Of the 147 applied renames in `renames.json` (38 types, 15 factories, 14 modifiers, 32
  members, 48 parameters), 133 map back to one Reactor name with nothing else to undo; 14 don't (many-to-one names,
  the forward tool's `with` and default arguments, and 4 input modifiers whose handler changed). Of the Isotope
  factories, modifiers and types that Isotope's own code uses (its sample app, tests and devtools test app), 95% by
  count are Reactor's names too or reverse one-to-one.
- **Values and Isotope's own API don't.** 30 record members changed shape (merged, split, retyped), 9 members and 9
  modifiers were removed (nothing to reverse to), and Isotope adds 7 factories, 8 modifiers, 12 types and 17 record
  members Reactor lacks. Each is a hand fix the other way.
- **It can't be checked here.** Reactor's apps target `net10.0-windows10.0.22621.0` with `UseWinUI`: a reverse output
  only builds on Windows with the Windows App SDK. The forward tool is measured on Linux in CI (`samples` job); a
  reverse one would need a Windows job, or would ship unmeasured.
- **Nobody needs it yet.** No user or issue asks for it; the forward tool still changes every few days (below), and a
  second direction doubles each change.

## 1. A round trip of upstream's samples

**Not measured yet:** the forward run of upstream's samples (`measure-samples.mjs --out`) that this section diffs against the originals was still running when this was written.

### Isotope's own code, by name

Identifiers (syntax only) that are one of Isotope's factory, modifier or type names, classed as in section 2: a factory
or modifier counted where it is called. Record members (initializers, `with`) aren't counted.

| | Files | Uses | Reactor's name too | Renamed, one-to-one | Ambiguous | Isotope's own | `using Avalonia.*` |
|---|---|---|---|---|---|---|---|
| `samples/Isotope.UI.Samples` | 14 | 483 | 433 | 22 | 13 | 15 | 24 |
| `tests/Isotope.UI.Avalonia.Tests` | 89 | 5,242 | 4,602 | 395 | 121 | 124 | 397 |
| `tests/Isotope.UI.Devtools.TestApp` | 1 | 49 | 45 | 2 | 2 | 0 | 0 |

- By kind (all three): factories 2,990 uses (2,686 Reactor's, 188 renamed, 71 ambiguous, 45 Isotope's own); modifiers
  978 (873, 17, 49, 39); types 1,806 (1,521, 214, 16, 55).
- The commonest that need a hand fix: `ListBox` (53 calls: Reactor's `ListView` or its own `ListBox`),
  `AccentButtonLook` (30), `WithModifiers` (22), `Bold` (19), `ContentDialogButton`/`ContentDialogResult` (18),
  `OnDoubleTapped` (10), `ProgressBar` (10), `Underline` (10), `Strikethrough` (8), `MountAllItems` (5).
- Every file that uses Avalonia's types has a `using Avalonia.*` (421 directives in all): each is a value a reverse
  tool maps to WinUI's or leaves for a hand fix.

## 2. What of the forward tool can run in reverse

**The tables (data):**

| Table | Reverses | Measured |
|---|---|---|
| `renames.json` types | mostly | 61 entries: 21 kept (no change), 38 renames, 2 removed (`BackdropKind`, `GridDefinition`). 34 renames are one-to-one; 2 Isotope names come from 4 Reactor names: `ProgressBarElement` ← `ProgressElement`, `ProgressRingElement`; `ListBoxElement` ← `ListViewElement`, `TemplatedListViewElement`. |
| `renames.json` factories | mostly | 50 entries: 35 kept, 15 renames: 11 one-to-one; `ProgressBar` ← `Progress`, `ProgressRing(value)`; `ProgressIndeterminate` ← `ProgressRing()`; `ScrollViewer` ← `ScrollView` plus a `with { ... }` the forward tool writes (a reverse must recognise the pattern to drop it). |
| `renames.json` modifiers | partly | 31 entries: 8 kept, 14 renames, 9 removed. 8 renames are one-to-one; `IsVisible` ← `IsActive`, `Active` (the forward tool also writes their default argument); 4 are `shape: true` input modifiers (`OnLongPress` → `OnHolding`, `OnCharacterReceived` → `OnTextInput`, `OnPointerCanceled` → `OnPointerCaptureLost`, `OnDoubleTap` → `OnDoubleTapped`), whose handlers differ: a hand fix either way. |
| `renames.json` members | partly | 101 entries: 32 renames (all one-to-one within their record), 28 kept, 30 shape changes (12 retyped in place, 2 split into several members, 16 merged or renamed with another shape: `Label` and `ContentElement` are one `Content`, `CheckedState` and `IsChecked` one `bool? IsChecked`, `IsBold` is `FontWeight`), 9 removed, 2 isotope-only. |
| `renames.json` parameters | yes | 49 entries: 48 renames, none sharing a target; 1 removed. |
| `winui-types.json` | mostly | 108 WinUI types, 82 with an Avalonia type, onto 75 Avalonia types. 6 Avalonia types come from several WinUI types (`Control` ← `UIElement`, `FrameworkElement`; `TappedEventArgs` ← the tapped, double-tapped and right-tapped args; `SelectionMode` ← the TreeView and ListView modes; `ScrollBarVisibility`, `Color`, `FontWeight` ← two each). Of its 90 member maps, 37 have no Avalonia member, and 2 Avalonia members take two WinUI names (`Key.LeftCtrl` ← `Control`, `LeftControl`; `Key.LeftAlt` ← `Menu`, `LeftMenu`). |
| `winui-symbols.json` | nearly | 197 symbols onto 195 glyphs: 2 glyphs are 2 symbols each, so `FontIcon("\u...")` names one symbol back for all but 4. |
| `reactor-controls.json` | no | Reactor's 61 factories Isotope lacks: nothing to reverse. A reverse tool needs the opposite list (Isotope's own API, section 3). |

- **Isotope's own API** (reflection over the library, compared by name with upstream's source):

  | | Names | Same as Reactor's | Renamed, one-to-one | Ambiguous | Isotope's own |
  |---|---|---|---|---|---|
  | Factories | 93 | 72 | 10 | 4 | 7: `Bold`, `Italic`, `Underline`, `Span`, `LineBreak`, `Separator`, `WrapPanel` |
  | Modifiers | 102 | 81 | 5 | 8 | 8: `Italic`, `Underline`, `Strikethrough`, `LetterSpacing`, `BaselineAlignment`, `SelectionForegroundBrush`, `MountAllItems`, `WithModifiers` |
  | Types | 264 | 223 | 26 | 3 | 12: `AccentButtonLook`, `BoldElement`, `ItalicElement`, `UnderlineElement`, `SpanElement`, `SeparatorElement`, `WrapPanelElement`, `ContentDialogButton`, `ContentDialogResult`, `ItemsList`, `PanelChildren`, `WindowId` |
  | Record members (of records Reactor has) | 290 | 216 | 30 | 0 | 25, of which 8 are false (below) |

  - "Ambiguous": an Isotope name that two Reactor names became, or that is a rename target and a Reactor name too.
    Most of the latter are harmless the other way [J]: Reactor also has `HorizontalAlignment`, `VerticalAlignment`,
    `Header` and `HelpText`, so leaving them is right. The ones that need context: `ListBox` (Reactor's `ListView`, or
    its own `ListBox`), `ProgressBar` (`Progress`, or `ProgressRing(value)`), `ScrollViewer` (Reactor's `ScrollView`
    only with the forward tool's `with`), `IsVisible` (`IsActive` only on a ring), and the 4 shape-changed input
    modifiers.
  - Record members with no Reactor member: `CommandBarElement.OnIsOpenChanged`, `BorderElement.Padding`,
    `TextBlockElement.Inlines`, `InlineElement.Background` and `BaselineAlignment`, `NumericUpDownElement.FormatString`
    and `ShowButtonSpinner`, `AutoCompleteBoxElement.FilterMode`, `ListBoxElement.ItemsSource`, `LazyVStackElement` and
    `LazyHStackElement`'s `ItemsSource` and `ItemTemplate`, `TabControlElement.TabStripPlacement`,
    `SplitViewElement.PanePlacement`, `SelectableTextBlockElement.Inlines` and `SelectionForegroundBrush`. The 8 more the
    scan found on `RectangleElement` and `EllipseElement` (`Fill`, `Stroke`, `StrokeThickness`, `RadiusX`, `RadiusY`)
    are false: Reactor generates those records' members (`[GenerateReactorWrapper]`), which a syntax scan can't see.
- **Values** (reflection over the API's record properties and factory and modifier parameters): 81 distinct Avalonia
  types, 164 uses. 34 have one WinUI type in the table and reverse by it; 5 have several (`FontWeight`, `Control`,
  `TappedEventArgs`, `SelectionMode`, `ScrollBarVisibility`); 42 aren't in the table. Of those 42, 33 are controls and
  their enums, almost all the parameter of a `.Set(c => ...)` overload, most with a WinUI control of the same name
  [J]; the rest are event args Isotope added by #172 (`PointerPressedEventArgs`, `PointerReleasedEventArgs`,
  `PointerWheelEventArgs`, `PointerCaptureLostEventArgs`, which are all WinUI's `PointerRoutedEventArgs`) and text
  values (`FontStretch`, `TextDecorationCollection`, `BaselineAlignment`). The commonest, `IBrush` (21 uses),
  `FontFamily` (8) and `Thickness` (5), reverse by name; the value code inside a `.Set` lambda (Avalonia's own
  properties) doesn't, as WinUI's members differ there.
- **The analyzer** (`MigrationAnalyzer.cs`, 1,447 lines): direction-specific [J]. Every rule starts from a name that
  doesn't bind (Reactor's, in a project that references Isotope) and finds it in a table. Reverse code is the opposite
  case: it compiles, every symbol binds, and a rule would start from the bound symbol and look its Isotope name up
  backwards. That is simpler and more exact per rule, but none of the rules' code carries over; only the helpers
  (chain walking, usings, `Report`) do.
- **The code fix** (`MigrationCodeFix.cs`, 155 lines): carries over whole. It applies a diagnostic's replacement text,
  usings and line removals, whatever the direction.
- **The measurement** (`tools/migration/measure-samples.mjs` and `MigrationReport`): the worker pool, the fixer runs
  and the per-file counting carry over; the project-file step (Reactor's `csproj` instead of Isotope's) and the build
  don't, since a Reactor project builds only on Windows (above).

## 3. One tool or two, and keeping both directions in step

- **Same tables, separate rules** [J]. The tables are the shared part, and they are already written both ways for
  names. A direction switch inside one analyzer would put two rule sets that share no logic behind one `if`; a second
  analyzer (`Isotope.UI.Migration.Reverse`, its own diagnostic IDs) reading the same embedded tables keeps each
  readable and lets each ship or not.
- **What changes when the API grows** (measured from git, 2026-11-24 to 2026-12-01): `renames.json` changed in 29
  commits in 8 days; `src/Isotope.UI.Migration` in 28 commits (21 of them in its tables); `MigrationAnalyzer.cs` gained
  1,556 lines and lost 109. The forward tool has 118 tests.
- **Cost of a second direction** (estimates):
  - Each new rename entry: nothing for a plain one-to-one rename; a reverse test per many-to-one, shape or `with`
    entry (about 1 in 3 of the entries added since #31, by the counts above).
  - Each new Isotope-only API (`OnIsOpenChanged`, `MountAllItems`): a reverse "no Reactor counterpart" entry, which
    the forward tables don't hold today; `renames.json`'s `isotope-only` kind (2 entries) covers record members only.
  - Each forward rule that rewrites syntax (ScrollView's `with`, ProgressRing's arguments, the typed handlers of #174,
    the FontIcon glyphs of #150/#158): a reverse rule that recognises the pattern, about as large as the forward one.
  - Measuring it: a Windows CI job building upstream's samples after a round trip, where the forward job runs on
    Ubuntu in about 16 minutes.
  - Overall: about a third more work on each migration change, and a first build of the name-only half of a few days
    [estimate].

## 4. Recommendation

**Not now.** [J] Keep `renames.json` reversible as it is (it costs nothing: no entry breaks it on purpose), and add a
test that fails when a new entry makes an Isotope name ambiguous without saying so, if a reverse direction is ever
planned. If it is wanted later, build the **name-only half**: a separate analyzer over the same tables that renames
types, factories, modifiers, members and parameters back where one Reactor name answers, and reports everything else
(many-to-one names, shape changes, removed names, Isotope's own API, Avalonia values) for a hand fix, as the forward
tool reports what Isotope lacks. Value mappings come second, and only with a Windows job that builds the result.
