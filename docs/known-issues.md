# Known issues

What the alpha doesn't do yet, and where it behaves in a way you might not expect. An item with an issue number is
tracked there. This list is brought up to date before each release ([releasing](releasing.md)); what each release
adds is in [`CHANGELOG.md`](../CHANGELOG.md).

## Not checked yet

- **macOS** hasn't been run, in a real window or in CI (#62). CI runs the tests headless on Linux and Windows.
- **Window hooks** in a real window: dragging, the aspect ratio while resizing, covered, a second window (#270).
- **Drag and drop** from a drag source in a real window, on each system (#209).
- **Rich text:** whether a slider dragged inside text that changes survives the re-layout (#99).

## Not in the alpha

- ItemsRepeater (Avalonia's is a separate package, not added; GridView mounts every item, no virtualized grid) (#229).
- Reduced motion and the high contrast scheme's name on macOS and Linux: no platform service reads them yet, so
  `UseReducedMotion()` is `false` there and `UseHighContrastScheme()` gives a stand-in name (#231). An app can register
  its own (`IsotopePlatformServices.AccessibilityPreferences`).
- Reactor's `.WithFlyout(...)` modifier (#250).
- Async data: Reactor's `Pending` element, and `ResourceOptions.RefetchOnWindowFocus`, which Isotope's host doesn't
  trigger yet (#286).
- Forms and validation: Reactor's engine is there (`ValidationContext`, the rules, validators, masks and input
  formatters, #319), but the reconciler doesn't run it yet (#320):
  - `FormField`, `ValidationVisualizer` (and `.ShowErrors()`) and `ValidationRule` have no control yet: mounting one
    throws `NotSupportedException`;
  - `.Validate(...)` and `.Immediate()` only record what they're given;
  - `UseValidationContext()` doesn't share its context with child components (give it to them with
    `.Provide(ValidationContexts.Current, ctx)`), and a context's `Changed` is raised at once, during a render, rather
    than after it.
  `FormField(FieldDescriptor, …)` waits for the PropertyGrid.
- Localization (`UseIntl`, `LocaleProvider`); PropertyGrid; masked text; the tray icon.
- Animation beyond opacity, scale, rotation and translation: layout animation, springs, enter and exit transitions and
  interaction states.
- Window options as a `WindowSpec`: `UseOpenWindow` takes the title and size as parameters.
- An analyzer for a hook's missing dependencies (Reactor's `REACTOR_HOOKS_007`): list them by hand.
- Devtools over a real window: the devtools run the app headless (#154).
- The migration analyzer (`Isotope.UI.Migration`) and the MCP server (`Isotope.UI.Mcp`) aren't published; they build
  from the repository.
- A package icon.

## The public API

- Until 1.0, any release may change the API. `api/` lists it, and a change to it shows in the release's diff.
- `Isotope.UI.Core.V1Protocol` and `Isotope.UI.Core.V1Protocol.Descriptor` are public: the descriptors the generator
  writes into a control library ([Writing controls](guide/writing-controls.md)) use them. An app doesn't need them.
- `Isotope.UI.Core.Internal` (`IItemViewSource`, `IKeyedItemSource`) is public as Reactor ships it, and will most
  likely become internal in a later release: don't build on it.

## Behaves differently

Components:

- A different render function in the same slot (`page == 0 ? Component(Settings) : Component(Tasks)`, or the same with
  `Memo`) mounts afresh with its own state, as in React. Reactor keeps the first function's hooks and throws
  `HookOrderException`; keying each one was its workaround, and still works (#282). A lambda is one component
  whatever it calls, so `Component(ctx => pages[page](ctx))` still needs a key per page, and so do
  `Component(a.Render)` and `Component(b.Render)`, one method on two objects.
- Under hot reload (`dotnet watch`), an edit that changes what an inline lambda captures makes it another function:
  that component mounts afresh and loses its state.

Keyboard shortcuts:

- While the focus is in a windowed popup, the page's shortcuts don't run (WinUI runs them).
- Two shortcuts on one key run in the order they appeared, not the one nearest the focus. A `CommandHost`'s shortcut
  goes before the focused button's own shortcut on the same key.
- A flyout's content isn't inside the `CommandHost` that opened it, so the host's shortcuts don't reach it.
- In a `ContentDialog`, a key that types a character in the focused text box can still run a shortcut on that key, and
  a window `KeyBinding` on a dialog shortcut's key runs before the dialog's focused text box.
- An app's own `KeyDown` handler on the window, added before the first shortcut appears, runs before the shortcuts.
- A command bar's overflow buttons have no shortcut while the overflow is closed.

Animation:

- A transform transition with no transform value still takes over the control's `RenderTransform`: a button's
  pressed shrink is gone while it is set.
- A theme changed while a control stays attached isn't read again for its transitions.
- A `.Set(...)` that writes `Transitions` on every render replaces Isotope's opacity transition, so an opacity change
  doesn't animate on that control: set them once in `.OnMount(...)`.

Windows:

- `UseWindowDragMove` starts a drag from a pointer press only. `UseWindowAspectRatio` corrects the client area after
  each resize, not during the drag. `UseIsCovered` means minimized or hidden, not covered by another window.
- The window hooks need a desktop lifetime: elsewhere `UseOpenWindow` returns null.

Tabs, as Reactor's:

- Tabs match by position, keys or not. Reordering them keeps the selected index, which then shows the tab moved there.
  A moved tab's state doesn't follow it: keyed content is remounted, and unkeyed content of the same type keeps its
  state at its position, under the tab now there. Closing the selected tab, or one before it, keeps the selected index
  too, so the tab after it is shown, with no report; when the selected tab was the last, the tab now at its index, or
  the last, is selected and reported (#280).

Controls, where Avalonia's defaults are kept:

- `PasswordBox(...)` has no reveal button unless the Fluent theme's `revealPasswordButton` class is added.
- A pips pager shows its previous and next buttons; a date picker doesn't highlight today; the calendars take
  `DateTime`, not `DateTimeOffset`.
- A text box clears its selection when it loses the focus; `.Set(tb => tb.ClearSelectionOnLostFocus = false)` keeps it.
- `UseFocusTrap` doesn't move the focus in, restore it or handle Escape, as Reactor's doesn't.

Errors:

- When an app handles `Dispatcher.UnhandledException` and a posted job throws, Avalonia later raises
  `TaskScheduler.UnobservedTaskException` for the same exception.
