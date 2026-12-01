# Spike L: Reactor's animation on Avalonia

Issue #234 (roadmap E1). Research only: nothing is built into the product. Measured 2026-12-01 by an agent (Opus) on
Linux, headless, at main `27bc340`, upstream `93ecabb7` (UPSTREAM.lock), Avalonia 12.1.6. Measured numbers say how they
were measured; judgements are marked [J].

**How it was measured.** Two programs in `spikes/L-animation/` (its README gives the command behind each section):

- `count-usage.mjs` counts the calls of each animation API in upstream's samples (358 C# files), with comments and
  string literals blanked first, because the gallery pages print their own code again as text (section 1);
- `AnimationProbe` (Avalonia.Headless with Skia and the Fluent theme, as the library's tests) writes values, attaches
  transitions and reads the animated values mid-flight (section 4). Headless time is real: the headless render
  timer pulses Avalonia's animation clock with a stopwatch's elapsed time on each `ForceRenderTimerTick`, so a probe
  ticks once after a write (the transition's time 0), sleeps, ticks and reads. Probes use 600 ms linear transitions, so
  the progress read can be checked against the progress the elapsed time predicts. The compositor probes read pixels
  from rendered frames (`CaptureRenderedFrame`), because the compositor's animated values aren't readable on the UI
  thread.

Avalonia's behaviour described below and not measured was read from Avalonia 12.1.6's assemblies (decompiled):
`Animatable`, `Visual.SynchronizeCompositionProperties`, `CompositionVisual`, `TransitionInstance`, `SpringEasing`.
The tables give two runs of the final program; timings vary between runs, the other results didn't.

## Answer

**Recommendation for the alpha (#235): Avalonia's own property transitions, one transform per channel.** [J]

- `.Opacity()` stays on `Visual.Opacity`; `.OpacityTransition()` adds a `DoubleTransition` on `Opacity` to the control's
  `Transitions`.
- `.Scale()`, `.Rotation()` and `.Translation()` write a `ScaleTransform`, a `RotateTransform` and a
  `TranslateTransform`, held in one `TransformGroup` that Isotope sets once as the control's `RenderTransform`.
  `.ScaleTransition()`, `.RotationTransition()` and `.TranslationTransition()` give each transform its own
  `Transitions` (a `DoubleTransition` per property: `ScaleX`/`ScaleY`, `Angle`, `X`/`Y`). Only the channels whose
  transition is declared animate, as Reactor's; one `TransformOperations` with one transition can't do that (measured,
  section 4.2).
- The reconciler keeps five rules, each measured to matter (section 4.3): it writes a value only when it differs from
  the last render's (the library's other modifiers already do); it keeps the transition objects while their declaration
  is equal, because rebuilding them mid-flight cuts the animation to its end; on a control in the visual tree it writes
  the transitions before the values, so a value declared together with its transition animates; on a control not yet
  in the tree it writes the values first, because a transform isn't a visual and its transitions would animate the
  mount; and it builds the control's `Transitions` from the theme's plus its own, so a Button keeps its press
  animation. A retarget needs nothing: Avalonia starts it from the current value.

Why this over the compositor, which is what Reactor uses on WinUI [J]: the values live on the UI side, so `Bounds`,
`TransformToVisual`, popups and automation see them, and tests read them; the vocabulary (`Transitions`,
`RenderTransform`, `Easing`) is what Avalonia's users write in XAML; and nothing waits for the control's composition
visual, which exists only once it is rendered. The compositor stays the route for what transitions can't do: layout
animation, which works headless with an implicit `Offset` animation (measured, section 4.6).

What this costs, measured on 1,000 controls animating at once (section 4.5): 10 to 32 ms per frame on the UI thread,
rendering included, against 6 to 8 ms for rendering the same changes without transitions, so 4 to 23 µs per animating
control per frame. About 40 controls animating at once stay under a millisecond per frame [J, scaled from those
numbers].

## 1. Reactor's animation surface, and how upstream's samples use it

Reactor's `Animation/` folder and the modifiers over it, on WinUI. Upstream's guide (`docs/guide/animation.md`) states
the model: the compositor animates five properties of an element's composition visual (Opacity, Translation, Scale,
Rotation, CenterPoint) off the UI thread, and every API but layout and connected animation is that one pipeline.

| API | What it does on WinUI | Calls in samples (files) |
|---|---|---|
| `.Opacity(v)` | Writes the opacity (the visual's when Reactor holds it) | 45 (13) |
| `.Scale(v)` / `.Scale(Vector3)` | The visual's `Scale`; pivot at the leading top corner | 4 (3) |
| `.Rotation(deg)` | The visual's `RotationAngle` (degrees, clockwise) | 1 (1) |
| `.Translation(x, y, z)` | The visual's `Translation` (render offset; z for shadows) | 3 (3) |
| `.TransformOrigin(x, y)` | The pivot as a fraction of the size: an expression on `Size` | 2 (2) |
| `.CenterPoint(Vector3)` | The pivot in pixels (an offset when combined with the origin) | 0 |
| `.OpacityTransition(d?)` | Implicit animation on the visual's `Opacity`, 300 ms, curve (0.8, 0, 0.2, 1) | 3 (2) |
| `.ScaleTransition(t?)` / `.TranslationTransition(t?)` | The same on `Scale` / `Translation`, with an axis mask | 3 (2) / 2 (2) |
| `.RotationTransition(d?)` | The same on `RotationAngle` | 0 |
| `.BackgroundTransition(d?)` | XAML's `BrushTransition`, Grid and StackPanel only | 2 (1) |
| `.Animate(curve, props)` | Implicit animations with one curve (ease, linear or spring) on the chosen visual properties | 1 (1) |
| `AnimationScope.WithAnimation(curve, action)` | Writes made inside the action animate with the curve | 1 (1) |
| `Animations.Animate(kind, action)` | Ambient animation of a keyed list's inserts, moves and removals | 3 (3) |
| `.Transition(t, curve?)` | Enter and exit (Fade, Slide, Scale, combined, asymmetric) when the element mounts or unmounts | 2 (2) |
| `.LayoutAnimation(d?)` / `.SpringLayoutAnimation(...)` | Implicit animation on the visual's `Offset` (and size) after layout moves it | 5 (2) / 1 (1) |
| `.InteractionStates(b, curve?)` | Values per pointer-over, pressed and focused state, played without a render | 2 (1) |
| `.Keyframes(name, trigger, b)` | A keyframe animation of the five properties, replayed when the trigger changes | 1 (1) |
| `.Stagger(delay)` | Delays each child's animations by its index | 1 (1) |
| `.ScrollLinked(...)` | Expression animations driven by a ScrollViewer's offset | 0 |
| `.ConnectedAnimation(key)` | Snapshot on unmount, played into the element with the same key | 6 (2) |
| `.WithTransitions(...)` | XAML theme transitions on a panel's children | 1 (1) |
| `Curve.Spring` / `Curve.Ease` | Curves for the above (spring: damping ratio and period, physics on the compositor) | 2 (1) / 1 (1) |

Counts: `node spikes/L-animation/count-usage.mjs`. Most calls sit in three demo files (the gallery's
`TransitionsPage` and `ConnectedAnimationPage`, and the test app's `TransitionsDemo`). Outside them: `.Opacity()` in 11
more files, mostly static values; `.Scale()`, `.Rotation()`, `.Translation()` and `.TransformOrigin()` on the gallery's
pointer page, driven by gestures with no transition; `.Transition(Fade + Slide)` in one app; `Animations.Animate` in
three. After `.Opacity()`, the alpha's set has the most calls: 16 (`.Scale` 4, `.Rotation` 1, `.Translation` 3 and
their transitions 3, 3 and 2, `.RotationTransition` 0), then layout animation 6 and connected animation 6.

Upstream's own machinery for this is large: `AnimationHelper.cs` alone is 815 lines, `ImplicitAnimationSlots.cs` 298
(who owns each implicit-animation key of a visual), `TransformOriginBinding.cs` 165, and `FacadeConflictDiagnostic.cs`
reports WinUI's refusal to mix the XAML transform facades with the composition visual. None of it ports: it manages
WinUI's handoff visual, which Avalonia doesn't have.

## 2. Avalonia 12's counterparts

- **Property transitions** (`Animatable.Transitions`): `DoubleTransition`, `TransformOperationsTransition`,
  `BrushTransition`, `ColorTransition`, `ThicknessTransition`, `CornerRadiusTransition`, `PointTransition`,
  `SizeTransition`, `VectorTransition`, `RelativePointTransition`, `BoxShadowsTransition`, `EffectTransition` and
  others, each with `Duration`, `Delay` and `Easing`. A transition fires when the property's value is changed by a
  local value or a style (not by an animation), and runs on the UI thread, from the animation clock. It starts from the
  current animated value when the target changes mid-flight. A `Visual` disables its transitions while it is out of the
  visual tree, so values written before attaching don't animate; a `Transform` is not a visual and its transitions are
  always on.
- **Easings:** the classic set (`CubicEaseOut`, `SineEaseInOut`…), `SplineEasing(x1, y1, x2, y2)` for a cubic bezier
  (Reactor's default curve is `SplineEasing(0.8, 0, 0.2, 1)`), and `SpringEasing(mass, stiffness, damping,
  initialVelocity)`. The spring is an easing: a damped oscillator solved over the transition's fixed duration, not a
  physics animation that settles in its own time, and a retarget starts again from zero velocity.
- **Keyframe animations** (`Avalonia.Animation.Animation`): `KeyFrames` with `Setter`s at cues, `Duration`, `Delay`,
  `IterationCount` (including infinite), `PlaybackDirection`, `FillMode`, `Easing`, and `RunAsync(control,
  cancellationToken)`, which completes when the animation does.
- **Transforms:** `Visual.RenderTransform` (an `ITransform`: `ScaleTransform`, `RotateTransform`, `TranslateTransform`,
  `SkewTransform`, `MatrixTransform`, `TransformGroup`, or `TransformOperations`, the CSS-like immutable list), around
  `RenderTransformOrigin`, a `RelativePoint` whose **default is the centre** (WinUI's pivot is the top-left corner). A
  render transform doesn't change layout; hit testing follows it.
- **The compositor:** `ElementComposition.GetElementVisual(control)` gives the control's `CompositionVisual` once it is
  rendered. Its `Opacity`, `Offset`, `Translation`, `Scale`, `RotationAngle`, `CenterPoint`, `Orientation`, `Size` and
  `TransformMatrix` each accept an implicit animation (`ImplicitAnimations`, keyed by property name; key frames with
  `this.FinalValue` and an `Easing`), and `ExpressionAnimation` exists. Avalonia's own sync writes `Offset`, `Size`,
  `Opacity` and `TransformMatrix` (the render transform) from the control, so an implicit animation on `Offset` animates
  layout moves and one on `Opacity` animates the control's opacity; `Translation`, `Scale`, `RotationAngle` and
  `CenterPoint` are never written by Avalonia, so they are free for Isotope, as WinUI's handoff visual is for Reactor.
  There's no spring animation on the compositor (key frames only, with any `Easing`).
- **Page transitions** (`CrossFade`, `PageSlide`, `CompositePageTransition`) for content changes: Isotope's
  NavigationHost already uses them (#189).
- **No counterpart:** physics springs that keep their velocity across a retarget, a connected-animation service,
  scroll-driven expressions (no composition property set for a ScrollViewer's offset), XAML's theme transitions
  (`EntranceThemeTransition`…), and a vector transition on `ScaleTransform` (two `DoubleTransition`s instead).

## 3. The mapping

| Reactor | Avalonia mechanism | Verdict |
|---|---|---|
| `.Opacity()` | `Visual.Opacity` (already in the library) | alpha (exists) |
| `.OpacityTransition(d?)` | `DoubleTransition` on `Opacity` in the control's `Transitions` | **alpha** |
| `.Scale()`, `.Rotation()`, `.Translation()` | `ScaleTransform`, `RotateTransform`, `TranslateTransform` in one `TransformGroup` as `RenderTransform` | **alpha** |
| `.ScaleTransition()`, `.RotationTransition()`, `.TranslationTransition()` | `DoubleTransition`s on each transform's properties, in its own `Transitions` | **alpha** |
| `.TransformOrigin(x, y)` | `RenderTransformOrigin` = `RelativePoint(x, y, Relative)` | alpha (the pivot must be settable with Scale and Rotation) |
| `.CenterPoint(v)` | `RenderTransformOrigin` = `RelativePoint(x, y, Absolute)`; combined with an origin, a translate pair in the group | later |
| `.BackgroundTransition(d?)` | `BrushTransition` on `Background` (any control with one, not panels only) | later, small |
| `.Animate(curve, props)` | The same transitions, built from the curve, on the chosen channels | later |
| `Curve.Ease`, `Curve.Linear` | `SplineEasing`, `LinearEasing` with the duration | later, with `.Animate` |
| `Curve.Spring`, `.SpringLayoutAnimation` | `SpringEasing` with stiffness and damping from the ratio and period, over a computed settling time | later (approximation: no velocity hand-over) |
| `AnimationScope.WithAnimation(Async)` | Transitions attached for the writes of one render, removed after; `Async` waits for their end | later |
| `Animations.Animate(kind)` | Insert and remove through enter and exit; moves through layout animation | later |
| `.Transition(t, curve?)` | Enter: mount at the start values, then write the targets under transitions. Exit: keep the control (the reconciler's tier 3 exit-transition seam) until an `Animation.RunAsync` ends | later |
| `.LayoutAnimation(d?)` | Implicit `Offset` (and `Size`) animation on the composition visual | later (works headless, section 4.6) |
| `.InteractionStates(...)` | A `Style` per state (`:pointerover`, `:pressed`, `:focus`) with setters and transitions, in the control's `Styles` | later |
| `.Keyframes(name, trigger, b)` | `Avalonia.Animation.Animation` with `KeyFrames`, run with `RunAsync` when the trigger changes; `Loop` as `IterationCount.Infinite` | later |
| `.Stagger(delay)` | Each child's transitions get `Delay` = index × delay | later |
| `.ScrollLinked(...)` | No compositor route: a ScrollViewer `Offset` handler writing the values | later, or none |
| `.ConnectedAnimation(key)` | No service: animate the new control from the old one's bounds (transforms), optionally over a snapshot | none for now |
| `.WithTransitions(...)` (theme transitions) | No counterpart; enter animations would come from `.Transition` | none |
| `ImplicitAnimationSlots`, `FacadeConflictDiagnostic`, `TransformOriginBinding` | Not needed: no handoff visual, no facades | none |

## 4. Measured

### 4.1 The recommended mechanism, per channel

One box per channel, each changed from its start value under a 600 ms linear transition; read at the tick after
300 ms (two runs):

| Channel | Run 1 | Run 2 |
|---|---|---|
| Opacity 1 → 0 | 0.489 at 306 ms (progress 0.51; linear predicts 0.51) | 0.490 at 306 ms (0.51; 0.51) |
| Scale 1 → 2 | 1.511 (0.51) | 1.510 (0.51) |
| Rotation 0° → 90° | 45.9° (0.51) | 45.9° (0.51) |
| Translation 0 → 200 px | 102.1 px (0.51) | 102.1 px (0.51) |

The animated translation reaches `RenderTransform.Value` (its matrix's offset read 102.1 mid-flight in both runs), and
every channel ends at its target after the duration.

### 4.2 The alternative: one `TransformOperations`

The three transform channels as one `TransformOperations` with one `TransformOperationsTransition` animate too (scale
1.513 and 1.517, 46.2° and 46.5°, 102.7 and 103.4 px at 311 and 313 ms), and end at their targets. But they share one
property, so they share one transition: with only `.ScaleTransition()` declared, the rotation and the translation
animated with it. Reactor animates only the declared channels. The per-channel version, measured the same way, kept the
scale mid-flight (1.51 in both runs) while the translation snapped to its target (200).

### 4.3 The rules the reconciler keeps

| Probe | Result |
|---|---|
| Mount: values and transitions written before the control enters the tree | The first frame shows the declared values (opacity 0.4, scale 1.5, translation 50) |
| A transform's transition attached before its first value | Animates on mount: ScaleX 1.002 on the first frame instead of 1.5. So on a mount the values go first |
| Retarget mid-flight (200 → back to 0 at 300 ms) | Continues from the current value: 103.1 then 102.6, 104.3 then 103.8 on the next frame (a 0.5 px step) |
| An equal `double` written at 300 ms | No restart: 172.9 px at 519 ms and 173.2 px at 520 ms, progress 0.86 and 0.87 as the original track predicts (a restart would read about 0.68) |
| An equal, new `TransformOperations` written mid-flight | Restarts it: 160.5 px at 660 ms in both runs, instead of 200. `TransformOperations` has no value equality |
| `Transitions` rebuilt mid-flight with new, equal objects | Cuts the animation: opacity 0.48 mid-flight, 0.00 after the rebuild |
| On a control in the tree, opacity and scale declared in the same render as their transitions, and a first translation with its transition | Animate: progress 0.51 at 305 and 309 ms for all three (linear predicts 0.51). With the values written first instead, all three jumped to their targets (progress 1.00 at 301 ms) |
| Every transform modifier removed | `RenderTransform` cleared, the transforms dropped |
| A Button with `.OpacityTransition()` | Its `Transitions`: the theme's `RenderTransform` one and the declared `Opacity` one; the opacity animates (progress 0.52 at 312 ms, 0.51 at 307 ms); with the transition removed, the theme's alone again |
| A transition removed mid-flight | The value goes to its target (0.20) |

### 4.4 End to end through the library

The library's `.Opacity()` modifier through its public `Reconciler`, with a `DoubleTransition` attached once in
`.Set(...)` (the setter runs before the modifiers, as upstream's): the mount showed 0.40 at once; an update to 1
animated (progress 0.35 at 208 ms and 0.34 at 206 ms), and a re-render with the same opacity right after didn't
restart it (0.86 at 514 and 516 ms, as the original track predicts; a restart would read about 0.68); it ended at 1 on
the same control. The library's existing skip of an unchanged
modifier is what keeps the animation running.

### 4.5 The theme, and the cost

**Fluent theme census:** every public, non-abstract control type in Avalonia.Controls with a parameterless constructor
(except top levels) was put in a window, then given the `:pointerover`, `:pressed` and `:checked` pseudo-classes in
turn, reading `Transitions` and `RenderTransform` in each state. Of 126 types (one more threw on creation or attach):

- 4 set `Transitions` on themselves, the same in every state read: Button, HyperlinkButton and ToggleButton (on
  `RenderTransform`), ToolTip (on `Opacity`). A local `Transitions` alone would replace them; the recommended write
  path merges them (section 4.3).
- 6 set `RenderTransform` on themselves: Button, HyperlinkButton, RepeatButton, ToggleButton and NotificationCard (in
  every state read), DropDownButton (`:pressed`). Isotope's local `RenderTransform` would replace the theme's press
  effect on them while a transform modifier is set.

**Cost:** 1,000 Borders (16 × 16) in an 800 × 600 headless window, Skia rendering. "Update" is writing the new values to
all of them; "frame" is one `ForceRenderTimerTick` with the jobs it posts, averaged over 10 frames while the transitions
run (3 s long). The render baseline has no transitions but writes new values every frame, so each frame renders changed
transforms. Medians of 5 runs after a warm-up, two runs of the program:

| Case | Update ms | Update KB | ms per frame | KB per frame |
|---|---|---|---|---|
| All four channels: no transitions, written once | 1.4 / 1.2 | 649 | 0 | 0 |
| All four: render baseline | 1.2 / 1.0 | 649 | 8.4 / 8.0 | 1,002 |
| All four: per channel (recommended) | 10.0 / 16.6 | 4,907 | 31.6 / 31.1 | 4,145 / 4,144 |
| All four: operations (alternative) | 5.6 / 5.6 | 2,657 | 18.1 / 16.7 | 3,053 / 2,812 |
| Translation only: no transitions, written once | 0.4 / 0.3 | 336 | 0 | 0 |
| Translation only: render baseline | 0.3 / 0.2 | 336 | 5.8 / 5.6 | 689 |
| Translation only: per channel | 1.0 / 3.6 | 1,141 | 11.2 / 9.8 | 1,432 / 1,241 |
| Translation only: operations | 1.6 / 1.1 | 1,797 | 11.3 / 13.3 | 2,475 / 2,640 |

Per channel runs six transitions per control when all four channels change (opacity, two for scale, angle, two for
translation) against the alternative's two, and costs nearly twice as much per frame then; with one channel changing
the two are close. Above the render baseline, per-channel transitions add 4 to 23 µs per animating control per frame
on the UI thread (operations: 5 to 10). The compositor route
would move that work off the UI thread; it wasn't measured (headless rendering runs on the UI thread).

### 4.6 The compositor (the later route)

Implicit animations on a 40 × 40 box's composition visual, 600 ms linear, read from rendered frames:

| Probe | At about 300 ms | After the duration |
|---|---|---|
| `Offset`: a spacer above grows from 0 to 200 px (a layout move, as `.LayoutAnimation()`) | Top row at 100 px in both runs, while `Bounds.Top` already reads 200 | 200 |
| `Translation`, written on the visual (a channel Avalonia never writes) | Left column at 75 px of 150 in both runs, while `Bounds.Left` reads 0 | 150 |
| `Opacity`: the control's `Opacity` set to 0, synced by Avalonia to the visual | Rendered alpha 0.51 in both runs, while `Visual.Opacity` already reads 0 | not read |

So layout animation needs nothing Avalonia lacks: the reconciler sets an `Offset` implicit animation on the control's
visual once it has one. The values the compositor animates are invisible to the UI thread, which is the trade-off of
that route.

## 5. The design for the alpha (#235)

**API** (Avalonia value types; the names are Reactor's where Avalonia has no member of its own, Avalonia's where it
does):

```csharp
.Opacity(double)                                            // exists
.OpacityTransition(TimeSpan? duration = null, Easing? easing = null)
.Scale(double uniform) / .Scale(double x, double y)
.ScaleTransition(TimeSpan? duration = null, Easing? easing = null)
.Rotation(double degrees)                                   // clockwise, as Reactor and RotateTransform.Angle
.RotationTransition(TimeSpan? duration = null, Easing? easing = null)
.Translation(double x, double y)                            // Reactor's z dropped: Avalonia is 2D
.TranslationTransition(TimeSpan? duration = null, Easing? easing = null)
.RenderTransformOrigin(RelativePoint origin)                // Reactor's .TransformOrigin(x, y)
```

Defaults: 300 ms and `SplineEasing(0.8, 0, 0.2, 1)`, Reactor's transition curve (upstream measured WinUI's XAML
transitions as that bezier, `AnimationHelper.TransitionEasing`). `Easing` is Avalonia's
`Avalonia.Animation.Easings.Easing`.

**Members on `ElementModifiers`:** `Vector? Scale`, `double? Rotation`, `Vector? Translation`, `RelativePoint?
RenderTransformOrigin`, and one `VisualTransitions? Transitions` record (four optional `(TimeSpan Duration, Easing
Easing)` entries) with value equality: durations by value, easings by value for the ones Avalonia ships with parameters
(`SplineEasing` by its four points, `SpringEasing` by its four values), by type for the parameterless ones, by reference
otherwise. Each joins `Merge`, the element comparison and the unset path.

**The write path,** in `ApplyModifiers` (as `PerChannel.Apply` in the spike):

1. The order: on a control in the visual tree, the transitions (step 3) before the values (step 2), so a value declared
   with its transition in the same render animates; on a control not yet in the tree (a mount), the values first, so
   the transforms' transitions, which run while detached, don't animate the mount. The control's own transitions are
   off until it is attached, so either order mounts opacity without animating.
2. The values: opacity as today. The first time a transform modifier or transition is declared, create the three
   transforms and the group, and set the group as `RenderTransform` once (kept per control in the reconciler's state for
   it). Write `ScaleX`/`ScaleY`, `Angle`, `X`/`Y` only when the modifier differs from the last render's.
3. The transitions: when a channel's declaration differs from the last render's, give its transform a new
   `Transitions`; otherwise touch nothing. The opacity transition goes in the control's `Transitions`, built together
   with any the theme set on the control: clear the local value, read the theme's, and set a new collection of the
   theme's transitions and the declared one (the theme's collection is shared between controls and never mutated). The
   theme's styles reach the control when it is attached, so this runs again on attach, keeping the same transition
   object so the change neither restarts nor cuts it.
4. Unset: a channel's modifier removed writes its identity value; all removed clears `RenderTransform` and drops the
   transforms; a transition removed clears that `Transitions` (the value goes to its target, measured), and the
   control's falls back to the theme's.

**Migration** (`renames.json`, the migration tables): `.Translation(x, y, 0)` → `.Translation(x, y)`, with a diagnostic
for a non-zero z; `.Scale(Vector3)` → `.Scale(x, y)`; `.TransformOrigin(x, y)` →
`.RenderTransformOrigin(new RelativePoint(x, y, RelativeUnit.Relative))`; `.ScaleTransition(Vector3Transition)` and
`.TranslationTransition(Vector3Transition)` → the duration, with a diagnostic when the axis mask leaves an axis out; a
`TimeSpan` argument stays.

**Tests** (headless, as the probes: write, tick, sleep, tick, read): each channel mid-flight; only declared channels
animate; mount doesn't animate; a value declared with its transition animates; an unchanged re-render doesn't restart
(read late, where a restart lags the original track most); a changed transition rebuilds and an equal one doesn't; a
retarget continues; unset restores identity; Button keeps its theme transition. A test that sleeps needs a margin: the
probes checked progress within 0.15 of the elapsed time's (0.1 for the late reads).

## 6. Later

- **Layout animation** (`.LayoutAnimation()`, and the moves of `Animations.Animate`): an implicit `Offset` animation,
  and `Size` for a resize, on the control's composition visual, set once it is rendered (measured to work headless,
  section 4.6). Whether a keyed move keeps the control's composition visual, and so its animation, wasn't measured.
- **Springs** (`Curve.Spring`, `.SpringLayoutAnimation`): `SpringEasing` with mass 1, stiffness ω², damping 2ζω, where
  ω = 2π × duration / period (Avalonia's solver runs its time from 0 to 1 over the duration), over a duration long
  enough to settle. An approximation: Avalonia
  solves the spring over a fixed duration, and a retarget starts at zero velocity, where WinUI's spring keeps its
  velocity. Not measured.
- **`.Animate(curve)` and `WithAnimation`:** the alpha's transitions built from a curve, on every channel or the chosen
  ones; `WithAnimation` attaches them for one render's writes.
- **Enter and exit** (`.Transition`): enter by mounting at the start values and writing the targets under transitions;
  exit through the reconciler's exit-transition seam (`RemoveChildWithExitTransition`, tier 3 today), keeping the
  control until an `Animation.RunAsync` completes.
- **Interaction states:** a `Style` per state with setters on the channels and the brushes, in the control's `Styles`;
  it meets the theme's own pointer-over and pressed styles on the button family.
- **Keyframes:** `Avalonia.Animation.Animation` with `KeyFrames`, run when the trigger changes.
- **Stagger, scroll-linked, connected animation, background transition:** as the mapping table says.

## 7. Risks

- **The button family's theme transforms.** A transform modifier on Button, HyperlinkButton, RepeatButton,
  ToggleButton, DropDownButton or NotificationCard replaces the Fluent theme's press scale while it is set (measured
  that the theme sets `RenderTransform` on them; the replacement follows from local values outranking styles). Either
  document it, or move the transform channels to the compositor later (they would compose with the theme's
  `RenderTransform`).
- **The pivot.** Avalonia's default origin is the centre; Reactor's is the top-left corner. Code migrated from Reactor
  that scales or rotates without `.TransformOrigin` turns about a different point. Both sample files that set an origin
  set the centre. Decided (the developer, 2026-12-01): the centre, Avalonia's default; the migration should report
  such code once the migration side is unfrozen (#235).
- **Rebuilt easings.** An easing created in each render (`new CubicEaseOut()`) has no value equality of its own; the
  comparison by type and parameters above keeps the transitions, and an unknown easing type compared by reference
  rebuilds them each render, cutting a running animation (measured, section 4.3).
- **UI-thread cost** grows with the number of controls animating at once: 4 to 23 µs each per frame here, on top of
  rendering (section 4.5). Many hundreds animating together would want the compositor.
- **Right-to-left:** Reactor's origin is flow-relative. Avalonia applies its mirror transform before the render
  transform; whether `RenderTransformOrigin` is flow-relative there wasn't measured.
- **Headless timing is real time.** Tests of transitions sleep, and a loaded machine stretches the sleeps; checks on
  progress against the elapsed time hold, fixed expectations wouldn't.
