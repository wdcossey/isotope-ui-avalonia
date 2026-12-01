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
// The drop-down is any flyout element, as upstream's (#256): MenuItems(...), an Avalonia MenuFlyout whose items are
// updated in place by position (MenuItemsSync), or ContentFlyout(...) or any other element, an Avalonia Flyout whose
// content is a subtree reconciled in place, as the context flyout's (#225). It is the control's own flyout slot in
// FlyoutSlots (Slot.Own), written from the descriptor, so the flyout is made once per control, an open one follows the
// state, and a click calls the current render's callback.

/// <summary>
/// A button that opens a flyout when clicked, as an Avalonia <see cref="Avalonia.Controls.DropDownButton"/>:
/// <c>DropDownButton("Sort", MenuItems(MenuItem("By name", byName), MenuItem("By date", byDate)))</c>. Its
/// <see cref="Content"/> is a string or any element, as a <see cref="ButtonElement"/>'s.
/// </summary>
/// <param name="Content">The button's content: a string or other value written as it is, or an element mounted as its child.</param>
/// <param name="Flyout">The flyout the button opens, or null for none: a menu, <c>MenuItems(...)</c>; a flyout of elements,
/// <c>ContentFlyout(...)</c>; or any other element, the content of a flyout.</param>
[GenerateIsotopeDescriptor(typeof(DropDownButton))]
[WrapManual("Content")]
[WrapManual("Flyout")]
public partial record DropDownButtonElement(object? Content, Element? Flyout = null) : Element
{
    internal Action<DropDownButton>[] Setters { get; init; } = [];

    private static partial ControlDescriptor<DropDownButtonElement, DropDownButton> Customize(ControlDescriptor<DropDownButtonElement, DropDownButton> d)
        => d.WithContent(static e => e.Content)
            .ImperativeBridged(
                mount:  static (ctx, c, e) => FlyoutSlots.Apply(ctx.Reconciler, c, FlyoutSlots.Slot.Own, null, e.Flyout, ctx.RequestRerender),
                update: static (ctx, c, o, n) => FlyoutSlots.Apply(ctx.Reconciler, c, FlyoutSlots.Slot.Own, o.Flyout, n.Flyout, ctx.RequestRerender));
}

/// <summary>
/// A button of two parts, as an Avalonia <see cref="Avalonia.Controls.SplitButton"/>: the primary part runs
/// <see cref="OnClick"/> (or <see cref="Command"/>), and the arrow opens the flyout, <see cref="Flyout"/>:
/// <c>SplitButton("Send", send, MenuItems(MenuItem("Send later", sendLater)))</c>.
/// </summary>
/// <param name="Content">The primary part's content: a string or other value written as it is, or an element mounted as its child.</param>
/// <param name="OnClick">Called when the primary part is clicked (Avalonia's <c>Click</c>).</param>
/// <param name="Flyout">The flyout the arrow opens, or null for none: a menu, <c>MenuItems(...)</c>; a flyout of elements,
/// <c>ContentFlyout(...)</c>; or any other element, the content of a flyout.</param>
[GenerateIsotopeDescriptor(typeof(SplitButton))]
[WrapManual("Content")]
[WrapManual("Flyout")]
[WrapManual("Command")]
public partial record SplitButtonElement(object? Content, Action? OnClick = null, Element? Flyout = null) : Element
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
            .ImperativeBridged(
                mount:  static (ctx, c, e) => FlyoutSlots.Apply(ctx.Reconciler, c, FlyoutSlots.Slot.Own, null, e.Flyout, ctx.RequestRerender),
                update: static (ctx, c, o, n) => FlyoutSlots.Apply(ctx.Reconciler, c, FlyoutSlots.Slot.Own, o.Flyout, n.Flyout, ctx.RequestRerender))
            .OneWaySplitButtonCommand(static e => e.Command, static e => e.OnClick is not null);
}

/// <summary>
/// A split button whose primary part stays pressed, as an Avalonia <see cref="Avalonia.Controls.ToggleSplitButton"/>: a
/// click on the primary part toggles <see cref="IsChecked"/> and reaches <see cref="OnIsCheckedChanged"/>, and the arrow
/// opens the flyout, <see cref="Flyout"/>. <see cref="IsChecked"/> defaults to <see cref="Optional{T}.Unset"/>, so the control
/// owns its state until one is given; given the state's value, it is controlled by it, as a <see cref="ToggleSwitchElement"/>
/// is: what the user toggles reaches the callback, and what the state writes doesn't come back through it.
/// </summary>
/// <param name="Content">The primary part's content: a string or other value written as it is, or an element mounted as its child.</param>
/// <param name="IsChecked">Whether the primary part is pressed; unset, the control owns it.</param>
/// <param name="OnIsCheckedChanged">Called with the new value when the user toggles the primary part.</param>
/// <param name="Flyout">The flyout the arrow opens, or null for none: a menu, <c>MenuItems(...)</c>; a flyout of elements,
/// <c>ContentFlyout(...)</c>; or any other element, the content of a flyout.</param>
[GenerateIsotopeDescriptor(typeof(ToggleSplitButton), Exclude = new[] { "IsCheckedChanged" })]
[WrapManual("Content")]
[WrapManual("IsChecked")]
[WrapManual("Flyout")]
[WrapManual("Command")]
public partial record ToggleSplitButtonElement(
    object? Content,
    Optional<bool> IsChecked = default,
    Action<bool>? OnIsCheckedChanged = null,
    Element? Flyout = null) : Element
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
            .ImperativeBridged(
                mount:  static (ctx, c, e) => FlyoutSlots.Apply(ctx.Reconciler, c, FlyoutSlots.Slot.Own, null, e.Flyout, ctx.RequestRerender),
                update: static (ctx, c, o, n) => FlyoutSlots.Apply(ctx.Reconciler, c, FlyoutSlots.Slot.Own, o.Flyout, n.Flyout, ctx.RequestRerender))
            .OneWaySplitButtonCommand(static e => e.Command, static e => e.OnIsCheckedChanged is not null);
}
