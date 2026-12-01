#!/usr/bin/env dotnet
// Migrates a Reactor project to Isotope on your own copy (#221): the migration guide's steps 1 to 3
// (docs/guide/migrating-from-reactor.md), run for you. Nothing of upstream's comes into this repository: a sample is
// fetched from upstream's public repository into the output folder you name, and stays yours.
//
//   dotnet run tools/migrate-reactor/migrate-reactor.cs -- <project.csproj | folder> --out <new folder>
//   dotnet run tools/migrate-reactor/migrate-reactor.cs -- --sample <name> --out <new folder> [--commit <sha>]
//   dotnet run tools/migrate-reactor/migrate-reactor.cs -- --list-samples [--commit <sha>]
//
// It copies the project's folder to --out (never changing the original), writes an Isotope project file in place of
// each Reactor one, applies the migration's code fixes until they change nothing, then prints what is left (the
// migration's diagnostics and the compile errors, per file) and builds. The hand fixes are yours: the report says what
// to use for each, and the guide and the MCP server's map_reactor_name help.
//
// --sample fetches upstream's samples (git, a partial clone of only that sample) at the commit in UPSTREAM.lock, the one
// the migration's tables were written from, unless --commit names another. The projects reference this checkout of
// Isotope (no packages are published yet), so keep the checkout where it is while you use the result.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

const string UpstreamUrl = "https://github.com/microsoft/microsoft-ui-reactor";
// The rules with a code fix (the guide's step 2; tools/migration/measure-samples.mjs applies the same).
string[] fixable = ["ISOMIG001", "ISOMIG003", "ISOMIG004", "ISOMIG006", "ISOMIG008", "ISOMIG009", "ISOMIG014", "ISOMIG017"];
const int MaxPasses = 4;

try
{
    return Run(args);
}
catch (ToolException e)
{
    Console.Error.WriteLine("migrate-reactor: " + e.Message);
    return 1;
}

int Run(string[] argv)
{
    string? input = null, sample = null, outDir = null, commit = null;
    var list = false;
    for (var i = 0; i < argv.Length; i++)
    {
        switch (argv[i])
        {
            case "--out" when i + 1 < argv.Length: outDir = argv[++i]; break;
            case "--sample" when i + 1 < argv.Length: sample = argv[++i]; break;
            case "--commit" when i + 1 < argv.Length: commit = argv[++i]; break;
            case "--list-samples": list = true; break;
            case "-h" or "--help": return Usage(0);
            default:
                if (argv[i].StartsWith('-') || input is not null) return Usage(2);
                input = argv[i];
                break;
        }
    }

    var repo = RepoRoot();
    commit ??= LockedCommit(repo);
    if (list)
    {
        if (input is not null || sample is not null || outDir is not null) return Usage(2);
        var scratch = Directory.CreateTempSubdirectory("migrate-reactor-");
        try
        {
            foreach (var name in SampleNames(Fetch(scratch.FullName, commit, sample: null))) Console.WriteLine(name);
        }
        finally { DeleteTree(scratch.FullName); }
        return 0;
    }
    if (outDir is null || (input is null) == (sample is null)) return Usage(2);

    var output = Path.GetFullPath(outDir);
    if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        throw new ToolException($"--out {outDir} is not empty: give a new or empty folder");
    if (IsInside(output, repo))
        throw new ToolException("--out is inside this repository: give a folder outside it (the result is your copy, not the repository's)");

    string source;
    if (sample is not null)
    {
        if (sample.Contains("..") || Path.IsPathRooted(sample)) throw new ToolException($"--sample {sample}: give a sample's name, as --list-samples prints it");
        Directory.CreateDirectory(output);
        string? found;
        try
        {
            found = SampleFolder(Fetch(Path.Combine(output, ".upstream"), commit, sample), sample);
        }
        catch (ToolException)
        {
            DeleteTree(output); // it was new or empty, so nothing of yours is in it
            throw;
        }
        if (found is null)
        {
            DeleteTree(output);
            throw new ToolException($"upstream has no sample '{sample}' at {commit[..12]}: --list-samples lists them");
        }
        source = found;
        Console.WriteLine($"Fetched upstream's sample '{sample}' at {commit[..12]} into {Path.Combine(output, ".upstream")}");
    }
    else
    {
        var full = Path.GetFullPath(input!);
        source = File.Exists(full) && full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(full)!
            : Directory.Exists(full) ? full
            : throw new ToolException($"{input} is neither a .csproj nor a folder");
        if (IsInside(output, source)) throw new ToolException("--out is inside the project's folder: give a folder outside it");
    }

    var app = Path.Combine(output, "app");
    CopyProject(source, app);
    // The copy stands alone: no Directory.Build.* of a folder above it applies, and the SDK is this repository's (C# 15).
    foreach (var f in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
        File.WriteAllText(Path.Combine(output, f), "<Project />\n");
    File.Copy(Path.Combine(repo, "global.json"), Path.Combine(output, "global.json"));

    var projects = Directory.EnumerateFiles(app, "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
    if (projects.Count == 0) throw new ToolException("no .csproj in " + source);
    Console.WriteLine();
    Console.WriteLine("1. The project file" + (projects.Count > 1 ? "s" : ""));
    foreach (var project in projects)
    {
        var dropped = Convert(project, app, repo);
        Console.WriteLine($"   {Rel(output, project)}: net10.0, Isotope's library, desktop startup and the migration analyzer");
        foreach (var d in dropped) Console.WriteLine($"     dropped {d} (no Isotope counterpart: the build says what it was used for)");
    }
    var xaml = Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories).ToList();
    if (xaml.Count > 0)
        Console.WriteLine($"   {xaml.Count} XAML file(s) left as they are (Isotope has no XAML: remove them, and their code-behind, by hand)");

    Console.WriteLine();
    Console.WriteLine("2. The fixes (dotnet format analyzers, until a pass changes nothing)");
    foreach (var project in projects)
    {
        // A build first, as it is: it builds Isotope and the analyzer, which the fixes and the report load. The app's own
        // compile errors are expected here.
        Dotnet(output, ["build", project, "-nologo", "-v:q", "-clp:NoSummary"], allowFailure: true);
        for (var pass = 1; pass <= MaxPasses; pass++)
        {
            var before = Snapshot(app);
            var watch = Stopwatch.StartNew();
            var (formatCode, formatText) = Dotnet(output, ["format", "analyzers", project, "--no-restore", "--severity", "warn", "--diagnostics", .. fixable], allowFailure: true);
            if (formatCode != 0 && !formatText.Contains(": error ", StringComparison.Ordinal))
                throw new ToolException("dotnet format failed:\n" + formatText.Trim());
            var changed = ChangedFiles(before, Snapshot(app));
            Console.WriteLine($"   {Rel(output, project)} pass {pass}: {changed} file(s) changed ({watch.Elapsed.TotalSeconds:0.0} s)");
            if (changed == 0) break;
            if (pass == MaxPasses) Console.WriteLine($"   still changing after {MaxPasses} passes: run the step again, or see the guide");
        }
    }

    Console.WriteLine();
    Console.WriteLine("3. What is left (the migration's diagnostics, then compile errors per file)");
    var report = new StringBuilder();
    foreach (var project in projects)
    {
        var (_, text) = Dotnet(repo, ["run", "--project", Path.Combine(repo, "tools", "migration", "MigrationReport"), "--", project], allowFailure: true);
        report.Append("# ").Append(Rel(output, project)).Append('\n').Append(text).Append('\n');
    }
    var reportFile = Path.Combine(output, "migration-report.txt");
    File.WriteAllText(reportFile, report.ToString());
    Console.Write(Indent(report.ToString().Replace(app + Path.DirectorySeparatorChar, ""), "   "));

    Console.WriteLine();
    Console.WriteLine("4. The build");
    var built = true;
    foreach (var project in projects)
    {
        var (code, build) = Dotnet(output, ["build", project, "-nologo", "-v:q", "-clp:NoSummary"], allowFailure: true);
        var errors = build.Split('\n').Where(l => l.Contains(": error ", StringComparison.Ordinal)).Distinct().Count();
        Console.WriteLine($"   {Rel(output, project)}: " + (code == 0 ? "builds" : $"{errors} compile error(s) left"));
        built &= code == 0;
    }

    Console.WriteLine();
    Console.WriteLine("Your copy: " + app);
    Console.WriteLine("The report: " + reportFile);
    Console.WriteLine(built
        ? "It builds. Remove the analyzer's ProjectReference from the project file, then run it: dotnet run --project <the project>"
        : "Next: fix what the report lists by hand (docs/guide/migrating-from-reactor.md; the MCP server's map_reactor_name), then build again.");
    return 0;
}

int Usage(int code)
{
    var w = code == 0 ? Console.Out : Console.Error;
    w.WriteLine("usage: dotnet run tools/migrate-reactor/migrate-reactor.cs -- <project.csproj | folder> --out <new folder>");
    w.WriteLine("       dotnet run tools/migrate-reactor/migrate-reactor.cs -- --sample <name> --out <new folder> [--commit <sha>]");
    w.WriteLine("       dotnet run tools/migrate-reactor/migrate-reactor.cs -- --list-samples [--commit <sha>]");
    return code;
}

// ── upstream's samples ───────────────────────────────────────────────────────────────────────────

// A partial clone of upstream at the commit, with only the samples' project files (to list them), or one sample's
// folder, checked out.
string Fetch(string into, string sha, string? sample)
{
    Directory.CreateDirectory(into);
    Git(into, "init", "-q");
    Git(into, "remote", "add", "origin", UpstreamUrl);
    Git(into, "fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", sha);
    if (sample is null) Git(into, "sparse-checkout", "set", "--no-cone", "/samples/**/*.csproj");
    else Git(into, "sparse-checkout", "set", "--no-cone", "/samples/" + sample + "/", "/samples/apps/" + sample + "/");
    Git(into, "checkout", "-q", "FETCH_HEAD");
    return into;
}

// The samples: each folder under samples/ and samples/apps/ with a project file in it, at any depth (chat's are in
// App/, Chat.Model/ and Chat.UI/).
static IEnumerable<string> SampleNames(string clone) =>
    new[] { Path.Combine(clone, "samples"), Path.Combine(clone, "samples", "apps") }
        .Where(Directory.Exists)
        .SelectMany(d => Directory.EnumerateDirectories(d))
        .Where(d => Path.GetFileName(d) != "apps" && Directory.EnumerateFiles(d, "*.csproj", SearchOption.AllDirectories).Any())
        .Select(Path.GetFileName)
        .OfType<string>()
        .Order(StringComparer.Ordinal);

static string? SampleFolder(string clone, string name) =>
    name == "apps" ? null
        : new[] { Path.Combine(clone, "samples", name), Path.Combine(clone, "samples", "apps", name) }
            .FirstOrDefault(d => Directory.Exists(d) && Directory.EnumerateFiles(d, "*.csproj", SearchOption.AllDirectories).Any());

// ── the project-file step ────────────────────────────────────────────────────────────────────────

// Writes an Isotope project file in place of a Reactor one (as tools/migration/measure-samples.mjs does): net10.0, no
// WinUI, Isotope's library, desktop startup and the migration analyzer; references to projects outside the copy and
// NuGet packages are dropped and returned.
static List<string> Convert(string file, string copyRoot, string repo)
{
    var doc = XDocument.Load(file);
    var root = doc.Root ?? throw new ToolException(file + " is empty");
    // Properties from unconditional property groups only: a conditional one can't be evaluated here.
    string? Prop(string name) => root.Elements().Where(e => e.Name.LocalName == "PropertyGroup" && e.Attribute("Condition") is null)
        .SelectMany(g => g.Elements()).LastOrDefault(e => e.Name.LocalName == name)?.Value;
    var dir = Path.GetDirectoryName(file)!;
    var dropped = new List<string>();
    var keptRefs = new List<string>();
    foreach (var r in root.Descendants().Where(e => e.Name.LocalName == "ProjectReference").Select(e => e.Attribute("Include")?.Value).OfType<string>())
    {
        var target = Path.GetFullPath(Path.Combine(dir, r.Replace('\\', Path.DirectorySeparatorChar)));
        if (IsInside(target, copyRoot) && File.Exists(target)) keptRefs.Add(r);
        else dropped.Add("project " + Path.GetFileNameWithoutExtension(r.Replace('\\', '/')));
    }
    foreach (var p in root.Descendants().Where(e => e.Name.LocalName == "PackageReference").Select(e => e.Attribute("Include")?.Value).OfType<string>())
        dropped.Add("package " + p);
    var removes = root.Descendants().Where(e => e.Name.LocalName == "Compile").Select(e => e.Attribute("Remove")?.Value).OfType<string>().ToList();
    var outputType = (Prop("OutputType") ?? "").EndsWith("Exe", StringComparison.Ordinal) ? "Exe" : "Library";
    var src = Path.Combine(repo, "src");

    var group = new XElement("PropertyGroup",
        new XElement("OutputType", outputType),
        new XElement("TargetFramework", "net10.0"),
        new XElement("ImplicitUsings", Prop("ImplicitUsings") ?? "disable"),
        new XElement("Nullable", Prop("Nullable") ?? "disable"),
        new XElement("LangVersion", Prop("LangVersion") ?? "15"));
    foreach (var name in new[] { "RootNamespace", "AssemblyName", "AllowUnsafeBlocks", "DefineConstants" })
        if (Prop(name) is { } value) group.Add(new XElement(name, value));
    var items = new XElement("ItemGroup",
        new XElement("ProjectReference", new XAttribute("Include", Path.Combine(src, "Isotope.UI.Avalonia", "Isotope.UI.Avalonia.csproj"))),
        new XElement("ProjectReference", new XAttribute("Include", Path.Combine(src, "Isotope.UI.Avalonia.Desktop", "Isotope.UI.Avalonia.Desktop.csproj"))),
        new XElement("ProjectReference", new XAttribute("Include", Path.Combine(src, "Isotope.UI.Migration", "Isotope.UI.Migration.csproj")),
            new XAttribute("OutputItemType", "Analyzer"), new XAttribute("ReferenceOutputAssembly", "false")));
    foreach (var r in keptRefs) items.Add(new XElement("ProjectReference", new XAttribute("Include", r)));
    foreach (var r in removes) items.Add(new XElement("Compile", new XAttribute("Remove", r)));
    var converted = new XDocument(new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"),
        new XComment(" Converted from a Reactor project by tools/migrate-reactor (Isotope). Remove the analyzer's reference once it builds. "),
        group, items));
    File.WriteAllText(file, converted.ToString() + "\n");
    return dropped;
}

// ── helpers ──────────────────────────────────────────────────────────────────────────────────────

// The repository this tool is in: the folder above it that holds UPSTREAM.lock.
static string RepoRoot()
{
    var starts = new[] { AppContext.GetData("EntryPointFilePath") as string, Environment.CurrentDirectory }.OfType<string>();
    foreach (var start in starts)
        for (var dir = new DirectoryInfo(Path.GetFullPath(start)); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "UPSTREAM.lock")) && Directory.Exists(Path.Combine(dir.FullName, "src", "Isotope.UI.Avalonia")))
                return dir.FullName;
    throw new ToolException("run it from Isotope's repository: no UPSTREAM.lock above it");
}

static string LockedCommit(string repo)
{
    foreach (var line in File.ReadLines(Path.Combine(repo, "UPSTREAM.lock")))
        if (line.StartsWith("baseline=", StringComparison.Ordinal) && line.Length == "baseline=".Length + 40)
            return line["baseline=".Length..];
    throw new ToolException("UPSTREAM.lock has no 'baseline=<commit>' line");
}

static void CopyProject(string from, string to)
{
    foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
    {
        var rel = Path.GetRelativePath(from, file);
        var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Any(p => p is "bin" or "obj" or ".git" or ".vs")) continue;
        var target = Path.Combine(to, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
}

static Dictionary<string, string> Snapshot(string folder) =>
    Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
        .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
        .ToDictionary(f => f, f => System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));

static int ChangedFiles(Dictionary<string, string> before, Dictionary<string, string> after) =>
    after.Count(kv => !before.TryGetValue(kv.Key, out var h) || h != kv.Value) + before.Keys.Count(k => !after.ContainsKey(k));

static bool IsInside(string path, string folder)
{
    var rel = Path.GetRelativePath(Path.GetFullPath(folder), Path.GetFullPath(path));
    return rel == "." || (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel));
}

static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

static string Indent(string text, string prefix) =>
    string.Join('\n', text.TrimEnd().Split('\n').Select(l => l.Length == 0 ? l : prefix + l.TrimEnd('\r'))) + "\n";

static void DeleteTree(string folder)
{
    // git's object files are read-only on Windows.
    foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
    Directory.Delete(folder, recursive: true);
}

static void Git(string cwd, params string[] args)
{
    var (code, text) = Exec("git", cwd, args);
    if (code != 0) throw new ToolException($"git {string.Join(' ', args)} failed:\n{text.Trim()}");
}

// Runs dotnet and returns its output; a failure throws unless allowFailure, which returns it with its exit code.
static (int Code, string Output) Dotnet(string cwd, string[] args, bool allowFailure = false)
{
    var (code, text) = Exec("dotnet", cwd, args);
    if (code != 0 && !allowFailure) throw new ToolException($"dotnet {string.Join(' ', args.Take(2))} failed:\n{text.Trim()}");
    return (code, text);
}

static (int Code, string Output) Exec(string file, string cwd, string[] args)
{
    var info = new ProcessStartInfo(file) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var a in args) info.ArgumentList.Add(a);
    info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
    info.Environment["DOTNET_NOLOGO"] = "1";
    info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    using var p = Process.Start(info) ?? throw new ToolException("can't start " + file);
    var output = new StringBuilder();
    p.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.Append(e.Data).Append('\n'); };
    p.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.Append(e.Data).Append('\n'); };
    p.BeginOutputReadLine();
    p.BeginErrorReadLine();
    p.WaitForExit();
    return (p.ExitCode, output.ToString());
}

sealed class ToolException(string message) : Exception(message);
