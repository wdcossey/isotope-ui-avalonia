# Writing components

A component is a C# function from state to UI: it takes a `RenderContext`, reads its state through hooks, and returns
an `Element`, a description of the controls to show. Isotope mounts the description as Avalonia controls and, when the
state changes, renders the function again and updates only the controls that changed. There is no XAML, no binding
and no view model.

Every C# block on this page is a region of the test project (`tests/Isotope.UI.Avalonia.Tests`), compiled and run by
its tests, and `DocSnippetTests` fails if the page and the code drift apart.

## A project

An app's project file needs only the desktop package, `Isotope.UI.Avalonia.Desktop`: it brings the library and its
generator with it (referencing `Isotope.UI.Avalonia` too does no harm). `dotnet add package Isotope.UI.Avalonia.Desktop
--prerelease` adds the latest alpha; `<version>` below is that version. The packages target `net9.0`, `net10.0` and
`net11.0`; on `net9.0`, add `<LangVersion>14</LangVersion>` for `IsotopeApp.Run`.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Isotope.UI.Avalonia.Desktop" Version="<version>" />
  </ItemGroup>
</Project>
```

`IsotopeApp.Run(...)` in `Program.cs` opens the window (see *Running an app* below).

## The vocabulary

Component files import the element factories and the element types:
`using Isotope.UI;`, `using Isotope.UI.Core;` and `using static Isotope.UI.Factories;`. The names are Avalonia's: a
factory and its element are named after the Avalonia control (`TabControl(...)` builds a `TabControlElement`), and a
modifier after the property it sets (`.HorizontalAlignment(...)`). Microsoft.UI.Reactor's names stay where Avalonia has
no counterpart, and for the stack shortcuts `VStack` and `HStack`. Factory parameters and element members have Avalonia's names (`Text`, `Minimum`,
`IsChecked`, `SelectedDate`; a callback is `On` plus an Avalonia event, `OnClick`, or `On` plus a property and
`Changed`, `OnTextChanged`), and their value types (`Thickness`, `IBrush`, `Orientation`, …) are Avalonia's.

| Factory | Element | Avalonia control |
|---|---|---|
| `TextBlock(text)`, `TextBlock(inlines)` | `TextBlockElement` | `TextBlock` (text, or `Inlines`: see rich text below) |
| `SelectableTextBlock(text)`, `SelectableTextBlock(inlines)`, `SelectableTextBlock(paragraphs)` | `SelectableTextBlockElement` | `SelectableTextBlock` (Reactor's `RichTextBlock`) |
| `Run(text)`, `Span(...)`, `Bold(...)`, `Italic(...)`, `Underline(...)`, `LineBreak()`, `InlineUIContainer(child)`, `Paragraph(...)` | `RunElement`, `SpanElement`, …, `RichTextParagraph` | Avalonia's inlines (`Run`, `Span`, …); a paragraph is a `Span` |
| `Button(content, onClick)`, `Button(command)` | `ButtonElement` | `Button` (`content` is a string or any element) |
| `ToggleButton(content, isChecked, onIsCheckedChanged)`, `ThreeStateToggleButton(content, isChecked, onIsCheckedChanged)`, `ToggleButton(command, isChecked)` | `ToggleButtonElement` | `ToggleButton` |
| `RepeatButton(content, onClick)`, `RepeatButton(command)` | `RepeatButtonElement` | `RepeatButton` |
| `HyperlinkButton(content, navigateUri, onClick)`, `HyperlinkButton(command)` | `HyperlinkButtonElement` | `HyperlinkButton` |
| `DropDownButton(content, flyout)` | `DropDownButtonElement` | `DropDownButton` (`flyout` is `MenuItems(...)`, `ContentFlyout(...)` or any element; see drop-down and split buttons below) |
| `SplitButton(content, onClick, flyout)`, `SplitButton(command, flyout)` | `SplitButtonElement` | `SplitButton` |
| `ToggleSplitButton(content, isChecked, onIsCheckedChanged, flyout)`, `ToggleSplitButton(command, isChecked, flyout)` | `ToggleSplitButtonElement` | `ToggleSplitButton` |
| `TextBox(text, onTextChanged, placeholderText)` | `TextBoxElement` | `TextBox` |
| `PasswordBox(text, onTextChanged, placeholderText)` | `TextBoxElement` | `TextBox` with its `PasswordChar` (see below) |
| `AutoCompleteBox(text, onTextChanged, onQuerySubmitted)` | `AutoCompleteBoxElement` | `AutoCompleteBox` (its `ItemsSource` shown as given; `FilterMode` lets Avalonia filter them) |
| `Slider(value, minimum, maximum, onValueChanged)` | `SliderElement` | `Slider` (`.StepFrequency(...)` and `.Header(...)`, see below) |
| `NumericUpDown(value, onValueChanged)` | `NumericUpDownElement` | `NumericUpDown` (Reactor's `double` values; `NaN` is an empty box) |
| `CheckBox(isChecked, onIsCheckedChanged, content)`, `ThreeStateCheckBox(isChecked, onIsCheckedChanged, content)` | `CheckBoxElement` | `CheckBox` |
| `ToggleSwitch(isChecked, onIsCheckedChanged, onContent, offContent, content)` | `ToggleSwitchElement` | `ToggleSwitch` |
| `RadioButton(content, isChecked, onIsCheckedChanged, groupName)` | `RadioButtonElement` | `RadioButton` |
| `ComboBox(items, selectedIndex, onSelectedIndexChanged)` | `ComboBoxElement` | `ComboBox` (`.Header(...)`, see below) |
| `ListBox(items, selectedIndex, onSelectedIndexChanged)` (strings), `ListBox(selectedIndex, onSelectedIndexChanged, items...)` (elements), `ListBox(items, keySelector, itemTemplate)` (data) | `ListBoxElement`, `ListBoxElement<T>` | `ListBox` (Reactor's `ListView` and `ItemsView` too; see list boxes below) |
| `GridView(selectedIndex, onSelectedIndexChanged, items...)`, `GridView(items, keySelector, itemTemplate)` | `ListBoxElement`, `ListBoxElement<T>` | `ListBox` with a `WrapPanel` as its `ItemsPanel` (see below) |
| `Carousel(selectedIndex, onSelectedIndexChanged, items...)`, `Carousel(items, keySelector, itemTemplate)` | `CarouselElement`, `CarouselElement<T>` | `Carousel` (Reactor's `FlipView`) |
| `RefreshContainer(content, onRefreshRequested)` | `RefreshContainerElement` | `RefreshContainer` |
| `LazyVStack(items, keySelector, itemTemplate)`, `LazyHStack(...)`, `VirtualList(itemCount, renderItem, ...)` | `LazyVStackElement<T>`, `LazyHStackElement<T>`, `VirtualListElement` | `ItemsControl` over a `VirtualizingStackPanel`, in a `ScrollViewer` (see long lists below) |
| `DatePicker(selectedDate, onSelectedDateChanged)` | `DatePickerElement` | `DatePicker` |
| `TimePicker(selectedTime, onSelectedTimeChanged)` | `TimePickerElement` | `TimePicker` |
| `CalendarDatePicker(selectedDate, onSelectedDateChanged)` | `CalendarDatePickerElement` | `CalendarDatePicker` |
| `Calendar(selectedDates, onSelectedDatesChanged)` | `CalendarElement` | `Calendar` (Reactor's `CalendarView`) |
| `PipsPager(numberOfPages, selectedPageIndex, onSelectedPageIndexChanged)` | `PipsPagerElement` | `PipsPager` |
| `ProgressBar(value)`, `ProgressIndeterminate()` | `ProgressBarElement` | `ProgressBar` |
| `Image(source)` | `ImageElement` | `Image` (a file path, `file://` or `avares://` URI) |
| `Icon(PathIcon(data))`, `Icon(FontIcon(glyph))`, `Icon(BitmapIcon(source))`, `Icon(ImageIcon(source))` | `IconElement` | `PathIcon`, a `TextBlock`, a bitmap icon or an `Image`, from the data (see icons below) |
| `Rectangle()`, `Ellipse()` | `RectangleElement`, `EllipseElement` | `Rectangle`, `Ellipse` (Avalonia's shapes: `Fill`, `Stroke`, `StrokeThickness`; a rectangle's `RadiusX` and `RadiusY`) |
| `Line(startX, startY, endX, endY)`, `Line(startPoint, endPoint)`, `Path2D(data)` | `LineElement`, `PathElement` | `Line`, `Path` (a path's `Data` is a `Geometry`, or path markup; see panels and shapes below) |
| `Border(child)` | `BorderElement` | `Border` |
| `ScrollViewer(content)` | `ScrollViewerElement` | `ScrollViewer` (Reactor's `ScrollView` is one with `HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled`, content as wide as the view; the migration writes it; `.HorizontalScrollMode(...)` and `.VerticalScrollMode(...)`, see below) |
| `Viewbox(child)` | `ViewboxElement` | `Viewbox` |
| `Expander(header, content, isExpanded, onIsExpandedChanged)` | `ExpanderElement` | `Expander` (`.Header(element)` for an element header) |
| `TabControl(selectedIndex, onSelectedIndexChanged, TabItem(header, content), ...)`, `TabControl(TabItem(...), ...)` | `TabControlElement` | `TabControl` (a `TabItem` per tab) |
| `TreeView(TreeViewItem(header, items...), ...)` | `TreeViewElement` | `TreeView` (a `TreeViewItem` per `TreeViewItemData`; `OnItemInvoked` and `OnExpanding` get the node's data) |
| `SplitView(pane, content)` | `SplitViewElement` | `SplitView` (open by default, as Reactor's) |
| `MenuBar(Menu(header, items...), ...)` | `MenuElement` | `Menu` (items: `MenuItem(header, onClick)` or `MenuItem(command)`, `ToggleMenuItem`, `RadioMenuItem`, `MenuSubItem`, `MenuSeparator()`) |
| `CommandBar(primaryCommands, secondaryCommands)` | `CommandBarElement` | `CommandBar` (items: `CommandBarButton(label, onClick, icon)` or `CommandBarButton(command)`, `CommandBarToggleButton`, `CommandBarSeparator()`; see command bars below) |
| `CommandHost(commands, child)` | `CommandHostElement` | `Decorator` (the commands' shortcuts run while the focus is inside the child; see commands below) |
| `ContentDialog(title, content, primaryButtonText)` | `ContentDialogElement` | none: Isotope's own dialog, drawn inside the window over the page (see dialogs below) |
| `Flyout(target, content)`, `MenuFlyout(target, items...)` | `FlyoutElement`, `MenuFlyoutElement` | `Flyout`, `MenuFlyout` on the target's control (a button's `Flyout`, else its attached flyout; see flyouts below) |
| `ContentFlyout(content, placement)` | `ContentFlyoutElement` | `Flyout`, for `.ContextFlyout(...)` and a drop-down or split button's `flyout` (see flyouts below) |
| `Popup(child, isOpen, onClosed)` | `PopupElement` | `Popup` (see popups below) |
| `Separator()` | `SeparatorElement` | `Separator` (Avalonia-only, so Avalonia's name) |
| `Grid(columnDefinitions, rowDefinitions, ...)` | `GridElement` | `Grid` (tracks are `GridSize.Auto`, `GridSize.Star(weight)`, `GridSize.Px(size)`) |
| `WrapPanel(...)` | `WrapPanelElement` | `WrapPanel` (Avalonia-only, so Avalonia's name) |
| `Canvas(...)`, `UniformGrid(...)`, `UniformGrid(orientation, ...)`, `RelativePanel(...)` | `CanvasElement`, `UniformGridElement`, `RelativePanelElement` | `Canvas`, `UniformGrid`, `RelativePanel` (see panels and shapes below) |
| `VStack(...)`, `HStack(...)`, `VStack(spacing, ...)`, `HStack(spacing, ...)` | `StackPanelElement` | `StackPanel` |
| `Flex(...)`, `Flex(direction, ...)`, `FlexRow(...)`, `FlexColumn(...)` | `FlexElement` | `FlexPanel` (flexbox) |
| `Component(render)`, `RenderEachTime(render)` | `FuncElement` | a function component |
| `Component<T>()`, `Component<T, TProps>(props)` | `ComponentElement` | a `Component` class |
| `Memo(render, dependencies...)` | `MemoElement` | a function component that re-renders only when a dependency changes |
| `Group(...)`, `Empty()` | `GroupElement`, `EmptyElement` | none (a fragment; nothing) |
| `When(condition, then)`, `If(condition, then, otherwise)`, `Expr(render)`, `ForEach(items, render)` | the element they choose, `EmptyElement` or a `GroupElement` | none (helpers: `ForEach` keys each element from an `IIsotopeKeyed` item) |
| `ErrorBoundary(child, fallback)` | `ErrorBoundaryElement` | a `Border` holding the child, or the fallback when the child throws ([Error boundaries](error-boundaries.md)) |

A control library can add its own controls to this vocabulary, with factories and elements of the same kind in its own
namespace: see [Writing controls for Isotope](writing-controls.md).

> **Coming from Reactor?** `Component(render)` is an Isotope addition: it wraps an inline function as a component, the
> same element upstream's `RenderEachTime(render)` builds. Both exist here, and `RenderEachTime` works as it does in
> Reactor, except that a different render function in the same slot mounts afresh (Reactor ran it on the first
> function's hooks, and threw `HookOrderException`; #282). `Memo(render, ...)` does the same. Factories, elements and modifiers take Avalonia's names where Reactor's differ: `TabControl` and `TabItem`
> for `TabView` and `Tab`, `NumericUpDown` for `NumberBox`, `AutoCompleteBox` for `AutoSuggestBox`, `ProgressBar` for
> `Progress`, `ScrollViewer` for `ScrollView`, `TreeViewItem` for `TreeNode`, `CommandBarButton`, `CommandBarToggleButton` and `CommandBarSeparator` for
> `AppBarButton`, `AppBarToggleButton` and `AppBarSeparator`, `.HorizontalAlignment` and
> `.VerticalAlignment` for `.HAlign` and `.VAlign` (Reactor has them as aliases), and `.ContextFlyout` for
> `.WithContextFlyout`. The elements and item records follow (`StackPanelElement` for `StackElement`, `MenuElement` for `MenuBarElement`,
> `CommandBarButtonData` for `AppBarButtonData`, `CommandBarItemBase` for `AppBarItemBase`).
> `VStack`, `HStack` and the menu factories (`MenuBar`, `Menu`, `MenuItem`, `MenuItems`…) keep Reactor's names.
> Members and parameters take Avalonia's names too (`Text` for `Content`, `Minimum` for `Min`, `IsChecked` for `IsOn`,
> one `Content` for `Label` and `ContentElement`). `tools/naming/renames.json` lists every one, with the reason for each
> name kept, and the migration tool (#33) reads it.

### Children, components and controlled inputs

A function component is the function given to `Component` (or `Memo`), as a class component is its type:
`page == 0 ? Component(Settings) : Component(Tasks)` mounts `Tasks` afresh when the page changes, with its own state,
and unmounts `Settings` (its effects' cleanups run, and its state goes with it). A lambda written inline,
`Component(ctx => Row(ctx, item))`, is the same component on every render, so it keeps its state, whatever it calls:
`Component(ctx => pages[page](ctx))` is one component for every page, and runs each page on the last one's hooks. Key
it by page (`.WithKey(...)`), or pass the page's function itself. A method is one component on any object, too:
`Component(a.Render)` and `Component(b.Render)` in one slot share their state unless they have different keys.

Children may be `null`, so `show ? TextBlock("Saved") : null` is a child that comes and goes. Its unkeyed siblings
keep their controls when it does. An input control (`TextBox`, `AutoCompleteBox`, `Slider`, `NumericUpDown`, `CheckBox`, `ToggleSwitch`,
`ToggleSplitButton`, `RadioButton`, `ComboBox`, `ListBox`, `Carousel`, `TabControl`, `Expander`, `DatePicker`, `TimePicker`, `CalendarDatePicker`,
`Calendar`, `PipsPager`) given no value owns its own; given the state's value
and a change callback, it is controlled by it: what the user changes reaches the callback, and what the state writes
doesn't come back through it. `ToggleButton`'s `isChecked`, a toggle menu item's and `SplitView`'s `IsPaneOpen` are
written when they change, as in Reactor: a click toggles the control, and it keeps that state until the value changes.

A text box's selection works the same way. `SelectionStart` and `SelectionEnd` (Avalonia's names; Reactor's
`SelectionLength` is `SelectionEnd = SelectionStart + length`) are written after the text, when they change: alone,
either puts the caret there. To write the same selection again later, set them back to `null` once it has been
applied. `OnSelectionChanged` gets Reactor's arguments, the selected text, its first index and its length, once for
each change, and not for the selection the state writes. Other changes the app didn't ask for are reported too: a
shorter text written moves the caret, and, unlike WinUI's, Avalonia's text box clears its selection when it loses
focus (`.Set(tb => tb.ClearSelectionOnLostFocus = false)` keeps it).

<!-- snippet: text-selection -->
```csharp
public static Element Quote(RenderContext ctx)
{
    var (text, setText) = ctx.UseState("The quick brown fox");
    var (quoted, setQuoted) = ctx.UseState("");
    return VStack(
        new TextBoxElement(text, setText)
        {
            SelectionStart = 4, SelectionEnd = 9, // "quick", selected when the box appears
            OnSelectionChanged = (selected, start, length) => setQuoted(selected),
        }.Set(tb => tb.ClearSelectionOnLostFocus = false), // keep it when the user clicks elsewhere, as WinUI does
        TextBlock(quoted.Length == 0 ? "Select some text" : "Quoted: " + quoted));
}
```

### Buttons, grids and modifiers

A button (`Button`, `ToggleButton`, `RepeatButton`, `HyperlinkButton`, `DropDownButton`, `SplitButton`,
`ToggleSplitButton`) takes a string or any element as its content:
`Button(HStack(Image("save.png"), TextBlock("Save")), onSave)`. An element content, a tab's content and a split view's
pane and content are reconciled in place, so a component inside keeps its state.

Inside a `Grid`, `.Grid(row: 1, column: 0, columnSpan: 2)` sets a child's cell. With the factories imported, a bare
`Grid`, `Border` or `ScrollViewer` names the factory, so Avalonia's attached-property calls need the type in full
(`Avalonia.Controls.Grid.GetRow(...)`) or an alias. The same goes for `Menu`, `MenuItem`, `SplitView`, `Separator`, `Viewbox`, `TreeView`,
`TreeViewItem`, `TabControl`, `TabItem`, `NumericUpDown`, `AutoCompleteBox`, `ProgressBar`, `DropDownButton`, `SplitButton`,
`ToggleSplitButton`, `Calendar`, `CalendarDatePicker`, `PipsPager`, `Carousel`, `RefreshContainer`, `Canvas`, `RelativePanel` and `UniformGrid` (with
`Avalonia.Controls.Primitives` imported), and,
with `Avalonia.Controls.Shapes` imported, `Rectangle`, `Ellipse` and `Line`. A type still names
Avalonia's control: `new TabControl()`, `typeof(ProgressBar)` and a variable's type are unaffected.

Modifiers and keys chain onto any element: `.Margin(...)` (uniform, horizontal and vertical, per side or a
`Thickness`), `.Width(...)`, `.Height(...)`, `.Size(...)`, `.HorizontalAlignment(...)`, `.VerticalAlignment(...)`, `.Opacity(...)`,
`.IsEnabled(...)`, `.Background(...)` (a brush or a colour string), `.AutomationName(...)` (and the accessibility
modifiers below), `.ToolTip(text)` (or
`.ToolTip(text, placement)`), `.WithToolTip(element)` (any element as the tooltip; a component inside keeps its
state), `.ContextFlyout(MenuItems(...))` (a context menu, as an Avalonia `MenuFlyout`; `.ContextFlyout(ContentFlyout(...))`
for elements) and `.WithKey(...)`. Inside
a `Flex` container, `.Flex(grow: 1, ...)` sets a child's flex data, and inside a `Canvas` or a `RelativePanel`,
`.Canvas(left, top)` and `.RelativePanel(name, ...)` place a child (see panels and shapes below). Container settings that have no factory parameter
are set with `with`: `FlexRow(...) with { ColumnGap = 8 }`.

### Auto-complete box

An auto-complete box reports what the user types to `onTextChanged`, a suggestion they pick to `OnSuggestionChosen`,
and Enter to `onQuerySubmitted`. Its suggestions are a function of the state, so derive them from the typed text:

<!-- snippet: auto-suggest-box -->
```csharp
public static Element FruitPicker(RenderContext ctx, string[] fruit)
{
    var (query, setQuery) = ctx.UseState("");
    var (chosen, setChosen) = ctx.UseState("");
    var matches = query.Length == 0 ? [] : fruit.Where(f => f.StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToArray();
    return VStack(
        AutoCompleteBox(onTextChanged: setQuery, onQuerySubmitted: setChosen).SuggestionChosen(setChosen)
            with { ItemsSource = matches },
        TextBlock($"Chosen: {chosen}"));
}
```

### Commands and shortcuts

A `Command` bundles an action with its label, enabled state, description and shortcut. `Button(command)`,
`MenuItem(command)` and `.Command(command)` on any button use it: a click runs it, the button is disabled while
`IsEnabled` is false, the description is the tooltip and the `Accelerator` the shortcut (`Accelerator(Key.S, KeyModifiers.Control)`). It is Avalonia's
`ICommand` underneath. `UseCommand` tracks an async action, so the button is disabled while it runs:

<!-- snippet: command -->
```csharp
public static Element Uploader(RenderContext ctx, Func<Task> upload)
{
    var send = ctx.UseCommand(new Command { Label = "Upload", ExecuteAsync = upload, Description = "Upload the file" });
    return VStack(
        Button(send),
        TextBlock(send.IsExecuting ? "Uploading..." : "Ready"));
}
```

A menu item's `KeyboardAccelerators` and `Description` are its shortcut and tooltip:
`MenuItem("Save", save) with { KeyboardAccelerators = [new(Key.S, KeyModifiers.Control)] }`.

`StandardCommand` makes the common commands with their label, icon and shortcut: `Cut`, `Copy`, `Paste`, `Undo`,
`Redo`, `Delete`, `SelectAll`, `Save`, `Open`, `Close`, `Share`, `Play`, `Pause`, `Stop`, `Forward` and `Backward`, each
from an `Action` or a `Func<Task>`, with `canExecute`. Change any member with `with`. The shortcuts use the platform's
command modifier, as Avalonia's own text box shortcuts do (its `PlatformHotkeyConfiguration`): Ctrl on Windows and
Linux, Cmd on macOS, where Redo is Shift+Cmd+Z instead of Ctrl+Y. Delete is the forward Delete key alone on every
platform (Fn+Delete on a Mac laptop), and Share and the media commands have no shortcut. The icon is the glyph WinUI
draws for the command's symbol, `FontIcon("\uE74E")` for Save, in the Segoe icon fonts that only Windows has (see WinUI
symbols, below): elsewhere the font is missing, so an app that runs there gives its own, `with { Icon = PathIcon(...) }`.
Shortcuts work as WinUI's. A shortcut runs only while its control is on screen, and only when the focused control
doesn't use the key: a focused text box (an auto-complete box's or a numeric up-down's too) keeps Copy, Paste, Undo,
Select all and Delete, and the preset runs from anywhere else. A key the text box doesn't use, Ctrl+S, still reaches
it, and a key that types a character there (a bare letter, Space) is the text box's. A shortcut clicks its control, so
a toggle button's toggles it, and an explicit callback takes it over the command, as it takes a click. While a dialog
is open, only the dialog's own shortcuts run.

<!-- snippet: standard-command -->
```csharp
public static Element Editor(RenderContext ctx, Action save)
{
    var (text, setText) = ctx.UseState("Hello");
    var (copied, setCopied) = ctx.UseState("");
    // Ctrl+C and Ctrl+V on Windows and Linux, Cmd+C and Cmd+V on macOS.
    var copy = StandardCommand.Copy(() => setCopied(text));
    var paste = StandardCommand.Paste(() => setText(text + copied), canExecute: copied.Length > 0);
    return VStack(
        MenuBar(Menu("Edit", MenuItem(copy), MenuItem(paste))),
        CommandBar([CommandBarButton(StandardCommand.Save(save) with { Label = "Save draft" })]),
        TextBlock(text));
}
```

`CommandHost(commands, child)` scopes shortcuts to part of the page: a command's `Accelerator` runs it only while the
focus is inside `child`, so two panes can each have their own F5. The host draws nothing (it is an Avalonia
`Decorator`) and runs the command itself. With hosts inside hosts, the one nearest the focus goes first, and a host's
shortcut goes before any button's on the same key, the focused button's too. The host keeps the key while its command
can't run (disabled, or still running), so the key doesn't reach a shortcut further out. The rules above hold: a focused text box keeps its keys, and while a dialog is open only a host
inside the dialog runs. A flyout's content isn't inside the host it was opened from.

<!-- snippet: command-host -->
```csharp
public static Element MailAndCalendar(RenderContext ctx)
{
    var (refreshed, setRefreshed) = ctx.UseState("nothing");
    // F5 refreshes the pane that holds the focus.
    Command Refresh(string pane) =>
        new() { Label = "Refresh", Execute = () => setRefreshed(pane), Accelerator = new(Key.F5, KeyModifiers.None) };
    return VStack(
        HStack(
            CommandHost([Refresh("mail")], TextBox(placeholderText: "Search mail")),
            CommandHost([Refresh("calendar")], TextBox(placeholderText: "Search events"))),
        TextBlock($"Refreshed: {refreshed}"));
}
```

> **Coming from Reactor?** `AutoCompleteBox` (Reactor's `AutoSuggestBox`) has no `Header` or `QueryIcon` here, a command's `AccessKey` is written only on a
> command bar button, for assistive technology (Avalonia's access keys come from an underscore in the content), and menu items have no icons yet: a command's `Icon`
> is drawn on a command bar button only, not on a menu item or a button. A click on a
> suggestion doesn't submit the query. `StandardCommand` keeps its members; its shortcuts are Ctrl on Windows and Linux,
> as Reactor's, and Cmd on macOS, and its icons are `FontIconData` glyphs (Isotope has no `SymbolIconData`).
> `CommandHost` keeps Reactor's shape and its rule that the host takes its key while the focus is inside it, even when
> the command can't run; an `ExecuteAsync` runs too, and a host's shortcut goes before any button's on the same key.

### Text

Text is styled with upstream's modifiers, which take Avalonia's value types: `.FontSize(20)`, `.Bold()`,
`.SemiBold()`, `.FontWeight(FontWeight.Light)`, `.FontStyle(FontStyle.Italic)`, `.FontFamily("Consolas")`,
`.TextWrapping()`, `.TextAlignment(...)`, `.TextTrimming(TextTrimming.CharacterEllipsis)`, `.LineHeight(...)` and
`.MaxLines(...)` on a text block, and `.Foreground("Red")` (or any `IBrush`), `.FontSize`, `.FontWeight` and `.FontFamily`
on a text block or any templated control (a button, a text box, …). As Reactor's, these do nothing on a panel or a
border.

<!-- snippet: text-styling -->
```csharp
public static Element Notice(string title, string body, bool urgent, Action dismiss) =>
    VStack(
        TextBlock(title).FontSize(20).SemiBold(),
        TextBlock(body).TextWrapping().MaxLines(3).TextTrimming(TextTrimming.CharacterEllipsis),
        Button("Dismiss", dismiss).Foreground(urgent ? "Red" : "Gray"));
```

> **Coming from Reactor?** `TextBlockElement.Weight` is `FontWeight`, and its `HorizontalAlignment` member is the
> `.HorizontalAlignment(...)` modifier. A text block has no `IsTextSelectionEnabled` (Avalonia's `SelectableTextBlock` is another
> control), and no `CharacterSpacing` or `TextDecorations` yet.

### Rich text

Rich text is a text block made of inlines: `TextBlock("Hello, ", Bold("world"))`, where a string is a run. The inlines
are Avalonia's: `Run`, `Span`, `Bold`, `Italic`, `Underline`, `LineBreak`, and `InlineUIContainer(element)`, which puts an
element in the flow of the text. They take the text modifiers (`.FontSize`, `.Foreground`, `.Bold()`, `.Italic()`,
`.Underline()`, `.Strikethrough()`, `.LetterSpacing`, …) and a key, as children do: a render updates each inline in place,
and a keyed one moves with its key. An element in an inline keeps its state. `SelectableTextBlock(...)` is text the user
can select and copy, made of inlines, or of Reactor's paragraphs, each on a line of its own:

<!-- snippet: rich-text -->
```csharp
public static Element ReleaseNote(RenderContext ctx)
{
    var (likes, setLikes) = ctx.UseState(0);
    return VStack(
        TextBlock("Version 2 is ", Bold("out"), ". Liked ", Run($"{likes}").Foreground("SeaGreen"), " times ",
            InlineUIContainer(Button("Like", () => setLikes(likes + 1)))),
        SelectableTextBlock(
            Paragraph(Italic("New: "), "rich text, as runs, spans and line breaks."),
            Paragraph("Select this text to copy it.").FontSize(12)));
}
```

> **Coming from Reactor?** `RichTextBlock` is `SelectableTextBlock`, which is always selectable, and `InlineUI` is
> `InlineUIContainer`. A run's `IsBold`, `IsItalic` and `IsStrikethrough` are `.Bold()`, `.Italic()` and `.Strikethrough()`
> (Avalonia's `FontWeight`, `FontStyle` and `TextDecorations`), and `CharacterSpacing` (1/1000 em) is `.LetterSpacing(...)`, in DIPs.
> On an inline, only the text modifiers apply: a margin or a tooltip does nothing, and is reported once on the `Isotope-UI`
> event source. Avalonia's text has no blocks, so a paragraph is a span on a
> line of its own, with no `Margin`, `TextIndent`, `TextAlignment` or `LineHeight`. There is no `Hyperlink` inline: put a
> `HyperlinkButton` in an `InlineUIContainer`. Avalonia lays the text out again whenever one of its inlines changes, and
> an element inside keeps its state but loses focus.

### Icons

Icons are `Icon(data)`, where the data says what the icon shows: `PathIcon("M 0,0 L 24,0 L 12,20 Z")` a shape, an
Avalonia `PathIcon` filled with the foreground and scaled to the icon's size (20 by 20 in the Fluent theme);
`FontIcon(glyph, fontFamily, fontSize)` a glyph of a font, as a text block; `ImageIcon(uri)` an image in its own
colours, as an `Image`; and `BitmapIcon(uri)` a bitmap's shape in the foreground (`showAsMonochrome: false` draws its
colours). Size an icon with `.Width(...)` and `.Height(...)` (a glyph with its font size), and colour it with
`.Foreground(...)` or a theme token. A render with data of the same kind updates the icon's control in place; data of
another kind mounts a new control:

<!-- snippet: icons -->
```csharp
const string Tick = "M 2,13 L 5,10 L 9,14 L 19,4 L 22,7 L 9,20 Z";

public static Element SaveButton(RenderContext ctx)
{
    var (saved, setSaved) = ctx.UseState(false);
    return HStack(8,
        Button(Icon(PathIcon(Tick)).Foreground(saved ? "SeaGreen" : "Gray"), () => setSaved(true)),
        // A glyph while unsaved, a shape once saved: another kind of data mounts another control.
        Icon(saved ? PathIcon(Tick) : FontIcon("!", fontSize: 16)).Width(24).Height(24),
        Icon(ImageIcon(new Uri("avares://MyApp/Assets/logo.png"))).Width(24).Height(24));
}
```

**WinUI symbols.** On Windows, `FontIcon(glyph, "Segoe Fluent Icons")` shows a WinUI symbol from the font Windows
installs: give the glyph as its code point, `"\uE74E"` for Save, and find the others on Microsoft's
[Segoe Fluent Icons page](https://learn.microsoft.com/windows/apps/design/style/segoe-fluent-icons-font). An app that runs
elsewhere brings its own icons: a `PathIcon` with path data from an icon set whose licence lets it ship them, or a
`FontIcon` in a font it ships. Isotope ships neither a symbol set nor a font: the Segoe fonts may not be shipped to other
platforms, and which icons an app uses is its own choice.

<!-- snippet: icons-segoe -->
```csharp
// Windows only: WinUI's Save symbol, from the Segoe Fluent Icons font that Windows installs.
public static Element SaveSymbol() => Icon(FontIcon("\uE74E", "Segoe Fluent Icons"));
```

> **Coming from Reactor?** WinUI's symbols aren't here: `Icon(Symbol.Home)`, `Icon("Home")` and `SymbolIcon(...)` show
> glyphs of Windows' Segoe icon fonts, which Isotope doesn't ship (see WinUI symbols above). A symbol's enum value isn't
> its glyph: `Symbol.Add` is 57609 (U+E109, the old Segoe UI Symbol code point), and WinUI 3 (Windows App SDK 1.5 and
> later) draws it as U+E710, so take the glyph from the Segoe Fluent Icons page. The migration does this for a command
> bar item's `icon: "Add"` and for `SymbolIcon("Add")` (or `SymbolIcon(Symbol.Add)`, which Reactor's factory doesn't
> take), and makes an icon string or a `SymbolIcon` that is a glyph already, `"\uE710"`, `FontIcon("\uE710")`, as
> WinUI draws it in the same fonts.
> A font the app ships is named by its resource: `FontIcon(glyph, "avares://MyApp/Assets/Fonts#My Icons")`.
> A `FontIcon` with no font uses WinUI's, Segoe Fluent Icons then Segoe MDL2 Assets, which only Windows has, at WinUI's
> size, 20. Its font is a name, as upstream's (null is the default), or Avalonia's `FontFamily`, and a glyph is centred in
> a box sized with `.Width(...)` and `.Height(...)`, as WinUI's is. An `ImageIcon` or `BitmapIcon` URI is
> a file or an `avares://` resource (WinUI's `ms-appx:///` isn't).

### List boxes and grid views

List boxes take strings, elements or data items. `ListBox(items, selectedIndex, onSelectedIndexChanged)` lists strings;
`ListBox(TextBlock("Apples"), TextBlock("Pears"))` lists elements, reconciled as a panel's children are (by key, else by
position, updated in place, and a keyed one moved with its control and a component's state); and
`ListBox(items, keySelector, itemTemplate)` builds an element per data item, keyed by the selector (items that are
`IIsotopeKeyed` can leave it out). `SelectedIndex` and `OnSelectedIndexChanged` are the controlled selection, as on the
other selecting controls; `.SelectionMode(...)` takes Avalonia's flags (`Multiple`: Ctrl and Shift add to the
selection, `Multiple | Toggle`: each tap selects or deselects), and `OnSelectionChanged` then receives every selected
index, or every selected item on a typed list. `OnItemClick` is called with the index or item the user taps or presses
Enter or Space on (after the tap selects it; a tap on a focusable control in an item, such as a button or a text box,
is that control's):

<!-- snippet: list-box -->
```csharp
public sealed record Person(string Id, string Name);

public static Element People(RenderContext ctx, IReadOnlyList<Person> people)
{
    var (selected, setSelected) = ctx.UseState(-1);
    var (opened, setOpened) = ctx.UseState("");
    return VStack(8,
        // Data items: the template builds each row, keyed by the person's id, so a row that moves keeps its control.
        ListBox(people, p => p.Id, (p, i) => TextBlock($"{i + 1}. {p.Name}")) with
        {
            SelectedIndex = selected,
            OnSelectedIndexChanged = setSelected,
            OnItemClick = p => setOpened(p.Name),
        },
        TextBlock(opened == "" ? "Click a person" : "Opened " + opened),
        // Elements as items, several selected with Ctrl and Shift.
        ListBox(TextBlock("Apples"), TextBlock("Pears"), TextBlock("Plums")).SelectionMode(SelectionMode.Multiple));
}
```

Every item's element is built on each render, but an element is mounted only when Avalonia first shows its item
(realises a container for it), from the item's latest element. From then on it is reconciled by key as above, and it
stays mounted while it is scrolled out of view, keeping its controls and a component's state, until it leaves the items
or the list box goes: scrolling never loses state, and by default an item never shown is never mounted. 10,000 element rows realise 8
containers in a 300-high list and mount in 14 to 36 ms headless (three invocations of `ListBoxMeasurements`, three runs
each; 0.33 to 0.52 s when every item was mounted), and an item mounted while the list is laid out reads the context values
the list box was rendered under. A keyed reorder moves the items, so nothing remounts, but Avalonia recycles a moved
item's container, as it does an item's scrolled out of view, so a control in it loses keyboard focus. An item that throws
when it is first shown gets the in-tree fallback in its place, since no error boundary is rendering then; once mounted,
its errors go to the nearest boundary, as any control's do, so put a boundary in the item to handle both alike. The
Avalonia list box's own `Items` and `SelectedItem` hold Isotope's item slots, not the item controls: read the indexes
or the typed callbacks instead. The selection follows its items when they move, and `OnSelectedIndexChanged` and `OnSelectionChanged`
report the new indexes; a removed item's selection is reported as gone (-1).

For items that must exist before they are shown (a component whose effect starts work or registers something, even for
an item scrolled out of view), `.MountAllItems()` mounts every element item once the list's render is over, before the
list is shown, and each new item after the render that adds it; a container shows the control mounted for its item. Each item then costs its controls and its render up
front, so keep the default for long lists. An item is mounted as one shown is: one that throws gets the in-tree fallback
in its place, and once mounted its errors go to the nearest boundary.

> **Coming from Reactor?** `ListView` is `ListBox`, and `ListView<T>` is `ListBox<T>` (the migration renames both, and
> its `viewBuilder` is `itemTemplate`). `ListViewSelectionMode.Extended` is `SelectionMode.Multiple`,
> `Multiple` is `SelectionMode.Multiple | SelectionMode.Toggle`, and `None` has no counterpart: an Avalonia list box
> always lets the user select, so use `Single` and ignore it. A list box has no `Header` (put a `TextBlock` above it),
> `ItemContainerStyle` or `IncrementalLoadingTrigger`. Upstream's `ListView` mounts the items in view too, but
> rebuilds them when the items array changes and when they are recycled; here an item keeps its state for as long as
> it is in the list.

Avalonia has no GridView: a grid of items is a list box whose items panel is a `WrapPanel`. `GridView(...)` is Reactor's
factory for one, with the list box's overloads (elements, a controlled selection, or data items with a key selector and
an item template); it builds a `ListBoxElement`, so the list box's members, modifiers and callbacks apply, and its
items run across and wrap onto the next row. A `WrapPanel` doesn't virtualize, so every item is mounted when the grid is
first shown. Any list box takes another panel with `.ItemsPanel(template)`, compared by reference: keep the template in a
static field. `Carousel(...)` shows one item at a time, Avalonia's `Carousel` (Reactor's `FlipView`), with the same
overloads and a controlled `SelectedIndex`; every page is mounted with the carousel and reconciled by key, so a page
keeps its state when it moves, and the page shown stays shown (its new index is reported). A carousel always shows a
page: a negative index leaves it to the control, and when the shown page leaves, the one now at its index is shown. Avalonia's carousel has no previous and next buttons: put buttons beside it, or turn on
swipes with `.IsSwipeEnabled()` (`.PageTransition(...)` and `.ViewportFraction(...)` are Avalonia's too).
`RefreshContainer(content, onRefreshRequested)` calls back when the user pulls a scrolling control in it past its
edge (with touch or a pen, or the mouse after `.IsMouseEnabled()`); the indicator ends when the callback returns.

<!-- snippet: carousel-grid-refresh -->
```csharp
public sealed record Photo(string Id, string Title);

public static Element Gallery(RenderContext ctx, IReadOnlyList<Photo> photos, Action reload)
{
    var (page, setPage) = ctx.UseState(0);
    return VStack(8,
        // One photo at a time, with buttons that move the controlled page (Avalonia's carousel has none).
        Carousel(photos, p => p.Id, (p, i) => TextBlock(p.Title)) with { SelectedIndex = page, OnSelectedIndexChanged = setPage },
        HStack(
            Button("Previous", () => setPage(Math.Max(page - 1, 0))),
            Button("Next", () => setPage(Math.Max(Math.Min(page + 1, photos.Count - 1), 0)))),
        // Every photo as a tile, wrapping onto rows, in a list the user pulls down to reload.
        RefreshContainer(
            GridView(photos, p => p.Id, (p, i) => TextBlock(p.Title).Width(120)) with { SelectedIndex = page, OnSelectedIndexChanged = setPage },
            reload));
}
```

> **Coming from Reactor?** `GridView` keeps its name and builds a `ListBoxElement` (`GridView<T>` a `ListBoxElement<T>`):
> its `viewBuilder` is `itemTemplate`, and it has no `Header`, `ItemContainerStyle` or `IncrementalLoadingTrigger`, as
> a list box hasn't. `FlipView` is `Carousel`, and `ItemsView` is `ListBox(items, keySelector, itemTemplate)`: its
> `OnItemInvoked` is `OnItemClick`, its item template returns the item's element with no `ItemContainer` around it,
> and a grid or flow `LayoutKind` is a `GridView`. `RefreshContainer` keeps its name; its `PullDirection` is Avalonia's
> `PullDirection`. `ItemsRepeater` isn't in Isotope yet (Avalonia's is a separate package): use `LazyVStack` or
> `LazyHStack` for a stack, `GridView` for a grid.

### Long lists

For long lists, the lazy stacks build and mount only the items Avalonia shows. `LazyVStack(items, keySelector,
itemTemplate)` and `LazyHStack(...)` take data items, as a typed list box does, and `VirtualList(itemCount, renderItem)`
takes a count and builds an item from its index, for items that come a page at a time or are too many to build up front
(`getItemKey` gives them keys, `itemHeight` a fixed height, `spacing` the gap; a lazy stack's `Spacing` is 8 by default,
as Reactor's). An item's element is built when Avalonia realises a container for it, and reconciled in place on each
render while it is shown; a shown item that moves by key keeps its controls and a component's state. An item that
scrolls out of view is **unmounted**, as upstream's are: its component's cleanups run, and it is mounted afresh if it
comes back. So state that must outlive scrolling belongs above the list, as the stars here do:

<!-- snippet: lazy-stacks -->
```csharp
public sealed record Message(string Id, string From, string Subject);

public static Element Inbox(RenderContext ctx, IReadOnlyList<Message> messages)
{
    var (starred, setStarred) = ctx.UseState(System.Collections.Immutable.ImmutableHashSet<string>.Empty);
    var (range, setRange) = ctx.UseState((First: 0, Last: 0));
    var list = ctx.UseRef<VirtualListRef?>(null);
    return VStack(8,
        // Data items: only the rows in view are built and mounted. A row's state that must outlive scrolling (here,
        // which messages are starred) lives above the list, since a row scrolled out of view is unmounted.
        LazyVStack(messages, m => m.Id, (m, i) => HStack(8,
            CheckBox(starred.Contains(m.Id), on => setStarred(on ? starred.Add(m.Id) : starred.Remove(m.Id)), ""),
            TextBlock(m.From).Width(120),
            TextBlock(m.Subject))).Height(240),
        // An item count and a builder: for items that come a page at a time, or are too many to build up front.
        VirtualList(100_000, i => TextBlock($"Row {i:N0}"), itemHeight: 28,
            @ref: r => list.Current = r,
            onVisibleRangeChanged: (first, last) => setRange((first, last))).Height(240),
        HStack(8,
            Button("Middle", () => list.Current?.ScrollToIndex(50_000)),
            TextBlock($"Showing {range.First:N0} to {range.Last:N0}")));
}
```

A `VirtualList`'s `@ref` receives a `VirtualListRef` after each render: `ScrollToIndex(i)` brings an item into view (and
mounts it; with an `itemHeight`, to the top), and `ScrollOffset` and `RestoreScrollOffset(offset)` save and restore the
scroll position; called on the first render, they scroll once the list is laid out. `onVisibleRangeChanged` is called with the first and last item at least partly in view whenever either changes ((-1, -1)
when none is). An item template that throws while its row is shown gets the in-tree fallback in that row. With
100,000 rows in a 300-high list, mounting takes 14 to 65 ms headless, showing 6 to 48 ms (15 rows built), a render of
the same items 2 to 4 ms, and a keyed reverse 23 to 48 ms (`LazyStackMeasurements`, three invocations of three runs).
Scrolling through 10,000 component rows leaves 15 mounted and about 3 to 5 MiB more memory, where a list box, which keeps
every row it has shown, ends with all 10,000 and about 115 MiB. Use a list box when the rows need selection or must keep
their state out of view, and a lazy stack when there are many. The Avalonia items control's own `ItemsSource` holds
Isotope's internal rows; `.Set(c => ...)` reaches the control.

> **Coming from Reactor?** `LazyVStack`, `LazyHStack` and `VirtualList` keep their names and parameters, but
> `viewBuilder` is `itemTemplate` (as `ListBox<T>`'s). `VirtualList`'s `estimatedItemHeight` and the lazy stacks'
> `EstimatedItemSize` are accepted but do nothing: Avalonia's panel estimates from the items it has measured.
> `VirtualList` returns a `VirtualListElement`, not a component, and `VirtualListRef.Repeater` is `ItemsControl`.

### Layout and accessibility

Layout has upstream's modifiers too: `.Padding(...)` (one value, horizontal and vertical, or per side:
`.Padding(top: 8)`), `.WithBorder("Gray", 2)`, `.BorderBrush(...)`, `.BorderThickness(...)`, `.CornerRadius(...)`,
`.MinWidth`, `.MaxWidth`, `.MinHeight` and `.MaxHeight`, `.Center()`, `.HorizontalContentAlignment(...)`,
`.VerticalContentAlignment(...)` and `.IsVisible(false)` (`.WithBorder` and `.BorderBrush` also take a theme token, as in
[Theme tokens](theme-tokens.md)). A stack, grid or wrap panel has no padding, border or corners
on Avalonia, so one that is given them is mounted inside a `Border` that has them, which takes its margin, size,
alignment and background too. As Reactor's, they do nothing on a flex container (`.FlexPadding(...)` is its padding).

<!-- snippet: layout-modifiers -->
```csharp
public static Element Card(string title, string body, bool selected) =>
    VStack(4,
        TextBlock(title).SemiBold(),
        TextBlock(body).TextWrapping())
        .Padding(12)
        .WithBorder(selected ? "DodgerBlue" : "LightGray", 2)
        .CornerRadius(8)
        .MaxWidth(320);
```

> **Coming from Reactor?** A panel that gains or loses its padding, border width or corner radius between renders is
> mounted again, and the state of the components inside it is lost: give it `.Padding(0)` rather than none. A border
> brush alone draws nothing without a width, so it doesn't need the `Border`, and a brush that comes and goes (a
> selection highlight) keeps the panel. The BiDi-aware
> `MarginInlineStart` family isn't here.

Accessibility has upstream's modifiers on Avalonia's `AutomationProperties`: `.AutomationId(...)` (for UI automation
and tests), `.HelpText(...)` (read after the name), `.LandmarkType(...)` (a region to jump to), `.LiveSetting()`
(announce changes; polite by default), and `.AccessibilityView(...)` with its shortcut `.AccessibilityHidden()`, which
hides a decorative image or icon. On a button with a command, `.HelpText` wins over the command's description, which
comes back when it goes. `.AccentButton()` gives a button the Fluent theme's `accent` class, the accent colour for a
view's main action:

<!-- snippet: accessibility -->
```csharp
public static Element SaveBar(RenderContext ctx)
{
    var (status, setStatus) = ctx.UseState("Not saved");
    return HStack(8,
        Button("Save", () => setStatus("Saved")).AccentButton()
            .AutomationId("SaveButton")
            .HelpText("Saves the document to disk"),
        Image("save.png").Width(16).AccessibilityHidden(),
        TextBlock(status).LiveSetting())
        .LandmarkType(AutomationLandmarkType.Form);
}
```

Another theme may not style the `accent` class, and the button then looks plain. For an app under such a theme,
`.AccentButton(AccentButtonLook.Brushes)` sets the accent brushes on the button itself instead: its normal, pointer-over,
pressed and disabled states take the accent theme tokens (`Theme.Accent`, `Theme.AccentSecondary`, `Theme.AccentTertiary`,
`Theme.AccentDisabled`, and the text-on-accent ones), which follow the theme variant, the app's resources and the
contrast preference. As with the Fluent class, the accent covers a background the element sets itself.
Under the Fluent theme the two looks differ: the tokens are WinUI's accent fill, as Reactor's accent button has it
(with the default accent, `#00589E` with white text in a light theme and `#64BBFF` with dark text in a dark one), and
the Fluent class keeps its own accent (`#0078D7` with white text in both).
`IsotopeApp.AccentButtonLook = AccentButtonLook.Brushes` makes it the look of every `.AccentButton()` that names none
(a change re-renders every host once); the default is the theme's class.

### Reactor's common members

Reactor's common members that Avalonia's controls lack are here with Reactor's names (#223). `.Header("Volume")` on a
slider or a combo box shows the text above it, inside the control, as WinUI's header: the control's template is shown
under a text block, so the control's size, margin, alignment and focus rectangle include the header; it has WinUI's header colours and
names the control for screen readers, unless the app gave it a label (`AutomationProperties.LabeledBy`). `.StepFrequency(5)` moves a slider's
value in steps of 5 from its minimum, for a drag, a click on the track and the arrow keys: Avalonia's slider snaps to its
ticks, so the step is its `TickFrequency` and its `SmallChange` (a `TickFrequency` the element sets wins: the value then
lands on the ticks, and an arrow key moves to the next one); with no
step (0, the default) the value moves freely, as Avalonia's does, where Reactor's default step is 1. A scroll viewer's
`.HorizontalScrollMode(ScrollMode.Disabled)` and `.VerticalScrollMode(...)` turn scrolling off on that axis: Avalonia's
`ScrollViewer` has no scroll mode, so `Disabled` is that axis's scroll bar, `Disabled`, which also makes the content as
wide (or as tall) as the view, where WinUI's keeps the content's size and stops only the user's scrolling. `.SubtleButton()`
is WinUI's subtle button, no fill or border until the pointer is over it: the Fluent theme has no class for it, so its
brushes (the theme's subtle fills and text colours) are set on the button, as `AccentButtonLook.Brushes` does, and the
look named last of the two wins. A text box takes `.AcceptsReturn()` and `.TextWrapping()` for several lines:

<!-- snippet: common-members -->
```csharp
public static Element SettingsPanel(RenderContext ctx)
{
    var (volume, setVolume) = ctx.UseState(50.0);
    var (theme, setTheme) = ctx.UseState(0);
    var (notes, setNotes) = ctx.UseState("");
    return ScrollViewer(VStack(12,
            Slider(volume, 0, 100, setVolume).StepFrequency(5).Header("Volume"),
            ComboBox(["Light", "Dark"], theme, setTheme).Header("Theme"),
            TextBox(notes, setNotes).AcceptsReturn().TextWrapping(),
            Button("Reset", () => setVolume(50)).SubtleButton()))
        .HorizontalScrollMode(ScrollMode.Disabled);
}
```

### Shapes and panels

`Rectangle()` and `Ellipse()` are Avalonia's shapes, with `.Fill(...)`, `.Stroke(...)` (a brush or a colour string)
and `.StrokeThickness(...)` (a stroke is 1 wide unless set, as WinUI's; Avalonia's own is 0); a rectangle's `RadiusX` and `RadiusY` round
its corners. A shape stretches to its box, so
size it. `.Set(c => ...)` is the escape hatch on the control elements (icons and item data have none): it runs on the
Avalonia control after the mount and every update, and a value it writes doesn't come back through the element's
callback. It has the last word: it runs after the element's own members, its children, its modifiers, flyouts and enabled
state, so what it writes wins (Reactor runs it before the children and modifiers;
[what wins](what-wins.md#setters-set) lists the cases). A new action each render means the element is never skipped, so
keep it for what has no member:

<!-- snippet: shapes -->
```csharp
public static Element Legend(string label, string color) =>
    HStack(6,
        (Rectangle() with { RadiusX = 2, RadiusY = 2 }).Size(10, 10).Fill(color),
        Ellipse().Size(10, 10).Stroke(color).StrokeThickness(1.5),
        TextBlock(label).Set(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
```

> **Coming from Reactor?** `.FullDescription(...)` is `.HelpText(...)`, since Avalonia has no full description,
> `.Landmark(...)` is `.LandmarkType(...)` and `.LiveRegion(...)` is `.LiveSetting(...)`; the migration renames them,
> and WinUI's `AutomationLandmarkType` and `AutomationLiveSetting` become Avalonia's (WinUI's `Custom` landmark has none:
> `Region` is the nearest). `.SubtleButton()` isn't here: the Fluent theme has no subtle button. A `.Set` action gets
> the Avalonia control, so WinUI members in it need Avalonia's (`TextWrapping` and `HorizontalScrollBarVisibility` are the
> same; `RadiusX` too). `.PlaceholderText(...)` works on a text box, a combo box and a numeric box, as in Reactor.

`Line(...)` and `Path2D(...)` draw lines and any geometry, with the same `.Fill(...)`, `.Stroke(...)` and
`.StrokeThickness(...)` as the other shapes, and Avalonia's stroke members: `.StrokeDashArray(4, 2)` (dashes and gaps, in
widths of the stroke), `.StrokeDashOffset(...)`, `.StrokeLineCap(...)`, and on a path `.StrokeJoin(...)`,
`.StrokeMiterLimit(...)` and `.FillRule(...)`. A line runs from one point to another in its own box. A path draws a
`Geometry` (`Path2D(geometry)`, or its `Data` member) or path markup (`Path2D("M 0 0 L 40 0 L 20 30 Z")`, its
`PathDataString`), which is parsed when the path mounts and again only when the string changes; markup Avalonia's parser
rejects draws the `Data` instead, or nothing, and logs a warning. Build markup from numbers with the invariant culture,
as the chart below does: under a culture with a decimal comma, `$"{0.5}"` is `0,5`. A fill rule never changes a `Data`
geometry you pass, which may be shared: the path draws a copy of it with that rule.

`Canvas(...)` places each child at `.Canvas(left, top)`, in DIPs from its top left corner, and `.CenterAt(x, y)` centres
a child on a point (`.Canvas(left, top, anchorX, anchorY)` takes another fraction of the child's own size off the
point, so a chart's labels and points need no known size). A child with no position sits at the top left, and a canvas
has no size of its own, so give it one:

<!-- snippet: canvas -->
```csharp
// A line chart of values from 0 to 100, one every 50 DIPs.
public static Element Chart(int[] values) =>
    Canvas(
        Line(0, 100, 200, 100).Stroke("Gray"),
        Path2D("M " + string.Join(" L ", values.Select((v, i) => FormattableString.Invariant($"{i * 50} {100 - v}"))))
            .Stroke("DodgerBlue").StrokeThickness(2),
        Group(values.Select((v, i) =>
            (Element)Ellipse().Size(8, 8).Fill("DodgerBlue").CenterAt(i * 50, 100 - v)).ToArray()),
        TextBlock("Sales").Canvas(left: 4, top: 4))
    .Size(200, 110);
```

`RelativePanel(...)` places children against the panel and each other: `.RelativePanel(name, ...)` names a child and
says where it goes, beside a sibling (`rightOf`, `below`, `leftOf`, `above`), aligned with one (`alignTopWith`,
`alignHorizontalCenterWith`, …) or with the panel (`alignLeftWithPanel`, `alignVerticalCenterWithPanel`, …). A name
that no child of the same panel has is ignored; children placed relative to each other in a circle make the layout
throw, as WinUI's does. `UniformGrid(...)` puts its children in equal cells, row by row; its
`Rows` and `Columns` fix the counts (0 chooses them), and `FirstColumn`, `RowSpacing` and `ColumnSpacing` are
Avalonia's. `UniformGrid(orientation, ...)` is one row or one column of them:

<!-- snippet: relative-panel -->
```csharp
public static Element ProfileCard(string name, string role) =>
    RelativePanel(
        Ellipse().Size(48, 48).Fill("SlateBlue")
            .RelativePanel("avatar", alignLeftWithPanel: true, alignVerticalCenterWithPanel: true),
        TextBlock(name).SemiBold()
            .RelativePanel("name", rightOf: "avatar", alignTopWith: "avatar"),
        TextBlock(role)
            .RelativePanel("role", rightOf: "avatar", below: "name"),
        Button("Follow")
            .RelativePanel("follow", alignRightWithPanel: true, alignVerticalCenterWithPanel: true))
    .Height(64);
```

<!-- snippet: uniform-grid -->
```csharp
public static Element Keypad(Action<string> onKey) =>
    UniformGrid(
        "123456789*0#".Select(c => (Element)Button(c.ToString(), () => onKey(c.ToString()))).ToArray())
    with { Columns = 3, RowSpacing = 4, ColumnSpacing = 4 };

public static Element Toolbar() =>
    UniformGrid(Orientation.Horizontal, Button("Cut"), Button("Copy"), Button("Paste"));
```

> **Coming from Reactor?** `Path2D` keeps Reactor's name: a `Path` factory would hide `System.IO.Path`, which C#
> projects import by default, so `Path.Combine(...)` would fail to compile in every file that imports the factories.
> A line's `X1`, `Y1`, `X2` and `Y2` are Avalonia's `StartPoint` and `EndPoint` (`Line(x1, y1, x2, y2)` still takes the
> four numbers), `.StrokeLineJoin(...)` is `.StrokeJoin(...)`, and Avalonia has one `.StrokeLineCap(...)` for a stroke's
> start, end and dashes, where WinUI has three. A path's `StrokeDashArray` is a list of numbers, not a
> `DoubleCollection`. A canvas's `Width`, `Height` and `Background` are the modifiers, as on any panel.
> `UniformGrid(orientation, items)` builds a `UniformGridElement` (Avalonia's `UniformGrid`), not a `GridElement`; it
> divides the space the same way, except that a hidden child gets no cell (Reactor's Grid kept its track empty). A
> path's `RenderTransform` turns around the middle of its box, Avalonia's `RenderTransformOrigin`, where WinUI's turns
> around the top left corner. A path's fill rule is the markup's own unless set (`F1` markup fills non-zero; Reactor's
> default forced even-odd), and markup with `NaN` or `Infinity` in it is rejected, as WinUI rejects it. `WrapGrid` has no counterpart (Avalonia has no `VariableSizedWrapGrid`): use
> `WrapPanel(...)`, whose `ItemWidth` and `ItemHeight` give every item the same cell. `InterspersedGrid` isn't here:
> build its `Grid`, with a star track for each item and a fixed one for each separator.

### Dialogs

`ContentDialog(title, content, primaryButtonText)` is a modal dialog, Isotope's own (Avalonia's core has none), drawn
inside the window over the dimmed page, which takes no pointer or keyboard input while it is open. It is shown from
state, as Reactor's: `IsOpen` opens and closes it, and a button, Esc or Enter closes it and reports how to `OnClosed`
(a `ContentDialogResult`), which sets the state back. `SecondaryButtonText` and `CloseButtonText` add buttons,
`DefaultButton` is the one Enter presses, drawn in the accent, and `IsPrimaryButtonEnabled` and
`IsSecondaryButtonEnabled` follow the state while it is open. The focus moves into the dialog when it opens and back
when it closes. Its content is reconciled in place, so a component inside keeps its state, and a dialog opened from
inside another opens over it:

<!-- snippet: content-dialog -->
```csharp
public static Element DeleteButton(RenderContext ctx, Action delete)
{
    var (open, setOpen) = ctx.UseState(false);
    return VStack(
        Button("Delete", () => setOpen(true)),
        ContentDialog("Delete the file?", TextBlock("This can't be undone."), "Delete") with
        {
            IsOpen = open,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            OnClosed = result =>
            {
                if (result == ContentDialogResult.Primary) delete();
                setOpen(false);
            },
        });
}
```

> **Coming from Reactor?** WinUI's `ContentDialogButton` and `ContentDialogResult` are Isotope's own enums here
> (`Isotope.UI.Core`), with the same members; the migration rewrites them. As in Reactor, a dialog a button closed opens
> again only when `IsOpen` goes false and then true, and `OnClosed` isn't raised when the dialog goes because its owner
> was unmounted. The dialog isn't a popup of its own, so two can be open at once (WinUI allows one per window): the later
> one is on top. It has no `.Set(...)`, as there is no Avalonia dialog control to run it on, and its card takes theme
> tokens from the window's and the app's resources, and its text the window's font, not the resources or font set on the
> controls around its element (it follows their theme variant and flow direction).

### Command bars

A command bar is Avalonia's `CommandBar`: `CommandBar(primaryCommands, secondaryCommands)` puts the primary commands
in the bar and the secondary ones in the overflow menu its "..." button opens, with `Content` (an element) at its start.
Its items are data, as a menu's are: `CommandBarButton(label, onClick, icon)` or `CommandBarButton(command)`,
`CommandBarToggleButton(label, isChecked, onIsCheckedChanged, icon)` and `CommandBarSeparator()`, updated in place by
position, and a click calls the current render's callback. An icon is the icon data `Icon(...)` shows
(`PathIcon(...)`, `FontIcon(...)`, …). A button's `IsEnabled`, `Description` (its tooltip and help text) and
`KeyboardAccelerators` (the first is its shortcut) are written when they change; a toggle's `IsChecked` is written when
it changes, as a `ToggleButton`'s. `DefaultLabelPosition` puts the labels under the icons, beside them or nowhere, and
`IsOpen` opens the overflow menu, written when it changes. `OnIsOpenChanged` reports the user opening and closing it (not a
change the app wrote), so with both in state the app's value follows the menu, and `true` opens it again after the user
closed it: `CommandBar(...) with { IsOpen = open, OnIsOpenChanged = setOpen }`. A command chosen in the overflow menu
closes it, unless the bar is sticky; Avalonia's other members, such as `IsSticky` and `IsDynamicOverflowEnabled`, are set
with `.Set(b => ...)`:

<!-- snippet: command-bar -->
```csharp
public static Element Toolbar(RenderContext ctx, Action save)
{
    var (bold, setBold) = ctx.UseState(false);
    var saveCommand = ctx.UseCommand(new Command
    {
        Label = "Save", Execute = save, Icon = PathIcon("M5,3H17L21,7V21H3V3H5M7,5V9H15V5H7Z"),
        Accelerator = new(Key.S, KeyModifiers.Control), Description = "Save the file",
    });
    return CommandBar(
        [
            CommandBarButton(saveCommand),
            CommandBarSeparator(),
            CommandBarToggleButton("Bold", bold, setBold, PathIcon("M7,4H13A4,4 0 0,1 13,12H7V4M7,12H14A4,4 0 0,1 14,20H7V12Z")),
        ],
        [CommandBarButton("Settings", () => { })]) with
    {
        Content = TextBlock("notes.txt"),
        DefaultLabelPosition = CommandBarDefaultLabelPosition.Right,
    };
}
```

> **Coming from Reactor?** `AppBarButton`, `AppBarToggleButton` and `AppBarSeparator` are `CommandBarButton`,
> `CommandBarToggleButton` and `CommandBarSeparator`, after Avalonia's controls; `CommandBar` keeps its name, and
> `DefaultLabelPosition` takes Avalonia's `CommandBarDefaultLabelPosition`, with WinUI's members. An item's icon is
> icon data, Reactor's `IconElement` (now `Icon`), not a WinUI symbol name: the migration renames the rest and rewrites
> `icon: "Add"` as `icon: FontIcon("\uE710")`, the symbol's glyph in WinUI's own fonts (see WinUI symbols, above), and
> a glyph already, `icon: "\uE710"`, as `icon: FontIcon("\uE710")`. A button's `AccessKey` is written as its
> `AutomationProperties.AccessKey`, which assistive technology announces, but Alt and the key don't press it: Avalonia's
> access keys come from an underscore in a text, and the button's label isn't one. A shortcut on a secondary command
> works only while the overflow menu is open (it is in the menu's popup). `OnIsOpenChanged` is Isotope's own: Reactor's
> bar has no callback, so its `IsOpen` couldn't follow the user.

A command bar flyout pops a command bar up from a target: `CommandBarFlyout(target, primaryCommands, secondaryCommands)`,
an Avalonia `Flyout` whose content is a `CommandBar` of the same items. The target is mounted as itself. A button target
opens the flyout when it is clicked (it is the button's `Flyout`); any other target opens it only through `IsOpen`, which
is one-shot: it opens the flyout on mount and when it goes from false to true, and false doesn't close it. The user closes
it with a click outside, Escape, or a secondary command, while a primary command leaves it open, as WinUI's do.
`Placement` takes Avalonia's `PlacementMode` (null keeps Avalonia's default), and `.Set(f => ...)` runs on the `Flyout`:

<!-- snippet: command-bar-flyout -->
```csharp
public static Element EditButton(Action<string> edit) =>
    CommandBarFlyout(Button("Edit"),
        [CommandBarButton("Cut", () => edit("cut")), CommandBarButton("Copy", () => edit("copy"))],
        [CommandBarButton("Select all", () => edit("select all"))]);
```

> **Coming from Reactor?** `CommandBarFlyout` keeps its name and members; Avalonia's core has none, and WinUI's
> `CommandBarFlyout` type is Avalonia's `Flyout` here (its `Content` is the `CommandBar`), so a `.Set(...)` that used the
> flyout's own `PrimaryCommands` reaches them through the bar. Reactor's `FlyoutPlacementMode.Auto` is no placement
> (null).

### Drop-down and split buttons

Three buttons open a flyout. `DropDownButton(content, flyout)` opens it when clicked. `SplitButton(content, onClick,
flyout)` has two parts: a click on the primary part calls `onClick` (Avalonia's `Click`), and its arrow opens the flyout.
`ToggleSplitButton(content, isChecked, onIsCheckedChanged, flyout)` is a split button whose primary part stays pressed:
its `isChecked` is controlled, as a `ToggleSwitch`'s is (what the user toggles reaches the callback, and what the state
writes doesn't come back through it), and left out, the control owns it. The flyout is any flyout element, as a context
flyout's: a menu, `MenuItems(...)` (an Avalonia `MenuFlyout`), or a flyout of elements, `ContentFlyout(...)` (an
Avalonia `Flyout`; any other element is a flyout's content too). It is the button's `Flyout`, made once and updated in
place, so an open flyout follows the state and an item calls the current render's callback; `MenuItems(placement, ...)`
and `ContentFlyout(content, placement)` set where it opens. A flyout that `.Set(...)` or a `Flyout(...)` or
`CommandBarFlyout(...)` around the button puts there wins; the button's own is back as soon as the `Flyout` is emptied
(when that wrapper goes, say), and a setter's flyout stays until then. A split button
takes a command too, `SplitButton(command, flyout)` or `.Command(command)`: the primary part runs it (a toggle split
button runs it on each toggle), the whole button, its arrow too, is disabled while it can't run, as Avalonia's is, and the
button's own callback, when set, wins.

<!-- snippet: split-buttons -->
```csharp
public static Element MailToolbar(RenderContext ctx, Action<string> run)
{
    var (bold, setBold) = ctx.UseState(false);
    return HStack(
        DropDownButton("Sort", MenuItems(
            MenuItem("By name", () => run("sort by name")),
            MenuItem("By date", () => run("sort by date")))),
        SplitButton("Send", () => run("send"), MenuItems(
            MenuItem("Send later", () => run("send later")))),
        ToggleSplitButton("Bold", bold, setBold, MenuItems(
            MenuItem("Italic", () => run("italic")))));
}
```

A flyout of elements is reconciled in place too, so a choice made in it shows while it is open:

<!-- snippet: split-button-content-flyout -->
```csharp
public static Element ZoomButton(RenderContext ctx, Action<int> zoom)
{
    var (percent, setPercent) = ctx.UseState(100);
    return SplitButton($"Zoom {percent}%", () => zoom(percent), ContentFlyout(
        VStack(
            Slider(percent, 25, 400, v => setPercent((int)v)),
            Button("Actual size", () => setPercent(100)).IsEnabled(percent != 100))));
}
```

> **Coming from Reactor?** The three keep their names, and `Label` and `ContentElement` are one `Content`, as on the other
> buttons. `Flyout` takes the same elements as Reactor's.

### Password box, calendars and pips pager

Avalonia has no PasswordBox: a password box is a `TextBox` with its `PasswordChar` set. `PasswordBox(text,
onTextChanged, placeholderText)` is Reactor's factory for one, showing `●` for each character; it builds a
`TextBoxElement`, so the text box's modifiers apply, `.PasswordChar('*')` changes the character (or makes any text box a
password box), and `.RevealPassword()` shows the text. The Fluent theme's eye button that shows it while pressed is a
style class: `.Set(tb => tb.Classes.Add("revealPasswordButton"))`. `CalendarDatePicker(selectedDate,
onSelectedDateChanged)` is a date box with a drop-down calendar, and `Calendar(selectedDates, onSelectedDatesChanged)` a
calendar (Reactor's `CalendarView`); both take Avalonia's `DateTime`, not Reactor's `DateTimeOffset`. A calendar's
`.SelectionMode(...)` lets the user pick one date (the default), one range or several, and its callback gets the whole
selection once after each change, a dragged range too. `PipsPager(numberOfPages, selectedPageIndex,
onSelectedPageIndexChanged)` is a row of page pips, with Avalonia's previous and next buttons shown unless
`.IsPreviousButtonVisible(false)` and `.IsNextButtonVisible(false)` hide them.

<!-- snippet: password-calendar-pips -->
```csharp
public static Element Booking(RenderContext ctx)
{
    var (password, setPassword) = ctx.UseState("");
    var (arrival, setArrival) = ctx.UseState<DateTime?>(null);
    var (nights, setNights) = ctx.UseState<IReadOnlyList<DateTime>>([]);
    var (page, setPage) = ctx.UseState(0);
    return VStack(
        PasswordBox(password, setPassword, placeholderText: "Password"),
        CalendarDatePicker(arrival, setArrival).PlaceholderText("Arrival"),
        Calendar(nights, setNights).SelectionMode(CalendarSelectionMode.SingleRange),
        PipsPager(5, page, setPage));
}
```

> **Coming from Reactor?** `PasswordBox` keeps its name and builds a `TextBoxElement`: its `password` and
> `onPasswordChanged` are `text` and `onTextChanged`, and it has no eye button unless the `revealPasswordButton` class
> is added (Reactor's default, `Peek`, had one). `CalendarView` is `Calendar`, and the calendars' `MinDate` and
> `MaxDate` are `DisplayDateStart` and `DisplayDateEnd`, `DateFormat` is `CustomDateFormatString` (a .NET format
> string), and `IsCalendarOpen` is `IsDropDownOpen`. A `CalendarDatePicker` doesn't highlight today unless
> `.IsTodayHighlighted()` is set (Avalonia's default; Reactor's did). A pips pager's `PreviousButtonVisibility` and
> `NextButtonVisibility` are Avalonia's booleans, and Avalonia shows both buttons where WinUI hid them. WinUI-only
> members (`NumberOfWeeksInView`, `IsGroupLabelVisible`, `WrapMode`…) are reported by the migration.

### Flyouts and popups

A flyout pops content up from a target: `Flyout(target, content)` is an Avalonia `Flyout`, and
`MenuFlyout(target, items...)` an Avalonia `MenuFlyout` of menu items (the same `MenuItem(...)`, `ToggleMenuItem`,
`MenuSeparator()`… as a menu bar's). As with the command bar flyout, the target is mounted as itself, a button target
opens the flyout when it is clicked (it is the button's `Flyout`), any other target only through `IsOpen` (a menu flyout
has none: put it on a button, open it with `FlyoutBase.ShowAttachedFlyout(control)`, or use `.ContextFlyout(MenuItems(...))`
for a right-click), and `IsOpen` is one-shot. The
user closes the flyout with a click outside or Escape; `OnOpened` and `OnClosed` (or `.Opened(...)` and `.Closed(...)`)
are raised just after (posted, so a render that opened it has finished) through the current render's element, and
`OnClosed` is the place to set the state that opened it back to false. The content is
mounted with the flyout and reconciled in place on every render, open or closed, so it shows the current state while
it is open and a component inside keeps its own. `Placement` takes Avalonia's `PlacementMode` and `ShowMode` its
`FlyoutShowMode` (null keeps Avalonia's defaults), and `.Set(f => ...)` runs on the `Flyout` or `MenuFlyout`:

<!-- snippet: flyout -->
```csharp
public static Element FilterButton(RenderContext ctx)
{
    var (onlyUnread, setOnlyUnread) = ctx.UseState(false);
    return Flyout(
        Button(onlyUnread ? "Filter: unread" : "Filter"),
        VStack(8,
            TextBlock("Show"),
            CheckBox(onlyUnread, setOnlyUnread, "Only unread")))
        with { Placement = PlacementMode.Bottom };
}
```

<!-- snippet: menu-flyout -->
```csharp
public static Element SortButton(Action<string> sort) =>
    MenuFlyout(Button("Sort"),
        MenuItem("By name", () => sort("name")),
        MenuItem("By date", () => sort("date")),
        MenuSeparator(),
        ToggleMenuItem("Descending"));
```

`.AttachedFlyout(...)` gives a control its flyout as a modifier, with no wrapper: on a button it is the button's own
`Flyout`, which a click opens, and on any other control Avalonia's `FlyoutBase.AttachedFlyout`, which
`FlyoutBase.ShowAttachedFlyout(control)` opens (from `.OnTapped(...)`, say). `MenuItems(...)` makes it a menu and
`ContentFlyout(...)` a flyout of elements; any other element is a flyout's content. As with the wrappers, its content is
reconciled in place on every render, and the flyout is taken off with its modifier or its control. A `Flyout(...)`,
`MenuFlyout(...)` or `CommandBarFlyout(...)` around the same control writes the same slot and wins, and a setter's flyout
wins over both:

<!-- snippet: attached-flyout -->
```csharp
public static Element Total(decimal total, string breakdown) =>
    TextBlock($"Total: {total:0.00}")
        .Background(Brushes.Transparent) // the whole block takes the tap, not only its letters
        .AttachedFlyout(ContentFlyout(TextBlock(breakdown)))
        .OnTapped((sender, _) => FlyoutBase.ShowAttachedFlyout((Control)sender));
```

`ContentFlyout(content, placement)` describes a flyout of elements without a target, for a flyout slot:
`.ContextFlyout(ContentFlyout(...))` opens it on a right-click or the menu key, as `.ContextFlyout(MenuItems(...))` opens
a menu (any other element there is a flyout's content too, as in Reactor), and a drop-down or split button's `flyout`
takes it (see drop-down and split buttons above). A control can have both a flyout and a context flyout, and each is taken off, with its content unmounted, when
its element goes or the control is unmounted:

<!-- snippet: content-flyout -->
```csharp
public static Element Row(string name, Action<string> rename) =>
    TextBlock(name).ContextFlyout(ContentFlyout(
        Component(ctx =>
        {
            var (text, setText) = ctx.UseState(name);
            return HStack(8, TextBox(text, setText), Button("Rename", () => rename(text)));
        })));
```

> **Coming from Reactor?** `Flyout`, `MenuFlyout` and `ContentFlyout` keep their names; `Flyout`'s `FlyoutContent` is
> `Content`, as Avalonia's `Flyout` has it, and the migration renames it. `ShowMode` takes Avalonia's `FlyoutShowMode`,
> which has no `Auto` (null). `AreOpenCloseAnimationsEnabled` isn't here, and `OverlayInputPassThroughElement` is set on
> the Avalonia flyout with `.Set(...)`, as a control (an element ref's). Reactor's `.WithFlyout(...)` is
> `.AttachedFlyout(...)`, after the Avalonia property it writes, and the migration renames it. As in Reactor, a menu flyout on a target that isn't a
> button is its attached flyout, which only `FlyoutBase.ShowAttachedFlyout(control)` opens, and `OnClosed` isn't raised when the flyout goes because its
> element or its target was unmounted. Avalonia's `ToggleButton`, `RepeatButton` and `HyperlinkButton` are buttons, so
> a click on one opens its flyout too (WinUI's aren't, so Reactor gave them an attached flyout).

A popup shows content above the page at its own place in the tree: `Popup(child, isOpen, onClosed)` is an Avalonia
`Popup`, which takes no room (a stack's spacing still counts it), with its child's top left corner where the popup is
laid out, moved by `.Offset(horizontal, vertical)`, as WinUI's. `IsOpen` is written when it changes, as an input's value
is, and `.IsLightDismissEnabled()` lets a click outside close it. Its closing raises `OnClosed` (and `.Closed(...)`),
posted as a flyout's is: set the state back to false there, or the popup stays closed while the state stays true. Its child is reconciled in place on
every render, open or closed. `.Set(p => ...)` runs on the `Popup` after the element's own writes, so it can place it
elsewhere (Avalonia's `Placement` and `PlacementTarget`):

<!-- snippet: popup -->
```csharp
public static Element SavedNotice(RenderContext ctx)
{
    var (open, setOpen) = ctx.UseState(false);
    return VStack(
        Button("Save", () => setOpen(true)),
        Popup(
            Border(TextBlock("Saved")).Padding(12).Background("#F0F0F0").CornerRadius(4),
            open,
            () => setOpen(false))
            .IsLightDismissEnabled()
            .Offset(0, 4));
}
```

> **Coming from Reactor?** `Popup` keeps its name and members. Reactor's puts WinUI's popup in a `StackPanel`; Isotope
> mounts the Avalonia `Popup` itself, so `.Set(...)`, a ref and the modifiers reach it. `IsOpen` is written only when it
> changes: Reactor's writes it whenever the popup's own differs, so a popup the user dismissed opened again on the next
> render while the state stayed true. For `.LightDismiss()`, obsolete in Reactor, use `.IsLightDismissEnabled()`.

### Input events

Input events chain onto any element too, named after Avalonia's events: `.OnPointerPressed(...)`,
`.OnPointerReleased(...)`, `.OnPointerMoved(...)`, `.OnPointerEntered(...)`, `.OnPointerExited(...)`,
`.OnPointerCaptureLost(...)`, `.OnPointerWheelChanged(...)`, `.OnTapped(...)`, `.OnDoubleTapped(...)`,
`.OnRightTapped(...)`, `.OnHolding(...)`, `.OnKeyDown(...)`, `.OnKeyUp(...)`, `.OnTextInput(...)`, `.OnGotFocus(...)`,
`.OnLostFocus(...)` and `.OnSizeChanged(...)`. A handler gets the element's control and Avalonia's event args
(`PointerPressedEventArgs`, `TappedEventArgs`, `KeyEventArgs`, …). The latest render's handler is the one called, so it
sees that render's state with no ref: the control is subscribed once, and a render only swaps the handler. A handler the
element drops is unsubscribed, and so is every handler when the control goes. The events of the controls inside reach
it as Avalonia routes them (all but entering, leaving and size, which are the control's own), so `e.Handled` stops one
there; and a control that handles an event itself doesn't pass it on (a button's press, a text box's arrows), except
for typed text on the control itself: `.OnTextInput` on a text box sees what the box takes, as WinUI's
`CharacterReceived` does (`e.Handled` is then true), while the elements around it don't.

<!-- snippet: input-events -->
```csharp
public static Element Cell(RenderContext ctx)
{
    var (pressed, setPressed) = ctx.UseState(false);
    var (flagged, setFlagged) = ctx.UseState(false);
    var (opened, setOpened) = ctx.UseState("");
    return Border(TextBlock(flagged ? "F" : opened))
        .Size(40, 40)
        .Background(pressed ? Brushes.LightGray : Brushes.Gray)
        .OnPointerPressed((_, _) => setPressed(true))
        .OnPointerReleased((_, _) => setPressed(false))
        .OnPointerExited((_, _) => setPressed(false))
        .OnTapped((_, e) => setOpened(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "all" : "one"))
        .OnRightTapped((_, e) =>
        {
            setFlagged(!flagged); // the latest render's handler, so the latest flagged
            e.Handled = true;
        });
}
```

`.OnRightTapped` is called on every right-click, and `.OnTapped` on every left click but a double-click's second, which
is an `.OnDoubleTapped`: a double-click is a tap and a double tap, as in WinUI. Avalonia's own `Tapped`, `DoubleTapped`
and `RightTapped` measure a second click inside the double-click time against the first, and raise nothing when the
control under the pointer changed in between (the first click re-rendered it, as opening or flagging a cell does) or the
pointer moved. Here each click is measured on its own: an element that saw the first press gets the double tap, and a
control the first click put there gets a tap. Where Avalonia does raise its event, that is the one handlers get, so a
control inside that handles it still stops them. A touch or pen tap is Avalonia's. `.OnHolding` is a touch or pen held still: a mouse doesn't hold, unless the control the pointer presses sets
Avalonia's `InputElement.IsHoldWithMouseEnabled`. A panel or border with no background isn't hit where it has no child,
as in WinUI, so give it `.Background(Brushes.Transparent)`; a shape with a pointer handler and no fill gets a transparent
one, as in Reactor. Keys reach the element with focus and the elements around it:

<!-- snippet: key-events -->
```csharp
public static Element Composer(RenderContext ctx, Action<string> send)
{
    var (draft, setDraft) = ctx.UseState("");
    return TextBox(draft, setDraft, placeholderText: "Message")
        .OnKeyDown((_, e) =>
        {
            if (e.Key != Key.Enter) return;
            send(draft);
            setDraft("");
            e.Handled = true;
        });
}
```

> **Coming from Reactor?** The modifiers keep Reactor's names where they are Avalonia's events, with Avalonia's args:
> `e.GetCurrentPoint(control).Properties.IsRightButtonPressed` reads as before, `e.Key` is Avalonia's `Key`
> (`Key.Enter`, `Key.D1`), and a tap's `e.KeyModifiers` takes the place of WinUI's key-state query. `OnLongPress` is
> `.OnHolding` (its `e.HoldingState` is `Started` when Reactor's gesture began), `OnCharacterReceived` is `.OnTextInput`
> (`e.Text` is a string), `OnPointerCanceled` is `.OnPointerCaptureLost`, and `OnDoubleTap` is `.OnDoubleTapped`: the
> migration reports each for a hand fix (ISOMIG007).

### Gestures and key preview

Gestures and key preview keep Reactor's names, since Avalonia has no events by them (#180): `.OnPan(...)`,
`.OnPinch(...)` and `.OnRotate(...)` take Reactor's handlers, of a `PanGesture`, `PinchGesture` or `RotateGesture`
(`using Isotope.UI.Input;`), called with the phases `Began`, `Changed`, `Ended`. A pan is any pointer (the mouse's main
button, a touch, a pen) moved past the tap distance, captured until it goes up, with its `Translation` from where it went
down; a pinch or a rotation is two touch or pen contacts, through Avalonia's `PinchGestureRecognizer`, its angle clockwise
positive. Avalonia has no inertia, so `withInertia` does nothing. `.OnPreviewKeyDown(...)` and `.OnPreviewKeyUp(...)` get
a key in its tunnelling phase, before the focused control does, and `.IsHoldWithMouseEnabled()` lets a mouse hold for
`.OnHolding`, as Reactor's `OnLongPress(enableMouseEmulation: true)` did. Build a dragged position from the pan's total
translation and where the last pan ended:

<!-- snippet: gestures -->
```csharp
public static Element DraggableCard(RenderContext ctx)
{
    var (rest, setRest) = ctx.UseState(new Point(0, 0)); // where the last pan left the card
    var (drag, setDrag) = ctx.UseState(new Point(0, 0)); // the pan in progress
    return Border(TextBlock("Drag me"))
        .Size(120, 80)
        .Background(Brushes.SteelBlue)
        .Margin(rest.X + drag.X, rest.Y + drag.Y, 0, 0)
        .OnPan(
            onChanged: g => setDrag(g.Translation),
            onEnded: g =>
            {
                setRest(new Point(rest.X + g.Translation.X, rest.Y + g.Translation.Y));
                setDrag(new Point(0, 0));
            });
}
```

### Drag and drop

Drag and drop keep Reactor's shapes over Avalonia's `DragDrop` (#188, `using Isotope.UI.Input;`). `.OnDragStart(() => payload)`
makes an element a drag source: a press moved past the tap distance starts a drag carrying the payload, and `onEnd` gets
the operation the target took. `.OnDrop<TElement, TPayload>(payload => ...)` makes one a target for payloads of that type,
and `.OnDrop(args => ...)`, `.OnDragEnter`, `.OnDragOver` and `.OnDragLeave` (Avalonia's event names) get a
`DragTargetArgs`, with the data, the position and the operation, which a handler may change or refuse. The operation is
the best both sides allow: move, then copy, then link. Within the app the target gets the source's own `DragData`;
another app gets its text.

<!-- snippet: drag-drop -->
```csharp
public static Element Board(RenderContext ctx)
{
    var (todo, setTodo) = ctx.UseState<string[]>(["Write", "Test"]);
    var (done, setDone) = ctx.UseState<string[]>([]);
    return HStack(16,
        VStack(todo.Select(task => (Element)Border(TextBlock(task)).Padding(8).Background(Brushes.LightGray)
                .OnDragStart(() => task, DragOperations.Move))
            .ToArray()).Width(120),
        VStack(done.Select(task => (Element)TextBlock(task)).ToArray()).Width(120).Height(200)
            .Background(Brushes.Transparent)
            .OnDrop<StackPanelElement, string>(task =>
            {
                setTodo(todo.Where(t => t != task).ToArray());
                setDone([.. done, task]);
            }));
}
```

More factories arrive with their controls. The [guide's index](README.md) lists every area and where it is
described.

## A counter

The state is a number, `UseState` holds it, and the button's click sets it. Setting it asks for a render, which builds
the new description, and Isotope updates the text block's text in place.

<!-- snippet: counter -->
```csharp
public static Element Counter(RenderContext ctx)
{
    var (count, setCount) = ctx.UseState(0);
    return VStack(
        TextBlock($"Clicked {count} times"),
        Button("Click", () => setCount(count + 1)));
}
```

## A todo app

A controlled text box (`UseState`), the list in a reducer (`UseReducer`), keyed rows that are components with their own
state, a derived count (`UseMemo`), an accent from a context (`UseContext`) and a flexbox layout. The rows are keyed
by the todo's id, so when the list is reversed each row keeps its controls and its own toggle count.

<!-- snippet: todo -->
```csharp
public sealed record Todo(int Id, string Title, bool Done);

private enum TodoAction { Add, Toggle, Remove, Reverse }

private sealed record TodoCommand(TodoAction Action, int Id = 0, string Title = "");

private sealed record TodoState(Todo[] Items, int NextId);

private static TodoState Reduce(TodoState s, TodoCommand c) => c.Action switch
{
    TodoAction.Add => s with { Items = [.. s.Items, new Todo(s.NextId, c.Title, false)], NextId = s.NextId + 1 },
    TodoAction.Toggle => s with { Items = s.Items.Select(t => t.Id == c.Id ? t with { Done = !t.Done } : t).ToArray() },
    TodoAction.Remove => s with { Items = s.Items.Where(t => t.Id != c.Id).ToArray() },
    TodoAction.Reverse => s with { Items = Enumerable.Reverse(s.Items).ToArray() },
    _ => s,
};

/// <summary>The accent behind the title, provided by the app.</summary>
public static readonly Context<IBrush?> Accent = new(null);

public static Element TodoApp(RenderContext ctx)
{
    var (draft, setDraft) = ctx.UseState("");
    var (state, dispatch) = ctx.UseReducer<TodoState, TodoCommand>(Reduce, new TodoState([], 1));
    // One dependency, the array, compared by reference: the reducer returns a new array on every change.
    var left = ctx.UseMemo(() => state.Items.Count(t => !t.Done), (object)state.Items);
    var accent = ctx.UseContext(Accent);

    void Add()
    {
        if (draft.Trim().Length == 0) return;
        dispatch(new TodoCommand(TodoAction.Add, Title: draft.Trim()));
        setDraft("");
    }

    return FlexColumn(
        TextBlock("Todos").Background(accent),
        FlexRow(
            TextBox(draft, setDraft, placeholderText: "What needs doing?").Flex(grow: 1),
            Button("Add", Add)) with { ColumnGap = 8 },
        VStack(4, state.Items
            .Select(t => (Element)Component(c => TodoRow(c, t, dispatch)).WithKey("todo-" + t.Id))
            .ToArray()).Flex(grow: 1),
        FlexRow(
            TextBlock($"{left} of {state.Items.Length} left").Flex(grow: 1),
            Button("Reverse", () => dispatch(new TodoCommand(TodoAction.Reverse))))
            with { ColumnGap = 8, AlignItems = FlexAlign.Center })
        with { RowGap = 8, FlexPadding = new Thickness(12) };
}

// One row: its own hook state (how many times it was toggled), which stays with the row when the list reorders.
private static Element TodoRow(RenderContext ctx, Todo todo, Action<TodoCommand> dispatch)
{
    var (toggles, setToggles) = ctx.UseState(0);
    return FlexRow(
        TextBlock((todo.Done ? "[x] " : "[ ] ") + todo.Title).Flex(grow: 1),
        TextBlock($"toggled {toggles}"),
        Button(todo.Done ? "Undo" : "Done", () =>
        {
            setToggles(toggles + 1);
            dispatch(new TodoCommand(TodoAction.Toggle, todo.Id));
        }),
        Button("Remove", () => dispatch(new TodoCommand(TodoAction.Remove, todo.Id))))
        with { ColumnGap = 8, AlignItems = FlexAlign.Center };
}
```

## The hooks

Hooks are called at the top of a component, in the same order on every render.

### UseState

A value the component keeps between renders, and a setter that asks for a render when the value changes.

<!-- snippet: use-state -->
```csharp
public static Element Toggle(RenderContext ctx)
{
    var (on, setOn) = ctx.UseState(false);
    return Button(on ? "On" : "Off", () => setOn(!on));
}
```

### UseReducer

State changed by actions: the reducer takes the state and an action and returns the next state.

<!-- snippet: use-reducer -->
```csharp
public static Element Stepper(RenderContext ctx)
{
    var (value, dispatch) = ctx.UseReducer<int, string>(
        (n, action) => action == "+" ? n + 1 : n - 1, 0);
    return HStack(
        Button("-", () => dispatch("-")),
        TextBlock(value.ToString()),
        Button("+", () => dispatch("+")));
}
```

### UseEffect

Work done after the render is applied, such as subscribing to something outside the component. The function it
returns cleans up. The effect runs again when a dependency changes, and the cleanup runs first.

<!-- snippet: use-effect -->
```csharp
public sealed class Ticker
{
    public event Action<int>? Ticked;
    public void Tick(int n) => Ticked?.Invoke(n);
}

public static Element LastTick(RenderContext ctx, Ticker ticker)
{
    var (last, setLast) = ctx.UseState(0);
    ctx.UseEffect(() =>
    {
        ticker.Ticked += setLast;               // runs after the render is applied
        return () => ticker.Ticked -= setLast;  // on unmount, or before re-running for a new ticker
    }, ticker);
    return TextBlock($"Last tick: {last}");
}
```

### UseMemo

A derived value, computed again only when a dependency changes.

<!-- snippet: use-memo -->
```csharp
public static Element Search(RenderContext ctx, string[] names)
{
    var (query, setQuery) = ctx.UseState("");
    var matches = ctx.UseMemo(
        () => names.Where(n => n.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray(),
        query, names);
    return VStack(
        TextBox(query, setQuery, placeholderText: "Search"),
        TextBlock($"{matches.Length} of {names.Length} match"));
}
```

### UseMemoCells

The cells of a long list or grid, built again only for the items that changed. `ctx.UseMemoCells(items, builder,
dependencies...)` (in `Isotope.UI.Hooks`) calls `builder(item, index)` for each item on the first render; after that, an
item equal to the last render's (`Equals`) keeps the cell built for it, and when nothing changed the same array comes
back, so the panel skips its children. A new dependency builds every cell again. Everything the builder captures that
can change is a dependency: Reactor's analyzer that catches a missing one (`REACTOR_HOOKS_007`) isn't in Isotope, so
list them yourself.

<!-- snippet: use-memo-cells -->
```csharp
public sealed record StockPrice(string Symbol, decimal Price);

public static Element Quotes(RenderContext ctx, IReadOnlyList<StockPrice> quotes, string currency)
{
    // A quote equal to the last render's keeps its cell; only the changed ones are built again.
    // currency is captured by the builder, so it is a dependency: a new one builds every cell.
    var rows = ctx.UseMemoCells(quotes, (q, _) => TextBlock($"{q.Symbol} {q.Price} {currency}"), currency);
    return VStack(rows);
}
```

Two variants, as in Reactor. `UseMemoCellsByKey(items, keySelector, builder, dependencies...)` matches cells by key
instead of position, so inserting, removing or reordering items rebuilds only the new ones (give the cells
`.WithKey(...)` too, and the panel moves their controls rather than rewriting them). A reused cell keeps what it was
built with, so its builder shouldn't show the index it is given. `UseMemoCellsByIndex(items, changedIndices, builder,
dependencies...)` takes the indices that changed from the caller (a ticker that knows which rows ticked) and builds only
those; the panel then visits only those cells, when the array is the panel's whole children (`VStack(cells)`, not
`VStack(header, ..cells)`) and no cell is `null`, `Empty()` or a group (the panel then takes a copy). Otherwise every
child is walked, with the same result.

A cell that holds a theme token in its resource overrides (`.Resources(r => r.Set(key, Theme.*))`) makes `UseMemoCells`
return a new array, and `UseMemoCellsByIndex`'s panel walk every child, as Reactor's do. `Theme.NotifyResourcesChanged()`
and a change of contrast or accent build every cell again, so a token a builder resolves (`ThemeRef.Resolve`,
`ThemeResource.Brush`) is resolved again, as it is in a memoized component; bound tokens (`.Foreground(Theme.*)`) follow
by themselves. Class components call the same hooks on `this`.

### UseCallback

A delegate that stays the same object until a dependency changes. Everything it captures that can change is a
dependency.

<!-- snippet: use-callback -->
```csharp
public static Element SaveButton(RenderContext ctx, string draft, Action<string> save)
{
    // The same delegate on every render until draft changes, so a memoized child that takes it can skip.
    var onSave = ctx.UseCallback(() => save(draft), draft, save);
    return Button("Save", onSave);
}
```

### UseRef

A mutable box that keeps its value between renders. Changing it doesn't ask for a render.

<!-- snippet: use-ref -->
```csharp
public static Element RenderCounter(RenderContext ctx)
{
    var renders = ctx.UseRef(0);
    renders.Current++; // a ref keeps a value between renders and never asks for one
    var (clicks, setClicks) = ctx.UseState(0);
    return Button($"Rendered {renders.Current} times", () => setClicks(clicks + 1));
}
```

### UseContext

A value provided to a subtree with `.Provide(context, value)`, read anywhere below it. Outside any provider it is the
context's default.

<!-- snippet: use-context -->
```csharp
public static readonly Context<string> Greeting = new("Hello");

public static Element Greeter(RenderContext ctx) => TextBlock($"{ctx.UseContext(Greeting)}, world");

public static Element Greeters(RenderContext ctx) => VStack(
    Component(Greeter),
    Component(Greeter).Provide(Greeting, "Bonjour"));
```

### UseElementRef

A ref to the control an element mounts as, for what the elements don't cover: focusing a text box, reading a control's
size. `.Ref(ref)` attaches it to an element; the ref holds the control while it is mounted, moves to a control that
replaces it, and is null before and after. `FocusManager.Focus(ref)` (in `Isotope.UI.Input`, with `Isotope.UI.Hooks` for
the hooks) focuses it, and takes Avalonia's `NavigationMethod` where Reactor's took WinUI's `FocusState`. Two other
namespaces have a `FocusManager`, as Reactor's: `Isotope.UI.Hooks` (the one `UseFocus` returns,
[platform hooks](platform-hooks.md#focus)) and Avalonia's `Avalonia.Input`. A file that imports one of them as well
names this one with an alias, as this page's examples do: `using FocusManager = Isotope.UI.Input.FocusManager;`.

<!-- snippet: use-element-ref -->
```csharp
public static Element SearchBox(RenderContext ctx)
{
    var box = ctx.UseElementRef<TextBox>(); // the same ref on every render
    var (query, setQuery) = ctx.UseState("");
    var (width, setWidth) = ctx.UseState("");
    return VStack(
        TextBox(query, setQuery, placeholderText: "Search").Ref(box),
        HStack(
            Button("Focus", () => FocusManager.Focus(box)),
            Button("Measure", () => setWidth($"{box.Current?.Bounds.Width:F0} wide"))),
        TextBlock(width));
}
```

A component's effects run after its render and before what it rendered mounts, as Reactor's do, so on the first render an
effect sees the ref still null. To focus a control as it appears, use `ctx.UseElementFocus()`: it returns a ref and a
`RequestFocus` that focuses it once the render is applied, and an effect may call it. For a form's focus order, and to
keep the focus inside a dialog, see `UseFocus` and `UseFocusTrap` ([platform hooks](platform-hooks.md#focus)).

`.OnMount(action)` runs once with the control when it mounts, after its children and before it is put in its parent, so
it isn't in a window yet (no focus, no size there); `.OnUnmount(action)` runs once when it goes (removed, replaced by
another kind of control, or its host disposed), before its children, with the latest render's delegate. Neither runs
when a keyed list moves the control.

<!-- snippet: on-mount -->
```csharp
public static Element NameField(RenderContext ctx, Action<string> log)
{
    var (name, setName) = ctx.UseState("Untitled");
    return TextBox(name, setName)
        .OnMount(c => ((TextBox)c).SelectAll())      // once, when the text box is created
        .OnUnmount(_ => log($"closed with {name}")); // once, when it goes: the latest render's
}
```

### Async data

`UseResource` reads data asynchronously, `UseMutation` writes it, and `UseInfiniteResource` reads a long list a page
at a time. Each one cancels work that's no longer needed, caches what it read, and renders the component again when a
result arrives. See [Async data](async-data.md).

### Platform hooks

The theme, the accessibility settings, the window and the displays, with Reactor's names: `UseColorScheme`,
`UseIsDarkTheme`, `UseHighContrast`, `UseHighContrastScheme`, `UseReducedMotion`, `UseWindow`, `UseWindowSize`,
`UseBreakpoint`, `UseWindowState`, `UseIsActive`, `UseWindowPosition`, `UseDpi`, `UseDisplays`, `UseClosingGuard` and
`UseIsCovered`. Each reads its value during the render and re-renders the component when it changes. `UseAnnounce` has
screen readers announce a message. `UseOpenWindow`, `UseWindowDragMove` and `UseWindowAspectRatio` open, move and shape
windows. See [Platform hooks](platform-hooks.md) for what each returns, examples, and what differs from Reactor.

## Running an app

An app is a root component in a window. With the `Isotope.UI.Avalonia.Desktop` package, one line in `Program.cs`
starts it, as in Reactor (`using Isotope.UI;`; top-level statements are fine):

<!-- snippet: run-app -->
```csharp
IsotopeApp.Run<CounterApp>("Counter", width: 400, height: 300);
```

Here the root is a class component:

<!-- snippet: counter-app -->
```csharp
public sealed class CounterApp : Component
{
    public override Element Render()
    {
        var (count, setCount) = UseState(0);
        return VStack(
            TextBlock($"Clicked {count} times"),
            Button("Click", () => setCount(count + 1)));
    }
}
```

`IsotopeApp.Run("Counter", Counter, width: 400, height: 300)` does the same for a function component. Both build the
default app builder, `IsotopeApp.CreateDefaultAppBuilder()` (Avalonia's platform detection and the Fluent theme), open
one window and run until it closes, then return the exit code. Their other parameters are Reactor's: `fullScreen`,
`icon` and `configure`, which gets the window's `IsotopeHostControl` before the root mounts. The icon is a factory,
`icon: () => new WindowIcon("app.ico")`, called when the window opens, because Avalonia can only build a `WindowIcon`
once the platform is set up. On Windows, a `Main` on an MTA thread (top-level statements, an async `Main`) is moved
to an STA thread, as Reactor does, because the clipboard and drag-and-drop need one.

**Desktop only for now:** Windows, macOS and Linux, with Avalonia's classic desktop lifetime. The browser and mobile
lifetimes aren't hosted yet.

An app that sets Avalonia up itself (its own `Application`, resources or theme) passes its `AppBuilder` instead:
`IsotopeApp.Run(builder, title, root, args)`, or `IsotopeApp.Run<TRoot>(builder, title, args)`, with the same options.
These need only the `Isotope.UI.Avalonia` library. The sample app ([`samples/Isotope.UI.Samples`](../../samples/Isotope.UI.Samples/Program.cs))
does this with the counter and the todo app. Run it with `dotnet run` in that folder.

Coming from Reactor: `Run` returns the exit code (Reactor's returns nothing, so its calls compile as they are), the
default title is "Isotope App", `configure` gets an `IsotopeHostControl` (Reactor's `ReactorHost`), and an icon is
`() => new WindowIcon(path)` (Reactor's `WindowIcon.FromPath(path)`). The `WindowSpec` overloads and the multi-window
`Run(Action<ReactorAppContext>)` aren't here yet.

`IsotopeApp.OpenWindow(title, root)` opens another window, with the same options and an optional `key`, which
`IsotopeApp.FindWindow(key)` finds it by while it is open (Reactor's `WindowSpec.Key` and `FindWindow`); a component
keeps one open with [`UseOpenWindow`](platform-hooks.md#more-windows). `IsotopeApp.Windows` lists the
windows `IsotopeApp` opened that are still open, in the order they opened (a snapshot, readable from any thread), and
`IsotopeApp.PrimaryWindow` is the first of them: the window `Run` opened, or once that closes the next one still open,
as Reactor's. They are Avalonia's `Window`, as `UseWindow()` returns, so Reactor's `PrimaryWindow.NativeWindow` and
`PrimaryWindow.Host.Window` are `PrimaryWindow` itself, and a window's `Closed`, `Activate()` and `Close()` are
Avalonia's (Isotope's `IsotopeWindow` is never created). A window the app builds itself isn't listed; Avalonia's
lifetime lists every window. A host's `Reconciler` is public, as Reactor's, so `configure: host => ...(host.Reconciler)`
compiles; Isotope's reconciler takes no registrations, though: a control is registered once for every host, by its
descriptor ([Writing controls](writing-controls.md)).

The window's content is an `IsotopeHostControl` (`using Isotope.UI.Hosting;`), which can also hold a root component
anywhere in an existing Avalonia layout. It renders on Avalonia's dispatcher: however many state changes arrive before
a pass runs, the root renders once. Leaving the visual tree doesn't unmount it; `Dispose` does.

Elements are plain data, so work done in a task can build elements and hand them back, through a state setter for
example. Making an element registers nothing with Avalonia: a control's properties are registered when its first
element mounts, on the UI thread. Avalonia objects you make yourself, such as a brush, a `TextDecorationCollection` or a
control, are different: the first one of a type registers its properties, which Avalonia expects on one thread. Make
those on the UI thread, or once up front, and share them.

When a render throws, the host's `RenderErrorHandler` is told (or `IsotopeApp.DefaultRenderErrorHandler`, for every
host that has none), and what it returns is shown instead. With no handler, or one that returns `null`, the exception
is shown.

- **A child component that throws** while it renders, or in an effect that render runs, is replaced in its own place.
  The rest of the window keeps its controls and state. The handler gets `IsHostLevel` false, with the source
  `ComponentRender` or `Effects`, and what it returns fills that component's place. Each later render of the
  component tries it again: a change of its own state, or a render of its parent that renders it again (a function
  component always is; a memo component when its dependencies change, a class component when its props do).
- **The root's render, its effects, or a control that fails to mount or update** replaces the host's whole content
  (`IsHostLevel` true). The next state change renders again.
- **A handler that throws, or whose element throws,** gets a neutral "Something went wrong." in that place instead. A
  handler that calls `error.Propagate()` gets nothing shown, and the exception is rethrown out of the dispatcher.
- **An [error boundary](error-boundaries.md)** shows a fallback of your own for its part of the tree. The handler isn't
  told about an error a boundary caught.

<!-- snippet: host-control -->
```csharp
// A root component inside any Avalonia layout: here, a window's content.
var host = new IsotopeHostControl(Counter)
{
    // Optional: what to show when a render throws (null keeps the built-in panel with the exception).
    RenderErrorHandler = error => TextBlock($"Something broke: {error.Exception.Message}"),
};
window.Content = host;

// When it's no longer needed: unmounts the tree and runs the effects' cleanups.
host.Dispose();
```
