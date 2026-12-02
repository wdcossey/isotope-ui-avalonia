using System.Reflection;
using System.Text;

namespace Isotope.UI.Tests.PublicApi;

/// <summary>
/// Compares an assembly's public API with its listing in <c>api/</c> (#236). A difference fails the test with the lines
/// added and removed, until the listing is updated in the same PR: run the tests with <c>ISOTOPE_UPDATE_API=1</c> and
/// they write the listings instead of comparing them. Every framework must give the same listing.
/// </summary>
internal static class PublicApiCheck
{
    public const string UpdateVariable = "ISOTOPE_UPDATE_API";

    /// <summary>Fails the test, with the lines added and removed, when the listing doesn't match.</summary>
    public static void Verify(Assembly assembly)
    {
        if (Compare(assembly) is { } failure) Xunit.Assert.Fail(failure);
    }

    /// <summary>Returns the failure message, or <c>null</c> when the listing matches (or was just written).</summary>
    private static string? Compare(Assembly assembly)
    {
        var name = assembly.GetName().Name!;
        var path = Path.Combine(RepoRoot(), "api", name + ".txt");
        var actual = PublicApiListing.For(assembly);
        var expected = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : "";
        if (expected == actual) return null;
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Write(path, actual);
            return null;
        }
        return Describe(name, path, expected, actual);
    }

    /// <summary>
    /// Writes the listing through a file of its own, then moves it into place: `dotnet test` runs each framework at once,
    /// and on Windows two writers of one file collide. They give the same text (the compare mode checks that).
    /// </summary>
    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, text);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(50 * attempt);
            }
            catch
            {
                File.Delete(temp);
                throw;
            }
        }
    }

    /// <summary>
    /// The lines added and removed, each member line with its type's line before it, counted as a multiset: a line many
    /// types share (`public override string ToString()`) still shows when one type gains or loses it.
    /// </summary>
    private static string Describe(string name, string path, string expected, string actual)
    {
        var expectedLines = WithType(expected);
        var actualLines = WithType(actual);
        var removed = Subtract(expectedLines, actualLines);
        var added = Subtract(actualLines, expectedLines);
        var text = new StringBuilder()
            .Append("The public API of ").Append(name).Append(" differs from api/").Append(Path.GetFileName(path))
            .Append(" (").Append(added.Count).Append(" lines added, ").Append(removed.Count).Append(" removed")
            .Append(added.Count + removed.Count == 0 ? ", lines moved" : "").Append(").\n")
            .Append("If the change is meant, update the listing in the same PR: run the tests with ")
            .Append(UpdateVariable).Append("=1 and commit api/.\n");
        const int shown = 40;
        foreach (var line in removed.Take(shown)) text.Append("- ").Append(line).Append('\n');
        foreach (var line in added.Take(shown)) text.Append("+ ").Append(line).Append('\n');
        if (removed.Count > shown || added.Count > shown) text.Append("(more not shown)\n");
        return text.ToString();
    }

    private static List<string> WithType(string listing)
    {
        var lines = new List<string>();
        var type = "";
        foreach (var line in listing.Split('\n'))
        {
            if (line.Length == 0) continue;
            if (line[0] != ' ' && line[0] != '[') type = line;
            lines.Add(line[0] == ' ' ? type + "\n    " + line : line);
        }
        return lines;
    }

    private static List<string> Subtract(List<string> from, List<string> take)
    {
        var counts = take.GroupBy(l => l, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var left = new List<string>();
        foreach (var line in from)
        {
            if (counts.TryGetValue(line, out var count) && count > 0) counts[line] = count - 1;
            else left.Add(line);
        }
        return left;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "UPSTREAM.lock"))) return dir.FullName;
        throw new InvalidOperationException("no UPSTREAM.lock above " + AppContext.BaseDirectory);
    }
}
