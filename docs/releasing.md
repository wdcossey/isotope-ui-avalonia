# Releasing

How the packages are built, checked and published (#52). **Publishing is the developer's call** (CLAUDE.md, ask first):
nothing is published except by pushing a `v*` tag, and agents never push tags.

## The packages

Five packages are packed and checked on every push. **A release publishes three of them:** the library, the desktop
startup and the devtools (#240). The migration analyzer and the MCP tool are packed, checked and smoke-tested with
them, in CI and in the release run, but stay unpublished until after the alpha (docs/roadmap.md). The published set is
`publish: true` in `tools/packaging/lib/checks.mjs` and `PUBLISHED_PACKAGES` in `.github/workflows/release.yml`; the
packaging tests fail if the two differ, so publishing another package means changing both.

| Package | What | Holds |
|---|---|---|
| `Isotope.UI.Avalonia` | The library | `lib/net9.0`, `lib/net10.0` and `lib/net11.0` (DLL and XML docs each), and the wrappers generator in `analyzers/dotnet/cs`, so a consumer's own `[GenerateIsotopeDescriptor]` records get descriptors as the library's do |
| `Isotope.UI.Avalonia.Desktop` | The one-line desktop startup | `lib/net9.0`, `lib/net10.0` and `lib/net11.0`; depends on the library at the same version, declaring every asset (`include="All"`, the generator included) |
| `Isotope.UI.Migration` (not published) | The Reactor → Isotope migration analyzer and code fixes | `analyzers/dotnet/cs` only; a development dependency with no dependencies |
| `Isotope.UI.Mcp` (not published) | The MCP server for coding agents (#60), a `dotnet tool` with the command `isotope-mcp`, and an MCP server package (`McpServer`, #68) | `tools/net10.0/any`: the tool and everything it runs, the library's and desktop startup's DLLs and XML docs (which it reads) and the migration among them; no dependencies, no native libraries and no desktop backends (it never runs Avalonia). `.mcp/server.json`, written at pack time: its name (`io.github.<owner>/<repo>`) and repository from the git remote, as SourceLink's, and the package's version. `THIRD-PARTY-NOTICES.md`: every third-party assembly it carries, by package, with the licence texts |
| `Isotope.UI.Devtools` | Live devtools over a running app (#63): `builder.UseDevtools()` and `--isotope-devtools` | `lib/net9.0`, `lib/net10.0` and `lib/net11.0`; depends on the library at the same version (every asset), on Avalonia's headless platform and Skia, and on the MCP SDK's core |

Each also carries its README (next to its project file), this repository's `LICENSE`, and upstream's licence and
third-party notices under `licenses/microsoft-ui-reactor/`, since the packages ship upstream's code (Yoga included).
The library and desktop packages have `.snupkg` symbol packages; the migration analyzer's PDB is embedded in its DLL,
and the tool's own PDB in its DLL, with the library's and desktop startup's PDBs next to their DLLs in the tool.

Metadata lives in `src/Directory.Build.props` and `src/Directory.Build.targets` (only the projects under `src/`):
`Authors` is "The Isotope.UI.Avalonia authors", the licence is the `MIT` expression, and the repository URL and
commit come from git when the package is built (SourceLink), so no file names the repository or a person.

## Versions

From git tags, by [MinVer](https://github.com/adamralph/minver) (a NuGet build package), with the tag prefix `v`:

- on a tag `v0.1.0-alpha.1`: `0.1.0-alpha.1`;
- on the commits after it: `0.1.0-alpha.1.<height>` (the number of commits since the tag), which NuGet orders between
  `0.1.0-alpha.1` and `0.1.0-alpha.2`;
- before the first tag: `0.1.0-alpha.0.<height>` (`MinVerDefaultPreReleaseIdentifiers` in `src/Directory.Build.props`),
  which NuGet orders below `0.1.0-alpha.1`, so a local build never looks newer than the first release. Before #240 it
  was `0.1.0-preview.0.<height>`, which orders above every alpha.

The releases are `0.1.0-alpha.1`, `0.1.0-alpha.2`… until the API settles; `-preview` comes later (docs/roadmap.md).
Only tagged versions are published. CI packs the in-between versions to check them, and throws them away.

## Building the packages locally

```sh
node tools/packaging/pack.mjs                 # packs into bin/packages, checks, runs the smoke test (each framework: needs the .NET 9 and 10 runtimes)
node tools/packaging/pack.mjs --no-smoke      # packs and checks only
node tools/packaging/pack.mjs --warnings-as-errors  # as CI: a build or pack warning fails it (a release leaves it off)
node tools/packaging/pack.mjs --out <empty dir> --expect-version 0.1.0-alpha.1
node --test tools/packaging/test/*.test.mjs   # the checks' own tests (no dotnet needed)
```

The script packs with `ContinuousIntegrationBuild`, which maps source paths to `/_/`, so no local path reaches a DLL
or PDB; a plain `dotnet pack` of a package fails on purpose and says so. Then it checks each package (layout,
metadata, the Isotope dependencies, SourceLink in every PDB at the package's commit, personal data in the nuspecs and
READMEs, local paths in every DLL, every PDB's source documents under the deterministic `/_/` root, and the tool package's types,
command, contents and lack of native libraries and desktop backends; its `server.json` against the package, and its
`THIRD-PARTY-NOTICES.md` naming every third-party DLL it carries, and matching what `lib/notices.mjs` generates from the
tool's restore: after a dependency change, `node tools/packaging/pack.mjs --write-notices` rewrites it, then pack again
and review its diff), and builds and runs `tests/Isotope.UI.PackageSmoke` against the packed
packages alone: a fresh packages folder, and a `nuget.config` that takes `Isotope.UI.*` from the packed folder only (never
nuget.org's copy of the same version):

- `App`: a headless counter (mount, click, re-render), a consumer-written `[GenerateIsotopeDescriptor]` element that
  only compiles if the bundled generator ran, and the desktop package's default app builder, set up headless. It
  references only the desktop package and builds with the consumer's default C# version and warnings as errors.
- `Migration`: `dotnet format analyzers` must find `ISOMIG001` and offer its fix, from the analyzer package.
- The MCP tool: installed from its package into a temporary `--tool-path` (never globally), started over stdio, it must
  list its six tools, answer `get_api UseState` with the hook's doc comment and `get_api IsotopeApp.Run` (the desktop
  startup it carries without the desktop backends), migrate a Reactor `NumberBox` with its notes, map
  `NumberBoxElement.Minimum`, and list the guides as resources.

The default output folder is emptied of earlier builds of these packages first. Another `--out` must be empty or
new, or given `--clean` to delete earlier builds of these packages in it; a folder holding anything else is refused,
and nothing else is ever deleted. The package READMEs' C# blocks are checked by the library tests
(`DocSnippetTests`), as the README's and the guide's are.

To try the local packages in an app, add the folder as a source:
`dotnet add package Isotope.UI.Avalonia --version <version> --source bin/packages`.

CI's `packages` job (`.github/workflows/ci.yml`) runs the same script on every push: on Ubuntu and Windows for a branch,
and on Ubuntu for a push to `main` (#336).

## One-time setup (the developer, before the first release)

1. **nuget.org account.** Sign in to nuget.org with the account that will own the packages.
2. **Reserve the `Isotope.UI.` prefix** for that account, so no one else can publish `Isotope.UI.*` packages:
   [ID prefix reservation](https://learn.microsoft.com/nuget/nuget-org/id-prefix-reservation) explains the request and
   its criteria. The first release doesn't need it, but a reservation only covers packages pushed after it is granted.
3. **Trusted publishing policy** ([NuGet trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)):
   on nuget.org, *Trusted Publishing*, add a GitHub Actions policy with this repository's owner and name, the workflow
   file `release.yml`, and the environment `nuget`. The workflow then gets a short-lived key per run; no API key is
   created or stored.
4. **GitHub environment `nuget`** (repository *Settings → Environments*):
   - add the secret `NUGET_USER`, the nuget.org *profile name* (not the email) of the account that created the policy.
     An environment secret is only given to the publish job;
   - add yourself as a **required reviewer**, so every publish waits for your approval. This is the gate that holds:
     the "tag on main" check lives in the tagged commit's own `release.yml`, so a tag on another commit could bring a
     copy without it, and nuget.org's policy only names the file and the environment;
   - limit its deployment branches and tags to the tag pattern `v*`.
5. **A tag ruleset** for `v*` (*Settings → Rules*), so only you can create, update or delete release tags.

The release workflow references the secret and the environment; this repository doesn't create them (CLAUDE.md: no
secrets or variables without the developer).

## Cutting a release

1. Pick the version: the first release is `0.1.0-alpha.1`, and the next ones `0.1.0-alpha.<n>`. One `v*` tag per
   commit: MinVer takes a commit's highest tag, so the workflow refuses a commit with two.
2. **The notes, through a PR before the tag**, so the tagged commit holds them: in `CHANGELOG.md`, the version's
   section gets what landed since it was written and the date in place of "(not released yet)" (the first alpha's
   section is written; a later release starts a new section at the top), and `docs/known-issues.md` follows the open
   issues: drop what was fixed, add what was found.
3. Check `main` is green on both systems, including the `packages` jobs: a push to `main` runs Ubuntu only (#336), so
   start a manual run of `ci` on `main` (*Actions → ci → Run workflow*) for Windows too, and check that it finished
   green on the exact commit you will tag (a merge while it waits can replace it, or move `main` on); run it again if
   not. Then, on that commit, run `node tools/packaging/pack.mjs` locally.
4. Tag that commit of `main` and push the tag:

   ```sh
   git fetch origin
   git tag -a v0.1.0-alpha.1 origin/main -m "0.1.0-alpha.1"
   git push origin v0.1.0-alpha.1
   ```

5. The `release` workflow runs:
   - `pack and check` fails unless the tag is `v<major>.<minor>.<patch>[-<pre-release>]`, the only `v*` tag of a
     commit of `main`, and unless MinVer's version equals the tag's. It packs the five packages, checks them, runs the
     smoke test, and uploads the three it publishes with their symbols (kept 30 days as the run's `packages` artifact).
   - `publish to nuget.org` (after your approval, if the environment requires it) exchanges the run's OIDC token for a
     key and pushes the three packages, each with its symbols; it refuses an artifact holding any other package. A
     re-run skips what is already there.
6. nuget.org validates and indexes the packages, which takes a few minutes. Check each package page: version, README,
   licence, the source repository link, and the symbols.
7. **First release only:** add a NuGet version badge to the top of the root `README.md`, next to the CI badges, e.g.
   `[![NuGet](https://img.shields.io/nuget/vpre/Isotope.UI.Avalonia)](https://www.nuget.org/packages/Isotope.UI.Avalonia)`
   (`vpre` while every release is a pre-release). Rewrite the README's status note ("Nothing is released and no packages
   are published yet…") to name the first alpha and link `CHANGELOG.md` and `docs/known-issues.md`, and make its MCP
   server section's "(nothing is published yet)" say the MCP server isn't published. The CI badges use paths relative
   to the repo (`../../actions/…`), which GitHub resolves on `main`, so the README names no account. There is no
   release badge: no GitHub Release is created for a tag (see below), so it would show none.

**If it fails before publishing,** delete the tag (`git push origin :refs/tags/v0.1.0-alpha.1` and
`git tag -d v0.1.0-alpha.1`), fix `main`, and tag again. **Once published,** a version can't be replaced: unlist it
on nuget.org if it must not be used, and release the next one.

## Not done yet

- No package icon (nuget.org shows its default).
- No GitHub Release is created for a tag; the packages are the release.
- The first real run of `release.yml` is the first release: the token exchange and the symbol push have only been
  reviewed, not run.
