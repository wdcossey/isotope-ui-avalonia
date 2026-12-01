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
    /// of a context menu or a flyout is its own anchor (the nearest menu around it isn't a bar): its shortcut fires while
    /// it is open, as before.
    /// </summary>
    internal static Control Anchor(Control control)
    {
        if (control is not MenuItem) return control;
        for (var e = control.GetLogicalParent(); e is not null; e = e.GetLogicalParent())
            if (e is MenuBase menu) return menu is Menu bar ? bar : control;
        return control;
    }

    /// <summary>Whether a control's shortcut may fire: its anchor in a visual tree, and it and every ancestor visible.</summary>
    internal static bool IsLive(Control control) => Anchor(control) is var anchor && TopLevel.GetTopLevel(anchor) is not null && anchor.IsEffectivelyVisible;

    // The watchers following each visual (an anchor or one of its visual ancestors), for one class handler of IsVisible
    // changes instead of a handler per visual and watcher. UI thread only.
    private static readonly Dictionary<Visual, HashSet<Watcher>> Watching = [];

    static AcceleratorScope() =>
        Visual.IsVisibleProperty.Changed.AddClassHandler<Visual>((v, _) =>
        {
            if (Watching.TryGetValue(v, out var watchers))
                foreach (var w in watchers.ToArray()) w.Update();
        });

    /// <summary>
    /// Follows one control: its anchor's attachment to the visual tree, and the visibility of the anchor and each visual
    /// ancestor (Avalonia raises no change of effective visibility), followed again whenever the anchor is attached or the
    /// control's logical parent changes (a menu item reaching its bar, or removed from it). It writes the control's
    /// HotKey only while that is what it wrote last, or empty, so a HotKey set otherwise (a <c>.Set</c>) is left alone.
    /// </summary>
    private sealed class Watcher
    {
        private readonly Control _control;
        private readonly List<Visual> _watched = [];
        private Control? _anchor;
        private KeyGesture? _written;
        private bool _writing;
        // Whether the anchor is in a visual tree: false from its detach event on, when Avalonia may still walk a
        // closing window's tree up to the window.
        private bool _anchorAttached;

        public Watcher(Control control)
        {
            _control = control;
            // The logical tree reaching a root (a parent item joining its bar), and the logical parent changing even where
            // the tree isn't rooted (an item removed from a bar in an unselected tab), each say the anchor again.
            control.AttachedToLogicalTree += (_, _) => Rebind();
            control.DetachedFromLogicalTree += (_, _) => Rebind();
            control.PropertyChanged += (_, e) =>
            {
                if (e.Property == StyledElement.ParentProperty) Rebind();
                // A HotKey cleared or set by other code: write the shortcut again where that leaves room for it.
                else if (e.Property == HotKeyManager.HotKeyProperty && !_writing) Update();
            };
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
                _anchorAttached = TopLevel.GetTopLevel(anchor) is not null;
            }
            Watch();
            Update();
        }

        private void OnAnchorAttached(object? sender, VisualTreeAttachmentEventArgs e) { _anchorAttached = true; Watch(); Update(); }

        private void OnAnchorDetached(object? sender, VisualTreeAttachmentEventArgs e) { _anchorAttached = false; Unwatch(); Update(); }

        // The anchor and its visual ancestors, while it is in a visual tree and the control has a shortcut.
        private void Watch()
        {
            Unwatch();
            if (_anchor is null || !_anchorAttached || _control.GetValue(GestureProperty) is null || TopLevel.GetTopLevel(_anchor) is null) return;
            for (Visual? v = _anchor; v is not null; v = v.GetVisualParent())
            {
                if (!Watching.TryGetValue(v, out var watchers)) Watching[v] = watchers = [];
                watchers.Add(this);
                _watched.Add(v);
            }
        }

        private void Unwatch()
        {
            foreach (var v in _watched)
                if (Watching.TryGetValue(v, out var watchers) && watchers.Remove(this) && watchers.Count == 0) Watching.Remove(v);
            _watched.Clear();
        }

        public void Update()
        {
            // An ancestor item moved where this one got no event of its own (a submenu taken out of a bar): follow
            // the anchor it has now.
            if (!ReferenceEquals(Anchor(_control), _anchor))
            {
                Rebind();
                return;
            }
            var wanted = _control.GetValue(GestureProperty);
            var target = wanted is not null && _anchorAttached && IsLive(_control) ? wanted : null;
            var current = HotKeyManager.GetHotKey(_control);
            // Only a HotKey this watcher wrote, or none, is replaced or cleared.
            if ((current is null || Equals(current, _written)) && !Equals(current, target))
            {
                _writing = true;
                try
                {
                    if (target is null) _control.ClearValue(HotKeyManager.HotKeyProperty);
                    else HotKeyManager.SetHotKey(_control, target);
                }
                finally { _writing = false; }
            }
            _written = target;
            // Nothing to follow without a shortcut; a shortcut given again to an attached control follows it again.
            if (wanted is null) Unwatch();
            else if (_watched.Count == 0) Watch();
        }
    }
}
