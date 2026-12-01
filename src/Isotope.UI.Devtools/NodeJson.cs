using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Isotope.UI.Diagnostics;

namespace Isotope.UI.Devtools;

/// <summary>
/// The text a control shows, as the tree reports it and <c>[name='…']</c> and <c>waitFor</c> match it. A headered control
/// (<see cref="TabItem"/>, <see cref="Expander"/>, <see cref="TreeViewItem"/>, and since #175 <see cref="MenuItem"/>) shows
/// its header when that is a string, as a button shows its content, so the item has the text rather than only the presenter
/// inside it; a headered content control with no string header shows its string content.
/// </summary>
internal static class NodeText
{
    public static string? Of(Visual visual) => visual switch
    {
        TextBlock t => t.Text ?? t.Inlines?.Text,
        TextBox t => t.Text,
        HeaderedContentControl h => h.Header as string ?? h.Content as string,
        HeaderedItemsControl h => h.Header as string,
        // MenuItem's base, which isn't a HeaderedItemsControl (Avalonia's IHeadered, which both implement, is internal).
        HeaderedSelectingItemsControl h => h.Header as string,
        ContentControl c => c.Content as string,
        ContentPresenter p => p.Content as string,
        _ => null,
    };
}

/// <summary>The factory call that built a control's element (#155), when the source map stamped it.</summary>
internal static class NodeSource
{
    /// <summary>
    /// The call site of the element the reconciler mounted <paramref name="visual"/> for, or <c>null</c>: a control it
    /// didn't mount (a template part, window chrome), an element built with <c>new</c> or outside a factory call, or one
    /// built while the flag was off or in a build without the source-map generator (Release, by default).
    /// </summary>
    public static global::Isotope.UI.Core.SourceLocation? Of(Visual visual) => visual is Control control ? IsotopeSourceMap.GetSource(control) : null;
}

/// <summary>
/// A tree node as JSON, after upstream's node schema (<c>reactor-tree/1</c>), with Avalonia's members. The summary view:
/// id, type, name, automation id and name, post-layout bounds in the window's coordinates, text, visibility, parent and
/// children, the component that rendered it, and the source file and line of the factory call that built it (#155; spec
/// 024's <c>reactor</c> block, as <c>source</c>). The full view adds what a layout bug needs. Empty fields are left out.
/// </summary>
internal static class NodeJson
{
    public const string Schema = "isotope-tree/1";

    public static JsonObject Summary(WalkedNode node, TopLevel window)
    {
        var v = node.Visual;
        var o = new JsonObject { ["id"] = node.Id, ["type"] = v.GetType().Name };
        Put(o, "name", (v as StyledElement)?.Name);
        Put(o, "automationId", AutomationProperties.GetAutomationId(v));
        Put(o, "automationName", AutomationProperties.GetName(v));
        o["bounds"] = Bounds(v, window);
        Put(o, "text", NodeText.Of(v));
        o["isVisible"] = IsVisible(v);
        Put(o, "component", node.Scope.Name);
        if (node.IsComponent) o["componentKind"] = node.Scope.Kind.ToString().ToLowerInvariant();
        // The path as the app's build recorded it (absolute in a local build): an agent opens it as it is.
        if (NodeSource.Of(v) is { } site) o["source"] = new JsonObject { ["file"] = site.FilePath, ["line"] = site.LineNumber };
        Put(o, "parentId", node.Parent?.Id);
        if (node.Children.Count > 0) o["childIds"] = new JsonArray([.. node.Children.Select(c => (JsonNode?)JsonValue.Create(c.Id))]);
        return o;
    }

    public static JsonObject Full(WalkedNode node, TopLevel window)
    {
        var o = Summary(node, window);
        var v = node.Visual;
        o["typeFullName"] = v.GetType().FullName;
        if (v is StyledElement se && se.Classes.Count > 0)
            o["classes"] = new JsonArray([.. se.Classes.Select(c => (JsonNode?)JsonValue.Create(c))]);
        if (v is InputElement ie)
        {
            o["isEnabled"] = ie.IsEffectivelyEnabled;
            o["isFocused"] = ie.IsFocused;
            o["isKeyboardFocusable"] = ie.Focusable && ie.IsEffectivelyEnabled && ie.IsEffectivelyVisible;
        }
        if (v is Layoutable l)
        {
            o["desiredSize"] = Size(l.DesiredSize);
            o["actualSize"] = Size(l.Bounds.Size);
            o["layout"] = Layout(l);
        }
        Put(o, "context", Context(v));
        Put(o, "visual", VisualInfo(v));
        Put(o, "state", State(v));
        return o;
    }

    public static bool IsVisible(Visual v) => v.IsEffectivelyVisible && v.Bounds.Width > 0 && v.Bounds.Height > 0;

    /// <summary>The visual's rectangle in <paramref name="window"/>'s coordinates, after layout.</summary>
    public static Rect WindowRect(Visual v, TopLevel window)
    {
        var origin = ReferenceEquals(v, window) ? new Point() : v.TranslatePoint(new Point(), window) ?? new Point();
        return new Rect(origin, v.Bounds.Size);
    }

    public static JsonObject Bounds(Visual v, TopLevel window) => Rect(WindowRect(v, window));

    public static JsonObject Rect(Rect r) => new()
    {
        ["x"] = Round(r.X), ["y"] = Round(r.Y), ["width"] = Round(r.Width), ["height"] = Round(r.Height),
    };

    private static JsonObject Size(Size s) => new() { ["width"] = Round(s.Width), ["height"] = Round(s.Height) };

    private static JsonArray Thickness(Thickness t) => [Round(t.Left), Round(t.Top), Round(t.Right), Round(t.Bottom)];

    public static double Round(double d) => double.IsFinite(d) ? Math.Round(d, 2) : 0;

    private static JsonObject Layout(Layoutable l)
    {
        var o = new JsonObject
        {
            ["margin"] = Thickness(l.Margin),
            ["horizontalAlignment"] = l.HorizontalAlignment.ToString(),
            ["verticalAlignment"] = l.VerticalAlignment.ToString(),
        };
        switch (l)
        {
            case TemplatedControl tc:
                o["padding"] = Thickness(tc.Padding);
                break;
            case Decorator d:
                o["padding"] = Thickness(d.Padding);
                break;
            case ContentPresenter cp:
                o["padding"] = Thickness(cp.Padding);
                o["horizontalContentAlignment"] = cp.HorizontalContentAlignment.ToString();
                o["verticalContentAlignment"] = cp.VerticalContentAlignment.ToString();
                break;
        }
        if (l is ContentControl cc)
        {
            o["horizontalContentAlignment"] = cc.HorizontalContentAlignment.ToString();
            o["verticalContentAlignment"] = cc.VerticalContentAlignment.ToString();
        }
        if (!double.IsNaN(l.Width)) o["width"] = Round(l.Width);
        if (!double.IsNaN(l.Height)) o["height"] = Round(l.Height);
        return o;
    }

    // What the parent's layout makes of this control: the stack's orientation, the grid cell, the dock side, the canvas position.
    private static JsonObject? Context(Visual v)
    {
        var parent = v.GetVisualParent();
        if (parent is null) return null;
        var o = new JsonObject { ["parentType"] = parent.GetType().Name };
        if (v is Control c)
        {
            switch (parent)
            {
                case StackPanel sp:
                    o["stackOrientation"] = sp.Orientation.ToString();
                    break;
                case Grid:
                    o["gridRow"] = Grid.GetRow(c);
                    o["gridColumn"] = Grid.GetColumn(c);
                    if (Grid.GetRowSpan(c) != 1) o["gridRowSpan"] = Grid.GetRowSpan(c);
                    if (Grid.GetColumnSpan(c) != 1) o["gridColumnSpan"] = Grid.GetColumnSpan(c);
                    break;
                case DockPanel:
                    o["dock"] = DockPanel.GetDock(c).ToString();
                    break;
                case Canvas:
                    if (!double.IsNaN(Canvas.GetLeft(c))) o["canvasLeft"] = Round(Canvas.GetLeft(c));
                    if (!double.IsNaN(Canvas.GetTop(c))) o["canvasTop"] = Round(Canvas.GetTop(c));
                    break;
            }
        }
        return o;
    }

    // Opacity, z-index and a transform, when they aren't the defaults.
    private static JsonObject? VisualInfo(Visual v)
    {
        var o = new JsonObject();
        if (v.Opacity != 1) o["opacity"] = Round(v.Opacity);
        if (v.ZIndex != 0) o["zIndex"] = v.ZIndex;
        if (v.ClipToBounds) o["clipToBounds"] = true;
        if (v.RenderTransform is { } t && !t.Value.IsIdentity)
        {
            var m = t.Value;
            o["renderTransform"] = new JsonArray(Round(m.M11), Round(m.M12), Round(m.M21), Round(m.M22), Round(m.M31), Round(m.M32));
        }
        return o.Count == 0 ? null : o;
    }

    // The control's own state, where it has one an agent checks: checked, selected, expanded, open, a value.
    private static JsonObject? State(Visual v)
    {
        var o = new JsonObject();
        if (v is ToggleButton tb) o["isChecked"] = tb.IsChecked is { } b ? b : null;
        if (v is ISelectable s) o["isSelected"] = s.IsSelected;
        if (v is Expander e) o["isExpanded"] = e.IsExpanded;
        if (v is TreeViewItem tvi) o["isExpanded"] = tvi.IsExpanded;
        if (v is ComboBox cb) o["isDropDownOpen"] = cb.IsDropDownOpen;
        if (v is MenuItem mi) o["isSubMenuOpen"] = mi.IsSubMenuOpen;
        if (v is SelectingItemsControl sic) o["selectedIndex"] = sic.SelectedIndex;
        if (v is RangeBase rb)
        {
            o["value"] = Round(rb.Value);
            o["minimum"] = Round(rb.Minimum);
            o["maximum"] = Round(rb.Maximum);
        }
        if (v is ScrollViewer sv)
        {
            o["offset"] = new JsonObject { ["x"] = Round(sv.Offset.X), ["y"] = Round(sv.Offset.Y) };
            o["extent"] = Size(sv.Extent);
            o["viewport"] = Size(sv.Viewport);
        }
        return o.Count == 0 ? null : o;
    }

    private static void Put(JsonObject o, string key, string? value)
    {
        if (!string.IsNullOrEmpty(value)) o[key] = value;
    }

    private static void Put(JsonObject o, string key, JsonNode? value)
    {
        if (value is not null) o[key] = value;
    }
}
