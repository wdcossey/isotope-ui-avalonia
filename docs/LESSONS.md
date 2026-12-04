# Lessons

Traps already hit, with the fix. Some come from earlier projects run the same way, and some from this one. Add one
when a new trap is hit, with the date. Never name people, other projects or clients.

## This project

- **The working directory drifts into `upstream/`, and its `global.json` changes the toolchain.** `dotnet test` then
  ran under Microsoft.Testing.Platform: it printed "Passed!" with no counts, and later rejected `--filter` and
  `--logger`. Give every build and test call an explicit working directory, and distrust a summary without counts.
  (2026-11-22)
- **A review finding the reviewer only "recalls" must be proven before it is fixed.** One review said "alignment changes
  don't re-measure in Avalonia". A test written for it stayed green with the fix removed, so the fix was dropped and the
  test kept as a guard. (2026-11-22)
- **A predicted bug can be real with a different cause.** A finding about a nested FlexPanel was reproduced by a test,
  but the cause was another one: Avalonia re-measures a child at its old exact slot. The fix followed the test, not the
  prediction. (2026-11-22)
- **Merging a branch that untracked a file deletes the working copy.** `git rm --cached` kept HANDOVER.md, but merging
  that change into a branch where the file was still tracked removed it from disk. Restore it from the previous commit
  (`git show HEAD~1:<file>`) once it is ignored. (2026-11-23)
- **A junction inside a worktree makes recursive deletes dangerous.** `git worktree remove --force` stopped at the
  `upstream` junction with "permission denied". Delete the link itself first (PowerShell `(Get-Item <link>).Delete()`),
  then the folder. Check `upstream/` is intact afterwards. (2026-11-22)
- **Research agents may be blocked from writing report files,** and their transcript file can come back empty. Brief
  them to return the whole report in their reply. (2026-11-22)
- **Branch names in merge subjects carry usernames.** "Merge pull request #N from org/<user>/…" brought contributors'
  usernames into script output. Strip the source branch when collecting history. (2026-11-23)

- **Vendored bytes need `-text`.** With `core.autocrlf=true` a checkout turns LF into CRLF, so a byte-exact `--check`
  fails on every Windows clone. `tools/sync` writes `src/Upstream/.gitattributes` with `* -text`. (2026-11-23)
- **Squash a branch whose history once held personal data.** An intermediate commit vendored a third-party notice
  naming a person; a later commit removed it. A `--no-ff` merge would have kept it in `main`'s history, so the branch was
  squashed into one commit. (2026-11-23)

- **A test that makes commits needs its own git identity.** A harness test passed on a developer machine and failed on a
  fresh CI runner ("Author identity unknown"): the code under test committed with the machine's identity. Fixture repos
  set `user.name`/`user.email` locally; reproduce with `GIT_CONFIG_GLOBAL=<empty file>` and `GIT_CONFIG_NOSYSTEM=1`.
  (2026-11-23)

- **`Dispatcher.UIThread` can change between Avalonia headless tests.** A cached UI-thread queue kept posting to an
  old dispatcher. Don't cache it; compare before reusing. (2026-11-23)
- **`Task.Run(...).GetAwaiter().GetResult()` can run the task inline on the waiting thread,** so a test of
  off-thread code silently ran on the UI thread. Use a dedicated `Thread`. (2026-11-23)

- **A guard on raw text fights ordered transform rules.** A rule that ate another rule's match made the "matches an
  unlisted file" guard fire. Check the text as transformed so far, and run repo-wide (glob) rules last so they can't hide
  new code from the guard. (2026-11-23)

- **Avalonia raises `TextBox.TextChanged` after the write, even outside a window.** A controlled write's echo arrives
  late, so each write needs its own suppression token, and headless tests pump the dispatcher. (2026-11-23)
- **An Avalonia control can raise its change event posted, from its template, or again when the template is applied.**
  An armed echo for one write and one event misses these: keep the value last written or reported and drop an event
  that reads it back (CalendarDatePicker, #228). (2026-12-01)
- **Headless transitions stall on an empty dispatcher queue.** Avalonia asks for a running transition's next frame
  through a DispatcherTimer, and `Dispatcher.RunJobs()` fires due timers only after it runs a job: a test that sleeps
  and pumps an empty queue sees the animation stand still. Post an empty job (`Dispatcher.UIThread.Post(() => { })`)
  before `RunJobs()` (#235). (2026-12-01)
- **Rules for newly vendored files must come before broader existing rules.** The "matches an unlisted file" guard sees
  the text as transformed so far, so a broader rule that runs first can consume what a new file-specific rule expects.
  (2026-11-23)
- **A test of an update path needs an element that changes,** or the update is skipped and the test passes with the
  behaviour broken (found while proving a test). (2026-11-23)

- **A regex scan can be quadratic on one long line, and ASCII in UTF-16 is valid UTF-8.** The first personal-data scan
  took 1.1 s on a 40k-character line (an unanchored email pattern), and read UTF-16 text as UTF-8 with NULs, finding
  nothing. Anchor patterns with a lookbehind, test a long line, and treat NUL bytes as binary. (2026-11-23)

- **Avalonia 12 binds `Dispatcher.UIThread` to the first thread that reads it** (reading it,
  `Dispatcher.CurrentDispatcher`, or creating a control). Ask `Dispatcher.FromThread(Thread.CurrentThread)` before
  `Dispatcher.UIThread.CheckAccess()`. A vendored upstream test found it as a 10 s timeout. (2026-11-23)
- **Avalonia clamps `DesiredSize` to the size offered; WinUI doesn't,** so ported code that measures at 0 to find
  min-content reads 0. (2026-11-23)
- **Avalonia's TextBlock lays out nothing at a width of 0** (its text layout is 0 wide, one line), so probe min-content
  at a width of 1 and add the Padding back. (2026-11-23)
- **A reorder test must move the row it checks:** a 3-item reverse leaves the middle row in place, so a positional diff
  passed it. (2026-11-23)
- **Plain `[Fact]` and `[AvaloniaFact]` tests share process-wide engine state** (`ReactorApp.UIDispatcher`); tests that
  set it run in a non-parallel collection. (2026-11-23) The whole assembly now runs one test at a time (#105). Each such
  test still restores it (below).

- **An exception escaping an Avalonia dispatcher job also faults the job's task, which nothing observes.** Avalonia's
  `DispatcherOperation.InvokeCore` creates the task in its `catch`, faults it and rethrows out of `RunJobs`; collected
  later, it fails upstream's tests that count unobserved task exceptions (`UseResourceThreadingTests`,
  `UseMutationThreadingTests`). A throwing `async void` does the same, because its exception is posted to the
  dispatcher (the drag source's start, #273). A test that lets one escape calls `UnobservedTasks.Surface()` before it
  ends. (2026-11-23; 2026-12-01)

- **A deliberate break that doesn't compile proves nothing:** with TreatWarningsAsErrors, `if (false)` fails the build
  and every test with it. Break with a condition the compiler can't fold. (2026-11-24)
- **The generator's analyzer warnings fail only in CI:** the test project builds it with warnings as warnings, while
  CI's sample-app build and `pack.mjs --warnings-as-errors` treat them as errors. An `==` between two symbols (RS1024)
  passed every local suite and the fresh-clone run, then failed `library` and `packages` on both OSes. Before pushing
  a generator change, run `dotnet build src/Isotope.UI.Avalonia.Generators -warnaserror`. (#281, 2026-12-03)
- **CI builds the tests with warnings as errors, and a local build doesn't** (`TreatWarningsAsErrors` is set in
  `ci.yml`'s environment). A nullable warning (CS8602) in a new test passed every local suite and the fresh-clone run,
  then failed `library` on both OSes. Before pushing, build the test project with `-p:TreatWarningsAsErrors=true`.
  (#299, 2026-12-04)
- **A sync can move spike A's error counts**, which the fresh-clone run doesn't check: upstream removing code the spike
  compiles against its stubs drops them. After a sync, run `node spikes/A-engine/run-spike.mjs 3` and `4` and compare
  with `expected-total.txt` and `expected-total-step4.txt`. (#299, 2026-12-04)
- **A temp clone of upstream on Windows needs `git -c core.longpaths=true`;** its tests/ paths are too long otherwise.
  (2026-11-24)

- **A control held one event payload** (upstream's box holds one type): a hand-coded event or controlled entry with
  another payload type replaced the first's, and it subscribed again on every render (a ComboBox lost its selection
  callback). Since #281 the seam keeps one payload per type, so a record's generated events and a helper's payload
  live side by side; entries of one control's own still share a type where they share state. (2026-11-24, 2026-12-03)
- **Avalonia's DatePicker sets MinYear/MaxYear in its constructor,** so ClearValue doesn't restore them, and it throws
  when MinYear passes MaxYear: write both, in order. (2026-11-24)
- **Avalonia raises Expander's Expanded/Collapsed after a posted transition;** a controlled entry listens to
  IsExpanded's change instead. (2026-11-24)
- **With `using static Isotope.UI.Factories`, `Grid.GetRow(...)` and `Border.BackgroundProperty` name the factory
  (CS0119).** Use an alias or the full name. (2026-11-24)

- **Yoga doesn't call a measure function for a child it sizes Exactly on both axes** (a basis of 0 with stretch), so
  FlexPanel's own final sweep measures that child, and a fix in the Yoga bridge alone misses it. (2026-11-24)
- **Two parts of a fix that each correct a bug hide each other from break tests.** A test stayed green with one part
  removed because the other corrected the layout one pass later. Prove it with both removed, and test what each part
  alone buys. (2026-11-24)

- **A headless benchmark that runs inside one dispatcher job never pumps the queue.** Closed windows piled up until the
  process reached 8.8 GB. Run `Dispatcher.UIThread.RunJobs()` and render a frame between runs, and print the heap at the
  end. (2026-11-24)
- **The first case timed in a fresh process runs cold.** A mount timed first took about 5 times as long as the same work
  later. Warm the JIT with an unprinted pass of every case before timing. (2026-11-24)

- **Roslyn `drop-member` keeps a `//` comment above the member** (only `///` and attributes go), so the comment
  outlives what it describes. Blank it with a text rule. (2026-11-24)
- **Replacing our type with upstream's can move a check from construction to render.** A setter that clears and then
  converts leaves the control half-built when the conversion throws. Convert first, then clear. (2026-11-24)

- **A keyed-move test must check that each key keeps its own control:** a wrong Move index left the texts in order,
  because the reconcile updated the swapped rows in place with each other's elements. (2026-11-24)

- **Avalonia's `SelectionChanged` and `PaneOpening`/`PaneClosing` bubble,** so a nested control's event reaches the
  outer control's handler: check `Source`. A test of this outside a window proves nothing, since untemplated content has
  no route to its host. (2026-11-24)
- **Avalonia's menu handler toggles a MenuItem before raising `Click`;** raising `ClickEvent` directly skips that. Click
  menus through a headless window. (2026-11-24)
- **A controlled value converted between types** (a double record, a decimal control) must be compared in the control's
  type, or a write that changes nothing leaves an echo token that swallows the next user change. (2026-11-24)
- **TabControl always keeps a tab selected,** so adding or removing tabs moves the selection inside the engine's update.
  (2026-11-24)

- **A break that crashes the test host (a stack overflow) shows as a smaller Total, not as the failing test.** Rerun
  that break filtered to the one test. (2026-11-24)

- **Avalonia's AutoCompleteBox raises `TextChanged` when it is shown with text,** without the text changing: drop a
  change event that leaves the text as it was. (2026-11-24)
- **A control's command disables it only once it is in a logical tree:** test command buttons in a headless window.
  (2026-11-24)
- **A subtree hung on an attached property (a tooltip) is invisible to walks over children and parents:** the dirty path
  and the context check must go through its owner. (2026-11-24)

- **A record member named like the control's content property becomes a generated child slot, even with
  `[WrapManual]`** (which does stop an items host); rule `gen-manual-content-slot` handles it. (2026-11-24)

- **csc doesn't run analyzers when a file has declaration errors, but `dotnet format` does:** count migration
  diagnostics outside the build. (2026-11-24)
- **Roslyn 4.14 can't read C# 14 extension members,** so tests compiling against `Isotope.UI.Avalonia.Desktop` need the
  SDK's compiler version. (2026-11-24)
- **`dotnet build -getItem` without `-t` only evaluates the project;** `dotnet msbuild -t:Build -getItem:…` prints the
  items even when the build fails. (2026-11-24)

- **A break must stop the behaviour, not one path to it:** `if (CheckAccess() && sender is null) Refresh()` still
  refreshed through the `else Dispatcher.Post(Refresh)` branch, so the test stayed green. Empty the handler instead.
  (2026-11-24)
- **`measure-samples.mjs` builds the worktree's library and checks git status at the end:** don't edit the worktree
  while it runs. (2026-11-24)

- **A scripted replace of a multi-line block must match exactly that block:** a pattern for "this bullet plus two
  lines" took the next bullet with it, and the README lost a line on `main` unnoticed. Diff the result before committing.
  (2026-11-24)

- **A skip count can come from a child:** an equal child under an updated parent is skipped too, so a test that a parent
  is skipped watches the parent's handler (a setter that counts), not `DebugElementsSkipped`. (2026-11-24)
- **`git checkout -- <file>` writes CRLF on Windows,** so an LF-anchored scripted edit made after restoring a break no
  longer matches: normalise line endings in the replace. (2026-11-24)

- **A portable PDB stores document paths in parts on its blob heap:** a byte search for a path finds nothing. Decode
  the Document table. (2026-11-24)
- **`dotnet build` keeps MSBuild nodes alive that lock DLLs in a temp `NUGET_PACKAGES` folder:** pass
  `--disable-build-servers`. (2026-11-24)
- **A headless `MouseDown`/`MouseUp` runs the due dispatcher timers first,** so a slow runner turns a click into a hold:
  a RepeatButton repeats, and a hover tooltip opens over the next control and takes its click. Mouse-click helpers that
  can reach a RepeatButton call `TestHost.HoldOffRepeat`, and the test app gives tooltips a one-minute `ShowDelay`. Reproduce with a
  `Thread.Sleep` between press and release (#55). (2026-11-24)
- **A project that references Isotope.UI.Avalonia.Desktop gets Avalonia's native libraries for every platform** (592 MB
  of Debug output for the MCP tool); a project that only reflects over the library drops them with a target after
  ResolvePackageAssets (src/Isotope.UI.Mcp). (2026-11-25)
- **An MCP stdio test that the server breaks can hang rather than fail,** leaving testhost and server processes that lock
  bin/ (MSB3027 on the next build): give stdio tests `[Fact(Timeout = ...)]`. (2026-11-25)
- **A ProjectReference to an Exe copies its runtimeconfig.json and deps.json next to the referencing tests,** so the
  tests can start it with `dotnet <tool>.dll` from their own folder. (2026-11-25)
- **C# 14 on net9.0 binds `array.Reverse()` to the span overload,** `MemoryExtensions.Reverse(Span<T>)`, which returns
  `void` (CS0023 on `.ToArray()`). .NET 10 added `Enumerable.Reverse(T[])`, so only net9.0 breaks. Write
  `Enumerable.Reverse(array)`. (2026-11-25)
- **C# 14 extension members can't be called at a framework's default C# version below 14.** A net9.0 app (C# 13) gets
  CS9260 on `ReactorApp.Run`. Measure a consumer at each target's default `LangVersion`, not the library's. (2026-11-25)
- **A package built in a clone of a local folder has no SourceLink.** Its `origin` is a path, so pack.mjs reports
  every package (no repository URL, no SourceLink). Set `origin` to the GitHub URL in a scratch clone first. (2026-11-25)
- **Avalonia's TextBlock has two contents that clear each other.** Writing `Text` (even `""`) empties `Inlines`, and adding
  an inline to a text block with text turns that text into a run. Write one or the other, and clear the other first. (2026-11-25)
- **A non-panel control's handler owns its child teardown.** Its unmount returns `CollectSelf`, so the generic
  `UnmountChildren` walk never reaches a child slot the handler mounted (a text block's inline UI): tear it down in the
  descriptor's unmount hook, and add the walk only for the isolated-teardown recovery. (2026-11-25)
- **A `using static Factories` method shadows an Avalonia type of the same name in a constant pattern.** `LineBreak =>`
  bound to the `LineBreak()` factory (CS0428); write a declaration pattern, `LineBreak _ =>`. (2026-11-25)
- **Roslyn binds no method body once a declaration has an error.** A probe expecting two errors, one in a declaration and
  one in a body, reports only the first: give each its own project (Spike J). (2026-11-25)
- **Avalonia's build telemetry can hold a DLL in a temporary NUGET_PACKAGES after a build.** Deleting the folder hit
  EPERM in 2 of 10 runs, after every test had passed: retry the delete and warn, as pack.mjs does, and set
  `AVALONIA_TELEMETRY_OPTOUT`. Set `process.exitCode`, not `process.exit()`, or piped output can be lost. (2026-11-25)
- **`dotnet test --no-build` exits 0 and prints nothing once the restore's NUGET_PACKAGES is gone.** The test SDK's
  props and targets aren't imported. Check for a result per framework, never only the exit code. (2026-11-25)
- **In a break-it loop, check the build's exit before reading the tests.** A break that also fails the build (CS0067
  under warnings-as-errors) leaves the previous binaries to pass. (2026-11-25)
- **dotnet format fixes the rules in a different order each run.** It takes the reported IDs from a hash set of strings,
  whose order follows the per-process string hash. Two runs on one project can add usings in another order and take a
  different number of passes. Compare runs by their counts, or with using directives sorted. (2026-11-26)
- **Don't build the worktree while `measure-samples.mjs` runs.** A worker holds DLLs it has loaded, and a build failed to
  copy `Isotope.UI.Avalonia.Generators.dll` over one. (2026-11-26)
- **A CPU-bound machine measures faster with fewer projects at once.** Each msbuild build and compile already uses more
  than one processor; on 4, 2 at once beat 4 by a third. (2026-11-26)
- **Headless Avalonia: `Dispatcher.UIThread.RunJobs()` doesn't fire DispatcherTimers** (a hold, a delay). Run
  `Dispatcher.UIThread.MainLoop(new CancellationTokenSource(duration).Token)` to let them fire. (2026-12-01)
- **A fresh-clone run plus `measure-samples.mjs` output can fill a small in-memory temp folder.** Put clones and sample
  outputs on disk, and delete each run's output before the next. (2026-12-01)
- **Headless Avalonia counts a click as a second click only within about 2 px of the first, and for the same button.**
  A test that needs `ClickCount` 2 clicks there. (2026-12-01)
- **To act after Avalonia's gesture recognizer, subscribe to the public `RoutedEvent.RouteFinished`:** Avalonia raises
  Tapped, DoubleTapped and RightTapped from it, and subscribed first. (2026-12-01)
- **Headless `MouseMove` carries button state only in its modifiers argument:** a drag passes
  `RawInputModifiers.LeftMouseButton`. (2026-12-01)
- **Avalonia reports a second mouse button's press or release, while one is held, as a pointer move,** not a press or
  release. (2026-12-01)
- **`PointerCaptureLost` is direct-routed:** an element doesn't hear that a control inside it lost capture. (2026-12-01)
- **Headless drag targets need DragEnter before DragOver or Drop:** Avalonia's drag device tracks the target from
  Enter. (2026-12-01)
- **`DragDrop.AllowDrop` is inherited,** and an element that allows drops answers the source's allowed effects unless
  something refuses: a target writes None for drags it doesn't want. (2026-12-01)
- **Avalonia raises DragLeave then DragEnter when a drag moves between controls inside an element:** decide a leave
  after the dispatcher turn. (2026-12-01)
- **`dotnet test` over several frameworks can print two summary lines run together on one line** (Windows, #268).
  A count check that reads one `Total:` per line saw two frameworks on a green run: take every match with
  `grep -o 'Total: *[0-9]*'`. (2026-12-01)
- **A plain `[Fact]` that makes an Avalonia object binds its thread-pool thread as Avalonia's UI thread** until the
  next headless test, and upstream's hooks then capture that thread's queue and post into a queue nothing pumps (#243).
  The test assembly parks the UI thread before each test (`ParkUIThread`). A plain test must not use
  `Dispatcher.UIThread` or make Avalonia objects in its class's constructor or fields; anything that needs the UI
  thread is an `[AvaloniaFact]`. xUnit v3 orders tests by a seed (`-diagnostics` prints it; `:<seed>` replays an
  order): to reproduce an order-dependent flake, pin the seed and run only the suspect pair with `-method`.
  (2026-12-01)
- **A flex child with `grow` and no `basis` or min size doesn't shrink below its content**, as CSS's `min-height: auto`
  doesn't: the sample app's split view (`Flex(grow: 1)` under the menu bar) took its content's height and ran 30 past
  the window's bottom once the page list was long (#238). To fill what's left and no more, give it
  `Flex(grow: 1, basis: 0, minHeight: 0)` (or `minWidth: 0` in a row). (2026-12-02)
- **A headless test that waits on an animation (a page transition too) must post a job and tick the render timer on
  each pump.** An animation asks for its next frame through a dispatcher timer, which `RunJobs()` on an empty queue
  doesn't fire: a navigation's transition never finished, which looked like a host fault (#238). Pump with
  `Dispatcher.UIThread.Post(() => { })`, `AvaloniaHeadlessPlatform.ForceRenderTimerTick()`, then `RunJobs()`.
  (2026-12-02)

## Git, GitHub and merging

- **The harness can block an agent's write to `FINDINGS.md`:** have agents return the section in their reply. (2026-11-24)

- **`git commit-tree` with the same tree, parent, message and identity in the same second gives the same commit:** a
  crafted "other" commit was the genuine one on a fast runner. Change a file or the date. (2026-11-24)
- **`actions/checkout` stores a token header for github.com in the checkout's git config:** run `git ls-remote` of
  another repo from outside the checkout. (2026-11-24)
- **A first push of a new branch that changes no filtered path doesn't start a `paths:`-filtered workflow:** dispatch it
  instead. (2026-11-24)

- **A merge made on GitHub (its button or `gh pr merge`) takes the author from the GitHub profile,** not from git config:
  the profile's name (the login if none is set) and the primary email unless email privacy is on. One leaked a full name
  and email into `main` and had to be rebuilt. Keep the profile name empty and email privacy on. (2026-11-24)

- **Actions minutes run out fast on a private repo:** one full CI run billed about 26 minutes (Windows jobs count 2x), and a
  day of agent work pushed about 90 runs. The repo went public on 2026-11-24, where hosted runners are free. (2026-11-24)

- **Stage files by name.** `git add -A` has committed a screenshot that should never have left the machine, and would
  sweep up untracked planning folders.
- **Never `git checkout -- <file>` or `git restore` over uncommitted work** to undo a deliberate break: it once threw
  away a new class. Commit first.
- **Strict branch protection makes merges serial.** Merge one PR, run `gh pr update-branch <next>`, wait for checks on
  the new head, then merge. The merge queue isn't available for personal-account private repos.
- **Counters bumped by two PRs merge "cleanly" but wrong.** Both raise the same value from the same base, so git sees
  identical lines, but the true total is the sum. Re-bump when updating the second.
- **Force-push may be blocked by the auto-mode classifier.** Update PR branches by merging the base in.
- **Squash merges strand stacked branches** and lose late pushes. Check `gh pr view <n> --json state` before pushing
  to a PR.
- **`gh pr checks` can report an old run.** Check the run for the exact head SHA: `gh run list --commit <sha>`. Check
  the jobs too: GitHub sometimes creates none, and the run looks done.
- **New PRs can open as drafts** without `--draft`. Check `isDraft`; run `gh pr ready`.
- **`gh pr merge --auto` stays armed through `gh pr update-branch`.** It merges before any local-only re-run.
- **Conflict markers can reach `main` through a green build** when they sit in a doc CI doesn't build. After any merge
  or rebase, `git grep -n -I -E '^(<<<<<<<|>>>>>>>)'` must print nothing.
- **A branch push cancels the branch's running CI (`cancel-in-progress`).** With a 16-minute job, push a proof break and
  its revert one after the other, each after its run ends, not together. (2026-11-25)
- **`gh run view --job <id> --log` waits until the whole run ends.** Read a finished job's log early with
  `gh api repos/<owner>/<repo>/actions/jobs/<id>/logs`. (2026-11-25)

## Parallel agents

- **Give agents an explicit model** (`opus`). Agents that inherit a capped model get cut off mid-task.
- **One temp folder per agent.** Shared ones get overwritten.
- **Agents never run git in the main clone,** and start every shell call with `cd <worktree> &&`.
- **`git worktree add -b x origin/main` makes `x` track `origin/main`.** Use `--no-track`, then `git push -u origin
  HEAD`.
- **Worktrees don't have git-ignored data** (here: `upstream/`). Provide it, and check the tests that need it didn't
  silently skip.
- **Shared files cause the conflicts.** Agents propose changes to them in their report instead of making them.
- **Agents don't stop processes they didn't start.**

## Reviews and tests

- **Never give `code-review` a range ending in `HEAD` from a worktree.** The review runs in the main clone. Name the
  branch (`<level> main...<branch>`) and check the files it lists are the branch's.
- **The default `code-review` cap is 10 findings.** Use `--max-findings all`.
- **Review passes are most of a change's token cost.** Set the level by what the pass checks (PROCESS §4) and always
  write it in the command.
- **A breakage list goes stale under review fixes.** Rerun the breaks on the final head. A break that no longer
  applies, or no longer builds, is still owed.
- **Prove the tests can fail.** Break each behaviour; a test that stays green is weak. Here, a margin test passed with
  margins ignored, because symmetric margins plus centring hid the bug.
- **A real run finds what tests miss.** Keep one real-window run per batch; it is ask-first.
- **`--no-build` runs stale binaries.**
- **Keep `dotnet test`'s `Passed!`/`Failed!` lines verbatim when filtering a break run.** A `sed` that shortened test
  names also rewrote the summary, so a break whose tests all passed read as a failure (#305, 2026-12-04).
- **Test in the layouts an app really uses,** not only a fixed-size box.
- **A custom Avalonia automation peer built on `ContentControlAutomationPeer` is invisible to screen readers.** That
  base class reports `IsControlElement` and `IsContentElement` as false. Override both to true, as
  `ToggleButtonAutomationPeer` does. Headless tests pass regardless.
- **PowerShell unrolls a one-item array a function returns.** Return it with `Write-Output -NoEnumerate`, and test the
  one-item case.
- **A proof helper that restores with `git checkout --` wipes uncommitted edits to that file.** Commit before proving,
  every time, even for a quick one. (2026-11-25)
- **A conditional's tuple type comes from its typed arm.** `cond ? (20.0, family) : default` is `(double, FontFamily)`,
  so `default` is `(0, null)`, not two nulls: a font size of 0 then threw in unrelated text tests. Cast the arm
  (`((double?)20.0, family)`). (2026-11-26)
- **A layout fit test that measures with `Measure(Size.Infinity)` reports wrapping text at its one-line width,** and
  depends on the system font (ubuntu-latest's is about 13% wider than Windows'). Check what is actually cut off instead: a
  control past its container's right edge, or one-line text narrower than it wants (#96). (2026-11-26)
- **A test that spawns a process must stop it when an assertion fails.** A failing check before the `kill` left the
  child running, and `node --test` waited on it without end (#106). Keep the children in a set and stop them in
  `finally`; give server tests a timeout. (2026-11-26)
- **Avalonia's statics expect one thread, and plain `[Fact]`s touch them.** Making an element record built its
  descriptor (until #112), which registered its control's properties from an unlocked id counter, so two properties got one id. Making a
  control binds a dispatcher. Run beside the headless session, these broke unrelated tests. The library tests run one at
  a time (`CollectionBehavior(DisableTestParallelization = true)` in TestApp.cs; #105). (2026-11-26)
- **To test what touches a static once per process, load it afresh.** A collectible `AssemblyLoadContext` that loads
  Avalonia's and our assemblies again from the test folder (everything else shared) starts with Avalonia's statics
  unregistered whatever the other tests did, so a plain-thread test can count the property ids a call hands out
  (`AvaloniaProperty.s_nextId`; #112). Return only the runtime's own types from it. (2026-11-29)
- **Reproduce a rare cross-thread race by repeating its trigger in a temporary test.** A plain `[Fact]` that made controls
  on new threads for 10 s failed 16 of 16 full runs, against 1 failure in 256 plain runs (#105). (2026-11-26)
- **A test that makes a `ReactorHostControl` puts `ReactorApp.UIDispatcher` back in `Dispose`** (its constructor sets
  it), in the `ReactorAppGlobals` collection. Left set, it failed 9 tests later in the run (off-thread navigation tests
  that expect a throw, and an async command test), and none of the leaking class's own. The failures first looked like
  the app's theme left dark by the same tests; run apart, the theme failed none (#125). (2026-11-29)
- **Avalonia keeps one measure per control and clamps its size to the constraint.** A panel that measures a child at
  exactly its own size hides the child's growth: re-measured on its own at that size, it reports the same size and the
  panel never hears (a growing text stayed cut off in a wrapped FlexPanel, #133). Leave a child measured at a
  constraint larger than its size, and reuse a measure only for offers it provably answers (`LayoutInformation` gives
  the previous constraint). (2026-11-29)
- **`git mv` stages the old content, so `git checkout -- <file>` after it restores the old file.** A file renamed with
  `git mv` and then rewritten was lost when a `git add` naming the old path failed (a bad pathspec adds nothing) and
  the break that followed was undone with `checkout --`. Check that the commit landed (`git log -1`) before a break.
  (2026-11-29)
- **`pgrep -f` matches the shell that runs it.** A `while pgrep -f "dotnet test"; do sleep; done` guard waited forever:
  its own command line holds the pattern. Use `pgrep -x` on a process name, or a bracket (`"[d]otnet test"`).
  (2026-11-29) Four agents' loops waited forever this way on 2026-12-01; the agent brief now says to let the harness
  notify the end of a background job instead.
- **Avalonia runs a control's and its ancestors' `KeyBindings` before raising `KeyDown`.** Marking a key handled in a
  `KeyDown` handler can't stop a window's shortcuts: a modal overlay has to shadow them with bindings of its own (#144).
  (2026-11-30)
- **In Avalonia 12 a window's visual parent is its `TopLevelHost`, whose logical parent is the window again.** A parent
  walk that takes the logical parent and falls back to the visual one loops forever unless it stops at the `TopLevel`
  (the error-recovery rollback hung on a control attached in the window but outside the ancestor, #144). (2026-11-30)
- **A short benchmark times code the tiered JIT hasn't optimised yet.** FlexPanel's measurements ran for about 2
  seconds and put one change at 20–50 ms; with `DOTNET_TieredCompilation=0` and the same Release build it was 2.3 ms, and
  the ratio to StackPanel fell from about 25–45 to about 11. The tiered numbers also changed with the order the
  measurements ran in. Time steady-state costs
  with tiered compilation off (or a long warm-up), and say which was used (#139). (2026-11-30)
- **A build in the worktree while `measure-samples.mjs` runs makes the measurement fail** with "Isotope.UI.Avalonia.dll
  isn't among the project's built references" (a review agent rebuilt the library mid-run). Run the measurement with
  nothing else building that worktree, and don't start a review then (#147). (2026-11-30)
- **A fresh-clone test build writes about 6.7 GB under `tests/`.** Each test project copies Skia's and HarfBuzz's
  natives for every runtime (17 folders, 0.58 GB) into its output, once per framework. Measured as file sizes (`du -sb`)
  after running the four suites from a fresh clone (#155):
  - the library's tests 1.88 GB (0.62 GB per framework);
  - the devtools' tests 1.82 GB and their test app 1.79 GB;
  - the migration's and the MCP server's tests 0.63 GB each.

  A filesystem that compresses reports about half of that as disk usage (3.3 GB, the "about 3.4 GB" first noted). A
  memory-backed temp folder holds the full size. There, clone to disk instead, or run one suite at a time and delete
  `bin` and `obj` between suites; the devtools suite alone needs 3.6 GB. (2026-11-30)

- **A random value in a page can match a "no such text" check.** The checklist page's CSP nonce is base64, so about one
  run in 300 it held "//" and a letter, which the "no address" check read as a URL (#211). Strip random values before
  such a check, and add a test with a fixed value that has the shape (2026-12-01).
- **A wait for something to happen needs a cap of seconds, not milliseconds.** Upstream's tests waited 200 ms for a
  thread-pool continuation; on a busy CI runner that sometimes wasn't enough (#211). The loop ends at the first sign,
  so a long cap costs nothing when it passes. A wait that checks something does *not* happen is the other way round:
  a slow runner makes it pass, never fail (2026-12-01).

- **A fresh clone of the whole test set may not fit in a small temp folder.** When the temp folder is an in-memory
  filesystem of a few GiB, the devtools build ran out of space after the library, migration and MCP suites (#199):
  clone to a disk-backed folder for a full run (2026-12-01).

- **A break script never restores a folder over uncommitted work.** In #200 one restored `src/` over review fixes not
  yet committed; they were re-applied by hand. Commit first, then break (2026-12-01).
- **`measure-samples.mjs --out` holds every sample's build output** (gigabytes): put it on a disk-backed folder, not a
  small in-memory temp folder (2026-12-01).
- **Avalonia throws on a resource of the wrong type.** A control that reads a double where its theme has a `Thickness`
  throws `InvalidCastException`, synchronously from the write to `Resources` (#200, 2026-12-01).

- **Avalonia raises `Classes.CollectionChanged` before its styles see the class change:** code that reads
  style-driven values after a class change posts its check to the dispatcher. A value set at animation priority hides
  changes to the base value (no PropertyChanged), so read `GetBaseValue` when something else says it changed (#223,
  2026-12-01).

- **Avalonia's TextBox keeps the base value of a coerced selection:** a `SelectionStart`/`SelectionEnd` written past
  the text's end is clamped and comes back when the text grows, so the order of writes changes which value an echo check
  records, not what the box holds. And it clears its selection on lost focus (`ClearSelectionOnLostFocus`), unlike
  WinUI (#195, 2026-12-01).

- **A test that renders an identical element twice proves nothing about the second render:** the reconciler skips it
  (`ShallowEquals`, `ModifiersEqual`). Make each render differ (a counter in a text), and prove the test fails with the
  behaviour broken (#225, 2026-12-01).

- **A record's static field that reads an Avalonia property runs that control's static constructor** when the first
  record is made, which may be off the UI thread (`OffThreadElementTests` fails): keep such arrays in a nested static
  class that only the reconcile reads (#227, 2026-12-01).

- **Avalonia hides an open flyout when a button's `Flyout` changes:** a slot written on every update closes another
  writer's open flyout, so write it only when it changes (#226, 2026-12-01).

- **A private-use glyph can be written out as an invisible character:** a file-writing step may turn a `\uE710`
  escape into the literal character, which reads as nothing in source and docs. After writing glyphs, check with
  `grep -P '[\x{E000}-\x{F8FF}]'` and put the escapes back (#193, 2026-12-01).

- **`Task.Run(work).Wait()` may run `work` on the waiting thread:** the scheduler inlines a task that hasn't started,
  so a test of "a call from another thread" can run it on the UI thread and pass with the thread handling broken. Use
  `new Thread(work)` with `Start()` and `Join()` (#231, 2026-12-02).

- **Avalonia keeps only the last window procedure hook's result:** `Win32Properties.AddWndProcHookCallback` chains
  hooks into one delegate and returns the last one's value when any set `handled`, so a library's hook that answers
  every message overrides an app's own. To watch a broadcast such as `WM_SETTINGCHANGE`, use a hidden top-level window
  of your own (a message-only window gets no broadcasts) (#231, 2026-12-02).

## Working with the developer

- **Push back with evidence** before building, then follow the answer.
- **Check a number a decision rests on before offering it.**
- **Put several questions in one dialog** with recommended options, not a wall of text.
- **Report tokens per change,** measured or said to be an estimate.
- **Scripts run on Linux, macOS and Windows:** Node, Python (stdlib) or PowerShell 7, with paths built with
  `path.join`/`Join-Path`.
- **Ask before anything that takes over the machine:** real windows, UI automation, devices.
