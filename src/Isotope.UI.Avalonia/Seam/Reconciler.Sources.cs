using Avalonia;
using Avalonia.Controls;

namespace Isotope.UI.Core;

// One table of sources per control (#305). Each property the reconciler writes on a control from its element's members and
// modifiers is a row: its sources (the record's own member, a modifier, a button's command) give one effective value, the
// highest-ranked source's (Ranked), and the table keeps the value it wrote last. Outside the table: IsEnabled, which takes
// every source, any one disabling, and compares with the control's own value (ApplyEnabled); an inline, which isn't a
// control, diffs its element against the last one (Reconciler.Inlines.cs), with its decorations added up
// (InlineDecorations); and what a handler writes from the record's other members.
// The ranking, lowest to highest, is the control's default or its theme's, a theme token (a style binding,
// Reconciler.Theme.cs, so under every local value), the record's member, a modifier (#306, Ranked), then a setter (which
// runs last, #304, outside the table). An inline ranks its member and modifier the same way (ApplyInlineProperties).
//
// A row's value is written when it differs from the one the table wrote last, not when a source's value changed since the
// last render: one source going and another taking over is a change only if the effective value changes, and a value the
// table never wrote (a remount's second pass, an element tooltip that held the slot) is written. It is cleared when no
// source has one, and only if the table wrote it. Something else writing the property in between (a setter, an
// .OnMount action) isn't overwritten until the effective value changes, as before.
public sealed partial class Reconciler
{
    // The rank of a record's own member and a modifier of the same property: the modifier first (#306).
    private static T? Ranked<T>(T? member, T? modifier) where T : struct => modifier ?? member;

    private static T? RankedRef<T>(T? member, T? modifier) where T : class => modifier ?? member;

    /// <summary>What a row does with a value something else wrote on the control since the row last wrote.</summary>
    private enum OtherWriters
    {
        /// <summary>The row writes its next value over it, and clears it when no source has one.</summary>
        Overwrite,

        /// <summary>The row writes its next value over it, but doesn't clear it (the text tooltip).</summary>
        KeepOnClear,

        /// <summary>
        /// The row leaves it in place, as when clearing, and records its own value without writing it, so it writes its
        /// next change: the help text when the modifier goes and the command's description comes back.
        /// </summary>
        Keep,
    }

    /// <summary>The values a control's table wrote last (#305), one per property, in <see cref="ReactorState"/>.</summary>
    internal sealed class WrittenValues
    {
        private AvaloniaProperty?[] _properties = new AvaloniaProperty?[4];
        private object?[] _values = new object?[4];
        private int _count;

        // A handful of rows per control: a linear search beats a dictionary's hashing and allocates less.
        public int IndexOf(AvaloniaProperty property)
        {
            for (int i = 0; i < _count; i++)
                if (ReferenceEquals(_properties[i], property)) return i;
            return -1;
        }

        public object? ValueAt(int index) => _values[index];

        public void Set(int index, AvaloniaProperty property, object value)
        {
            if (index < 0)
            {
                if (_count == _properties.Length)
                {
                    Array.Resize(ref _properties, _count * 2);
                    Array.Resize(ref _values, _count * 2);
                }
                index = _count++;
                _properties[index] = property;
            }
            _values[index] = value;
        }

        public void RemoveAt(int index)
        {
            _count--;
            _properties[index] = _properties[_count];
            _values[index] = _values[_count];
            _properties[_count] = null;
            _values[_count] = null;
        }

        public int Count => _count;
    }

    /// <summary>
    /// A control's table for one pass of writes (#305): read once, and stored on the control at its first write.
    /// </summary>
    private ref struct SourceTable(UIElement control)
    {
        private WrittenValues? _written = control.GetValue(ReactorAttached.StateProperty)?.Written;

        private readonly int IndexOf(AvaloniaProperty property) => _written?.IndexOf(property) ?? -1;

        private void Store(int index, AvaloniaProperty property, object value)
            => (_written ??= GetOrCreateReactorState(control).Written ??= new WrittenValues()).Set(index, property, value);

        /// <summary>Writes the effective value of a value-type property, or clears the one the table wrote.</summary>
        public void Write<T>(AvaloniaProperty<T> property, T? value) where T : struct
        {
            int index = IndexOf(property);
            if (value is { } v)
            {
                if (index >= 0 && _written!.ValueAt(index) is T last && EqualityComparer<T>.Default.Equals(last, v)) return;
                control.SetValue(property, v);
                Store(index, property, v);
            }
            else if (index >= 0)
            {
                _written!.RemoveAt(index);
                control.ClearValue(property);
            }
        }

        /// <summary>Writes the effective value of a property of a nullable value type, or clears the one the table wrote.</summary>
        public void WriteNullable<T>(AvaloniaProperty<T?> property, T? value) where T : struct
        {
            int index = IndexOf(property);
            if (value is { } v)
            {
                if (index >= 0 && _written!.ValueAt(index) is T last && EqualityComparer<T>.Default.Equals(last, v)) return;
                control.SetValue(property, v);
                Store(index, property, v);
            }
            else if (index >= 0)
            {
                _written!.RemoveAt(index);
                control.ClearValue(property);
            }
        }

        /// <summary>
        /// Writes the effective value of a reference-type property, or clears the one the table wrote; what
        /// <paramref name="others"/> says of a value something else wrote since (a setter's, an action's).
        /// </summary>
        public void WriteRef<T>(AvaloniaProperty<T> property, T? value, OtherWriters others = OtherWriters.Overwrite)
            where T : class?
        {
            int index = IndexOf(property);
            if (value is not null)
            {
                if (index >= 0)
                {
                    var last = _written!.ValueAt(index);
                    if (Equals(last, value)) return;
                    if (others == OtherWriters.Keep && !Equals(control.GetValue(property), last))
                    {
                        Store(index, property, value);
                        return;
                    }
                }
                control.SetValue(property, value);
                Store(index, property, value);
            }
            else if (index >= 0)
            {
                var last = _written!.ValueAt(index);
                _written.RemoveAt(index);
                if (others == OtherWriters.Overwrite || Equals(control.GetValue(property), last)) control.ClearValue(property);
            }
        }

        /// <summary>
        /// Forgets the value the table wrote for <paramref name="property"/>, when another of Isotope's writers takes the
        /// property over (an element tooltip takes the text tooltip's slot): the table writes it afresh when it is back.
        /// </summary>
        public void Forget(AvaloniaProperty property)
        {
            int index = IndexOf(property);
            if (index >= 0) _written!.RemoveAt(index);
        }
    }
}
