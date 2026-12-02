using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Isotope.UI.Core;

/// <summary>
/// The keyboard accelerators Isotope writes: a command's shortcut on a button, a menu item's or a command bar button's.
/// They follow WinUI's rules, which upstream's accelerators get from WinUI:
/// <list type="bullet">
/// <item>Only while the control is on screen (#196): in a visual tree and effectively visible. Avalonia registers a
/// <c>HotKey</c> window-wide, through the logical tree, so a button in a tab that isn't selected or inside a hidden
/// panel took the key, and the first registered won.</item>
/// <item>After the focused control (#254): the key goes to the focused control first and bubbles up as Avalonia's
/// <c>KeyDown</c>; an accelerator runs only when it reaches the <see cref="TopLevel"/> unhandled, as WinUI runs an
/// accelerator outside the key's route ("Input event priority" and "Resolving accelerators" in WinUI's keyboard
/// accelerator docs). So a focused text box keeps the keys it uses (Copy, Paste, Undo, Select all, Delete...) and a
/// key it doesn't use still reaches the accelerator. A key that types a character in a focused, editable text box
/// (a bare or Shift letter, a digit, Space) is its too, though Avalonia's text box takes the character as text input,
/// after the key. Avalonia's hot keys are key bindings, which run before the focused control sees the key: they aren't
/// used. On the top level, the handler is added when the first shortcut on it goes live, so it runs after the handlers
/// it had then (Avalonia's own, focus navigation and access keys, are added when it is made) and before any added
/// later.</item>
/// <item>Through the control (#255): as WinUI, the control's automation pattern is invoked, Invoke first, then
/// Toggle: a button's click, so a toggle button toggles, a split button runs its primary part and a menu item is
/// chosen. Avalonia's hot key ran an <see cref="ICommandSource"/>'s command without its click.</item>
/// <item>Scoped to a subtree by a command host (#205, upstream's <c>CommandHost</c>): a host's commands run only while
/// the focus is inside it (upstream's check), and before any other shortcut, the host nearest the focus first.</item>
/// </list>
/// The first command of a host around the focus whose shortcut matches takes the key, nearest host first, and runs if it
/// is enabled; else the first live, enabled control on the key's <see cref="TopLevel"/> whose shortcut matches, in the order the shortcuts went
/// live. While a dialog is open on the top level, only the dialog's shortcuts run, and a host's only when the host is
/// inside the dialog: it runs them itself for the keys that reach it (<see cref="ContentDialogSurface"/>, with
/// <see cref="TryRun(TopLevel, KeyEventArgs, Visual?)"/>), and the page's don't run behind it.
/// </summary>
internal static class AcceleratorScope
{
    private sealed class ScopeOwner;

    // The shortcut the element asked for, whether or not it is live.
    private static readonly AttachedProperty<KeyGesture?> GestureProperty =
        AvaloniaProperty.RegisterAttached<ScopeOwner, Control, KeyGesture?>("IsotopeAccelerator");

    private static readonly AttachedProperty<Watcher?> WatcherProperty =
        AvaloniaProperty.RegisterAttached<ScopeOwner, Control, Watcher?>("IsotopeAcceleratorWatcher");

    /// <summary>The shortcut a control carries (null: none), which fires while it is live.</summary>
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

    // A command host's commands (#205), the current render's.
    private static readonly AttachedProperty<Command[]?> HostCommandsProperty =
        AvaloniaProperty.RegisterAttached<ScopeOwner, Control, Command[]?>("IsotopeCommandHost");

    /// <summary>
    /// Makes <paramref name="host"/> a command host with <paramref name="commands"/> (each render's): their shortcuts run
    /// while the focus is inside it. Nothing is kept for a host but this value on the control: a key finds the hosts around
    /// the focus by walking up from it.
    /// </summary>
    internal static void SetHost(Control host, Command[]? commands)
    {
        if (host.GetValue(HostCommandsProperty) is null)
            host.AttachedToVisualTree += (_, _) => HookHost(host, TopLevel.GetTopLevel(host));
        host.SetValue(HostCommandsProperty, commands ?? []);
        HookHost(host, TopLevel.GetTopLevel(host));
    }

    // The top level's handler is added when a host with a shortcut is first in it, as for a live shortcut.
    private static void HookHost(Control host, TopLevel? top)
    {
        if (host.GetValue(HostCommandsProperty) is { } commands && Array.Exists(commands, c => c?.Accelerator is not null)) Hook(top);
    }

    // The commands of the hosts around the focus, nearest host first, along the visual tree (as upstream's check, so a
    // popup's content, in its own visual tree, isn't inside the host it was opened from); only the hosts inside
    // `within` when it is given (a dialog's). A host disabled or hidden needs no check: Avalonia moves the focus out of
    // it (measured, CommandHostTests).
    private static IEnumerable<Command> HostCommandsAround(Visual? focus, Visual? within)
    {
        for (var v = focus; v is not null && !ReferenceEquals(v, within); v = v.GetVisualParent())
            if (v is Control c && c.GetValue(HostCommandsProperty) is { } commands && (within is null || within.IsVisualAncestorOf(c)))
                foreach (var command in commands)
                    if (command is not null) yield return command;
    }

    // The first command of the hosts around the focus whose shortcut matches, nearest host first: it takes the key
    // whether or not it can run (disabled, running, or with no action), as upstream's host does once the focus is
    // inside it, so a key held for a host's command never reaches a shortcut further out.
    private static Command? HostCommandFor(Visual? focus, Visual? within, Func<KeyGesture, bool> matches)
    {
        foreach (var command in HostCommandsAround(focus, within))
            if (CommandBindings.Gesture(command.Accelerator) is { } gesture && matches(gesture)) return command;
        return null;
    }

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

    // The controls whose shortcut is live, in the order they went live. A control that leaves the tree is dropped, so
    // nothing is kept alive here. UI thread only.
    private static readonly List<Control> Live = [];

    // The top levels whose unhandled keys run shortcuts: each one a live shortcut's control or anchor has been in. Its
    // handler is added then, after Avalonia's own (added when the top level is made). UI thread only.
    private static readonly ConditionalWeakTable<TopLevel, object> Hooked = [];

    static AcceleratorScope() =>
        Visual.IsVisibleProperty.Changed.AddClassHandler<Visual>((v, _) =>
        {
            if (Watching.TryGetValue(v, out var watchers))
                foreach (var w in watchers.ToArray()) w.Update();
        });

    private static void Hook(TopLevel? top)
    {
        if (top is null || Hooked.TryGetValue(top, out _)) return;
        Hooked.Add(top, Hooked);
        top.AddHandler(InputElement.KeyDownEvent, OnUnhandledKeyDown, RoutingStrategies.Bubble);
    }

    // A key that reached the top unhandled: no control on its way used it. While a dialog is open, only its shortcuts
    // run (a key it passed on, an arrow or Tab, or one from a popup on the overlay layer): not the page's behind it.
    private static void OnUnhandledKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TopLevel top || e.Handled || TypesText(e) || !AnyMatch(e)) return;
        var dialog = OverlayLayer.GetOverlayLayer(top)?.Children.OfType<ContentDialogOverlay>().LastOrDefault();
        TryRun(top, e, within: dialog);
    }

    private static bool AnyMatch(KeyEventArgs e) =>
        Live.Exists(c => c.GetValue(GestureProperty) is { } g && g.Matches(e))
        || HostCommandFor(e.Source as Visual, within: null, g => g.Matches(e)) is not null;

    // A key a focused, editable text box takes as a character: no Ctrl, Alt or Meta, and a printable symbol.
    private static bool TypesText(KeyEventArgs e) =>
        (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0
        && e.KeySymbol is { Length: > 0 } symbol && !char.IsControl(symbol[0])
        && e.Source is TextBox { IsReadOnly: false };

    /// <summary>
    /// Runs the first shortcut that matches an unhandled key: a command of a host around the key's source (the focused
    /// element), nearest host first (which takes the key even if it can't run), else a live, enabled control's on <paramref name="top"/>; among the hosts and
    /// controls inside <paramref name="within"/> when it is given (a dialog's). Marks the key handled if one ran.
    /// </summary>
    internal static bool TryRun(TopLevel top, KeyEventArgs e, Visual? within)
    {
        if (e.Handled || TypesText(e) || !TryRun(top, gesture => gesture.Matches(e), within, e.Source as Visual)) return false;
        e.Handled = true;
        return true;
    }

    /// <summary>
    /// The same, for a gesture that matches (a key binding's, which has no key event to give), with the hosts around the
    /// top level's focused element.
    /// </summary>
    internal static bool TryRun(TopLevel top, Func<KeyGesture, bool> matches, Visual? within) =>
        TryRun(top, matches, within, top.FocusManager?.GetFocusedElement() as Visual);

    private static bool TryRun(TopLevel top, Func<KeyGesture, bool> matches, Visual? within, Visual? focus)
    {
        if (HostCommandFor(focus, within, matches) is { } hosted)
        {
            if (hosted.IsEnabled) CommandBindings.Invoke(hosted);
            return true;
        }
        // Most keys match nothing (each letter typed): the list is copied only for one that does, as running it may
        // change the list.
        if (!Live.Exists(c => c.GetValue(GestureProperty) is { } g && matches(g))) return false;
        foreach (var control in Live.ToArray())
        {
            if (control.GetValue(GestureProperty) is not { } gesture || !matches(gesture)) continue;
            if (!OnTopLevel(control, top) || !control.IsEffectivelyEnabled || !IsLive(control)) continue;
            if (within is not null && !within.IsVisualAncestorOf(Anchor(control))) continue;
            if (Invoke(control)) return true;
        }
        return false;
    }

    // Whether a control's shortcut belongs to a top level: its own (an open context menu's item is in its popup's), or its
    // anchor's (a menu bar's item is in its submenu's popup while that is open, and in no visual tree while it is closed).
    private static bool OnTopLevel(Control control, TopLevel top) =>
        ReferenceEquals(TopLevel.GetTopLevel(control), top) || ReferenceEquals(TopLevel.GetTopLevel(Anchor(control)), top);

    /// <summary>
    /// Invokes a control as WinUI's accelerator does, through its automation pattern: Invoke (a button's click, a split
    /// button's primary part, a menu item chosen), else Toggle (a toggle button's click, which toggles it and runs its
    /// command). False when the control has neither or can't run.
    /// </summary>
    internal static bool Invoke(Control control)
    {
        var peer = ControlAutomationPeer.CreatePeerForElement(control);
        try
        {
            if (peer.GetProvider<IInvokeProvider>() is { } invoke) invoke.Invoke();
            else if (peer.GetProvider<IToggleProvider>() is { } toggle) toggle.Toggle();
            else return false;
        }
        // Its command can't run (a menu item's peer checks): the key goes on, as it did past Avalonia's hot key.
        catch (ElementNotEnabledException) { return false; }
        return true;
    }

    /// <summary>
    /// Follows one control: its anchor's attachment to the visual tree, and the visibility of the anchor and each visual
    /// ancestor (Avalonia raises no change of effective visibility), followed again whenever the anchor is attached or the
    /// control's logical parent changes (a menu item reaching its bar, or removed from it). While the shortcut is live the
    /// control is in <see cref="Live"/>, and its automation accelerator key names the shortcut (as Avalonia's button peer
    /// named its <c>HotKey</c>), written only while that is what it wrote last, or empty, so a key set otherwise is left
    /// alone.
    /// </summary>
    private sealed class Watcher
    {
        private readonly Control _control;
        private readonly List<Visual> _watched = [];
        private Control? _anchor;
        private string? _writtenKey;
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
                // An accelerator key cleared or set by other code: write the shortcut's again where that leaves room.
                else if (e.Property == AutomationProperties.AcceleratorKeyProperty && !_writing) Update();
            };
            // A menu bar's item in its open submenu is in the popup's top level, where the focus may be.
            control.AttachedToVisualTree += (_, e) =>
            {
                if (_control.GetValue(GestureProperty) is not null) Hook(TopLevel.GetTopLevel(_control));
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
            var index = Live.IndexOf(_control);
            if (target is null && index >= 0) Live.RemoveAt(index);
            else if (target is not null && index < 0) Live.Add(_control);
            if (target is not null)
            {
                Hook(TopLevel.GetTopLevel(_anchor!));
                Hook(TopLevel.GetTopLevel(_control));
            }
            WriteAcceleratorKey(target?.ToString());
            // Nothing to follow without a shortcut; a shortcut given again to an attached control follows it again.
            if (wanted is null) Unwatch();
            else if (_watched.Count == 0) Watch();
        }

        // Only a key this watcher wrote, or none, is replaced or cleared.
        private void WriteAcceleratorKey(string? key)
        {
            var current = AutomationProperties.GetAcceleratorKey(_control);
            if ((current is null || current == _writtenKey) && current != key)
            {
                _writing = true;
                try
                {
                    if (key is null) _control.ClearValue(AutomationProperties.AcceleratorKeyProperty);
                    else AutomationProperties.SetAcceleratorKey(_control, key);
                }
                finally { _writing = false; }
            }
            _writtenKey = key;
        }
    }
}
