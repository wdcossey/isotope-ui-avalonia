using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;

namespace Isotope.UI.Devtools;

/// <summary>
/// The stable node ids (<c>r:&lt;window&gt;/&lt;component path&gt;/&lt;local&gt;</c>), as upstream's <c>NodeRegistry</c>: a
/// live visual gets its id the first time a walk sees it, and keeps it while it stays in its window, however the tree
/// around it changes. An id another live visual already holds is never given twice (the newcomer gets <c>~2</c>, <c>~3</c>,
/// …). An id whose visual has left its window answers "gone" until a visual computed to the same place takes it over.
/// UI thread only.
/// </summary>
internal sealed class NodeRegistry
{
    private readonly ConditionalWeakTable<Visual, string> _ids = new();
    private readonly Dictionary<string, WeakReference<Visual>> _byId = new(StringComparer.Ordinal);

    /// <summary>The id of <paramref name="visual"/>: the one it already has, else <paramref name="computed"/> or a free variant of it.</summary>
    public string Assign(Visual visual, string computed)
    {
        // Its earlier id, while no other live visual took it over when this one was out of its window.
        if (_ids.TryGetValue(visual, out var existing) && IsLive(visual)
            && (!_byId.TryGetValue(existing, out var current) || !current.TryGetTarget(out var owner) || ReferenceEquals(owner, visual) || !IsLive(owner)))
        {
            _byId[existing] = new WeakReference<Visual>(visual);
            return existing;
        }
        var id = computed;
        for (int n = 2; _byId.TryGetValue(id, out var holder) && holder.TryGetTarget(out var other) && !ReferenceEquals(other, visual) && IsLive(other); n++)
            id = computed + "~" + n;
        _ids.AddOrUpdate(visual, id);
        _byId[id] = new WeakReference<Visual>(visual);
        return id;
    }

    /// <summary>The live visual that holds <paramref name="id"/>, or <c>null</c>.</summary>
    public Visual? Find(string id) =>
        _byId.TryGetValue(id, out var weak) && weak.TryGetTarget(out var visual) && IsLive(visual) ? visual : null;

    /// <summary>Whether <paramref name="id"/> was ever given out (so a miss is "gone", not "unknown").</summary>
    public bool WasAssigned(string id) => _byId.ContainsKey(id);

    /// <summary>The id <paramref name="visual"/> holds, or <c>null</c>.</summary>
    public string? IdOf(Visual visual) => _ids.TryGetValue(visual, out var id) ? id : null;

    // In an open window: a visual that left the tree (unmounted) or whose window closed no longer holds its id.
    internal static bool IsLive(Visual visual) => TopLevel.GetTopLevel(visual) is { PlatformImpl: not null };
}
