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
  It needs no display, so it runs in a container or on CI too.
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
| `tree` | The visual tree as a flat list of nodes: id, Avalonia type, name, automation id and name, bounds in the window's coordinates, text, visibility, the component that rendered it, parent and children. `view: "full"` adds enabled and focus state, sizes, margin, padding and alignment, the parent's layout, opacity, transforms, classes, and the control's own state (checked, selected, value…). `selector` gives one subtree |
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
| Name | `[name='Increment']` | `.AutomationName(...)`, or failing that the control's text |
| Type path | `Button`, `Button[1]`, `StackPanel > TextBox` | Controls by Avalonia's type name, an index among the matches in tree order, each step below the one before |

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

## Not there yet

- **A real window** (`--window`, #154): the same server over the app's own window. Input and capture would need a
  second path besides the headless one.
- **Source file and line** on tree nodes (#155): each node names its component today. File and line need elements stamped
  with their call site.
- **Upstream's other tools:** `fire` (calling a handler directly), `reload` (the client restarts the server instead),
  and the property, style and resource tools.
