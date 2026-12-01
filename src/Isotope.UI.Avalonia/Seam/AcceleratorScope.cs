using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Isotope.UI.Core;

/// <summary>
/// A keyboard accelerator that fires only while its control is on screen (#196), as WinUI's do: a command's shortcut on
/// a button, a menu item's or a command bar button's. The shortcut is Avalonia's <c>HotKey</c>, but Avalonia registers
/// a hot key window-wide, through the logical tree: a button in a tab that isn't selected (in the tab's logical content,
/// out of the visual tree) or inside a hidden panel still takes the key, and the first registered wins. So the
/// shortcut asked for is kept here, and written as the control's <c>HotKey</c> only while the control is in a visual
/// tree and effectively visible: it is set again when the control comes back (a tab selected again, a panel shown).
/// Avalonia already skips a disabled control.
/// </summary>
internal static class AcceleratorScope
{
    private sealed class ScopeOwner;

    // The shortcut the element asked for, whether or not it is live.
    private static readonly AttachedProperty<KeyGesture?> GestureProperty =
        AvaloniaProperty.RegisterAttached<ScopeOwner, Control, KeyGesture?>("IsotopeAccelerator");

    private static readonly AttachedProperty<Watcher?> WatcherProperty =
        AvaloniaProperty.RegisterAttached<ScopeOwner, Control, Watcher?>("IsotopeAcceleratorWatcher");

    /// <summary>The shortcut a control carries (null: none), written as its HotKey while it is live.</summary>
    internal static void Set(Control control, KeyGesture? gesture)
    {
        if (gesture is null) control.ClearValue(GestureProperty);
        else control.SetValue(GestureProperty, gesture);
        var watcher = control.GetValue(WatcherProperty);
        if (watcher is null && gesture is not null)
        {
            watcher = new Watcher(control);
            control.SetValue(WatcherProperty, watcher);
        }
        watcher?.Update();
    }

    /// <summary>The shortcut a control carries, live or not.</summary>
    internal static KeyGesture? Get(Control control) => control.GetValue(GestureProperty);

    /// <summary>
    /// What must be on screen for a control's shortcut to fire: the control, or for an item of a menu bar the bar itself,
    /// since a submenu's items are out of the visual tree while it is closed and their shortcuts run them anyway. An item
    /// of a context menu or a flyout is its own anchor: its shortcut fires while it is open, as before.
    /// </summary>
    internal static Control Anchor(Control control) =>
        control is MenuItem && control.FindLogicalAncestorOfType<Menu>() is { } bar ? bar : control;

    /// <summary>Whether a control's shortcut may fire: its anchor in a visual tree, and it and every ancestor visible.</summary>
    internal static bool IsLive(Control control) => Anchor(control) is var anchor && TopLevel.GetTopLevel(anchor) is not null && anchor.IsEffectivelyVisible;

    /// <summary>
    /// Follows one control: its anchor's attachment to the visual tree, and the visibility of the anchor and each visual
    /// ancestor (Avalonia raises no change of effective visibility), followed again whenever the anchor is attached or the
    /// control moves in the logical tree (a menu item reaching its bar).
    /// </summary>
    private sealed class Watcher
    {
        private readonly Control _control;
        private readonly List<Visual> _watched = [];
        private Control? _anchor;

        public Watcher(Control control)
        {
            _control = control;
            control.AttachedToLogicalTree += (_, _) => Rebind();
            control.DetachedFromLogicalTree += (_, _) => Rebind();
            Rebind();
        }

        private void Rebind()
        {
            var anchor = Anchor(_control);
            if (!ReferenceEquals(anchor, _anchor))
            {
                if (_anchor is not null)
                {
                    _anchor.AttachedToVisualTree -= OnAnchorAttached;
                    _anchor.DetachedFromVisualTree -= OnAnchorDetached;
                }
                _anchor = anchor;
                anchor.AttachedToVisualTree += OnAnchorAttached;
                anchor.DetachedFromVisualTree += OnAnchorDetached;
            }
            Watch();
            Update();
        }

        private void OnAnchorAttached(object? sender, VisualTreeAttachmentEventArgs e) { Watch(); Update(); }

        private void OnAnchorDetached(object? sender, VisualTreeAttachmentEventArgs e) { Unwatch(); Update(); }

        // The anchor and its visual ancestors, while it is in a visual tree and the control has a shortcut.
        private void Watch()
        {
            Unwatch();
            if (_anchor is null || _control.GetValue(GestureProperty) is null || TopLevel.GetTopLevel(_anchor) is null) return;
            for (Visual? v = _anchor; v is not null; v = v.GetVisualParent())
            {
                v.PropertyChanged += OnPropertyChanged;
                _watched.Add(v);
            }
        }

        private void Unwatch()
        {
            foreach (var v in _watched) v.PropertyChanged -= OnPropertyChanged;
            _watched.Clear();
        }

        private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Visual.IsVisibleProperty) Update();
        }

        public void Update()
        {
            var wanted = _control.GetValue(GestureProperty);
            var live = wanted is not null && IsLive(_control);
            var current = HotKeyManager.GetHotKey(_control);
            if (live)
            {
                if (!Equals(current, wanted)) HotKeyManager.SetHotKey(_control, wanted!);
            }
            else if (current is not null) _control.ClearValue(HotKeyManager.HotKeyProperty);
            // Nothing to follow without a shortcut; a shortcut given again to an attached control follows it again.
            if (wanted is null) Unwatch();
            else if (_watched.Count == 0) Watch();
        }
    }
}
