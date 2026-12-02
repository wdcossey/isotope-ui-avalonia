// Types the public API listing is tested on (#236): one of each shape the listing has to write as C# would.
#pragma warning disable CS0067 // events never raised
#pragma warning disable CS0169 // a private field, there to be left out
namespace Isotope.UI.Avalonia.Tests.ApiFixture;

public class Signatures
{
    public const long Max = 5;
    public static readonly string?[] Names = [];
    public required string Name { get; init; }
    public int Count { get; protected set; }
    public string this[int index, string? key] => "";
    public string? this[string? a, string? b] => null;
    public event EventHandler<string?>? Changed;
    public (int Count, string? Name) Tuple(string? a) => default;
    public (string? Outer, (int Id, string? Inner) Nested)? NestedTuple() => null;
    public Dictionary<int, string?> Map(int? key, string[]? keys, string?[] names, List<int?> numbers) => new();
    public T Plain<T>(T value) => value;
    public T? Maybe<T>(T? value) where T : class => value;
    public T? MaybeStruct<T>(T? value) where T : struct => value;
    public T? Unconstrained<T>(T? value) => value;
    public TKey Constrained<TKey, TValue>(TKey key) where TKey : notnull where TValue : IComparable<TValue>, new() => key;
    public void Refs(ref int a, out string? b, in double c, params object[] rest) => b = null;
    public void Defaults(int n = 3, string s = "x", DayOfWeek day = DayOfWeek.Monday, double? d = null,
        CancellationToken token = default, string? @ref = null, double ratio = 0.5, char c = 'q', bool on = true,
        char nul = '\0', char quote = '\'', string tab = "a\tb\"c", double nan = double.NaN) { }
    public Outer<string?>.Inner<int>? Nested() => null;
    public static Signatures operator +(Signatures a, Signatures b) => a;
    public static implicit operator int(Signatures s) => 0;
    internal void Hidden() { }
    private int hidden;
}

public record Point(double X, double Y)
{
    public string? Label { get; init; }
}

public readonly record struct Size(double Width, double Height);

public abstract class Base<TProps> where TProps : class
{
    protected Base() { }
    protected internal virtual bool Update(TProps? old) => false;
    public abstract void Render();
    public override string ToString() => "";
}

public sealed class Derived : Base<string>
{
    public override void Render() { }
    public sealed override string ToString() => "";
}

[Flags]
public enum Mode : byte { None = 0, A = 1, B = 2, Both = 3 }

public delegate TResult? Maker<in TArg, out TResult>(TArg arg) where TResult : notnull;

public static class Extensions
{
    extension(Signatures s)
    {
        public int Twice() => 2;
        public bool IsEmpty => true;
    }

    extension<T>(List<T> list)
    {
        public int CountOf<U>(U item) => 0;
    }

    extension(Signatures)
    {
        public static Signatures Make() => null!;
    }

    public static int Classic(this string? s) => 1;
}

public class Outer<T>
{
    public class Inner<U>
    {
        public T? Value;
        public U? Other;
    }
}

public interface IShape
{
    static abstract IShape Create();
    double Area { get; }
    string Describe() => "";
    sealed string Helper() => "";
}

[Obsolete("Use Signatures.")]
public static class Old
{
    public static void Gone() { }
}

public class Names : List<string?>;

public class Strict : List<string>;

public sealed class Required
{
    [Obsolete("Use Create.")]
    public Required() { }

    public required string Id { get; init; }
}

internal sealed class NotListed
{
    public void Method() { }
}
