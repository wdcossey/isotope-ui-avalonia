# migrate-reactor

Migrates a Reactor project to Isotope on your own copy (#221): the migration guide's steps 1 to 3
(`docs/guide/migrating-from-reactor.md`), run for you. A .NET file-based app: it needs the .NET SDK in `global.json`
and git, nothing else.

```sh
# A Reactor project of your own (a .csproj, or the folder holding it): the original isn't changed.
dotnet run tools/migrate-reactor/migrate-reactor.cs -- path/to/MyApp.csproj --out ../myapp-isotope

# One of upstream's samples, fetched from upstream's public repository into --out.
dotnet run tools/migrate-reactor/migrate-reactor.cs -- --list-samples
dotnet run tools/migrate-reactor/migrate-reactor.cs -- --sample minesweeper --out ../minesweeper-isotope
```

`--out` is a new or empty folder outside this repository. In it:

- `app/`: the copy, with an Isotope project file in place of each Reactor one (net10.0; Isotope's library, desktop
  startup and the migration analyzer, as project references to this checkout, since no packages are published yet).
  References to projects outside the copy, and NuGet packages, are dropped and listed.
- `migration-report.txt`: what is left after the fixes: each migration diagnostic, with what to use instead, then the
  compile errors per file.
- `.upstream/` (with `--sample`): the partial clone it came from, at the commit in `UPSTREAM.lock`, the one the
  migration's tables were written from (`--commit` takes another).
- `global.json`, and empty `Directory.Build.*` files, so the copy builds with this repository's SDK and nothing from a
  folder above it.

It prints each step: the project file, each fix pass (until one changes nothing), the report, and the build. The hand
fixes are yours: the report says what to use for each, and so do the guide and the MCP server's `map_reactor_name`.
Keep this checkout where it is while you use the result: the project references point into it.

Nothing of upstream's comes into this repository (CLAUDE.md): the tool is how a sample gets migrated.
