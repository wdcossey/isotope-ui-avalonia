# Changelog

The notable changes to the published packages, `Isotope.UI.Avalonia`, `Isotope.UI.Avalonia.Desktop` and
`Isotope.UI.Devtools`. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html): until 1.0, any release may change the API. What doesn't work
yet is in [the known issues](docs/known-issues.md).

## 0.1.0-alpha.1 (not released yet)

The first alpha: a usable core for new apps, written as C# function components with React-style hooks on Avalonia 12,
with no XAML, bindings or view models. The packages target `net9.0`, `net10.0` and `net11.0`.

### Added

- **Components:** function and class components, keyed lists (a reorder moves controls instead of rebuilding them) and
  error boundaries, on Reactor's engine (vendored unchanged or through deterministic transforms, so its semantics track
  upstream's). One difference: a function component is its render function, so another function in the same slot
  mounts afresh with its own state, where Reactor reused the first one's hooks and threw (#282). Modifiers are set on
  the element itself: Reactor's legacy `ModifiedElement` wrapper isn't there, as upstream has since removed it too (#300).
- **Hooks:** `UseState`, `UseReducer`, `UseEffect`, `UseMemo`, `UseCallback`, `UseRef` and `UseContext`; async data
  (`UseResource`, `UseMutation`, `UseInfiniteResource`, the `Pending(fallback, child)` placeholder, and a refetch when
  the window is activated, `RefetchOnWindowFocus`, behind `IsotopeFeatureFlags.FocusRevalidation`, #286); element refs
  and mount callbacks (`.Ref`, `UseElementRef`, `.OnMount`, `.OnUnmount`, `FocusManager.Focus`); focus by name and focus traps (`UseFocus`, `UseFocusTrap`); and cells
  of a long list built again only for the items that changed (`UseMemoCells`, `UseMemoCellsByKey`,
  `UseMemoCellsByIndex`).
- **Platform hooks**, with Reactor's names: theme and colour scheme, high contrast, displays and DPI, and windows
  (`UseOpenWindow`, `UseWindowDragMove`, `UseWindowAspectRatio`, `UseIsCovered`). Accessibility: `UseReducedMotion`
  and `UseHighContrastScheme`, read through a platform service (`IsotopePlatformServices.AccessibilityPreferences`;
  the desktop package registers Windows' own), and `UseAnnounce` for screen reader announcements (#231). Reactor's theme tokens (`Theme.*`)
  and named text styles, a subtree in another theme (`.RequestedThemeVariant(...)`) and per-control resource overrides
  (`.Resources(...)`).
- **59 controls**, with Avalonia's names: text, selectable and rich text, images and icons; shapes (rectangle, ellipse,
  line, path); buttons (toggle, repeat, hyperlink, drop-down and split buttons); check box, radio button, toggle switch;
  text box (with its selection, and as a password box), numeric up-down, auto-complete box, combo box, list box (and as a
  grid, `GridView`), a carousel (Reactor's FlipView), lazy
  stacks and a virtual list, slider, progress; date and time pickers, a calendar and a calendar date picker, a pips
  pager; tabs, menus, context menus, tooltips, flyouts (as wrappers, or `.AttachedFlyout(...)`, Reactor's `.WithFlyout`, #250) and popups; a dialog (`ContentDialog`); split view, refresh container, expander,
  border, scroll viewer, separator, tree view, viewbox; and stack, grid, uniform grid, wrap, canvas, relative and
  flexbox (`FlexPanel`, over Reactor's port of Yoga) layouts.
- **The escape hatch** (`.Set(c => ...)`) on every control element, with the last word: it runs after the element's
  members, children and modifiers on every render, so what it writes wins (#304; Reactor runs it before the modifiers).
  `Reconciler.ApplySetters`, which a control library's handler may call, holds them to the end of the element's mount or
  update.
- **One value per property** (#305): each property an element sets is written from one row of a table kept per control,
  when its value, from all its sources, changes ([what wins](docs/guide/what-wins.md)). A command's description and the
  `.HelpText(...)` modifier are one row. **A modifier wins over the record's own member** of the same name (#306): a
  border's background, brush, thickness, corner radius and padding, a font icon's font and size, and the fonts of a text
  block, a selectable text block or an inline (and an inline's brushes) where a modifier is set as such (a wrapper's);
  Reactor does it for a border's `.Background(brush)` and `.BorderBrush(brush)`. A theme token modifier still yields to
  the member. `Card(...)`'s sizes are now the border's members, so `Card(child) with { BorderThickness = 2 }` keeps
  working, and a card's `.Padding(...)` and `.CornerRadius(...)` now take effect (its members won over them before).
  A flyout wrapper's modifier yields to its target's of the same name, at mount and on every update, where Reactor's
  wrapper wins (#327).
- **Commands:** a command bar and its flyout, Reactor's preset commands (`StandardCommand.Copy`, `Save`…) with the
  platform's shortcuts, and shortcuts scoped to a part of the UI (`CommandHost`).
- **Animation:** `.Opacity`, `.Scale`, `.Rotation` and `.Translation`, and a transition for each
  (`.OpacityTransition()`…) that animates a change from one render to the next.
- **Navigation:** `NavigationHost` renders a `UseNavigation` stack's current route, with a page cache, transitions and
  lifecycle callbacks.
- **Controls from other libraries:** an Avalonia control library declares element records for its own controls, and
  the generator in the library's package writes their descriptors. Item controls are generated too: a record's
  `Items`, and on a selecting control its `SelectedIndex` and `OnSelectedIndexChanged`, behave as Isotope's own tabs and
  carousel, and `[WrapItemContainer]` shows each item (a pivot's page, say) in the library's container. By hand,
  `ItemsDescriptor` does the same in `Customize` (#281).
  A secondary element slot (`[WrapElementSlot]`) may take text as well (`TextProperty`): the element wins while it's
  there. A slot puts back the control's own value (one its constructor set) when it lets go, and leaves alone a
  value something else wrote, and a component in it re-renders on its own state or context (#295). A slot member
  declared `IconData?` takes icon data. A full wrapper
  (`[GenerateIsotopeWrapper]`) also gets fluent modifiers for its members (`card.Footer("text")`), as Reactor's does.
  Two changes to what a full wrapper surfaces, as upstream's: a content-like `object` property (`Header`, `Footer`,
  `Title`, `Description`, a name ending in `Content`, or one with a `{Prop}Template`) is now a `string?` with an
  element `{Prop}Content` beside it (`ObjectProperties = ObjectPropertyMode.Value` keeps the `object?`), and an event
  turns on the control's `bool Is{Event}Enabled` while its callback is set (`[WrapEvent(..., Enables = "")]` turns
  that off) (#294). A full wrapper of a control derived from `Button` gets a Reactor `Command`, as `Button(Command)`
  has, in place of the button's own `ICommand`; `[WrapCommand]` shows its label, description or icon in the control's
  own properties, and `CommandBindings.BindCommand` adds it to a descriptor written by hand (#299).
- **Desktop startup** (`Isotope.UI.Avalonia.Desktop`): `IsotopeApp.Run(...)` opens a component in a window.
- **Devtools** (`Isotope.UI.Devtools`): with `builder.UseDevtools()` and `--isotope-devtools`, the app runs headless
  as an MCP server over its own stdio, so a coding agent can read the element tree, take screenshots, read component
  state, and click, type and press keys.
- **Packages:** SourceLink and symbol packages. In a Debug build, the devtools can say which file and line created
  each element.
- **Forms and validation,** Reactor's ([the guide](docs/guide/forms-and-validation.md)): `UseValidationContext()`,
  `.Validate(...)`, `FormField`, the visualizers (`.ShowErrors()`), `ValidationRule` and the built-in validators. The
  engine is upstream's, with its 461 tests, the mask engine and the input formatters (#319); the controls are
  Avalonia's, in Reactor's look from the theme tokens (#320), or Avalonia's own through `DataValidationErrors` with
  `ValidationDisplay.UseDataValidationErrors` (#321).

The Reactor → Isotope migration analyzer (`Isotope.UI.Migration`) and the MCP server for coding agents
(`Isotope.UI.Mcp`) are in the repository and build from it, but aren't published with this alpha.
