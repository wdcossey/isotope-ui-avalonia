using Isotope.UI.Tests.PublicApi;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The public API of the library and the desktop startup package matches its listing in <c>api/</c> (#236), so a change
/// to it is deliberate: it shows in the PR as a change to the listing. The devtools package has its own test. The
/// listing itself is tested on a fixture of each shape it writes (PublicApiFixture.cs).
/// </summary>
public sealed class PublicApiTests
{
    [Fact]
    public void Library_api_matches_its_listing() =>
        PublicApiCheck.Verify(typeof(IsotopeApp).Assembly);

    [Fact]
    public void Desktop_startup_api_matches_its_listing() =>
        PublicApiCheck.Verify(typeof(IsotopeAppDesktop).Assembly);

    [Fact]
    public void Listing_writes_each_shape_as_csharp()
    {
        var types = typeof(PublicApiTests).Assembly.GetTypes().Where(t => t.Namespace == "Isotope.UI.Avalonia.Tests.ApiFixture");
        var actual = PublicApiListing.For(types);
        // A Windows checkout gives this file, and so the literal, CRLF line ends.
        Assert.Equal(Expected.Replace("\r\n", "\n"), actual);
    }

    // What C# would write for each fixture type (PublicApiFixture.cs). The record struct's Equals(object) has no `?`:
    // the compiler records no nullability for it.
    private const string Expected = """

        namespace Isotope.UI.Avalonia.Tests.ApiFixture

        public abstract class Base<TProps> where TProps : class
            protected Base()
            public abstract void Render()
            public override string ToString()
            protected internal virtual bool Update(TProps? old)

        public sealed class Derived : Isotope.UI.Avalonia.Tests.ApiFixture.Base<string>
            public Derived()
            public override void Render()
            public sealed override string ToString()

        public static class Extensions
            public static int Classic(this string? s)
            extension(Isotope.UI.Avalonia.Tests.ApiFixture.Signatures s)
                public bool IsEmpty { get; }
                public int Twice()
            extension(Isotope.UI.Avalonia.Tests.ApiFixture.Signatures)
                public static Isotope.UI.Avalonia.Tests.ApiFixture.Signatures Make()
            extension<T>(System.Collections.Generic.List<T> list)
                public int CountOf<U>(U item)

        public interface IShape
            public double Area { get; }
            public static abstract Isotope.UI.Avalonia.Tests.ApiFixture.IShape Create()
            public virtual string Describe()
            public sealed string Helper()

        public delegate TResult? Maker<in TArg, out TResult>(TArg arg) where TResult : notnull

        [Flags]
        public enum Mode : byte
            None = 0
            A = 1
            B = 2
            Both = 3

        public class Names : System.Collections.Generic.List<string?>
            public Names()

        [Obsolete("Use Signatures.")]
        public static class Old
            public static void Gone()

        public class Outer<T>
            public Outer()

        public class Outer<T>.Inner<U>
            public U? Other
            public T? Value
            public Inner()

        public record Point : System.IEquatable<Isotope.UI.Avalonia.Tests.ApiFixture.Point>
            protected Point(Isotope.UI.Avalonia.Tests.ApiFixture.Point original)
            public Point(double X, double Y)
            protected virtual System.Type EqualityContract { get; }
            public string? Label { get; init; }
            public double X { get; init; }
            public double Y { get; init; }
            public void Deconstruct(out double X, out double Y)
            public override bool Equals(object? obj)
            public virtual bool Equals(Isotope.UI.Avalonia.Tests.ApiFixture.Point? other)
            public override int GetHashCode()
            protected virtual bool PrintMembers(System.Text.StringBuilder builder)
            public override string ToString()
            public static bool operator ==(Isotope.UI.Avalonia.Tests.ApiFixture.Point? left, Isotope.UI.Avalonia.Tests.ApiFixture.Point? right)
            public static bool operator !=(Isotope.UI.Avalonia.Tests.ApiFixture.Point? left, Isotope.UI.Avalonia.Tests.ApiFixture.Point? right)

        public sealed class Required
            [Obsolete("Use Create.")] public Required()
            public required string Id { get; init; }

        public class Signatures
            public const long Max = 5
            public static readonly string?[] Names
            public Signatures()
            public int Count { get; protected set; }
            public string this[int index, string? key] { get; }
            public string? this[string? a, string? b] { get; }
            public required string Name { get; init; }
            public event System.EventHandler<string?>? Changed
            public TKey Constrained<TKey, TValue>(TKey key) where TKey : notnull where TValue : System.IComparable<TValue>, new()
            public void Defaults(int n = 3, string s = "x", System.DayOfWeek day = System.DayOfWeek.Monday, double? d = null, System.Threading.CancellationToken token = default, string? @ref = null, double ratio = 0.5, char c = 'q', bool on = true, char nul = '\0', char quote = '\'', string tab = "a\tb\"c", double nan = double.NaN)
            public System.Collections.Generic.Dictionary<int, string?> Map(int? key, string[]? keys, string?[] names, System.Collections.Generic.List<int?> numbers)
            public T? Maybe<T>(T? value) where T : class
            public T? MaybeStruct<T>(T? value) where T : struct
            public Isotope.UI.Avalonia.Tests.ApiFixture.Outer<string?>.Inner<int>? Nested()
            public (string? Outer, (int Id, string? Inner) Nested)? NestedTuple()
            public T Plain<T>(T value)
            public void Refs(ref int a, out string? b, in double c, params object[] rest)
            public (int Count, string? Name) Tuple(string? a)
            public T? Unconstrained<T>(T? value)
            public static Isotope.UI.Avalonia.Tests.ApiFixture.Signatures operator +(Isotope.UI.Avalonia.Tests.ApiFixture.Signatures a, Isotope.UI.Avalonia.Tests.ApiFixture.Signatures b)
            public static implicit operator int(Isotope.UI.Avalonia.Tests.ApiFixture.Signatures s)

        public readonly record struct Size : System.IEquatable<Isotope.UI.Avalonia.Tests.ApiFixture.Size>
            public Size(double Width, double Height)
            public double Height { get; init; }
            public double Width { get; init; }
            public void Deconstruct(out double Width, out double Height)
            public bool Equals(Isotope.UI.Avalonia.Tests.ApiFixture.Size other)
            public override bool Equals(object obj)
            public override int GetHashCode()
            public override string ToString()
            public static bool operator ==(Isotope.UI.Avalonia.Tests.ApiFixture.Size left, Isotope.UI.Avalonia.Tests.ApiFixture.Size right)
            public static bool operator !=(Isotope.UI.Avalonia.Tests.ApiFixture.Size left, Isotope.UI.Avalonia.Tests.ApiFixture.Size right)

        public class Strict : System.Collections.Generic.List<string>
            public Strict()

        """;
}
