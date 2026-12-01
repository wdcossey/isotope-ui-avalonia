using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Core;

// The drop-down and split buttons (#226): upstream's DropDownButtonElement, SplitButtonElement and
// ToggleSplitButtonElement (src/Reactor/Core/Element.cs), on Avalonia's DropDownButton, SplitButton and
// ToggleSplitButton. Records mirror upstream's, with Avalonia's member names (#31) and value types: one Content for
// Reactor's Label and ContentElement, as the other buttons. Descriptors are generated; the content, the flyout, the
// command and ToggleSplitButton's controlled IsChecked are written in Customize.
//
// The drop-down is a menu for now, as the context menu's (MenuItems(...), a MenuFlyoutContentElement): an Avalonia
// MenuFlyout this binding makes once per control and keeps in the control's Flyout, its items updated in place by
// position (MenuItemsSync), so an open menu follows the state and a click calls the current render's callback. Upstream's
// Flyout is any flyout element (a menu or a ContentFlyout of elements); the flyouts of elements come with #225.

/// <summary>
/// A button that opens a menu when clicked, as an Avalonia <see cref="Avalonia.Controls.DropDownButton"/>:
/// <c>DropDownButton("Sort", MenuItems(MenuItem("By name", byName), MenuItem("By date", byDate)))</c>. Its
/// <see cref="Content"/> is a string or any element, as a <see cref="ButtonElement"/>'s.
/// </summary>
/// <param name="Content">The button's content: a string or other value written as it is, or an element mounted as its child.</param>
/// <param name="Flyout">The menu the button opens (<c>MenuItems(...)</c>), or null for none.</param>
[GenerateIsotopeDescriptor(typeof(DropDownButton))]
[WrapManual("Content")]
[WrapManual("Flyout")]
public partial record DropDownButtonElement(object? Content, MenuFlyoutContentElement? Flyout = null) : Element
{
    internal Action<DropDownButton>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<DropDownButtonElement, DropDownButton> Customize(ControlDescriptor<DropDownButtonElement, DropDownButton> d)
        => d.WithContent(static e => e.Content)
            .Imperative(
                mount:  static (c, e) => ButtonMenuFlyout.Apply(c, Button.FlyoutProperty, null, e.Flyout),
                update: static (c, o, n) => ButtonMenuFlyout.Apply(c, Button.FlyoutProperty, o.Flyout, n.Flyout));
}

/// <summary>
/// A button of two parts, as an Avalonia <see cref="Avalonia.Controls.SplitButton"/>: the primary part runs
/// <see cref="OnClick"/> (or <see cref="Command"/>), and the arrow opens the menu, <see cref="Flyout"/>:
/// <c>SplitButton("Send", send, MenuItems(MenuItem("Send later", sendLater)))</c>.
/// </summary>
/// <param name="Content">The primary part's content: a string or other value written as it is, or an element mounted as its child.</param>
/// <param name="OnClick">Called when the primary part is clicked (Avalonia's <c>Click</c>).</param>
/// <param name="Flyout">The menu the arrow opens (<c>MenuItems(...)</c>), or null for none.</param>
[GenerateIsotopeDescriptor(typeof(SplitButton))]
[WrapManual("Content")]
[WrapManual("Flyout")]
[WrapManual("Command")]
public partial record SplitButtonElement(object? Content, Action? OnClick = null, MenuFlyoutContentElement? Flyout = null) : Element
{
    /// <summary>
    /// The command the primary part runs (upstream's member), from <c>SplitButton(command)</c>, <c>.Command(command)</c> or
    /// an initializer: it disables the button while <see cref="Core.Command.IsEnabled"/> is false, and a click on the
    /// primary part runs it, unless <see cref="OnClick"/> is set, which wins. Mapped to Avalonia's <c>SplitButton.Command</c>.
    /// </summary>
    public Command? Command { get; init; }

    internal Action<SplitButton>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => CommandBindings.EffectiveCallback(OnClick, Command) is not null;

    private static partial ControlDescriptor<SplitButtonElement, SplitButton> Customize(ControlDescriptor<SplitButtonElement, SplitButton> d)
        => d.WithContent(static e => e.Content)
            .Imperative(
                mount:  static (c, e) => ButtonMenuFlyout.Apply(c, SplitButton.FlyoutProperty, null, e.Flyout),
                update: static (c, o, n) => ButtonMenuFlyout.Apply(c, SplitButton.FlyoutProperty, o.Flyout, n.Flyout))
            .OneWaySplitButtonCommand(static e => e.Command, static e => e.OnClick is not null);
}

/// <summary>
/// A split button whose primary part stays pressed, as an Avalonia <see cref="Avalonia.Controls.ToggleSplitButton"/>: a
/// click on the primary part toggles <see cref="IsChecked"/> and reaches <see cref="OnIsCheckedChanged"/>, and the arrow
/// opens the menu, <see cref="Flyout"/>. <see cref="IsChecked"/> defaults to <see cref="Optional{T}.Unset"/>, so the control
/// owns its state until one is given; given the state's value, it is controlled by it, as a <see cref="ToggleSwitchElement"/>
/// is: what the user toggles reaches the callback, and what the state writes doesn't come back through it.
/// </summary>
/// <param name="Content">The primary part's content: a string or other value written as it is, or an element mounted as its child.</param>
/// <param name="IsChecked">Whether the primary part is pressed; unset, the control owns it.</param>
/// <param name="OnIsCheckedChanged">Called with the new value when the user toggles the primary part.</param>
/// <param name="Flyout">The menu the arrow opens (<c>MenuItems(...)</c>), or null for none.</param>
[GenerateIsotopeDescriptor(typeof(ToggleSplitButton), Exclude = new[] { "IsCheckedChanged" })]
[WrapManual("Content")]
[WrapManual("IsChecked")]
[WrapManual("Flyout")]
[WrapManual("Command")]
public partial record ToggleSplitButtonElement(
    object? Content,
    Optional<bool> IsChecked = default,
    Action<bool>? OnIsCheckedChanged = null,
    MenuFlyoutContentElement? Flyout = null) : Element
{
    /// <summary>
    /// The command each toggle runs (upstream's member), unless <see cref="OnIsCheckedChanged"/> is set, which wins. It
    /// disables the button while <see cref="Core.Command.IsEnabled"/> is false.
    /// </summary>
    public Command? Command { get; init; }

    internal Action<ToggleSplitButton>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => CommandBindings.EffectiveCallback(OnIsCheckedChanged, Command) is not null;

    // As upstream's: IsChecked is the controlled value (upstream's valueDiffEcho), written when the control has drifted
    // from it, with the change event that reads that write back dropped, so the engine's writes never reach the callback.
    // Avalonia's ToggleSplitButton toggles in OnClickPrimary, raising IsCheckedChanged, then raises Click and runs its
    // Command: the command runs on each toggle, unless the callback is set (the adapter steps aside), as upstream's
    // trampoline does.
    private static partial ControlDescriptor<ToggleSplitButtonElement, ToggleSplitButton> Customize(ControlDescriptor<ToggleSplitButtonElement, ToggleSplitButton> d)
        => d.WithContent(static e => e.Content)
            .Controlled<bool, RoutedEventArgs>(
                get:         static e => e.IsChecked,
                set:         static (c, v) => c.IsChecked = v,
                subscribe:   static (fe, h) => ((ToggleSplitButton)fe).IsCheckedChanged += h,
                unsubscribe: static (fe, h) => { /* the trampoline lives as long as the control, as upstream's */ },
                callback:    static e => e.OnIsCheckedChanged,
                readBack:    static c => c.IsChecked)
            .Imperative(
                mount:  static (c, e) => ButtonMenuFlyout.Apply(c, SplitButton.FlyoutProperty, null, e.Flyout),
                update: static (c, o, n) => ButtonMenuFlyout.Apply(c, SplitButton.FlyoutProperty, o.Flyout, n.Flyout))
            .OneWaySplitButtonCommand(static e => e.Command, static e => e.OnIsCheckedChanged is not null);
}

/// <summary>
/// Writes a button's menu (#226): an Avalonia <see cref="MenuFlyout"/> made once per control and kept in its
/// <c>Flyout</c>, its items updated in place by position, as the context menu's are.
/// </summary>
internal static class ButtonMenuFlyout
{
    private sealed class Owner;

    // The menu this binding made for a control. Only that one is ever replaced or cleared, so a flyout a setter wrote is
    // left alone when the element has no menu.
    private static readonly AttachedProperty<MenuFlyout?> OwnedProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, MenuFlyout?>("IsotopeButtonMenuFlyout");

    // Whether the control's slot is watched, so that the menu goes back in when another flyout leaves the slot empty.
    private static readonly AttachedProperty<bool> WatchedProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, bool>("IsotopeButtonMenuFlyoutWatched");

    /// <summary>
    /// Makes the control's <paramref name="slot"/> hold <paramref name="newMenu"/>'s items, or takes the menu this binding
    /// wrote off when there is none. A flyout a <c>.Set(...)</c> or a <c>CommandBarFlyout</c> around the button writes
    /// comes after this, so it wins, and keeps the slot: the menu is written over another flyout only when the menu comes
    /// (on mount, or after a render without one) and that flyout isn't open, since Avalonia hides an open flyout when the
    /// slot changes. When the slot is left empty (that flyout taken off, at any time), the menu goes back in at once.
    /// </summary>
    internal static void Apply(Control control, StyledProperty<FlyoutBase?> slot, MenuFlyoutContentElement? oldMenu,
        MenuFlyoutContentElement? newMenu)
    {
        var owned = control.GetValue(OwnedProperty);
        if (newMenu is null)
        {
            if (owned is null) return;
            control.ClearValue(OwnedProperty); // first, so the watch doesn't put it back
            if (ReferenceEquals(control.GetValue(slot), owned)) control.ClearValue(slot);
            return;
        }
        var fresh = owned is null;
        if (owned is null)
        {
            owned = new MenuFlyout();
            control.SetValue(OwnedProperty, owned);
            Watch(control, slot);
        }
        var current = control.GetValue(slot);
        if (current is null || (!ReferenceEquals(current, owned) && (fresh || oldMenu is null) && !current.IsOpen))
            control.SetValue(slot, owned);
        // The same menu element as the last render's (a skipped or memoized menu): its items are already there.
        if (!fresh && ReferenceEquals(oldMenu, newMenu)) return;
        if (newMenu.Placement is { } placement)
        {
            if (owned.Placement != placement) owned.Placement = placement;
        }
        // Cleared only when the last render set it, so a placement a setter writes isn't cleared and rewritten every
        // render (as the command bar flyout's).
        else if (fresh || oldMenu?.Placement is not null) owned.ClearValue(PopupFlyoutBase.PlacementProperty);
        MenuItemsSync.Sync(ItemsList.Of(owned.Items), newMenu.Items);
    }

    // A command bar flyout around the button is taken off after the button's update (it is written with the modifiers), and
    // may be released while it is open, when the menu stepped aside for it: its slot is left empty, and a skipped render
    // (the same menu element) wouldn't fill it. The menu goes back as soon as the slot is emptied, while the element has one.
    private static void Watch(Control control, StyledProperty<FlyoutBase?> slot)
    {
        if (control.GetValue(WatchedProperty)) return;
        control.SetValue(WatchedProperty, true);
        control.PropertyChanged += (_, e) =>
        {
            if (e.Property == slot && e.NewValue is null && control.GetValue(OwnedProperty) is { } menu) control.SetValue(slot, menu);
        };
    }
}
