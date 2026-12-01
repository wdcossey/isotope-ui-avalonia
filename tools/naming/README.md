# The rename table

`renames.json` maps Reactor's names to Isotope's Avalonia names (#31). The library's tests check the code against it
(`tests/Isotope.UI.Avalonia.Tests/RenameTableTests.cs`), and the Reactor migration analyzer (#33) reads it to rewrite
Reactor code. Change it in the same commit as the code it describes.

## The naming rule

A member of an element record has Avalonia's name when it is one of these, on the record's Avalonia control:

- a property or an event (`Text`, `Minimum`, `IsChecked`, `Content`);
- `On` plus an event, for a callback (`OnClick` for `Click`, `OnTextChanged` for `TextChanged`);
- `On` plus a property plus `Changed`, for a value's callback (`OnSelectedIndexChanged`, `OnIsExpandedChanged`).

The generator maps members by these names, so a record that follows the rule needs no `[WrapAlias]`. A member with no
Avalonia counterpart keeps Reactor's name and gets a `kept` entry that says why; one that Isotope added, with no
Reactor or Avalonia counterpart, gets an `isotope-only` entry. Factory parameters are the members'
names in camel case (`text`, `onTextChanged`).

Types, factories and modifiers follow Avalonia too (#46):

- a record is named after its control, `{Control}Element` (`TabControlElement`), or `{Control}Data` for an item's data
  (`TabItemData`);
- a factory that builds a record is named after the record's control (`TabControl`, `TabItem`);
- a renamed modifier takes the name of the Avalonia property it sets (`HorizontalAlignment`, `ContextFlyout`), or `On`
  plus the Avalonia event it handles (`OnHolding` for `Holding`, #172).

A name that doesn't follow them has a `kept` entry that says why: Avalonia has no counterpart (`ThreeStateCheckBox`,
`FlexElement`), Avalonia's name would give another Reactor name a new meaning (`MenuBar`, `MenuFlyoutContentElement`),
or the developer chose to keep it (`VStack` and `HStack`, Reactor's shortcuts for a `StackPanel`).
`RenameTableTests` checks every record and factory against these rules.

**One Reactor name for each Isotope name** (spike K, #163; #215): a reverse migration (Isotope to Reactor) could rename
each Isotope name back by name, except the ones that several Reactor names map to: `ProgressBar` is Reactor's
`Progress` and `ProgressRing(value)`, and `HorizontalAlignment` is Reactor's `HorizontalAlignment` and its shorthand
`HAlign`. `RenameTableTests` lists those, each with why, and fails when an entry adds another without listing it, or
when a listed one comes from one Reactor name again. A Reactor type, factory or modifier with no entry here keeps its
name, so it counts as a source too: the migration's tables list Reactor's (`src/Isotope.UI.Migration/Tables`:
`reactor-api.json`'s types and factories, `reactor-modifiers.json`). Record members and parameters are compared among
the table's entries only, since no table here lists Reactor's. Member entries that are all `shape` changes are left out
(`Label` and `ContentElement` are one `Content`): a shape change is a hand fix either way.

## Format

`version` is 1. The sections:

| Section | Entry | Meaning |
|---|---|---|
| `records` | `"<record>": "<control>"` | Each element or data record (by Reactor's type name, also when an applied `types` entry gives it an Avalonia name: `TreeViewNodeData` is `TreeViewItemData` in the code) and the full name of the Avalonia type its members are named after. Every record with `[GenerateIsotopeDescriptor]` is listed, with the control in that attribute. |
| `members` | `{ "record", "reactor", "avalonia", "kind", "note"? }` | A record member whose Reactor name or shape differs, that keeps Reactor's name, or that is Isotope's own. |
| `parameters` | `{ "factory", "reactor", "avalonia", "position"?, "note"? }` | A factory parameter renamed, in every overload of that factory (`factory` is Isotope's name). `avalonia` null: the parameter has no counterpart, `note` says what to do instead, and `position` (its index) lets the migration find a positional argument too. |
| `modifiers` | `{ "reactor", "avalonia", "target"?, "status", "note"?, "argument"?, "conflicts"?, "shape"? }` | An extension method on elements (`target`: the record it extends, when only one). `argument`: written when a call has none (Reactor's default value: `IsActive()` is `IsVisible(true)`); a call that names its one argument loses the name. `conflicts`: modifiers that make the rename unsafe in the same chain, which is then reported for a hand fix (a ring's `IsActive` beside `IsVisible`, #142). `shape`: `true` when the Isotope modifier takes another handler (Reactor's `OnLongPress` gives a gesture, `OnHolding` Avalonia's event args, #172), so every call is reported for a hand fix with the note (ISOMIG007) and never renamed. |
| `types` | `{ "reactor", "avalonia", "status", "note"? }` | A record or data type. |
| `factories` | `{ "reactor", "avalonia", "status", "note"?, "with"?, "arguments"? }` | A factory method. `arguments`: the entry applies to calls with that many arguments only, so one Reactor factory can map to several (`ProgressRing()` is `ProgressIndeterminate()`, `ProgressRing(value)` is `ProgressBar(value)`, #142); entries that share a Reactor name each have one. `with` is an object initializer the migration writes onto each call it renames, `(ScrollViewer(...) with { ... })`, so the call keeps the Reactor factory's behaviour; its names are written in full, because a using added for them can give other Reactor names a meaning. |

In `members`:

- `record` is Reactor's record name, a key of `records`; `reactor` is Reactor's member name, or null for an
  `isotope-only` member.
- `avalonia` is the member's name here: a string, or an array when one member became several (`GridElement.Definition`
  is `ColumnDefinitions` and `RowDefinitions`), or null for a `removed` member.
- `kind` is one of:
  - `rename`: the same member under another name. A migration renames it.
  - `shape`: the member changed shape (merged with another, split, or retyped); `note` says how. A migration flags it
    for a hand fix, or fixes the simple cases. Several entries can share one `avalonia` member (`Label` and
    `ContentElement` are one `Content`); an entry whose `avalonia` equals `reactor` is a retyped member.
  - `kept`: no Avalonia counterpart, so the name stays (`avalonia` equals `reactor`); `note` says why.
  - `removed`: no counterpart and no member here (`avalonia` is null); `note` says what to do instead. A migration
    reports it (`TextBlockElement.IsTextSelectionEnabled`: use a `SelectableTextBlock`).
  - `isotope-only`: a member Isotope added, which neither Reactor nor Avalonia has (`reactor` is null, `avalonia` is
    its name); `note` says what it does. A migration has nothing to rewrite, so it leaves it alone
    (`ListBoxElement.MountAllItems`, #120).

`status` is one of:

- `applied`: the code has the Avalonia name only;
- `proposed`: the code still has Reactor's name, and applying it is a rename in the code plus a status change here;
- `kept`: the code keeps Reactor's name (`avalonia` equals `reactor`), and `note` says why: Avalonia has no counterpart
  (the named text styles, `Caption` and `Title`, and `ApplyStyle`, #44), or a reason of #46's (`VStack`, `MenuBar`). A
  migration leaves it alone.

An `avalonia` of `null` in `modifiers`, `types` or
`factories` means Reactor's name is gone with no counterpart (`GridDefinition`); it is applied, and `note` says what
replaces it. Entries in `members` and `parameters` are applied.
No type, factory or modifier entry is `proposed` since #46.

## Porting a tier 3 change from upstream

Upstream's element records, factories and `Customize` bodies use Reactor's names. When a sync report lists a tier 3 PR
that touches them:

1. Port the change with Isotope's names: look each Reactor member, parameter and modifier up here.
2. A new Reactor member gets the Avalonia name the rule gives it, and an entry here (`rename`, `shape` or `kept`).
3. A new record gets a `records` entry. `RenameTableTests` fails until every member and parameter follows the rule
   or the table.
