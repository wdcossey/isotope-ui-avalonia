# Spike K: a reverse migration, Isotope to Reactor

Issue #163. The program behind the tables of [the report](../../docs/spikes/K-reverse-migration.md). **Untested spike
code:** it isn't built by the repo's build or CI, and has no tests. It reads the rename and WinUI tables, upstream's
source in the `upstream/` cache (at `UPSTREAM.lock`'s baseline), and Isotope's library by reflection; it writes nothing.

Run each command from this folder, with the repository's root as the first argument (`../..` here):

| Report table | Command |
|---|---|
| Section 2, the tables and Isotope's API names | `dotnet run -c Release -- names ../..` |
| Section 2, values | `dotnet run -c Release -- values ../..` |
| Section 1, Isotope's own code by name | `dotnet run -c Release -- usage ../.. ../../samples/Isotope.UI.Samples ../../tests/Isotope.UI.Avalonia.Tests ../../tests/Isotope.UI.Devtools.TestApp` |
| Section 1, what the forward migration changed, and the split by what a reverse needs | `dotnet run -c Release -- roundtrip ../.. ../../upstream/samples <out>/samples` |
| Section 1, a name-only reverse by syntax (the four rows) | `dotnet run -c Release -- reverse ../.. ../../upstream/samples <out>/samples`, then the same with `--prefer-renames`, then with `--prefer-renames --winui` (the first row is the forward migration's own output, printed by each) |

`<out>` is the folder of a forward run of upstream's samples, made first from the repository's root:

```sh
node tools/migration/measure-samples.mjs --out <empty folder outside the repo> --jobs 2
```

Its counts were the samples baseline's when the report was written (main `4a1cdce`, upstream `93ecabb7`). `<out>/samples`
holds the migrated copies; the originals are `upstream/samples`.
