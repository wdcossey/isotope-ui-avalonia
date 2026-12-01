# Isotope.UI.Devtools

Live devtools for [Isotope.UI.Avalonia](https://www.nuget.org/packages/Isotope.UI.Avalonia) apps, for coding agents. An
app calls `builder.UseDevtools()` on its Avalonia `AppBuilder` (under `#if DEBUG`), and an agent's MCP client starts it
with `--isotope-devtools`, for example `dotnet run --project MyApp -- --isotope-devtools`. The app then runs on Avalonia's
headless platform, drawn with Skia, and is an MCP server over its own stdin and stdout.

| Tool | What it does |
|---|---|
| `windows`, `components` | The open windows, and the components mounted in each |
| `tree` | The visual tree after layout: each control's stable id, type, automation id and name, bounds, text, the component that rendered it, and in a Debug build the source file and line that built it |
| `screenshot` | A PNG of the window or of one control |
| `state` | The hook values of a component, or of all of them |
| `click`, `type`, `key`, `focus`, `scroll`, `toggle`, `select` | Input through Avalonia's own pointer and keyboard, after which the app settles, so the next tree shows the result |
| `waitFor` | Waits until the tree matches a predicate |
| `version` | The app's build and the versions |

Controls are selected by node id (`r:main/Counter/#increment`), automation id (`#increment`), name (`[name='Save']`),
type path (`Button[1]`, `StackPanel > TextBox`) or source line (`{file:'Counter.cs',line:12}`).

There is no port and no token: only the process that started the app can talk to it. stdout belongs to the protocol,
so the app's `Console.Out` moves to stderr. When the client closes stdin, the app shuts down.

The guide, with the MCP client configs: `docs/guide/devtools.md` in the repository, also served by the repository's MCP
server (`Isotope.UI.Mcp`, not on nuget.org yet) as `isotope://guides/devtools`.

Targets `net9.0`, `net10.0` and `net11.0`, and must have the same version as `Isotope.UI.Avalonia`.

> **Alpha.** The API may still change. An independent project, not affiliated with or endorsed by Microsoft or the
> Avalonia project.

## Licence

MIT. See `LICENSE` and `licenses/microsoft-ui-reactor/` in the package.
