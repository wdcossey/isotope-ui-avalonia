using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace Isotope.UI.Core;

// The command bar flyout (#149): upstream's CommandBarFlyoutElement (src/Reactor/Core/Element.cs) and its lifecycle
// (OverlayLifecycle's MountCommandBarFlyout and UpdateCommandBarFlyout). Avalonia has no CommandBarFlyout, so it is an
// Avalonia Flyout whose content is an Avalonia CommandBar, its items #147's data, updated in place by position. The record
// wraps its target, as upstream's does; the reconciler unwraps it (Reconciler.Unwrap): the
// target is mounted and updated as itself, so its control keeps its own element, and the flyout is written on that control
// with the other modifiers, as .ContextFlyout(...) writes its menu (MenuElements.cs): made once, updated in place, and
// taken off when the wrapper goes or the control is unmounted.

/// <summary>
/// A command bar that pops up from <see cref="Target"/> (Reactor's CommandBarFlyout): an Avalonia
/// <see cref="Avalonia.Controls.Flyout"/> whose content is an Avalonia <see cref="Avalonia.Controls.CommandBar"/>, with
/// <see cref="PrimaryCommands"/> in the bar and <see cref="SecondaryCommands"/> in the overflow menu its "..." button opens.
/// <para>
/// On a button (an Avalonia <see cref="Button"/>) the flyout is the button's <c>Flyout</c>, so a click opens it, as
/// upstream's; on any other control it is the control's <c>FlyoutBase.AttachedFlyout</c>, opened only by
/// <see cref="IsOpen"/>, as upstream's attached flyout. A secondary command chosen closes the flyout and a primary one leaves
/// it open, as WinUI's do; the user also closes it with a click outside or Escape.
/// </para>
/// </summary>
/// <param name="Target">The element the flyout opens from; it is mounted and updated as itself.</param>
/// <param name="PrimaryCommands">The commands in the bar.</param>
/// <param name="SecondaryCommands">The commands in the bar's overflow menu.</param>
public record CommandBarFlyoutElement(
    Element Target,
    CommandBarItemBase[]? PrimaryCommands = null,
    CommandBarItemBase[]? SecondaryCommands = null) : Element
{
    /// <summary>
    /// Opens the flyout, as upstream's: a one-shot trigger. The flyout is shown on mount when this is already true (once
    /// the target is loaded), and on the false to true edge of an update. Setting it back to false doesn't close the flyout:
    /// the user does (a click outside, Escape, or a secondary command). A target replaced by another kind of control takes
    /// its open flyout with it, and the new one isn't opened: there is no false to true edge, as upstream's.
    /// </summary>
    public bool IsOpen { get; init; }

    /// <summary>Where the flyout opens relative to its target; null (upstream's <c>Auto</c>) keeps Avalonia's default.</summary>
    public PlacementMode? Placement { get; init; }

    internal Action<Flyout>[] Setters { get; init; } = [];
}

/// <summary>Writes a <see cref="CommandBarFlyoutElement"/>'s flyout on its target's control and keeps it in step.</summary>
internal static class CommandBarFlyoutSync
{
    // What this sync made for a control: the flyout, its bar, and the element it was last written with.
    internal sealed class Installed(Flyout flyout, CommandBar bar)
    {
        internal readonly Flyout Flyout = flyout;
        internal readonly CommandBar Bar = bar;
        internal CommandBarFlyoutElement? Current;
        internal EventHandler<RoutedEventArgs>? PendingOpen;
    }

    private sealed class Owner;

    private static readonly AttachedProperty<Installed?> InstalledProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, Installed?>("IsotopeCommandBarFlyout");

    // On the flyout's bar: its flyout, which a secondary command closes.
    private static readonly AttachedProperty<Flyout?> FlyoutOfBarProperty =
        AvaloniaProperty.RegisterAttached<Owner, CommandBar, Flyout?>("IsotopeCommandBarFlyoutOfBar");

    /// <summary>The flyout <paramref name="bar"/> is the content of, if this sync made it.</summary>
    internal static Flyout? FlyoutOf(CommandBar bar) => bar.GetValue(FlyoutOfBarProperty);

    /// <summary>What this sync made for <paramref name="control"/>, or null.</summary>
    internal static Installed? InstalledOn(Control control) => control.GetValue(InstalledProperty);

    /// <summary>
    /// Writes the flyout of <paramref name="newElement"/> on <paramref name="control"/>: made on first use, updated in place,
    /// and taken off when <paramref name="newElement"/> is null. <paramref name="oldElement"/> is the one the control was
    /// last written with, for the one-shot <see cref="CommandBarFlyoutElement.IsOpen"/>.
    /// </summary>
    internal static void Apply(Reconciler reconciler, Control control, CommandBarFlyoutElement? oldElement,
        CommandBarFlyoutElement? newElement, Action requestRerender)
    {
        if (newElement is null)
        {
            if (oldElement is not null) Release(reconciler, control);
            return;
        }
        // Refused before anything is written, so a refused render mounts no icon it can't tear down.
        CommandBarItemsSync.Validate(newElement.PrimaryCommands, newElement.SecondaryCommands);
        if (control.GetValue(InstalledProperty) is not { } installed)
        {
            var bar = new CommandBar();
            var flyout = FlyoutSlots.MarkCreated(new Flyout { Content = bar });
            bar.SetValue(FlyoutOfBarProperty, flyout);
            installed = new Installed(flyout, bar);
            control.SetValue(InstalledProperty, installed);
        }
        installed.Current = newElement;
        // As the other modifiers, it is written before the target's setters (#304), so a flyout a setter assigns wins. It
        // doesn't take the place of a setter's open one (Avalonia hides an open flyout when the slot changes): it goes in
        // once that one closes, if the slot still holds it.
        if (SlotOf(control) is { } open && FlyoutSlots.IsOpenAndNotOurs(open))
            FlyoutSlots.InstallWhenClosed(open,
                () => ReferenceEquals(SlotOf(control), open) && ReferenceEquals(control.GetValue(InstalledProperty), installed),
                () => Install(control, installed.Flyout));
        else Install(control, installed.Flyout);
        if (newElement.Placement is { } placement)
        {
            if (installed.Flyout.Placement != placement) installed.Flyout.Placement = placement;
        }
        // Cleared only when the last render set it, so a placement a setter writes isn't cleared and rewritten every render.
        else if (oldElement?.Placement is not null) installed.Flyout.ClearValue(PopupFlyoutBase.PlacementProperty);
        var owner = new CommandBarItemsSync.Owner(installed.Bar, reconciler, requestRerender);
        CommandBarItemsSync.Sync(owner, installed.Bar.PrimaryCommands, newElement.PrimaryCommands);
        CommandBarItemsSync.Sync(owner, installed.Bar.SecondaryCommands, newElement.SecondaryCommands);
        Reconciler.ApplySettersNow(newElement.Setters, installed.Flyout); // before it opens
        if (newElement.IsOpen && oldElement is not { IsOpen: true }) Open(control, installed);
    }

    /// <summary>
    /// Takes the flyout off <paramref name="control"/>, when its wrapper goes or the control is unmounted: closes it, unmounts
    /// its items' icons, and clears the slot it holds if it still holds it.
    /// </summary>
    internal static void Release(Reconciler reconciler, Control control)
    {
        if (control.GetValue(InstalledProperty) is not { } installed) return;
        control.ClearValue(InstalledProperty);
        installed.Current = null;
        if (installed.PendingOpen is { } pending)
        {
            control.Loaded -= pending;
            installed.PendingOpen = null;
        }
        if (installed.Flyout.IsOpen) installed.Flyout.Hide();
        CommandBarItemsSync.Clear(reconciler, installed.Bar.PrimaryCommands);
        CommandBarItemsSync.Clear(reconciler, installed.Bar.SecondaryCommands);
        switch (control)
        {
            case Button button when ReferenceEquals(button.Flyout, installed.Flyout):
                button.ClearValue(Button.FlyoutProperty);
                break;
            case SplitButton split when ReferenceEquals(split.Flyout, installed.Flyout):
                split.ClearValue(SplitButton.FlyoutProperty);
                break;
            default:
                if (ReferenceEquals(FlyoutBase.GetAttachedFlyout(control), installed.Flyout))
                    control.ClearValue(FlyoutBase.AttachedFlyoutProperty);
                break;
        }
    }

    // A button's own Flyout, which its click opens; else the attached flyout, which only IsOpen opens (upstream's slots).
    private static FlyoutBase? SlotOf(Control control) => control switch
    {
        Button button => button.Flyout,
        SplitButton split => split.Flyout,
        _ => FlyoutBase.GetAttachedFlyout(control),
    };

    private static void Install(Control control, Flyout flyout)
    {
        switch (control)
        {
            case Button button:
                if (!ReferenceEquals(button.Flyout, flyout)) button.Flyout = flyout;
                break;
            case SplitButton split:
                if (!ReferenceEquals(split.Flyout, flyout)) split.Flyout = flyout;
                break;
            default:
                if (!ReferenceEquals(FlyoutBase.GetAttachedFlyout(control), flyout)) FlyoutBase.SetAttachedFlyout(control, flyout);
                break;
        }
    }

    // Shown at the target now if it is loaded, else once it is, if the control's element still asks for it then (a render
    // in between may have set IsOpen back to false, taken the flyout off, or unmounted the control).
    private static void Open(Control control, Installed installed)
    {
        if (control.IsLoaded)
        {
            installed.Flyout.ShowAt(control);
            return;
        }
        if (installed.PendingOpen is not null) return;
        EventHandler<RoutedEventArgs>? onLoaded = null;
        onLoaded = (_, _) =>
        {
            control.Loaded -= onLoaded;
            installed.PendingOpen = null;
            if (ReferenceEquals(control.GetValue(InstalledProperty), installed) && installed.Current is { IsOpen: true })
                installed.Flyout.ShowAt(control);
        };
        installed.PendingOpen = onLoaded;
        control.Loaded += onLoaded;
    }
}

public sealed partial class Reconciler
{
    // The flyout element (a command bar flyout, or #225's flyout or menu flyout) of the control an update is replacing
    // (UpdateChildTracked), which the mount that replaces it reads first.
    private Element? _replacedFlyout;

    /// <summary>
    /// Writes the command bar flyout the modifiers carry (#149), after the control's other modifiers. <paramref name="old"/>
    /// is the last render's, also when the control is new because its target couldn't be updated.
    /// </summary>
    private void ApplyCommandBarFlyout(UIElement control, CommandBarFlyoutElement? old, CommandBarFlyoutElement? next, Action requestRerender)
    {
        if (old is null && next is null) return;
        CommandBarFlyoutSync.Apply(this, control, old, next, requestRerender);
    }
}
