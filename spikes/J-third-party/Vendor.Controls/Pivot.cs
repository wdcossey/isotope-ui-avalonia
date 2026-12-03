using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Vendor.Controls;

/// <summary>
/// A pivot: pages, each a <see cref="PivotItem"/> with a header, one always selected. Its template shows the headers in a
/// row and the selected page's content below them, as Avalonia's <c>TabControl</c> does (<see cref="SelectedContent"/>).
/// </summary>
public class Pivot : SelectingItemsControl
{
    public static readonly StyledProperty<object?> SelectedContentProperty =
        AvaloniaProperty.Register<Pivot, object?>(nameof(SelectedContent));

    private static readonly FuncTemplate<Panel?> HeaderRow = new(() => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 });

    static Pivot()
    {
        SelectionModeProperty.OverrideDefaultValue<Pivot>(SelectionMode.Single | SelectionMode.AlwaysSelected);
        ItemsPanelProperty.OverrideDefaultValue<Pivot>(HeaderRow);
        TemplateProperty.OverrideDefaultValue<Pivot>(new FuncControlTemplate<Pivot>((pivot, scope) =>
        {
            var headers = new ItemsPresenter { Name = "PART_ItemsPresenter" }.RegisterInNameScope(scope);
            var page = new ContentPresenter { Name = "PART_SelectedContentHost" }.RegisterInNameScope(scope);
            page[!ContentPresenter.ContentProperty] = pivot[!SelectedContentProperty];
            var root = new DockPanel { Children = { headers, page } };
            DockPanel.SetDock(headers, Dock.Top);
            return root;
        }));
    }

    /// <summary>The selected page's content, which the template shows.</summary>
    public object? SelectedContent { get => GetValue(SelectedContentProperty); set => SetValue(SelectedContentProperty, value); }

    // The items are PivotItems: the pivot makes none of its own.
    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
    {
        recycleKey = null;
        return item is not PivotItem;
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new PivotItem();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // The selected page's content, as the selection or the pages change.
        if (change.Property == SelectedIndexProperty || change.Property == ItemCountProperty)
            SelectedContent = (SelectedItem as ContentControl)?.Content;
    }
}

/// <summary>A pivot's page: its <see cref="HeaderedContentControl.Header"/> shows in the pivot's header row.</summary>
public class PivotItem : HeaderedContentControl
{
    static PivotItem()
    {
        TemplateProperty.OverrideDefaultValue<PivotItem>(new FuncControlTemplate<PivotItem>((item, _) =>
        {
            var header = new ContentPresenter { Name = "PART_HeaderPresenter" };
            header[!ContentPresenter.ContentProperty] = item[!HeaderProperty];
            return header;
        }));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectingItemsControl.IsSelectedProperty)
            FontWeight = change.GetNewValue<bool>() ? FontWeight.SemiBold : FontWeight.Normal;
        // A selected page whose content is replaced shows the new one.
        else if (change.Property == ContentProperty && Parent is Pivot pivot && ReferenceEquals(pivot.SelectedItem, this))
            pivot.SelectedContent = Content;
    }
}
