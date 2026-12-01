using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The command bar (#147): upstream's CommandBarElement and its item records (AppBarItemBase and its kinds, in
// src/Reactor/Core/Element.cs), on Avalonia 12.1's own CommandBar, CommandBarButton, CommandBarToggleButton and
// CommandBarSeparator. Each item maps to one Avalonia control, so the records take Avalonia's names: AppBarButtonData is
// CommandBarButtonData, and so on. As the menus' items (MenuElements.cs), the items hold no elements: they are Avalonia
// controls built from the data and updated in place by position, and a click reads the item's current data, so it calls
// the current render's callback. Unlike a menu item, an item has an icon, Isotope's IconData (not upstream's string, a WinUI
// symbol name): it is mounted as an IconElement, owned by the bar, so it is drawn as Icon(...) draws it and torn down with
// its item.

/// <summary>An item of a command bar: a <see cref="CommandBarButtonData"/>, a toggle or a separator.</summary>
public abstract record CommandBarItemBase;

/// <summary>
/// A button of a command bar, as an Avalonia <see cref="Avalonia.Controls.CommandBarButton"/>: its <see cref="Label"/> under
/// (or beside) its <see cref="Icon"/>, running <see cref="OnClick"/> when clicked.
/// </summary>
public record CommandBarButtonData(string Label, Action? OnClick = null, IconData? Icon = null) : CommandBarItemBase
{
    public bool IsEnabled { get; init; } = true;

    /// <summary>
    /// Keyboard shortcuts that click the button (upstream's member). The first is the button's shortcut, active while the
    /// button is on screen (#196): not in a tab that isn't selected or a hidden panel; a secondary command's, or one moved
    /// to the overflow menu, only while that menu is open. As WinUI's, it runs when the focused control doesn't use the
    /// key (#254). One shortcut is bound per button, so the others aren't.
    /// </summary>
    public KeyboardAcceleratorData[]? KeyboardAccelerators { get; init; }

    /// <summary>
    /// The button's access key (upstream's member), written as its <c>AutomationProperties.AccessKey</c>, which assistive
    /// technology announces. Avalonia's access keys come from an underscore in a text's content, and a command bar
    /// button's label isn't such a text, so Alt and the key don't press it.
    /// </summary>
    public string? AccessKey { get; init; }

    /// <summary>The button's tooltip and help text (upstream's member).</summary>
    public string? Description { get; init; }
}

/// <summary>
/// A button of a command bar that stays pressed, as an Avalonia <see cref="Avalonia.Controls.CommandBarToggleButton"/>.
/// <see cref="IsChecked"/> is written when it changes, as a ToggleButton's: a click toggles the button and calls
/// <see cref="OnIsCheckedChanged"/> with the new value, and the button keeps the toggled state until the data's value changes.
/// </summary>
public record CommandBarToggleButtonData(string Label, bool IsChecked = false, Action<bool>? OnIsCheckedChanged = null, IconData? Icon = null)
    : CommandBarItemBase;

/// <summary>A line between the commands of a command bar, as an Avalonia <see cref="Avalonia.Controls.CommandBarSeparator"/>.</summary>
public record CommandBarSeparatorData() : CommandBarItemBase;

/// <summary>
/// A bar of commands, as an Avalonia <see cref="Avalonia.Controls.CommandBar"/>: <see cref="PrimaryCommands"/> in the bar,
/// <see cref="SecondaryCommands"/> in the overflow menu its "..." button opens, and an element, <see cref="Content"/>, at its
/// start. <see cref="IsOpen"/> opens the overflow menu, and is written when it changes, so the menu the user opened or
/// closed stays as it is until the value changes; <see cref="OnIsOpenChanged"/> reports the user's opening and closing, so
/// fed into the state that drives <see cref="IsOpen"/> it makes the value controlled. Choosing a command in the overflow
/// menu closes it, as WinUI's does, unless the bar is sticky (<c>.Set(b => b.IsSticky = true)</c>).
/// </summary>
[GenerateIsotopeDescriptor(typeof(CommandBar))]
[WrapManual("PrimaryCommands")]
[WrapManual("SecondaryCommands")]
[WrapManual("IsOpen")]
public partial record CommandBarElement(
    CommandBarItemBase[]? PrimaryCommands = null,
    CommandBarItemBase[]? SecondaryCommands = null) : Element
{
    /// <summary>Where the buttons' labels go: under their icons (the default), beside them, or nowhere.</summary>
    public CommandBarDefaultLabelPosition DefaultLabelPosition { get; init; } = CommandBarDefaultLabelPosition.Bottom;

    /// <summary>Whether the overflow menu is open; written when it changes (see <see cref="OnIsOpenChanged"/>).</summary>
    public bool IsOpen { get; init; }

    /// <summary>
    /// Called with true when the overflow menu opens and false when it closes, for the user's actions only (Isotope's own:
    /// Reactor's record has none): the "..." button, a light dismiss, Escape, or a command chosen in the menu. A change the
    /// app wrote through <see cref="IsOpen"/> isn't reported.
    /// </summary>
    public Action<bool>? OnIsOpenChanged { get; init; }

    /// <summary>An element shown at the start of the bar, reconciled in place across renders.</summary>
    public Element? Content { get; init; }

    internal Action<CommandBar>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnIsOpenChanged is not null;

    // Opened and Closed are bubbling routed events on Avalonia: a command bar in this one's content raises them on this one
    // too, so only this bar's own are reported. Avalonia raises them inside an IsOpen write, which the engine makes in an
    // echo-suppression scope, as a setter's writes are.
    private static readonly EventHandler<RoutedEventArgs> __OpenedTrampoline = static (s, args) => ReportIsOpen((CommandBar)s!, args, true);

    private static readonly EventHandler<RoutedEventArgs> __ClosedTrampoline = static (s, args) => ReportIsOpen((CommandBar)s!, args, false);

    private static void ReportIsOpen(CommandBar bar, RoutedEventArgs args, bool open)
    {
        if (!ReferenceEquals(args.Source, bar)) return;
        // An open menu's popup closes when the bar leaves the tree (its popup closes on detach, and the popup's two-way
        // IsOpen writes the bar's), before or after the bar is unmounted: not the user's doing.
        if (!((Avalonia.LogicalTree.ILogical)bar).IsAttachedToLogicalTree) return;
        if (!Reconciler.TryGetReactorState(bar, out var state)) return;
        if (ChangeEchoSuppressor.ShouldSuppress(state)) return;
        (state.Element as CommandBarElement)?.OnIsOpenChanged?.Invoke(open);
    }

    // The items are written on every update, by position, then IsOpen when it changes. This entry comes before the generated
    // ones (DefaultLabelPosition), so it runs first; the bar applies its label position to items whenever either changes. The
    // items' icons are elements the bar owns, so its teardown unmounts them. Null items, and items of a kind the bar doesn't
    // know, are refused before anything is written, so a refused render mounts no icon it can't tear down.
    private static partial ControlDescriptor<CommandBarElement, CommandBar> Customize(ControlDescriptor<CommandBarElement, CommandBar> d)
        => d.ImperativeBridged(
            mount: static (ctx, c, e) =>
            {
                CommandBarItemsSync.Validate(e.PrimaryCommands, e.SecondaryCommands);
                var owner = new CommandBarItemsSync.Owner(c, ctx.Reconciler, ctx.RequestRerender);
                CommandBarItemsSync.Sync(owner, c.PrimaryCommands, e.PrimaryCommands);
                CommandBarItemsSync.Sync(owner, c.SecondaryCommands, e.SecondaryCommands);
                WriteIsOpen(c, e.IsOpen);
            },
            update: static (ctx, c, oldEl, newEl) =>
            {
                CommandBarItemsSync.Validate(newEl.PrimaryCommands, newEl.SecondaryCommands);
                var owner = new CommandBarItemsSync.Owner(c, ctx.Reconciler, ctx.RequestRerender);
                CommandBarItemsSync.Sync(owner, c.PrimaryCommands, newEl.PrimaryCommands);
                CommandBarItemsSync.Sync(owner, c.SecondaryCommands, newEl.SecondaryCommands);
                if (oldEl.IsOpen != newEl.IsOpen) WriteIsOpen(c, newEl.IsOpen);
            },
            unmount: static (ctx, c) =>
            {
                CommandBarItemsSync.Clear(ctx.Reconciler, c.PrimaryCommands);
                CommandBarItemsSync.Clear(ctx.Reconciler, c.SecondaryCommands);
            })
            .HandCodedEvent<V1Protocol.CommandBarEventPayload, EventHandler<RoutedEventArgs>>(
                subscribe:       static (c, h) => c.Opened += h,
                callbackPresent: static e => e.OnIsOpenChanged,
                trampoline:      __OpenedTrampoline,
                slotIsNull:      static p => p.OpenedTrampoline is null,
                setSlot:         static (p, h) => p.OpenedTrampoline = h)
            .HandCodedEvent<V1Protocol.CommandBarEventPayload, EventHandler<RoutedEventArgs>>(
                subscribe:       static (c, h) => c.Closed += h,
                callbackPresent: static e => e.OnIsOpenChanged,
                trampoline:      __ClosedTrampoline,
                slotIsNull:      static p => p.ClosedTrampoline is null,
                setSlot:         static (p, h) => p.ClosedTrampoline = h);

    // The events the write raises are echoes: dropped in a scope rather than by a token, so a write the bar doesn't act on
    // leaves nothing behind. Written with SetCurrentValue, as the bar's own "..." button writes it, so the popup's two-way
    // binding of IsOpen keeps working.
    private static void WriteIsOpen(CommandBar c, bool open)
    {
        if (c.IsOpen == open) return;
        var state = Reconciler.GetOrCreateReactorState(c);
        state.EchoSuppressScopeDepth++;
        try { c.SetCurrentValue(CommandBar.IsOpenProperty, open); }
        finally { state.EchoSuppressScopeDepth--; }
    }
}

/// <summary>Builds a command bar's Avalonia items from their data and keeps them in step with it, by position.</summary>
internal static class CommandBarItemsSync
{
    /// <summary>The bar the items belong to, and the reconciler that mounts their icons.</summary>
    internal readonly record struct Owner(CommandBar Bar, Reconciler Reconciler, Action RequestRerender);

    // What an item control was last written with: its data, its icon's element and the icon's control, and its bar.
    private sealed class ItemState(CommandBarItemBase data, CommandBar bar)
    {
        internal CommandBarItemBase Data = data;
        internal readonly CommandBar Bar = bar;
        internal IconElement? IconElement;
        internal Control? IconControl;
    }

    private sealed class StateOwner;

    private static readonly AttachedProperty<ItemState?> StateProperty =
        AvaloniaProperty.RegisterAttached<StateOwner, Control, ItemState?>("IsotopeCommandBarItem");

    /// <summary>The data an item control was last written with, or null for a control this sync didn't make.</summary>
    internal static CommandBarItemBase? DataOf(Control item) => item.GetValue(StateProperty)?.Data;

    /// <summary>Throws when either list of a bar's items holds a null, or an item of a kind the bar doesn't know.</summary>
    internal static void Validate(CommandBarItemBase[]? primaryCommands, CommandBarItemBase[]? secondaryCommands)
    {
        Check(primaryCommands, nameof(CommandBarElement.PrimaryCommands));
        Check(secondaryCommands, nameof(CommandBarElement.SecondaryCommands));

        static void Check(CommandBarItemBase[]? items, string name)
        {
            if (items is null) return;
            for (int i = 0; i < items.Length; i++)
                switch (items[i])
                {
                    case null:
                        throw new ArgumentException($"A command bar's items can't be null ({name}[{i}]).", name);
                    case CommandBarButtonData or CommandBarToggleButtonData or CommandBarSeparatorData:
                        break;
                    default:
                        throw new NotSupportedException(
                            $"A command bar's item is a CommandBarButtonData, CommandBarToggleButtonData or CommandBarSeparatorData, not {items[i].GetType().Name} ({name}[{i}]).");
                }
        }
    }

    /// <summary>Makes <paramref name="items"/> show <paramref name="data"/>: each item updated in place when its kind matches.</summary>
    internal static void Sync(Owner owner, IList<ICommandBarElement> items, CommandBarItemBase[]? data)
    {
        var count = data?.Length ?? 0;
        for (int i = 0; i < count; i++)
        {
            var next = data![i];
            var existing = i < items.Count ? items[i] : null;
            if (TryUpdate(owner, existing, next)) continue;
            var created = Create(owner, next);
            if (existing is null) items.Add(created);
            else
            {
                // The old item's icon is unmounted while it is still in the bar, then the item is replaced.
                Release(owner.Reconciler, existing);
                items[i] = created;
            }
        }
        for (int i = items.Count - 1; i >= count; i--)
        {
            Release(owner.Reconciler, items[i]);
            items.RemoveAt(i);
        }
    }

    /// <summary>Unmounts every item's icon and empties <paramref name="items"/>, when the bar is torn down.</summary>
    internal static void Clear(Reconciler reconciler, IList<ICommandBarElement> items)
    {
        foreach (var item in items) Release(reconciler, item);
        items.Clear();
    }

    private static ICommandBarElement Create(Owner owner, CommandBarItemBase data)
    {
        Control item = data switch
        {
            CommandBarButtonData => new CommandBarButton(),
            CommandBarToggleButtonData => new CommandBarToggleButton(),
            _ => new CommandBarSeparator(), // Validate refused any other kind
        };
        if (item is Button button) button.Click += OnClick;
        var state = new ItemState(data, owner.Bar);
        item.SetValue(StateProperty, state);
        Write(owner, item, state, old: null, data);
        return (ICommandBarElement)item;
    }

    private static bool TryUpdate(Owner owner, ICommandBarElement? existing, CommandBarItemBase data)
    {
        if (existing is not Control item || item.GetValue(StateProperty) is not { } state || state.Data.GetType() != data.GetType())
            return false;
        var old = state.Data;
        state.Data = data;
        Write(owner, item, state, old, data);
        return true;
    }

    // Writes what differs from the item's last data (all of it when it is new), as a controlled value equal to the last
    // render's isn't re-applied.
    private static void Write(Owner owner, Control item, ItemState state, CommandBarItemBase? old, CommandBarItemBase data)
    {
        switch (data, item)
        {
            case (CommandBarButtonData d, CommandBarButton b):
            {
                var o = old as CommandBarButtonData;
                if (b.Label != d.Label) b.Label = d.Label;
                if (b.IsEnabled != d.IsEnabled) b.IsEnabled = d.IsEnabled;
                WriteIcon(owner, b, state, d.Icon, static (c, icon) => ((CommandBarButton)c).Icon = icon);
                WriteShortcut(b, o, d);
                if (o is null || o.AccessKey != d.AccessKey)
                {
                    if (d.AccessKey is { } key) AutomationProperties.SetAccessKey(b, key);
                    else b.ClearValue(AutomationProperties.AccessKeyProperty);
                }
                if (o is null || o.Description != d.Description)
                {
                    if (d.Description is { } description)
                    {
                        ToolTip.SetTip(b, description);
                        AutomationProperties.SetHelpText(b, description);
                    }
                    else
                    {
                        b.ClearValue(ToolTip.TipProperty);
                        b.ClearValue(AutomationProperties.HelpTextProperty);
                    }
                }
                break;
            }
            case (CommandBarToggleButtonData t, CommandBarToggleButton tb):
                if (tb.Label != t.Label) tb.Label = t.Label;
                WriteIcon(owner, tb, state, t.Icon, static (c, icon) => ((CommandBarToggleButton)c).Icon = icon);
                // As a ToggleButton's: written when the declared value changes, so the button keeps a toggle until then.
                // Items are paired by position, so an item whose label changed is another item: its value is written.
                if (old is not CommandBarToggleButtonData ot || ot.IsChecked != t.IsChecked || ot.Label != t.Label)
                    tb.IsChecked = t.IsChecked;
                break;
            case (CommandBarSeparatorData, CommandBarSeparator):
                break;
        }
    }

    // The first accelerator is the button's shortcut, written when it changes, as a menu item's, and live only while the
    // button is on screen (#196, AcceleratorScope).
    private static void WriteShortcut(CommandBarButton b, CommandBarButtonData? old, CommandBarButtonData d)
    {
        var gesture = CommandBindings.Gesture(d.KeyboardAccelerators is { Length: > 0 } keys ? keys[0] : null);
        var before = old is null ? null : CommandBindings.Gesture(old.KeyboardAccelerators is { Length: > 0 } was ? was[0] : null);
        if (old is not null && Equals(before, gesture)) return;
        AcceleratorScope.Set(b, gesture);
    }

    // The icon is an IconElement the bar owns: mounted, updated in place while its kind stays the same, or replaced.
    private static void WriteIcon(Owner owner, Control item, ItemState state, IconData? icon, Action<Control, Control?> setIcon)
    {
        var next = icon is null ? null : new IconElement(icon);
        if (state.IconElement is null && next is null) return;
        var control = owner.Reconciler.ReconcileV1Child(state.IconElement, next, state.IconControl, owner.RequestRerender) as Control;
        state.IconElement = next;
        if (!ReferenceEquals(state.IconControl, control))
        {
            state.IconControl = control;
            setIcon(item, control);
        }
    }

    // Unmounts an item's icon while the item still shows it, then takes it off the item.
    private static void Release(Reconciler reconciler, ICommandBarElement element)
    {
        if (element is not Control item || item.GetValue(StateProperty) is not { } state || state.IconControl is not { } icon) return;
        reconciler.UnmountChild(icon);
        switch (item)
        {
            case CommandBarButton b: b.ClearValue(CommandBarButton.IconProperty); break;
            case CommandBarToggleButton t: t.ClearValue(CommandBarToggleButton.IconProperty); break;
        }
        state.IconControl = null;
        state.IconElement = null;
    }

    private static void OnClick(object? sender, RoutedEventArgs args)
    {
        var item = (Control)sender!;
        if (item.GetValue(StateProperty) is not { } state) return;
        // As WinUI's: a command chosen in the overflow menu closes it, unless the bar is sticky.
        if (item is ICommandBarElement { IsInOverflow: true } && state.Bar.IsOpen && !state.Bar.IsSticky)
            state.Bar.SetCurrentValue(CommandBar.IsOpenProperty, false);
        // As WinUI's CommandBarFlyout (#149): a secondary command chosen closes the flyout, a primary one leaves it open.
        if (CommandBarFlyoutSync.FlyoutOf(state.Bar) is { IsOpen: true } flyout && state.Bar.SecondaryCommands.Contains((ICommandBarElement)item))
            flyout.Hide();
        switch (state.Data)
        {
            case CommandBarButtonData d:
                d.OnClick?.Invoke();
                break;
            case CommandBarToggleButtonData t:
                // Avalonia's ToggleButton toggles in OnClick before it raises Click, as WinUI's does.
                t.OnIsCheckedChanged?.Invoke(((ToggleButton)item).IsChecked == true);
                break;
        }
    }
}
