using Avalonia.Media;

namespace Isotope.UI.Core;

// The decorations an inline shows (#112): its TextDecorations member, else an Underline span's own underline (Avalonia's
// default for it), then those .Underline() and .Strikethrough() added, each at a place it has none at yet. Built when the
// inline is mounted, on the UI thread, since a decoration is an Avalonia object.
internal static class InlineDecorations
{
    /// <summary>The added decorations after adding the one at <paramref name="location"/> (once each, in order).</summary>
    internal static AddedDecorations Add(AddedDecorations added, TextDecorationLocation location) => (added, location) switch
    {
        (AddedDecorations.None, TextDecorationLocation.Underline) => AddedDecorations.Underline,
        (AddedDecorations.None, TextDecorationLocation.Strikethrough) => AddedDecorations.Strikethrough,
        (AddedDecorations.Underline, TextDecorationLocation.Strikethrough) => AddedDecorations.UnderlineThenStrikethrough,
        (AddedDecorations.Strikethrough, TextDecorationLocation.Underline) => AddedDecorations.StrikethroughThenUnderline,
        _ => added,
    };

    /// <summary>The decorations to write on the inline, or <see langword="null"/> to leave Avalonia's (none added).</summary>
    internal static TextDecorationCollection? Effective(InlineElement el)
    {
        if (el.AddedDecorations == AddedDecorations.None) return el.TextDecorations;
        var result = el.TextDecorations ?? (el is UnderlineElement ? TextDecorations.Underline : null);
        foreach (var location in Locations(el.AddedDecorations))
            result = With(result, location == TextDecorationLocation.Underline ? TextDecorations.Underline : TextDecorations.Strikethrough);
        return result;
    }

    private static TextDecorationLocation[] Locations(AddedDecorations added) => added switch
    {
        AddedDecorations.Underline => [TextDecorationLocation.Underline],
        AddedDecorations.Strikethrough => [TextDecorationLocation.Strikethrough],
        AddedDecorations.UnderlineThenStrikethrough => [TextDecorationLocation.Underline, TextDecorationLocation.Strikethrough],
        AddedDecorations.StrikethroughThenUnderline => [TextDecorationLocation.Strikethrough, TextDecorationLocation.Underline],
        _ => [],
    };

    // The decorations an inline has, and those of the added collection whose places it has none at yet.
    private static TextDecorationCollection With(TextDecorationCollection? existing, TextDecorationCollection added)
    {
        if (existing is not { Count: > 0 }) return added;
        var merged = new TextDecorationCollection(existing);
        foreach (var decoration in added)
            if (!merged.Any(d => d.Location == decoration.Location)) merged.Add(decoration);
        return merged;
    }
}
