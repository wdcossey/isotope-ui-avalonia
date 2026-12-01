# Theme tokens

Reactor's `Theme` tokens, on Avalonia: semantic brushes such as `Theme.PrimaryText`, `Theme.CardBackground` and
`Theme.Accent`, with Reactor's names. They follow the light and dark themes and high contrast, without a re-render.

Every code block on this page is a region of the test project, run by `ThemeTokenTests` or `ResourceOverrideTests` in
a headless window.

## Using them

A token goes where a brush would, through the `ThemeRef` overloads of `Background`, `Foreground`, `BorderBrush`,
`WithBorder` and a split view's `PaneBackground`:

<!-- snippet: theme-card -->
```csharp
public static Element Card(RenderContext ctx)
{
    var (count, setCount) = ctx.UseState(0);
    return Border(
            VStack(8,
                TextBlock("Theme tokens").Foreground(Theme.PrimaryText),
                TextBlock($"Clicked {count} times").Foreground(Theme.SecondaryText),
                Button("Click", () => setCount(count + 1))))
        .Background(Theme.CardBackground)
        .WithBorder(Theme.CardStroke);
}
```

- `Theme` holds upstream's 36 tokens: text (`PrimaryText`, `SecondaryText`, `TertiaryText`, `DisabledText`,
  `AccentText`), accent fills, surfaces (`SolidBackground`, `CardBackground`, `LayerFill`, `SubtleFill`, `SmokeFill`),
  control fills, strokes (`CardStroke`, `SurfaceStroke`, `DividerStroke`, `ControlStroke`…) and the signal colours
  (`SystemSuccess`, `SystemCaution`, `SystemCritical`… and their backgrounds).
- `Theme.Ref("TextOnAccentFillColorPrimaryBrush")` names any other key.
- With `using static Isotope.UI.Core.Theme;`, the tokens are bare names: `.Foreground(SecondaryText)`.

## Where the values come from

A token is a resource key (`Theme.PrimaryText` is `TextFillColorPrimaryBrush`, WinUI's name). For a control it
resolves, in this order:

1. **The resources the control sees,** for its theme variant: its own, its ancestors', the window's, the
   application's and its styles'. An app overrides a token by defining its key there, for one theme or both.
2. **Isotope's built-in values,** which are WinUI's Fluent values for light and dark. Avalonia's Fluent theme doesn't
   define these keys.
   - The accent tokens take the Fluent theme's `SystemAccentColor` shades, which follow the platform's accent colour.
   - In high contrast (the platform's contrast preference, as `UseHighContrast` reads it), the built-in values are
     Windows' High Contrast Black or White colours, for a dark or light theme.

A bound token is resolved again when the control's theme variant changes, when the resources it sees change, and
when the contrast preference changes. No component re-renders. A brush the element sets itself, such as
`.Background(Brushes.Red)` or a border's `BorderBrush`, wins over a token, as a local value does in Avalonia.

## A subtree in another theme

`.RequestedThemeVariant(variant)` puts an element and everything inside it in a theme variant, whatever its window's or
the app's: a dark sidebar beside light content, or a panel that follows a toggle. `ThemeVariant.Default` follows the
parent's variant again.

<!-- snippet: theme-variant-sidebar -->
```csharp
public static Element Sidebar(RenderContext ctx)
{
    var (dark, setDark) = ctx.UseState(true);
    return HStack(
        VStack(8,
                TextBlock("Sidebar").Foreground(Theme.PrimaryText),
                ToggleSwitch(dark, setDark))
            .Background(Theme.SolidBackground)
            // Dark whatever the app's theme; Default follows it again.
            .RequestedThemeVariant(dark ? ThemeVariant.Dark : ThemeVariant.Default),
        TextBlock("Content").Foreground(Theme.PrimaryText));
}
```

- It is Avalonia's `RequestedThemeVariant` (`ThemeVariant` is in `Avalonia.Styling`), written on the element's own
  control, which is then the scope of its subtree, as a `ThemeVariantScope` is: no control is added around it. The
  element's own tokens (the sidebar's background above) take the variant too, as on WinUI.
- Inside it, bound tokens, the Fluent theme's control looks and the resources the controls see follow the variant, with
  no re-render. Switching the variant, or adding or taking off the modifier on a later render, updates the same
  controls: nothing is mounted again, and their state stays.
- The theme hooks don't see it: `UseColorScheme()` and `UseIsDarkTheme()` in a component inside report the host's
  theme, as upstream's report the app's. So a token read in a render (`ThemeRef.Resolve(key, dark)`, below) is the
  host's theme's, and a `ThemeResource` value ([below](#other-theme-resources)) the app's; inside a subtree with its
  own variant, use a bound token.

## Reading a token in a render

`ThemeRef.Resolve(key, isDark)` returns the brush (Avalonia's `IBrush`) from the application's resources and the
built-in values. Pair it with `UseIsDarkTheme()`, which re-renders the component when the theme changes:

<!-- snippet: theme-resolve -->
```csharp
public static Element Swatch(RenderContext ctx)
{
    // A brush read in the render: the theme hook re-renders the component when the theme changes.
    var dark = ctx.UseIsDarkTheme();
    IBrush? accent = ThemeRef.Resolve(Theme.Accent.ResourceKey, dark);
    return TextBlock(dark ? "Accent on dark" : "Accent on light").Background(accent);
}
```

After editing the application's resources in a way that isn't a theme change, call `Theme.NotifyResourcesChanged()`:
every live host renders its whole tree once, past memoized components, as upstream's does. A host does the same by
itself when the platform's contrast preference switches (high contrast on or off), since the theme variant, and so
`UseIsDarkTheme()`, may not change with it.

## Other theme resources

`ThemeResource` (upstream's helper) reads a resource by key from the application's resources and its styles, for the
app's theme: `ThemeResource.CornerRadius("ControlCornerRadius")` and `ThemeResource.CornerRadius("OverlayCornerRadius")`
are the Fluent theme's radii for controls and for flyouts and cards. `ThemeResource.Brush(key)` falls back to the
built-in tokens, as a `ThemeRef` does. `Double`, `Thickness` and `Get<T>` read other values. Each returns Avalonia's
type, and throws `KeyNotFoundException` for a missing key (`Get<T>` returns its default instead). Unlike a bound
token, a value read this way doesn't follow a theme change on its own.

## Per-control resource overrides

`.Resources(r => r.Set(key, value))` puts values in the control's own resources, where its theme looks first. The
Fluent theme styles each state of a control from such keys, so a button gets brand colours for its pointer-over and
pressed states too, with no new template. Set on a panel, the values reach every control inside it:

<!-- snippet: theme-resources -->
```csharp
public static Element BrandButtons(RenderContext ctx) =>
    VStack(8,
        // A brand-coloured button: its theme uses the values in every state it styles.
        Button("Submit", () => { }).Resources(r => r
            .Set("ButtonBackground", "#0078D4")
            .Set("ButtonBackgroundPointerOver", "#106EBE")
            .Set("ButtonBackgroundPressed", "#005A9E")
            .Set("ButtonForeground", "#FFFFFF")),
        // Set on a panel, the values reach the buttons inside it. A token follows the theme.
        HStack(8,
                Button("Accent", () => { }),
                Button("Thick border", () => { }))
            .Resources(r => r
                .Set("ButtonBackground", Theme.Accent)
                .Set("ButtonForeground", Theme.Ref("TextOnAccentFillColorPrimaryBrush"))
                .Set("ButtonBorderThemeThickness", 3.0)));
```

- **Values:** a colour string (parsed with Avalonia's `Brush.Parse`) or an `IBrush`, a token, a number, a
  `CornerRadius`, a `Thickness`, a `FontWeight`, a `FontFamily`, a `bool`, a `GridLength`, or `SetColor(key, color)`
  for a resource that is a colour. A number under a key whose theme value is a thickness or a corner radius is that
  value on every side or corner (`ButtonBorderThemeThickness`, `ControlCornerRadius`), and a colour string or a token
  under a key whose theme value is a colour is that colour, with the brush's opacity as its alpha (`SystemAccentColor`):
  Avalonia doesn't convert them, and a control given a resource of the wrong type throws. The theme's value is looked
  up outside the control, so a key a window or a panel defines is converted for theirs once the control is in it.
- **A token** is resolved as a bound token is, from the resources outside the control and then the built-in values,
  for the control's theme variant and contrast preference. It is resolved again when they change, with no re-render. A
  key given a token and a literal takes the token's brush, and the literal while the token resolves to nothing.
- **Every render** writes the values, so a value from state follows it, and a key the render no longer sets is removed.
  Only keys the overrides wrote are removed, and only while they still hold the value written: a resource your own code
  set since stays, and one the overrides replaced comes back. Between renders, a value your code puts under one of the
  keys stays until the next render writes the key again. Calling `.Resources` again on the same element replaces its
  overrides.
- **The keys are Avalonia's theme's.** Avalonia's Fluent theme names the controls' resources as WinUI does for the keys
  upstream's samples set (`ButtonBackground`, `ButtonBackgroundPointerOver`, `ButtonBorderBrush`, `ButtonForeground`…,
  `ButtonBorderThemeThickness`, `ControlCornerRadius`, `TextControlForeground`), so Reactor code keeps its keys. For
  another control, look up its keys in Avalonia's Fluent theme: a key the theme doesn't use is stored and changes nothing.

## Coming from Reactor

- **The values.** WinUI resolves the keys from its own theme resources; here they come from the app's Avalonia
  resources, then from Isotope's copy of WinUI's Fluent values. The look matches WinUI's, not Avalonia Fluent's own
  control colours.
- **High contrast** uses Windows' default high-contrast colours: Avalonia exposes the contrast preference, not the
  user's high-contrast palette.
- **Style priority.** Upstream applies a token as a synthesized `{ThemeResource}` style; here it is a binding at
  Avalonia's style priority. In both, a brush set on the element wins.
- **Borders on panels.** Avalonia's panels (`VStack`, `Grid`…) have no border, so a stack, grid or wrap panel given
  `WithBorder` (a border width) is mounted inside a `Border` that takes its token
  ([Writing components](writing-components.md)); `BorderBrush` alone, with no width, draws nothing.
  A property a control doesn't have, or whose type isn't a brush, is skipped, as is `Foreground` on a `Border`.
- **Resource overrides** (`.Resources(...)`, above) are written into Avalonia's `Resources` as upstream's are into
  WinUI's, with Avalonia's value types. Here a token in them is resolved again by the control itself when its theme or
  the contrast preference changes, as a bound token is; a number or colour string is converted to the theme's type for
  its key; and an invalid colour string throws `FormatException`, where upstream's stores a grey brush.
- **`.RequestedTheme(ElementTheme.Dark)`** is `.RequestedThemeVariant(ThemeVariant.Dark)`, which the migration
  rewrites ([above](#a-subtree-in-another-theme)).
- The type ramp is the named text styles (`Title`, `Body`, `Caption`…, [text styles](text-styles.md)). Upstream's
  `Theme` has no spacing or corner-radius tokens: its corner radii are `ThemeResource.CornerRadius(...)`, above.
