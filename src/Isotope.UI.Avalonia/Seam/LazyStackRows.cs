using System.Collections;
using System.Collections.Specialized;
using Isotope.UI.Core.Internal;

namespace Isotope.UI.Core;

// A lazy stack's rows (#121): the ItemsSource of its ItemsControl, one upstream ReactorRow (an index and a key) per item.
// Upstream's lazy stack edits an ObservableCollection<ReactorRow> with KeyedListDiff, one Insert, RemoveAt or Move per
// change; each Move shifts the rows between, so a keyed reverse of 100,000 rows took 29.6 to 49.7 s headless
// (LazyStackMeasurements, three invocations of three runs; FINDINGS, #121). Here a render's new order is reached by the same edits when there are a few (Avalonia then
// recycles only the containers they touch), and past EditLimit by one Reset with the rows in their new order: Avalonia
// recycles every container and prepares the shown ones again, and as the rows are the same objects, a row still shown
// finds its mounted control and keeps its state.

/// <summary>A lazy stack's rows, in order, as Avalonia's items source: a read-only list that raises its own changes.</summary>
internal sealed class LazyStackRows : IList, IReadOnlyList<ReactorRow>, INotifyCollectionChanged
{
    /// <summary>The most edits a render makes one at a time; more are one Reset.</summary>
    internal const int EditLimit = 64;

    private List<ReactorRow> _rows = new();
    private readonly Dictionary<string, ReactorRow> _byKey = new(StringComparer.Ordinal);

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    public int Count => _rows.Count;

    public ReactorRow this[int index] => _rows[index];

    /// <summary>The row with <paramref name="key"/>, if it is one of the rows.</summary>
    public bool TryGetRow(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ReactorRow? row) => _byKey.TryGetValue(key, out row);

    /// <summary>Whether the rows' keys are their positions ("0", "1", ...), as a VirtualList with no key function's.</summary>
    public bool Positional { get; set; }

    /// <summary>The rows <paramref name="keys"/> name, in order, with no change raised: the first rows of a list.</summary>
    public void Seed((int Index, string Key)[] keys)
    {
        _rows = new List<ReactorRow>(keys.Length);
        _byKey.Clear();
        foreach (var (_, key) in keys) Add(new ReactorRow { Index = _rows.Count, Key = key });
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>
    /// A positional list (keys "0", "1", ...) to <paramref name="count"/> rows: rows added or taken at the end, with no key
    /// array built. Returns the rows that left.
    /// </summary>
    public List<ReactorRow>? ResizePositional(int count)
    {
        int old = _rows.Count;
        if (count == old) return null;
        List<ReactorRow>? gone = null;
        bool oneAtATime = Math.Abs(count - old) <= EditLimit;
        if (count > old)
        {
            for (int i = old; i < count; i++)
            {
                var row = new ReactorRow { Index = i, Key = i.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                Add(row);
                if (oneAtATime) CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, row, i));
            }
        }
        else
        {
            gone = _rows.GetRange(count, old - count);
            for (int i = old - 1; i >= count; i--)
            {
                var row = _rows[i];
                _rows.RemoveAt(i);
                _byKey.Remove(row.Key);
                if (oneAtATime) CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, row, i));
            }
        }
        if (!oneAtATime) CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        Reconciler.CountPerfChanges(oneAtATime ? (uint)Math.Abs(count - old) : 1u);
        return gone;
    }

    /// <summary>
    /// Puts the rows in <paramref name="keys"/>'s order: a row whose key stays is kept (the same object), a new key gets a
    /// new row. Returns the rows that left.
    /// </summary>
    /// <returns>The rows that left, or null for none.</returns>
    public List<ReactorRow>? Apply((int Index, string Key)[] keys)
    {
        int oldCount = _rows.Count, newCount = keys.Length;
        int prefix = 0;
        while (prefix < oldCount && prefix < newCount && string.Equals(_rows[prefix].Key, keys[prefix].Key, StringComparison.Ordinal))
            prefix++;
        int suffix = 0;
        while (suffix < oldCount - prefix && suffix < newCount - prefix
            && string.Equals(_rows[oldCount - 1 - suffix].Key, keys[newCount - 1 - suffix].Key, StringComparison.Ordinal))
            suffix++;
        if (prefix == oldCount && prefix == newCount) return null;

        // The rows of the changed middle, in their new order: kept by key, else new.
        var remaining = new Dictionary<string, ReactorRow>(oldCount - prefix - suffix, StringComparer.Ordinal);
        for (int i = prefix; i < oldCount - suffix; i++) remaining[_rows[i].Key] = _rows[i];
        var middle = new ReactorRow[newCount - prefix - suffix];
        for (int i = 0; i < middle.Length; i++)
        {
            var key = keys[prefix + i].Key;
            middle[i] = remaining.Remove(key, out var kept) ? kept : new ReactorRow { Key = key };
        }
        List<ReactorRow>? gone = remaining.Count > 0 ? [.. remaining.Values] : null;

        var edits = PlanEdits(prefix, suffix, middle, remaining);
        if (edits is null)
        {
            // Too many to raise one at a time: the new order, and one Reset.
            var next = new List<ReactorRow>(newCount);
            for (int i = 0; i < prefix; i++) next.Add(_rows[i]);
            next.AddRange(middle);
            for (int i = oldCount - suffix; i < oldCount; i++) next.Add(_rows[i]);
            _rows = next;
            Reindex(0, newCount);
            RebuildKeys();
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
        else
        {
            foreach (var edit in edits) Raise(edit);
        }
        Reconciler.CountPerfChanges(edits is null ? 1u : (uint)edits.Count);
        return gone;
    }

    private readonly record struct Edit(NotifyCollectionChangedAction Action, int From, int To, ReactorRow Row);

    // The edits that turn the rows into prefix + middle + suffix, one at a time, on a copy of the old middle (the prefix and
    // suffix don't change): the removals (from the end), then each middle place in order, an insertion or a move into it.
    // Null when there are more than EditLimit.
    private List<Edit>? PlanEdits(int prefix, int suffix, ReactorRow[] middle, Dictionary<string, ReactorRow> gone)
    {
        var plan = new List<Edit>();
        var rows = _rows.GetRange(prefix, _rows.Count - prefix - suffix);
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            if (!gone.TryGetValue(rows[i].Key, out var row) || !ReferenceEquals(row, rows[i])) continue;
            if (plan.Count == EditLimit) return null;
            plan.Add(new Edit(NotifyCollectionChangedAction.Remove, prefix + i, prefix + i, row));
            rows.RemoveAt(i);
        }
        for (int place = 0; place < middle.Length; place++)
        {
            var row = middle[place];
            if (place < rows.Count && ReferenceEquals(rows[place], row)) continue;
            if (plan.Count == EditLimit) return null;
            int current = IndexOf(rows, row, place + 1);
            if (current < 0)
            {
                plan.Add(new Edit(NotifyCollectionChangedAction.Add, prefix + place, prefix + place, row));
                rows.Insert(place, row);
            }
            else
            {
                plan.Add(new Edit(NotifyCollectionChangedAction.Move, prefix + current, prefix + place, row));
                rows.RemoveAt(current);
                rows.Insert(place, row);
            }
        }
        return plan;
    }

    // From both ends at once: a row moved from the far end is found at once.
    private static int IndexOf(List<ReactorRow> rows, ReactorRow row, int start)
    {
        for (int lo = start, hi = rows.Count - 1; lo <= hi; lo++, hi--)
        {
            if (ReferenceEquals(rows[lo], row)) return lo;
            if (ReferenceEquals(rows[hi], row)) return hi;
        }
        return -1;
    }

    private void Raise(Edit edit)
    {
        switch (edit.Action)
        {
            case NotifyCollectionChangedAction.Remove:
                _rows.RemoveAt(edit.From);
                _byKey.Remove(edit.Row.Key);
                Reindex(edit.From, _rows.Count);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, edit.Row, edit.From));
                break;
            case NotifyCollectionChangedAction.Add:
                _rows.Insert(edit.To, edit.Row);
                _byKey[edit.Row.Key] = edit.Row;
                Reindex(edit.To, _rows.Count);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, edit.Row, edit.To));
                break;
            case NotifyCollectionChangedAction.Move:
                _rows.RemoveAt(edit.From);
                _rows.Insert(edit.To, edit.Row);
                Reindex(Math.Min(edit.From, edit.To), Math.Max(edit.From, edit.To) + 1);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, edit.Row, edit.To, edit.From));
                break;
        }
    }

    // Each row's index is its place, as the row is built from it; kept up to date before each change is raised, because
    // Avalonia can prepare a container while it handles one.
    private void Reindex(int from, int to)
    {
        for (int i = from; i < to; i++) _rows[i].Index = i;
    }

    private void Add(ReactorRow row)
    {
        _rows.Add(row);
        _byKey.TryAdd(row.Key, row);
    }

    private void RebuildKeys()
    {
        _byKey.Clear();
        foreach (var row in _rows) _byKey.TryAdd(row.Key, row);
    }

    public IEnumerator<ReactorRow> GetEnumerator() => _rows.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _rows.GetEnumerator();

    // The read-only IList Avalonia's ItemsSourceView reads.
    object? IList.this[int index]
    {
        get => _rows[index];
        set => throw new NotSupportedException();
    }

    bool IList.IsFixedSize => false;

    bool IList.IsReadOnly => true;

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    int IList.Add(object? value) => throw new NotSupportedException();

    void IList.Clear() => throw new NotSupportedException();

    bool IList.Contains(object? value) => value is ReactorRow row && TryGetRow(row.Key, out var found) && ReferenceEquals(found, row);

    int IList.IndexOf(object? value) =>
        value is ReactorRow row && TryGetRow(row.Key, out var found) && ReferenceEquals(found, row) ? row.Index : -1;

    void IList.Insert(int index, object? value) => throw new NotSupportedException();

    void IList.Remove(object? value) => throw new NotSupportedException();

    void IList.RemoveAt(int index) => throw new NotSupportedException();

    void ICollection.CopyTo(Array array, int index) => ((ICollection)_rows).CopyTo(array, index);
}
