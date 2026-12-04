# Animation

Reactor's basic animation on Avalonia (#235): an element's opacity, scale, rotation and translation, and a transition for
each that animates a change from one render to the next. You declare the values a render wants and which of them
animate; Isotope writes them through Avalonia's own property transitions, so nothing runs a timer of yours.

Every code block on this page is a region of the test project, run by `AnimationTests` in a headless window.

## Values and transitions

<!-- snippet: animation-reveal -->
```csharp
public static Element Reveal(RenderContext ctx)
{
    var (open, setOpen) = ctx.UseState(false);
    return VStack(8,
        Button(open ? "Hide details" : "Show details", () => setOpen(!open)),
        Border(TextBlock("Details"))
            // Faded out and 20 px up while closed; the transitions animate each change.
            .Opacity(open ? 1 : 0)
            .Translation(0, open ? 0 : -20)
            .OpacityTransition()
            .TranslationTransition(TimeSpan.FromMilliseconds(200), new CubicEaseOut()));
}
```

| Modifier | What it sets |
|---|---|
| `.Opacity(o)` | The control's `Opacity` |
| `.Scale(uniform)`, `.Scale(x, y)` | A `ScaleTransform` in the control's `RenderTransform` |
| `.Rotation(degrees)` | A `RotateTransform`, clockwise |
| `.Translation(x, y)` | A `TranslateTransform`: an offset from where layout put the control |
| `.RenderTransformOrigin(point)` | The pivot of the scale and the rotation (Avalonia's `RenderTransformOrigin`) |
| `.OpacityTransition(duration?, easing?)` | Animates a change of the opacity |
| `.ScaleTransition(...)`, `.RotationTransition(...)`, `.TranslationTransition(...)` | The same for the scale, the rotation and the translation |

- **Only the channels with a transition animate.** The others change at once, as Reactor's do.
- **The defaults are Reactor's:** 300 ms along the curve (0.8, 0, 0.2, 1), Avalonia's `SplineEasing(0.8, 0, 0.2, 1)`: a
  slow start, a fast middle and a slow end. Any of Avalonia's easings can take its place (`new CubicEaseOut()`,
  `new SpringEasing(...)`…).
- **The first render doesn't animate.** A control shows the values it mounts with at once; the transitions animate the
  changes of later renders. A value declared in the same render as its transition animates, on a control already shown.
- **A change mid-flight continues from where the value is,** and a render that declares the same values and transitions
  again leaves a running animation alone (equal easings, by their values, count as the same).
- **A transition changed or taken off mid-flight ends the running animation at its target.**
- **Taking a modifier off** puts that channel back to its identity (opacity 1, scale 1, no turn, no offset), animated if
  its transition is still declared; with every transform modifier and transform transition off, the control's
  `RenderTransform` is cleared.

The scale, rotation and translation change how the control is drawn and where it takes input, not its layout: the
controls around it don't move.

## The pivot

Scale and rotation turn about the control's centre, Avalonia's default. `.RenderTransformOrigin(...)` moves the pivot,
as a fraction of the control's size or in pixels (Avalonia's `RelativePoint`):

<!-- snippet: animation-pivot -->
```csharp
public static Element Needle(double degrees) =>
    Rectangle()
        .Fill(Brushes.OrangeRed)
        .Size(4, 60)
        // Turns about the middle of its bottom edge, not its centre.
        .RenderTransformOrigin(new RelativePoint(0.5, 1, RelativeUnit.Relative))
        .Rotation(degrees)
        .RotationTransition();
```

## Coming from Reactor

| Reactor | Isotope |
|---|---|
| `.Scale(new Vector3(x, y, 1))` | `.Scale(x, y)` |
| `.Translation(x, y, z)` | `.Translation(x, y)`: Avalonia draws in 2D, so z (a shadow's depth) has no counterpart |
| `.TransformOrigin(x, y)` | `.RenderTransformOrigin(new RelativePoint(x, y, RelativeUnit.Relative))` |
| `.ScaleTransition(new Vector3Transition { Duration = d })` | `.ScaleTransition(d)`; both axes animate, so a `Components` mask has no counterpart |
| `.OpacityTransition(d)`, `.RotationTransition(d)` | The same, with an optional easing after the duration |

- **The pivot moves.** Reactor's default pivot is the leading top corner; Isotope's is the centre. Code that scales or
  rotates without `.TransformOrigin` turns about another point: add `.RenderTransformOrigin(RelativePoint.TopLeft)` for
  Reactor's.
- **On the UI thread, not the compositor.** Reactor animates the element's composition visual; Isotope animates the
  control's properties, so `Bounds`, hit testing and tests see the animated values. Many hundreds of controls animating
  at once cost frame time on the UI thread (spike L measured 4 to 23 µs per control per frame).
- **Not here yet:** layout animation, springs that keep their velocity, enter and exit transitions, interaction states,
  keyframes, stagger and connected animation (spike L, `docs/spikes/L-animation.md`, section 6).

## What the modifiers take over

- **The control's `RenderTransform`,** while any transform modifier or transform transition is set. The Fluent theme
  gives the button family (Button, HyperlinkButton, RepeatButton, ToggleButton, DropDownButton) a `RenderTransform` of
  its own, the slight shrink while pressed, and a transition for it: a transform modifier replaces both on that
  control, and they come back when the modifiers go. On a Path, the transform modifiers replace the path's own
  `RenderTransform` while they are set, and it comes back when they go.
- **The control's `Transitions`,** while `.OpacityTransition()` is set: they are the control's own (its theme's, or
  those the element writes) and the opacity's. A `.Set(...)` that writes `Transitions` runs on every render, after the
  modifiers (#304), so its collection replaces Isotope's and an opacity change doesn't animate: set them once, in
  `.OnMount(...)`, instead, and Isotope merges its own into them. The transform transitions are on the transforms, so a
  setter's `Transitions` doesn't touch them.
