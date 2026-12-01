# Spike L: animation on Avalonia

Issue #234. The programs behind [the report](../../docs/spikes/L-animation.md). **Untested spike code:** neither is
built or run by the repo's build or CI, and neither has tests. Both write nothing.

| Report section | Command |
|---|---|
| 1, how upstream's samples use each API | `node spikes/L-animation/count-usage.mjs` from the repository's root (reads `upstream/samples` at `UPSTREAM.lock`'s baseline) |
| 4 (4.1 to 4.6), the probes, the theme census and the cost | `dotnet run -c Release` from this folder, optionally `-- <controls> <runs>` (default `1000 5`) |

`AnimationProbe` runs headless (Avalonia.Headless with Skia and the Fluent theme, as the library's tests) and prints
each probe's numbers and checks; it exits with 2 if a check fails. Time is real: Avalonia's headless render timer pulses
the animation clock with a stopwatch's elapsed time on each `ForceRenderTimerTick`, so a probe writes a value, ticks
(the transition's time 0), sleeps, ticks again and reads the animated value; a check compares the progress with the
progress the elapsed time predicts (linear easing, within 0.15). A busy machine stretches the waits, not the results.

It prototypes the write path the report recommends (`PerChannel` in `Program.cs`) and the alternative it compares it
with (`AsOperations`) outside the library: neither is the library's code. The end-to-end probe uses the library's
existing `.Opacity()` modifier through its public `Reconciler`, with a transition attached in `.Set(...)`.
