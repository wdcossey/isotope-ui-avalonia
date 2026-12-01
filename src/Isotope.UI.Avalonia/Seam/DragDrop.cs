using Avalonia;
using Avalonia.Input;

namespace Isotope.UI.Input;

// Our own version (tier 3) of upstream's drag-and-drop types (#188; src/Reactor/Input/DragData.cs, DragOperations.cs,
// DragTargetArgs.cs and DragConfigs.cs), with upstream's names and shapes over Avalonia's DragDrop: Avalonia's Point and
// KeyModifiers, and its IDataTransfer underneath (Reconciler.DragDrop.cs). DragData carries typed payloads, text and custom
// formats, eager or from a function; upstream's URIs, HTML, RTF, files, bitmaps and async providers aren't here yet.

/// <summary>The operations a drag allows or a drop target accepts; the same values as Avalonia's <c>DragDropEffects</c>.</summary>
[Flags]
public enum DragOperations
{
    /// <summary>No operation: the drop is refused, or the drag was cancelled.</summary>
    None = 0,
    /// <summary>The data is copied.</summary>
    Copy = 1 << 0,
    /// <summary>The data is moved.</summary>
    Move = 1 << 1,
    /// <summary>The data is linked.</summary>
    Link = 1 << 2,
    /// <summary>Any of the three.</summary>
    All = Copy | Move | Link,
}

/// <summary>How a drag the element started ended: the operation the target took, or none when nothing took it.</summary>
/// <param name="CompletedOperation">The operation the drop target accepted; <see cref="DragOperations.None"/> when cancelled.</param>
/// <param name="WasCancelled">True when no target took the drop.</param>
public readonly record struct DragEndContext(DragOperations CompletedOperation, bool WasCancelled);

/// <summary>
/// The data a drag carries: typed payloads (one per type), text and custom formats, each a value or a function called
/// when the target reads it. Within the app the target gets this same object; another app gets the text.
/// </summary>
public sealed class DragData
{
    /// <summary>The format id of text, which another app can read too.</summary>
    public const string TextFormatId = "Text";

    private readonly Dictionary<string, Func<object?>> _formats = new(StringComparer.Ordinal);

    /// <summary>Data with text.</summary>
    public static DragData Text(string text) => new DragData().WithText(text);

    /// <summary>Data with a typed payload, which <see cref="TryGetTypedPayload{T}"/> of the same type reads.</summary>
    public static DragData Typed<T>(T payload) => new DragData().WithTypedPayload(payload);

    /// <summary>The format id of a typed payload of <typeparamref name="T"/>.</summary>
    public static string TypedFormatId<T>() => "isotope/typed/" + typeof(T).FullName;

    /// <summary>The format ids the data has.</summary>
    public IReadOnlyCollection<string> AvailableFormats => _formats.Keys;

    /// <summary>Whether the data has <paramref name="formatId"/>.</summary>
    public bool HasFormat(string formatId) => _formats.ContainsKey(formatId);

    /// <summary>Adds a typed payload, replacing one of the same type.</summary>
    public DragData WithTypedPayload<T>(T payload) => Set(TypedFormatId<T>(), () => payload);

    /// <summary>The typed payload of <typeparamref name="T"/>, if the data has one.</summary>
    public bool TryGetTypedPayload<T>(out T payload) => TryGet(TypedFormatId<T>(), out payload);

    /// <summary>Adds text.</summary>
    public DragData WithText(string text) => Set(TextFormatId, () => text);

    /// <summary>Adds text, from a function called when a target reads it (each time it does).</summary>
    public DragData WithText(Func<string> provider) => Set(TextFormatId, () => provider());

    /// <summary>The text, if the data has some.</summary>
    public bool TryGetText(out string text) => TryGet(TextFormatId, out text);

    /// <summary>Adds a value under a format id of the app's own (within the app only).</summary>
    public DragData WithCustomFormat(string formatId, object payload) => Set(formatId, () => payload);

    /// <summary>Adds a value under a format id of the app's own, from a function called when a target reads it.</summary>
    public DragData WithCustomFormat(string formatId, Func<object> provider) => Set(formatId, () => provider());

    /// <summary>The value under <paramref name="formatId"/>, if the data has one of type <typeparamref name="T"/>.</summary>
    public bool TryGetCustomFormat<T>(string formatId, out T value) => TryGet(formatId, out value);

    private DragData Set(string formatId, Func<object?> value)
    {
        _formats[formatId] = value;
        return this;
    }

    private bool TryGet<T>(string formatId, out T value)
    {
        if (_formats.TryGetValue(formatId, out var get))
        {
            switch (get())
            {
                case T cast:
                    value = cast;
                    return true;
                // A null payload of a type that can be null is still the payload.
                case null when default(T) is null:
                    value = default!;
                    return true;
            }
        }
        value = default!;
        return false;
    }
}

/// <summary>What a drop target's handlers get (<c>.OnDragEnter</c>, <c>.OnDragOver</c>, <c>.OnDragLeave</c>, <c>.OnDrop</c>).</summary>
public sealed class DragTargetArgs
{
    /// <summary>The arguments, for the reconciler.</summary>
    public DragTargetArgs(DragData data, Point position, DragOperations allowedOperations, KeyModifiers modifiers, DragEventArgs e)
    {
        Data = data;
        Position = position;
        AllowedOperations = allowedOperations;
        Modifiers = modifiers;
        Event = e;
    }

    /// <summary>The drag's data: the source's own within the app, or the text another app gave.</summary>
    public DragData Data { get; }

    /// <summary>The pointer's position, in the element's coordinates.</summary>
    public Point Position { get; }

    /// <summary>The operations the drag's source allows.</summary>
    public DragOperations AllowedOperations { get; }

    /// <summary>The keyboard modifiers held (Avalonia's <c>KeyModifiers</c>, where Reactor gave WinUI's drag modifiers).</summary>
    public KeyModifiers Modifiers { get; }

    /// <summary>
    /// The operation the target accepts: set beforehand to the best the source allows and the target accepts (move, then
    /// copy, then link); <see cref="DragOperations.None"/> refuses the drop.
    /// </summary>
    public DragOperations AcceptedOperation { get; set; }

    /// <summary>Avalonia's own event args, for what the rest doesn't cover (its <c>DataTransfer</c>).</summary>
    public DragEventArgs Event { get; }
}

/// <summary>The configuration of an element's drag source (<see cref="Core.ElementModifiers.DragSource"/>).</summary>
/// <param name="GetData">Called when a drag starts, for its data; null declines the drag.</param>
public sealed record DragSourceConfig(Func<DragData?> GetData)
{
    /// <summary>The operations the drag allows; null allows all.</summary>
    public DragOperations? AllowedOperations { get; init; }

    /// <summary>Called when a drag would start: false keeps it from starting.</summary>
    public Func<bool>? CanDrag { get; init; }

    /// <summary>Called when the drag ends, with the operation the target took.</summary>
    public Action<DragEndContext>? OnEnd { get; init; }
}

/// <summary>The configuration of an element's drop target (<see cref="Core.ElementModifiers.DropTarget"/>).</summary>
public sealed record DropTargetConfig
{
    /// <summary>Called on a drop (<c>.OnDrop(args =&gt; ...)</c>).</summary>
    public Action<DragTargetArgs>? OnDrop { get; init; }

    /// <summary>Called on a drop, for a typed payload (<c>.OnDrop&lt;T&gt;(payload =&gt; ...)</c>); it wins over <see cref="OnDrop"/>.</summary>
    public Action<DragTargetArgs>? TypedDrop { get; init; }

    /// <summary>
    /// The format of <see cref="TypedDrop"/>'s payload (<see cref="DragData.TypedFormatId{T}"/>): a drag without it isn't
    /// for the typed drop.
    /// </summary>
    public string? TypedFormatId { get; init; }

    /// <summary>Called when a drag comes over the element.</summary>
    public Action<DragTargetArgs>? OnDragEnter { get; init; }

    /// <summary>Called as a drag moves over the element.</summary>
    public Action<DragTargetArgs>? OnDragOver { get; init; }

    /// <summary>Called when a drag leaves the element without dropping.</summary>
    public Action<DragTargetArgs>? OnDragLeave { get; init; }

    /// <summary>The operations the target accepts.</summary>
    public DragOperations AcceptedOperations { get; init; } = DragOperations.All;
}

/// <summary>Upstream's negotiation of a drop's operation.</summary>
public static class DragOperationNegotiation
{
    /// <summary>The best operation both allow: move, then copy, then link; none when they share none.</summary>
    public static DragOperations Negotiate(DragOperations source, DragOperations target)
    {
        var both = source & target;
        if ((both & DragOperations.Move) != 0) return DragOperations.Move;
        if ((both & DragOperations.Copy) != 0) return DragOperations.Copy;
        if ((both & DragOperations.Link) != 0) return DragOperations.Link;
        return DragOperations.None;
    }
}
