# Devtools for agents

`Isotope.UI.Devtools` lets a coding agent see and drive a running Isotope app. Started with `--isotope-devtools`, the
app runs on Avalonia's headless platform and is an MCP server over its own stdin and stdout. The agent reads the
element tree with its post-layout bounds, takes screenshots, reads component state, and clicks, types and presses keys
through Avalonia's own input. It is modelled on Microsoft.UI.Reactor's devtools (`mur devtools`): the same tools,
arguments and results, written for Avalonia.

The code blocks on this page are regions of the devtools test app (`tests/Isotope.UI.Devtools.TestApp`), which
`Isotope.UI.Devtools.Tests` starts with the flag and drives over stdio.

## Set up

Devtools need two things: the `UseDevtools()` call on the app's `AppBuilder`, from the package `Isotope.UI.Devtools`,
and the command-line flag `--isotope-devtools`. The call goes under `#if DEBUG`, so a release build has no devtools.
Without the flag, the call changes nothing and the app opens its usual window.

Add the package to the app's project, in Debug builds only:

```xml
<ItemGroup Condition="'$(Configuration)' == 'Debug'">
  <PackageReference Include="Isotope.UI.Devtools" Version="<the version of your Isotope.UI.Avalonia>" />
</ItemGroup>
```

Then call `UseDevtools()` on the builder before `IsotopeApp.Run`:

<!-- snippet: devtools-start -->
```csharp
public static int Main(string[] args)
{
    var builder = IsotopeApp.CreateDefaultAppBuilder();
    #if DEBUG
    builder.UseDevtools(); // with --isotope-devtools: headless, and an MCP server over stdin and stdout
    #endif
    return IsotopeApp.Run(builder, "Devtools test app", App, args, width: 600, height: 600);
}
```

An app with its own builder (`AppBuilder.Configure<App>().UsePlatformDetect()`) calls it the same way, after the
builder's platform calls: a platform call after it would put a real window back, so the app stops at start-up instead. The package
and `Isotope.UI.Avalonia` must have the same version: at start-up, `UseDevtools()` throws if they don't.

What the flag changes:

- **No real window.** The app runs on Avalonia's headless platform, drawn with Skia, so screenshots show real frames.
  It needs no display, so it runs in a container or on CI too. Text is drawn with the fonts installed on the machine,
  so emoji need an emoji font there: without one (a bare container or CI image) they draw as empty boxes. On Linux,
  install Noto Color Emoji (`google-noto-color-emoji-fonts` on Fedora, `fonts-noto-color-emoji` on Debian and Ubuntu);
  Windows and macOS have one already.
- **stdout belongs to the protocol.** `Console.Out` moves to stderr when `UseDevtools()` runs, so the app's own
  `Console.WriteLine` output goes there. Call `UseDevtools()` before anything prints.
- **The client owns the app.** When the client closes stdin, the app shuts down. To reload after a code change,
  rebuild and restart the server from the client.
- **No port and no token.** Only the process that started the app can talk to it, over the pipes it holds.

If the app is started with the flag but never calls `UseDevtools()`, `IsotopeApp.Run` opens no window. It prints how to
add the call to stderr and exits with code 2.

## Connect an MCP client

The server is the app itself, started with the flag. Claude Code:

```sh
claude mcp add my-app -- dotnet run --project path/to/MyApp -- --isotope-devtools
```

Or a project's `.mcp.json`, which Claude Code and other clients read:

```json
{
  "mcpServers": {
    "my-app": { "command": "dotnet", "args": ["run", "--project", "path/to/MyApp", "--", "--isotope-devtools"] }
  }
}
```

VS Code (`.vscode/mcp.json`):

```json
{
  "servers": {
    "my-app": { "type": "stdio", "command": "dotnet", "args": ["run", "--project", "path/to/MyApp", "--", "--isotope-devtools"] }
  }
}
```

`dotnet run` builds the app before starting it. If the client gives up on a slow first build, build first and add
`--no-build` after `run`, or start the built DLL: `dotnet path/to/MyApp/bin/Debug/net10.0/MyApp.dll --isotope-devtools`.

## Tools

| Tool | What it does |
|---|---|
| `windows` | The open windows: `id` (`main`, `win2`, …), title, bounds, whether it is the main one, and its root component |
| `components` | The components mounted in a window, in tree order: id, name, kind (`root`, `function`, `memo`, `class`), parent, hook count |
| `tree` | The visual tree as a flat list of nodes: id, Avalonia type, name, automation id and name, bounds in the window's coordinates, text, visibility, the component that rendered it, the source file and line that built it (`source`, see below), parent and children. `view: "full"` adds enabled and focus state, sizes, margin, padding and alignment, the parent's layout, opacity, transforms, classes, and the control's own state (checked, selected, value…). `selector` gives one subtree |
| `screenshot` | A PNG of the window, or of one control's bounds (`selector`) |
| `state` | The hook table of one component (`selector`: its id, its name, or any control inside it) or of all of them: each hook's kind, index, value type and value |
| `click` | A pointer press and release at the control's centre (`button`: left, right or middle) |
| `type` | Text typed into a text box (or the one inside the control), at the end of its text or in place of it (`clear: true`) |
| `key` | A key press with `modifiers` (`Control`, `Shift`, `Alt`, `Meta`), to the focused control or to `selector` |
| `focus` | Keyboard focus on a control |
| `scroll` | Mouse-wheel scrolling by pixels (`by: { horizontal, vertical }`), or a control brought into view (`to`) |
| `toggle` | A click on a check box, radio button, toggle switch or toggle button (or an expander's header), with its new state |
| `select` | A click on an item of a list box, combo box (opened first), tab control or tree view |
| `waitFor` | Waits until a `predicate` (`selector`, `textEquals`, `textMatches`, `visible`, `count`) holds, or `timeoutMs` passes |
| `version` | The build (it changes with every build of the app), the process id and the Isotope, devtools and Avalonia versions |

Input goes through Avalonia's own input, as a user's does: hit testing, routing, focus and the controls' own handlers
all run, and nothing calls a handler directly. A click first checks what is under the point. If another control covers
the target, or it is scrolled out of view, the click is refused with `obscured` rather than landing on something else.
After an action, the tool waits until the app has rendered and laid out what it caused, so the next `tree` or
`screenshot` shows the result.

Each result is JSON in a text block (`screenshot` adds the image). A failure is an error result,
`{ "error": { "code", "message", … } }`. The codes are:

- `unknown-selector`, `gone`, `invalid-selector`, and `ambiguous-selector` with its `candidates`;
- `unknown-window`, `window-required` with the `activeIds`, and `window-mismatch`;
- `not-interactable` with a `reason`, `obscured` with what was `hit`, and `offscreen`;
- `no-pattern` (the control can't do that), `not-scrollable`, `unknown-key`, `invalid-argument`, `not-ready` and `timeout`.

## Selectors and node ids

A tool that acts on a control takes a selector:

| Selector | Example | Matches |
|---|---|---|
| Node id | `r:main/Counter/#increment` | The id `tree` gave the control |
| Automation id | `#increment` | `.AutomationId("increment")` |
| Name | `[name='Increment']` | `.AutomationName(...)`, or failing that the control's text (the tree's `text`: a text block's or text box's text; a menu item's, tab's, expander's or tree view item's string header; or else a content control's string content, as a button's). The outermost control that matches claims the controls inside it, so the button, not the text block in it, is the one match |
| Type path | `Button`, `Button[1]`, `StackPanel > TextBox` | Controls by Avalonia's type name, an index among the matches in tree order, each step below the one before |
| Source | `{file:'Counter.cs',line:12}`, `{component:'Counter',line:12}` | The control whose element that line built (see below). `file` is the tree's `source.file` or its last segments (`Pages/Counter.cs`); `component` is the tree's `component`; give a line and either or both |

A selector that matches several controls is an error that lists them; a tool never picks the first. Give the controls
an agent drives an automation id, as this component does:

<!-- snippet: devtools-counter -->
```csharp
public static Element Counter(RenderContext ctx)
{
    var (count, setCount) = ctx.UseState(0);
    return HStack(
        TextBlock($"Clicked {count} times").AutomationId("count"),
        Button("Increment", () => setCount(count + 1)).AutomationId("increment"));
}
```

A node id is `r:<window>/<component path>/<local part>`:

- **Component path.** The chain of mounted components from the root, such as `App/Counter`. A second component of
  the same name under the same parent is `Counter[1]`.
- **Local part.** `#<automationId>` when the control has an automation id. Otherwise `<Type>[n]`, its index among the
  controls of that type in the same component (template parts included): `r:main/App/Counter/TextBlock[0]`.
- **Components and window.** A component's own node is its path alone: `r:main/App/Counter`. The window is
  `r:main/~`, and what lies outside every component (the window's frame, the popup layer) is under `r:main/~/`.

As in Reactor, a control gets its id the first time a tree walk sees it, and keeps it while it lives, however the tree
around it changes. When the control leaves the window, its id answers `gone`, until a control in the same place
takes it over.

## Source file and line

In a Debug build, each `tree` node whose control a factory call built says where that call is, so an agent can go
from what it sees to the line to change:

```json
{ "id": "r:main/App/Counter/#count", "type": "TextBlock", "text": "Clicked 0 times", "component": "Counter",
  "source": { "file": "/src/MyApp/Program.cs", "line": 42 } }
```

`file` is the path the build recorded: absolute in a local build, `/_/…` in a deterministic CI build. The line is the
one with the call's opening parenthesis. A line that built several controls (a row and its buttons, a list's items)
makes a source selector ambiguous, and the error lists the candidates' ids.

It works as Reactor's source mapping does (its spec 010), with Isotope's names, and has two switches:

- **The build:** the MSBuild property `IsotopeSourceMap`, which `Isotope.UI.Avalonia` sets on in Debug builds and off
  in Release. When it is on, the package's source-map generator adds a C# interceptor to each `Factories` call in the
  project, which calls the factory and stamps the element it returns (a copy, `with { CallSite = … }`). No factory
  signature changes. The project also gets the define `ISOTOPE_SOURCEMAP`. A Release build doesn't load the generator
  and costs nothing. The generator adds to the build time of each Debug build, in proportion to the factory calls it
  intercepts: measured on this repository, the compiler's time for its test project (2,405 calls) went from 1.8–2.0 s to
  4.6–5.1 s, and for the sample app (229 calls) from 0.07–0.10 s to 0.22–0.30 s. To turn it off in Debug, or on in Release (the binary then holds the source
  paths: don't ship one), set the property in the project:

  ```xml
  <PropertyGroup>
    <IsotopeSourceMap>false</IsotopeSourceMap>
  </PropertyGroup>
  ```

- **The run:** `IsotopeSourceMap.Enabled` (`Isotope.UI.Diagnostics`), off by default, even in Debug. The interceptors
  stamp only while it is on, so a Debug run without devtools allocates nothing more per element. (Each
  `IsotopeApp.Run`, `OpenWindow` or `Mount` call also opens a small root-mount scope, upstream's, which nothing reads yet.) `UseDevtools()` turns it on when
  the app starts with `--isotope-devtools`; the environment variable `ISOTOPE_SOURCEMAP=1` turns it on at start-up for
  any run, and code can set it.

`IsotopeSourceMap.GetSource(control)` gives a mounted control's call site in code, as `tree` reads it.

What has no `source`: template parts (a button's presenter and text), window chrome, elements built with `new` or by
code that isn't a `Factories` call, and elements built before the flag was on. A helper that wraps a factory reports
its own line; mark it `[IsotopeSourceTransparent]` to report its caller's instead (the generator warns with
`ISOTOPE_SOURCEMAP_001` when it can't honour that: the helper must be static and not private).

## Not there yet

- **A real window** (`--window`, #154): the same server over the app's own window. Input and capture would need a
  second path besides the headless one.
- **Upstream's other tools:** `fire` (calling a handler directly), `reload` (the client restarts the server instead),
  and the property, style and resource tools.
