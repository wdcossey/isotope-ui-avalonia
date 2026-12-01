using Avalonia.Layout;
using Isotope.UI.Core;

namespace Isotope.UI;

// The panel factories of #227, as part of our own version (tier 3) of upstream's src/Reactor/Elements/Dsl.cs: Canvas and
// RelativePanel as upstream's, and UniformGrid as Avalonia's control, with upstream's one-row or one-column form too.

public static partial class Factories
{
    /// <summary>
    /// Children at fixed positions, as an Avalonia <see cref="Avalonia.Controls.Canvas"/>: place each with
    /// <c>.Canvas(left, top)</c> or <c>.CenterAt(x, y)</c>. A canvas sizes to nothing of its own, so give it a size.
    /// </summary>
    public static CanvasElement Canvas(params Element?[] children) => new(FilterChildren(children));

    /// <summary>
    /// Children in equal cells, as an Avalonia <see cref="Avalonia.Controls.Primitives.UniformGrid"/>, filled row by row;
    /// set the counts with <c>with { Rows = 2, Columns = 3 }</c> (0, the default, chooses them from the children).
    /// </summary>
    public static UniformGridElement UniformGrid(params Element?[] children) => new(FilterChildren(children));

    /// <summary>
    /// Children in equal cells along one line, as Reactor's <c>UniformGrid(orientation, items)</c>: one row of them,
    /// left to right, for <see cref="Orientation.Horizontal"/>, or one column, top to bottom, for
    /// <see cref="Orientation.Vertical"/>. Reactor builds a Grid of equal star tracks; this is Avalonia's uniform grid
    /// with one row or one column, which divides the space the same way, but for a hidden child, which gets no cell
    /// (Reactor's Grid kept its track).
    /// </summary>
    public static UniformGridElement UniformGrid(Orientation orientation, params Element?[] children)
        => orientation == Orientation.Horizontal
            ? new(FilterChildren(children)) { Rows = 1 }
            : new(FilterChildren(children)) { Columns = 1 };

    /// <summary>
    /// Children placed relative to the panel and to each other, as an Avalonia <see cref="Avalonia.Controls.RelativePanel"/>:
    /// name and place each with <c>.RelativePanel(name, rightOf: "other", alignTopWithPanel: true)</c>.
    /// </summary>
    public static RelativePanelElement RelativePanel(params Element?[] children) => new(FilterChildren(children));
}
