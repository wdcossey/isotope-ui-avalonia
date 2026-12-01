using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Isotope.UI.Core;

namespace Isotope.UI.Elements;

// Our own version (tier 3, #200) of upstream's ResourceBuilder (src/Reactor/Elements/ResourceBuilder.cs): its names and
// overloads, with Avalonia's value types. The reconciler writes the values into the control's Resources
// (Reconciler.Resources.cs).

/// <summary>
/// An element's resource overrides (upstream's record), built by <see cref="ResourceBuilder"/>: literal values, and theme
/// tokens resolved for the control and again when its theme changes. Two overrides are equal when they hold the same keys
/// with equal values (a token by its key), so an unchanged element that declares them can still be skipped.
/// </summary>
public sealed record ResourceOverrides(
    IReadOnlyDictionary<string, object> Literals,
    IReadOnlyDictionary<string, ThemeRef> ThemeRefs)
{
    /// <summary>Every key the overrides set, literal or token.</summary>
    internal IEnumerable<string> AllKeys => Literals.Keys.Concat(ThemeRefs.Keys).Distinct();

    /// <summary>Value equality: the same keys, literals equal by value (a brush parsed again from the same colour is equal),
    /// tokens by their resource key.</summary>
    public bool Equals(ResourceOverrides? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || Literals.Count != other.Literals.Count || ThemeRefs.Count != other.ThemeRefs.Count) return false;
        foreach (var (key, value) in Literals)
            if (!other.Literals.TryGetValue(key, out var theirs) || !LiteralEquals(value, theirs)) return false;
        foreach (var (key, value) in ThemeRefs)
            if (!other.ThemeRefs.TryGetValue(key, out var theirs) || value.ResourceKey != theirs.ResourceKey) return false;
        return true;
    }

    /// <summary>
    /// <paramref name="outer"/>'s overrides with <paramref name="inner"/>'s, which win by key and kind: a wrapper's and
    /// the element it wraps (Reconciler.Unwrap), as their theme tokens merge. Either may be null.
    /// </summary>
    internal static ResourceOverrides? Merge(ResourceOverrides? outer, ResourceOverrides? inner)
    {
        if (outer is null) return inner;
        if (inner is null) return outer;
        var literals = new Dictionary<string, object>(outer.Literals, StringComparer.Ordinal);
        var themeRefs = new Dictionary<string, ThemeRef>(outer.ThemeRefs, StringComparer.Ordinal);
        // An inner key replaces the outer one of either kind; the inner element's own literal and token for a key stay
        // together, as its builder made them.
        foreach (var key in inner.AllKeys)
        {
            literals.Remove(key);
            themeRefs.Remove(key);
        }
        foreach (var (key, value) in inner.Literals) literals[key] = value;
        foreach (var (key, value) in inner.ThemeRefs) themeRefs[key] = value;
        return new ResourceOverrides(literals, themeRefs);
    }

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Literals.Count, ThemeRefs.Count);

    // A solid colour brush by its colour and opacity (a mutable brush included, which Avalonia compares by reference);
    // anything else by its own equality (an immutable brush, a font family, the value types).
    internal static bool LiteralEquals(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        if (a is ISolidColorBrush sa && b is ISolidColorBrush sb)
            return sa.Color == sb.Color && sa.Opacity == sb.Opacity && sa.Transform is null && sb.Transform is null
                && sa.GetType() == sb.GetType();
        return a.Equals(b);
    }
}

/// <summary>
/// Builds an element's resource overrides (upstream's builder, WinUI's "lightweight styling"): each <c>Set</c> puts a
/// value in the control's <see cref="StyledElement.Resources"/> under a key, so the control's theme picks it up for every
/// state it styles (pointer over, pressed, disabled) without a new template. Set on a panel, the values reach the controls
/// inside it, as Avalonia's resource lookup does.
/// <para>The keys are the Avalonia theme's (the Fluent theme's <c>ButtonBackground</c>, <c>ButtonBackgroundPointerOver</c>,
/// <c>ControlCornerRadius</c>…), which are WinUI's for the keys upstream's samples set.</para>
/// <code>
/// Button("Submit").Resources(r =&gt; r
///     .Set("ButtonBackground", "#0078D4")
///     .Set("ButtonBackgroundPointerOver", "#106EBE")
///     .Set("ButtonBackgroundPressed", "#005A9E")
///     .Set("ButtonForeground", "#FFFFFF"))
/// </code>
/// </summary>
public sealed class ResourceBuilder
{
    private readonly Dictionary<string, object> _literals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ThemeRef> _themeRefs = new(StringComparer.Ordinal);

    // As upstream's: a later Set of the same kind replaces an earlier one. A key with both a literal and a token takes the
    // token's brush, and the literal while the token resolves to nothing.
    private ResourceBuilder Literal(string key, object value)
    {
        ArgumentNullException.ThrowIfNull(key);
        _literals[key] = value;
        return this;
    }

    /// <summary>A brush from a colour: <c>#RRGGBB</c>, <c>#AARRGGBB</c> or a colour name, parsed by Avalonia's
    /// <see cref="Brush.Parse(string)"/> (which throws <see cref="FormatException"/> for anything else).</summary>
    public ResourceBuilder Set(string key, string color) => Literal(key, Brush.Parse(color));

    /// <summary>A brush.</summary>
    public ResourceBuilder Set(string key, IBrush brush) => Literal(key, brush ?? throw new ArgumentNullException(nameof(brush)));

    /// <summary>A theme token (<c>Theme.Accent</c>, <c>Theme.Ref("…")</c>): its brush for the control's theme, resolved again
    /// when the control's theme variant, the resources it sees or the contrast preference change, with no re-render.</summary>
    public ResourceBuilder Set(string key, ThemeRef themeRef)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (themeRef.ResourceKey is null) throw new ArgumentException("A ThemeRef needs a resource key (Theme.Ref(key)), not default.", nameof(themeRef));
        _themeRefs[key] = themeRef;
        return this;
    }

    /// <summary>A number. Under a key whose theme value is a <see cref="Thickness"/> or a <see cref="CornerRadius"/>
    /// (<c>ButtonBorderThemeThickness</c>), it is that value on every side or corner.</summary>
    public ResourceBuilder Set(string key, double value) => Literal(key, value);

    /// <summary>A whole number, stored as a <see cref="double"/> (<c>Set("ControlCornerRadius", 0)</c>): the same as the
    /// <see cref="double"/> overload, which a 0 would otherwise share with <see cref="FontWeight"/>, an enum here.</summary>
    public ResourceBuilder Set(string key, int value) => Literal(key, (double)value);

    /// <summary>A corner radius (<c>ControlCornerRadius</c>).</summary>
    public ResourceBuilder Set(string key, CornerRadius value) => Literal(key, value);

    /// <summary>A thickness (<c>ButtonPadding</c>, <c>ButtonBorderThemeThickness</c>).</summary>
    public ResourceBuilder Set(string key, Thickness value) => Literal(key, value);

    /// <summary>A font weight.</summary>
    public ResourceBuilder Set(string key, FontWeight value) => Literal(key, value);

    /// <summary>A font family (<c>ContentControlThemeFontFamily</c>).</summary>
    public ResourceBuilder Set(string key, FontFamily value) => Literal(key, value ?? throw new ArgumentNullException(nameof(value)));

    /// <summary>A Boolean.</summary>
    public ResourceBuilder Set(string key, bool value) => Literal(key, value);

    /// <summary>A colour, not a brush (<c>SystemAccentColor</c>). Use the string or <see cref="IBrush"/> overload for a
    /// resource that is a brush.</summary>
    public ResourceBuilder SetColor(string key, Color value) => Literal(key, value);

    /// <summary>A grid length.</summary>
    public ResourceBuilder Set(string key, GridLength value) => Literal(key, value);

    /// <summary>The overrides set so far, as an immutable snapshot.</summary>
    internal ResourceOverrides Build() => new(
        new Dictionary<string, object>(_literals, StringComparer.Ordinal),
        new Dictionary<string, ThemeRef>(_themeRefs, StringComparer.Ordinal));
}
