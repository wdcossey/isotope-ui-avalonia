# Isotope.UI.Avalonia.Desktop

The one-line desktop startup for [Isotope.UI.Avalonia](https://www.nuget.org/packages/Isotope.UI.Avalonia): React-style
function components and hooks for Avalonia 12.

`IsotopeApp.Run("Counter", Counter, width: 400, height: 300)` opens a function component in a window, and
`IsotopeApp.Run<App>("Title", width: 800, height: 600)` a class component, on Windows, macOS and Linux. Both run over
`IsotopeApp.CreateDefaultAppBuilder()`: an Avalonia app with the Fluent theme on the platform Avalonia detects. Pass that
builder, configured further, to `IsotopeApp.Run(builder, ...)` to keep the defaults and add to them.

The default builder also registers the platform's services: what Isotope reads from the OS where Avalonia doesn't
report it. On Windows, that's reduced motion and the high contrast scheme's name, for `UseReducedMotion()` and
`UseHighContrastScheme()`. An app that builds its own `AppBuilder` adds `.UseIsotopePlatformServices()`.

Targets `net9.0`, `net10.0` and `net11.0`. `IsotopeApp.Run` and `CreateDefaultAppBuilder` are C# 14 extension members:
an app on `net9.0` (C# 13 by default) sets `<LangVersion>14</LangVersion>`, which needs the .NET 10 SDK or later.

A package of its own, as `Avalonia.Desktop` is, so the library stays free of the desktop backends for other heads.

> **Alpha.** The API may still change. An independent project, not affiliated with or endorsed by Microsoft or the
> Avalonia project.

## Licence

MIT. See `LICENSE` and `licenses/microsoft-ui-reactor/` in the package.
