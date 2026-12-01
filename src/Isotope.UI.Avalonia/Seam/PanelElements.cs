using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

// The panels of #227: Canvas and RelativePanel, as upstream's CanvasElement and RelativePanelElement
// (src/Reactor/Core/Element.cs, with their children strategies in CanvasDescriptor.cs and PanelAttachedHooks.cs), and
// Avalonia's UniformGrid, which upstream builds as a Grid (Dsl.cs's UniformGrid). As Grid's, each panel's descriptor is
// generated, and every child's attached data is written after each reconcile of the panel's children: a child with none
// gets Avalonia's defaults back, so a control the reconciler reuses never keeps a stale position or reference.

namespace Isotope.UI.Core
{
    /// <summary>
    /// Children at fixed positions, as an Avalonia <see cref="Avalonia.Controls.Canvas"/>: place each with
    /// <c>.Canvas(left, top)</c>, or centre it on a point with <c>.CenterAt(x, y)</c>. A child with no position sits at the
    /// top left. Mirrors upstream's <c>CanvasElement</c>; its <c>Width</c>, <c>Height</c> and <c>Background</c> are the
    /// <c>.Width(...)</c>, <c>.Height(...)</c> and <c>.Background(...)</c> modifiers here, as on every other panel.
    /// </summary>
    [GenerateIsotopeDescriptor(typeof(Canvas))]
    [WrapPanelChildren(PerChild = "ApplyCanvasAttached")]
    public partial record CanvasElement(Element[] Children) : Element
    {
        private readonly Element[] _children = Reconciler.Flatten(Children);

        /// <summary>The children, with any <see cref="GroupElement"/> flattened into them.</summary>
        public Element[] Children
        {
            get => _children;
            init => _children = Reconciler.Flatten(value);
        }

        internal Action<Canvas>[] Setters { get; init; } = [];

        // A child's anchor (its fraction of its own size taken off its position), kept with the control, and whether
        // the control's size is watched for it. Upstream's CanvasChildrenStrategy keeps the same.
        private sealed class AnchorState
        {
            public CanvasAttached? Current;
            public bool Watched;
        }

        private static readonly ConditionalWeakTable<Control, AnchorState> Anchors = new();

        // As upstream's: a child with no position has Canvas.Left and Top cleared (Avalonia's default, NaN, is the top
        // left), and its anchor forgotten. An anchored child is placed again whenever its size changes, since its offset
        // is a fraction of that size, which the first layout only learns.
        private static void ApplyCanvasAttached(Canvas canvas, UIElement ui, Element child)
        {
            var ca = child.GetAttached<CanvasAttached>();
            if (ca is null)
            {
                ui.ClearValue(Canvas.LeftProperty);
                ui.ClearValue(Canvas.TopProperty);
                if (Anchors.TryGetValue(ui, out var stale)) stale.Current = null;
                return;
            }
            if (ca.AnchorX == 0 && ca.AnchorY == 0)
            {
                if (Anchors.TryGetValue(ui, out var existing)) existing.Current = null;
                Place(ui, ca);
                return;
            }
            var state = Anchors.GetValue(ui, static _ => new AnchorState());
            state.Current = ca;
            Place(ui, ca);
            if (state.Watched) return;
            state.Watched = true;
            ui.SizeChanged += static (sender, _) =>
            {
                if (sender is Control c && Anchors.TryGetValue(c, out var s) && s.Current is { } current) Place(c, current);
            };
        }

        private static void Place(Control c, CanvasAttached ca)
        {
            var left = ca.Left - ca.AnchorX * c.Bounds.Width;
            var top = ca.Top - ca.AnchorY * c.Bounds.Height;
            if (!c.IsSet(Canvas.LeftProperty) || Canvas.GetLeft(c) != left) Canvas.SetLeft(c, left);
            if (!c.IsSet(Canvas.TopProperty) || Canvas.GetTop(c) != top) Canvas.SetTop(c, top);
        }
    }

    /// <summary>
    /// Children in equal cells, as an Avalonia <see cref="Avalonia.Controls.Primitives.UniformGrid"/>: <see cref="Rows"/>
    /// and <see cref="Columns"/> fix the counts (0, the default, chooses them from the number of children), and the cells
    /// fill row by row. Upstream has no such element: its <c>UniformGrid(orientation, items)</c> builds a one-row or
    /// one-column Grid, which here is a uniform grid with one row or one column.
    /// </summary>
    [GenerateIsotopeDescriptor(typeof(UniformGrid))]
    public partial record UniformGridElement(Element[] Children) : Element
    {
        private readonly Element[] _children = Reconciler.Flatten(Children);

        /// <summary>The children, with any <see cref="GroupElement"/> flattened into them.</summary>
        public Element[] Children
        {
            get => _children;
            init => _children = Reconciler.Flatten(value);
        }

        /// <summary>The number of rows; 0 (the default) chooses it from the children and <see cref="Columns"/>.</summary>
        public int Rows { get; init; }

        /// <summary>The number of columns; 0 (the default) chooses it from the children and <see cref="Rows"/>.</summary>
        public int Columns { get; init; }

        /// <summary>The number of empty cells before the first child, in the first row.</summary>
        public int FirstColumn { get; init; }

        /// <summary>Space between rows, in DIPs.</summary>
        public double RowSpacing { get; init; }

        /// <summary>Space between columns, in DIPs.</summary>
        public double ColumnSpacing { get; init; }

        internal Action<UniformGrid>[] Setters { get; init; } = [];
    }

    /// <summary>
    /// Children placed relative to the panel and to each other, as an Avalonia <see cref="Avalonia.Controls.RelativePanel"/>:
    /// name a child and place it with <c>.RelativePanel(name, rightOf: "other", alignTopWithPanel: true)</c>. Mirrors
    /// upstream's <c>RelativePanelElement</c>.
    /// </summary>
    [GenerateIsotopeDescriptor(typeof(RelativePanel))]
    [WrapPanelChildren(AfterAll = "ApplyRelativePanelAttached")]
    public partial record RelativePanelElement(Element[] Children) : Element
    {
        private readonly Element[] _children = Reconciler.Flatten(Children);

        /// <summary>The children, with any <see cref="GroupElement"/> flattened into them.</summary>
        public Element[] Children
        {
            get => _children;
            init => _children = Reconciler.Flatten(value);
        }

        internal Action<RelativePanel>[] Setters { get; init; } = [];

        // The attached properties that name a sibling. Avalonia's take the sibling's control itself (a name is resolved
        // by XAML's compiler only), so the names are resolved here, among this render's children. In a class of their
        // own, so making a record (which may be off the UI thread) doesn't register RelativePanel's properties: they are
        // read first by the reconcile, on the UI thread (OffThreadElementTests).
        private static class PlacementProperties
        {
            public static readonly AttachedProperty<object>[] Siblings =
            [
                RelativePanel.RightOfProperty, RelativePanel.BelowProperty, RelativePanel.LeftOfProperty, RelativePanel.AboveProperty,
                RelativePanel.AlignLeftWithProperty, RelativePanel.AlignRightWithProperty, RelativePanel.AlignTopWithProperty,
                RelativePanel.AlignBottomWithProperty, RelativePanel.AlignHorizontalCenterWithProperty,
                RelativePanel.AlignVerticalCenterWithProperty,
            ];

            public static readonly AttachedProperty<bool>[] PanelAlignments =
            [
                RelativePanel.AlignLeftWithPanelProperty, RelativePanel.AlignRightWithPanelProperty, RelativePanel.AlignTopWithPanelProperty,
                RelativePanel.AlignBottomWithPanelProperty, RelativePanel.AlignHorizontalCenterWithPanelProperty,
                RelativePanel.AlignVerticalCenterWithPanelProperty,
            ];
        }

        // Two passes, as upstream's: map each child's name to its control, then write every child's properties. Unlike
        // upstream's, which clears them all and sets them again, each is written only when it changes (a write measures
        // the panel again), and the control's Name is left alone: Avalonia's can't change once the control is styled, and
        // nothing here looks the name up. A name no child of this render has is no reference (as upstream's), so no child
        // keeps a reference to a control that left the panel, which Avalonia's measure would throw for. (A control kept
        // in the panel to play an exit transition isn't among the pairs; Isotope has no exit transitions yet.)
        private static void ApplyRelativePanelAttached(RelativePanel panel, IReadOnlyList<(UIElement Mounted, Element ChildElement)> pairs)
        {
            var byName = new Dictionary<string, UIElement>(pairs.Count, StringComparer.Ordinal);
            foreach (var (mounted, child) in pairs)
                if (child.GetAttached<RelativePanelAttached>() is { } named) byName[named.Name] = mounted;

            foreach (var (mounted, child) in pairs)
            {
                var rpa = child.GetAttached<RelativePanelAttached>();
                var siblings = PlacementProperties.Siblings;
                for (var i = 0; i < siblings.Length; i++)
                    Write(mounted, siblings[i], rpa is null ? null : Sibling(byName, SiblingName(rpa, i)));
                var alignments = PlacementProperties.PanelAlignments;
                for (var i = 0; i < alignments.Length; i++)
                {
                    if (rpa is not null && PanelAlignment(rpa, i)) Write(mounted, alignments[i], true);
                    else if (mounted.IsSet(alignments[i])) mounted.ClearValue(alignments[i]);
                }
            }
        }

        private static UIElement? Sibling(Dictionary<string, UIElement> byName, string? name)
            => name is not null && byName.TryGetValue(name, out var control) ? control : null;

        private static string? SiblingName(RelativePanelAttached rpa, int index) => index switch
        {
            0 => rpa.RightOf,
            1 => rpa.Below,
            2 => rpa.LeftOf,
            3 => rpa.Above,
            4 => rpa.AlignLeftWith,
            5 => rpa.AlignRightWith,
            6 => rpa.AlignTopWith,
            7 => rpa.AlignBottomWith,
            8 => rpa.AlignHorizontalCenterWith,
            _ => rpa.AlignVerticalCenterWith,
        };

        private static bool PanelAlignment(RelativePanelAttached rpa, int index) => index switch
        {
            0 => rpa.AlignLeftWithPanel,
            1 => rpa.AlignRightWithPanel,
            2 => rpa.AlignTopWithPanel,
            3 => rpa.AlignBottomWithPanel,
            4 => rpa.AlignHorizontalCenterWithPanel,
            _ => rpa.AlignVerticalCenterWithPanel,
        };

        private static void Write<T>(UIElement control, AttachedProperty<T> property, T? value)
        {
            if (value is null)
            {
                if (control.IsSet(property)) control.ClearValue(property);
            }
            else if (!control.IsSet(property) || !Equals(control.GetValue(property), value))
                control.SetValue(property, value);
        }
    }

    /// <summary>
    /// A canvas child's position (upstream's <c>CanvasAttached</c>), set with <see cref="CanvasExtensions.Canvas{T}(T, double, double)"/>:
    /// <see cref="Left"/> and <see cref="Top"/> in DIPs, less <see cref="AnchorX"/> and <see cref="AnchorY"/>, fractions of
    /// the child's own width and height (0.5 and 0.5 centre it on the point).
    /// </summary>
    public record CanvasAttached(double Left = 0, double Top = 0)
    {
        /// <summary>The fraction of the child's width taken off <see cref="Left"/>: 0 (the default) is its left edge.</summary>
        public double AnchorX { get; init; }

        /// <summary>The fraction of the child's height taken off <see cref="Top"/>: 0 (the default) is its top edge.</summary>
        public double AnchorY { get; init; }
    }

    /// <summary>
    /// A relative panel child's name and placement (upstream's <c>RelativePanelAttached</c>), set with
    /// <see cref="RelativePanelExtensions.RelativePanel{T}"/>. The sibling members name another child of the same panel by
    /// its <see cref="Name"/>; the <c>…WithPanel</c> ones align the child with the panel's edges or centre.
    /// </summary>
    public record RelativePanelAttached(string Name)
    {
        public string? RightOf { get; init; }
        public string? Below { get; init; }
        public string? LeftOf { get; init; }
        public string? Above { get; init; }
        public string? AlignLeftWith { get; init; }
        public string? AlignRightWith { get; init; }
        public string? AlignTopWith { get; init; }
        public string? AlignBottomWith { get; init; }
        public string? AlignHorizontalCenterWith { get; init; }
        public string? AlignVerticalCenterWith { get; init; }
        public bool AlignLeftWithPanel { get; init; }
        public bool AlignRightWithPanel { get; init; }
        public bool AlignTopWithPanel { get; init; }
        public bool AlignBottomWithPanel { get; init; }
        public bool AlignHorizontalCenterWithPanel { get; init; }
        public bool AlignVerticalCenterWithPanel { get; init; }
    }
}

namespace Isotope.UI
{
    using Isotope.UI.Core;

    /// <summary>Sets an element's position in a <see cref="CanvasElement"/> parent (upstream's <c>CanvasExtensions</c>).</summary>
    public static class CanvasExtensions
    {
        /// <summary>This element at <paramref name="left"/>, <paramref name="top"/> (DIPs) in its canvas: Avalonia's <c>Canvas.Left</c> and <c>Canvas.Top</c>.</summary>
        public static T Canvas<T>(this T el, double left = 0, double top = 0) where T : Element =>
            (T)el.SetAttached(new CanvasAttached(left, top));

        /// <summary>
        /// This element at <paramref name="left"/>, <paramref name="top"/>, less <paramref name="anchorX"/> of its width and
        /// <paramref name="anchorY"/> of its height: 0, 0 puts its top left corner on the point, 0.5, 0.5 its centre, 1, 1
        /// its bottom right corner. The element is placed again whenever its size changes, so it needs no known size.
        /// </summary>
        public static T Canvas<T>(this T el, double left, double top, double anchorX, double anchorY) where T : Element =>
            (T)el.SetAttached(new CanvasAttached(left, top) { AnchorX = anchorX, AnchorY = anchorY });

        /// <summary>This element centred on <paramref name="x"/>, <paramref name="y"/> in its canvas: <c>.Canvas(x, y, 0.5, 0.5)</c>.</summary>
        public static T CenterAt<T>(this T el, double x, double y) where T : Element =>
            (T)el.SetAttached(new CanvasAttached(x, y) { AnchorX = 0.5, AnchorY = 0.5 });
    }

    /// <summary>Names and places an element in a <see cref="RelativePanelElement"/> parent (upstream's <c>RelativePanelExtensions</c>).</summary>
    public static class RelativePanelExtensions
    {
        /// <summary>
        /// This element named <paramref name="name"/> among its relative panel's children, and placed by Avalonia's
        /// <c>RelativePanel</c> attached properties: beside or aligned with the siblings named, or with the panel's edges
        /// and centre. A name no sibling has is ignored. A child placed relative to itself, or children placed relative
        /// to each other in a circle, make the panel's layout throw, as WinUI's does.
        /// </summary>
        public static T RelativePanel<T>(this T el,
            string name,
            string? rightOf = null,
            string? below = null,
            string? leftOf = null,
            string? above = null,
            string? alignLeftWith = null,
            string? alignRightWith = null,
            string? alignTopWith = null,
            string? alignBottomWith = null,
            string? alignHorizontalCenterWith = null,
            string? alignVerticalCenterWith = null,
            bool alignLeftWithPanel = false,
            bool alignRightWithPanel = false,
            bool alignTopWithPanel = false,
            bool alignBottomWithPanel = false,
            bool alignHorizontalCenterWithPanel = false,
            bool alignVerticalCenterWithPanel = false) where T : Element =>
            (T)el.SetAttached(new RelativePanelAttached(name)
            {
                RightOf = rightOf,
                Below = below,
                LeftOf = leftOf,
                Above = above,
                AlignLeftWith = alignLeftWith,
                AlignRightWith = alignRightWith,
                AlignTopWith = alignTopWith,
                AlignBottomWith = alignBottomWith,
                AlignHorizontalCenterWith = alignHorizontalCenterWith,
                AlignVerticalCenterWith = alignVerticalCenterWith,
                AlignLeftWithPanel = alignLeftWithPanel,
                AlignRightWithPanel = alignRightWithPanel,
                AlignTopWithPanel = alignTopWithPanel,
                AlignBottomWithPanel = alignBottomWithPanel,
                AlignHorizontalCenterWithPanel = alignHorizontalCenterWithPanel,
                AlignVerticalCenterWithPanel = alignVerticalCenterWithPanel,
            });
    }
}
