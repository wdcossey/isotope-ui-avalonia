# Theme tokens

Reactor's `Theme` tokens, on Avalonia: semantic brushes such as `Theme.PrimaryText`, `Theme.CardBackground` and
`Theme.Accent`, with Reactor's names. They follow the light and dark themes and high contrast, without a re-render.

Every code block on this page is a region of the test project, run by `ThemeTokenTests` in a headless window.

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
- **`.RequestedTheme(ElementTheme.Dark)`** is `.RequestedThemeVariant(ThemeVariant.Dark)`, which the migration
  rewrites ([above](#a-subtree-in-another-theme)).
- **Not ported yet:** per-control resource overrides (`.Resources(r => r.Set(key, themeRef))`). The type ramp is the
  named text styles (`Title`, `Body`, `Caption`…, [text styles](text-styles.md)). Upstream's `Theme` has no spacing or
  corner-radius tokens: its corner radii are `ThemeResource.CornerRadius(...)`, above.
