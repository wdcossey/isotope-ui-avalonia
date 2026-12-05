# How Isotope renders an element

This page follows one element from a component's render to the Avalonia control on screen. It explains why a
control shows the values it does, and which of two values wins. For each clash between two ways of setting a property,
see [What wins](what-wins.md).

## The path

```mermaid
flowchart LR
    A["A component renders<br/>and returns elements"] --> B{"The reconciler:<br/>same type and key<br/>as last time?"}
    B -- no --> M["Mount a new control"]
    B -- yes --> S{"Equal to<br/>last time?"}
    S -- yes --> K["Skip: write nothing"]
    S -- no --> H["The control's handler<br/>writes the record's members<br/>and its children"]
    M --> H
    H --> T["The table of sources<br/>writes each property's winner"]
    T --> F["Flyouts, then<br/>the enabled state"]
    F --> X["Setters run last"]
    X --> L["Input handlers, the ref,<br/>then .OnMount"]
```

1. **A component renders.** A component is a function of its state: it returns a tree of **elements**, immutable
   records such as `Border(...)` or `Button("Save", onClick)`. An element is a description; it holds no control.
   A state change (`setSaved(true)`) renders that component again, and the reconciler walks down from the root to it,
   skipping what hasn't changed on the way.
2. **The reconciler compares each element with last time's, at the same place.** An element of the same type (and the
   same key, in a keyed list) updates the control already there; any other mounts a new control and unmounts the old
   one. An element **equal** to last time's, with the same modifiers, is **skipped**: nothing is written to its control.
3. **The control's handler writes the record's members.** Each element type has a handler that knows its Avalonia
   control: it writes the members (a button's content, a text box's text) and reconciles the children. A value equal
   to last time's isn't written again, so a controlled text box doesn't fight the user's typing.
4. **The table of sources writes each property's winner.** A property can have several sources on one element: the
   record's member, a modifier of the same name, a button's command. Isotope keeps a table per control with one row per
   property; each row writes one value, the winner's, and only when it differs from what the row wrote last. A theme
   token (`.Background(Theme.CardBackground)`) is a style binding, under every value set here, so it shows only where
   nothing else sets the property.
5. **Flyouts, then the enabled state.** A flyout wrapper's flyout goes on the control, and `IsEnabled` takes every
   source: any one that disables the control disables it.
6. **Setters run last.** `.Set(c => ...)` runs on the control after everything above, on every render that updates the
   element, so what it writes wins.
7. **Input handlers, the ref, then `.OnMount`.** Event handlers are attached, the element's ref is written, and an
   `.OnMount` action runs once the control is complete: on its first mount only, not on an update.

## Where a value comes from

<!-- snippet: rendering-sources -->
```csharp
public static Element SaveCard(RenderContext ctx)
{
    var (saved, setSaved) = ctx.UseState(false);
    var card = Border(
            VStack(8,
                TextBlock(saved ? "Saved" : "Not saved yet"),
                Button("Save", () => setSaved(true))))
        with { Padding = new Thickness(8), CornerRadius = 4 }; // the record's own members
    return card
        .Padding(16)                       // a modifier: wins over the member's 8
        .Background(Theme.CardBackground)  // a theme token: under any value set here
        .Set(b => b.ClipToBounds = true);  // a setter: runs last, whenever the element updates
}
```

The border's padding has two sources, its member (8) and a modifier (16): the modifier wins, so the padding is 16. Its
corner radius has one, the member. Its background is the theme's card brush, because nothing else sets one. The
setter's `ClipToBounds` is written after all of them. Clicking Save renders the component again: the text block's text
changes, and the same border and text block are updated in place, not mounted again.

**The ranking**, lowest to highest, for one property of one control:

1. the control's own default, or its theme's;
2. a theme token;
3. the record's member;
4. a modifier;
5. a setter.

A flyout wrapper (`Flyout(target, content)`) merges its modifiers under its target's first; the merged modifiers then
rank as the target's own. `IsEnabled` is the exception to the ranking: any source that disables wins. Where Reactor
ranks these differently, [Migrating from Reactor](migrating-from-reactor.md#behaviour-that-differs-from-reactor) lists
it.

## What "skipped" means for an app

An element equal to last time's writes nothing to its control. So a value something else wrote since (an `.OnMount`
action, a handler of your own, the user) stays until the element changes in a way that touches it. In the same way, a
row of the table writes its value only when the value changes: a setter or an action that writes the same property in
between keeps its value until the row's value changes. A setter runs only when its element updates, not when it is
skipped, so it doesn't put a value back on its own either. When that isn't what you want, write the property one way
only.

## Why there are no proxy controls

Isotope writes to Avalonia's own controls (a `Button` element mounts an Avalonia `Button`); there's no layer of
Isotope controls (an `IsoButton`) between the elements and Avalonia. A proxy layer was considered as a way to settle
clashes between sources, and dropped (2026-12-05): the table of sources and the ranking settle them on Avalonia's
controls, and a proxy layer would put a second tree of controls between the elements and Avalonia, in the way of
`.Set(...)`, styles and other libraries that expect Avalonia's controls.
