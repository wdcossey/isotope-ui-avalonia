using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Isotope.UI.Core.V1Protocol;

namespace Isotope.UI.Core;

// Flyouts (#225): upstream's FlyoutElement, MenuFlyoutElement and ContentFlyoutElement (src/Reactor/Core/Element.cs) and
// their lifecycle (OverlayLifecycle's MountFlyout/UpdateFlyoutElement and MountMenuFlyout/UpdateMenuFlyout, and
// Reconciler.Flyouts' flyout slots), on Avalonia's Flyout and MenuFlyout. As the command bar flyout (#149), a flyout that
// wraps its target is unwrapped (Reconciler.Unwrap): the target is mounted and updated as itself, and
// the flyout is written on its control with the other modifiers. ContentFlyout and MenuItems describe a flyout for a slot:
// the context flyout (.ContextFlyout(...)), and the drop-down and split buttons' own flyout (their Flyout, #226, #256). The
// .AttachedFlyout(...) modifier (#250) writes the slot a flyout element around the control writes, which wins.
//
// A flyout of elements is an Avalonia Flyout whose Content is a subtree owned off to the side, as an element tooltip's
// (Reconciler.ToolTip.cs): mounted with its flyout (while it is closed too, as upstream's), reconciled in place on every
// update of its control, so a component inside keeps its state and an open flyout follows the state, and unmounted when
// the flyout goes or its control is unmounted. A menu flyout's items are data, as a context menu's (MenuItemsSync).

/// <summary>
/// A flyout that pops <see cref="Content"/> up from <see cref="Target"/> (Reactor's Flyout), as an Avalonia
/// <see cref="Avalonia.Controls.Flyout"/>. On a button (an Avalonia <see cref="Button"/>) the flyout is the button's
/// <c>Flyout</c>, so a click opens it, as upstream's; on any other control it is the control's
/// <c>FlyoutBase.AttachedFlyout</c>, opened only by <see cref="IsOpen"/>, as upstream's attached flyout. The user closes it
/// with a click outside or Escape. Its content is reconciled in place on every render, open or closed, so a component
/// inside keeps its state and an open flyout shows the current state.
/// </summary>
/// <param name="Target">The element the flyout opens from; it is mounted and updated as itself.</param>
/// <param name="Content">The flyout's content.</param>
public record FlyoutElement(Element Target, Element Content) : Element
{
    /// <summary>
    /// Opens the flyout, as upstream's: a one-shot trigger. The flyout is shown on mount when this is already true (once
    /// the target is loaded), and on the false to true edge of an update. Setting it back to false doesn't close the flyout:
    /// the user does. Set it back to false from <see cref="OnClosed"/>, so the next true is a fresh edge.
    /// </summary>
    public bool IsOpen { get; init; }

    /// <summary>Where the flyout opens relative to its target; null (upstream's <c>Auto</c>) keeps Avalonia's default.</summary>
    public PlacementMode? Placement { get; init; }

    /// <summary>How the flyout reacts to the pointer outside it (Avalonia's <c>FlyoutShowMode</c>); null keeps Avalonia's default.</summary>
    public FlyoutShowMode? ShowMode { get; init; }

    /// <summary>Raised after the flyout has opened (posted, so a render that opens it has finished).</summary>
    public Action? OnOpened { get; init; }

    /// <summary>
    /// Raised after the flyout has closed (posted): the user closed it, or a setter did. Not when it goes because its element
    /// or its target was unmounted, or another kind of flyout (a menu flyout) took its place, as upstream's.
    /// </summary>
    public Action? OnClosed { get; init; }

    internal Action<Flyout>[] Setters { get; init; } = [];

    protected internal override bool HasCallbacks => OnOpened is not null || OnClosed is not null;
}

/// <summary>
/// A flyout of elements for a flyout slot (Reactor's ContentFlyout): <c>.ContextFlyout(ContentFlyout(content))</c>, or a
/// drop-down or split button's flyout, <c>SplitButton("Apply", apply, ContentFlyout(content))</c>, as an Avalonia
/// <see cref="Avalonia.Controls.Flyout"/> whose content is <see cref="Content"/>, reconciled in place on every render. Not
/// mounted on its own: it describes a flyout.
/// </summary>
/// <param name="Content">The flyout's content.</param>
public record ContentFlyoutElement(Element Content) : Element
{
    /// <summary>Where the flyout opens relative to its control; null (upstream's <c>Auto</c>) keeps Avalonia's default.</summary>
    public PlacementMode? Placement { get; init; }
}

/// <summary>
/// A menu that pops up from <see cref="Target"/> (Reactor's MenuFlyout), as an Avalonia <see cref="Avalonia.Controls.MenuFlyout"/>
/// of <see cref="Items"/>, updated in place by position as a context menu's are. On a button the flyout is the button's
/// <c>Flyout</c>, so a click opens it; on any other control it is the control's <c>FlyoutBase.AttachedFlyout</c>, which
/// only <c>FlyoutBase.ShowAttachedFlyout(control)</c> opens, as upstream's (it has no <c>IsOpen</c>; use
/// <c>.ContextFlyout(MenuItems(...))</c> for a menu that a right-click opens).
/// </summary>
/// <param name="Target">The element the menu opens from; it is mounted and updated as itself.</param>
/// <param name="Items">The menu's items.</param>
public record MenuFlyoutElement(Element Target, MenuFlyoutItemBase[] Items) : Element
{
    internal Action<MenuFlyout>[] Setters { get; init; } = [];
}

/// <summary>
/// Writes the flyouts described by elements on a control and keeps them in step: the flyout a <see cref="FlyoutElement"/>
/// or <see cref="MenuFlyoutElement"/> around the element gives its control (the button's <c>Flyout</c>, else the attached
/// flyout), the context flyout (<c>.ContextFlyout(...)</c>), and a drop-down or split button's own flyout (its element's
/// <c>Flyout</c>, #256). The <c>.AttachedFlyout(...)</c> modifier writes the attached slot when no flyout element around the
/// control does (#250); when the slot passes between the two, the last flyout is released and a new one made.
/// </summary>
internal static class FlyoutSlots
{
    /// <summary>Which of the control's flyouts.</summary>
    internal enum Slot
    {
        /// <summary>A button's own <c>Flyout</c>, which its click opens; else <c>FlyoutBase.AttachedFlyout</c>.</summary>
        Attached,

        /// <summary><c>Control.ContextFlyout</c>, which a right-click or the menu key opens.</summary>
        Context,

        /// <summary>
        /// A drop-down or split button's own <c>Flyout</c>, from its element's <c>Flyout</c> (#256): the same Avalonia
        /// property as the attached slot's on that button, which a flyout element around the button, a command bar flyout
        /// or a setter writes after it and so wins. It takes another flyout's place only when it comes and that flyout isn't
        /// open, and goes back in as soon as the property is emptied (#226). As in the other slots, a switch between a menu
        /// and a flyout of elements makes a new flyout, so an open one closes (upstream's makes a new one too).
        /// </summary>
        Own,
    }

    /// <summary>What this sync made for a control's slot: the flyout, its mounted content, and the element it was last written with.</summary>
    internal sealed class Installed(FlyoutBase flyout, Slot slot)
    {
        internal readonly FlyoutBase Flyout = flyout;

        internal readonly Slot Slot = slot;

        /// <summary>The control mounted for a flyout of elements, or null.</summary>
        internal Control? Content;

        /// <summary>The element the slot was last written with; null once it is taken off, so its callbacks aren't called.</summary>
        internal Element? Current;

        internal EventHandler<RoutedEventArgs>? PendingOpen;

        internal bool IsMenu => Flyout is MenuFlyout;

        /// <summary>The flyout element the slot was last written with, whose callbacks the flyout calls (the attached slot's).</summary>
        internal FlyoutElement? CurrentFlyout => FlyoutOf(Slot, Current);
    }

    private sealed class Owner;

    private static readonly AttachedProperty<Installed?> AttachedSlotProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, Installed?>("IsotopeAttachedFlyout");

    private static readonly AttachedProperty<Installed?> ContextSlotProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, Installed?>("IsotopeContextFlyout");

    private static readonly AttachedProperty<Installed?> OwnSlotProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, Installed?>("IsotopeOwnFlyout");

    // Whether the own slot's Avalonia property is watched, so that the button's flyout goes back in when another flyout
    // leaves it empty.
    private static readonly AttachedProperty<bool> OwnSlotWatchedProperty =
        AvaloniaProperty.RegisterAttached<Owner, Control, bool>("IsotopeOwnFlyoutWatched");

    // #304: a flyout Isotope created (a flyout element's, a command bar flyout's), which it may take out of a slot while
    // it is open, as it did before; any other open flyout (a setter's) keeps the slot until it closes.
    private static readonly AttachedProperty<bool> IsotopeCreatedProperty =
        AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, bool>("IsotopeCreatedFlyout");

    // The install waiting for an open flyout of someone else's to close (one per flyout; a later one replaces it).
    private static readonly AttachedProperty<Action?> PendingInstallProperty =
        AvaloniaProperty.RegisterAttached<Owner, AvaloniaObject, Action?>("IsotopePendingFlyoutInstall");

    internal static T MarkCreated<T>(T flyout) where T : FlyoutBase
    {
        flyout.SetValue(IsotopeCreatedProperty, true);
        return flyout;
    }

    /// <summary>Whether <paramref name="flyout"/> is open and someone else's (a setter's), so it keeps its slot (#304).</summary>
    internal static bool IsOpenAndNotOurs(FlyoutBase? flyout) => flyout is { IsOpen: true } && !flyout.GetValue(IsotopeCreatedProperty);

    /// <summary>
    /// Runs <paramref name="install"/> when <paramref name="open"/> closes, if <paramref name="stillWanted"/> then: an
    /// install skipped for a setter's open flyout, which a later render might not come to do (#304).
    /// </summary>
    internal static void InstallWhenClosed(FlyoutBase open, Func<bool> stillWanted, Action install)
    {
        bool hooked = open.GetValue(PendingInstallProperty) is not null;
        open.SetValue(PendingInstallProperty, () => { if (stillWanted()) install(); });
        if (hooked) return;
        void OnClosed(object? sender, EventArgs e)
        {
            open.Closed -= OnClosed;
            var pending = open.GetValue(PendingInstallProperty);
            open.ClearValue(PendingInstallProperty);
            pending?.Invoke();
        }
        open.Closed += OnClosed;
    }

    private static AttachedProperty<Installed?> PropertyOf(Slot slot) => slot switch
    {
        Slot.Attached => AttachedSlotProperty,
        Slot.Context => ContextSlotProperty,
        _ => OwnSlotProperty,
    };

    /// <summary>What this sync made for <paramref name="control"/>'s <paramref name="slot"/>, or null.</summary>
    internal static Installed? InstalledOn(Control control, Slot slot) => control.GetValue(PropertyOf(slot));

    // In the attached slot, the flyout element around the target describes the flyout. In the context slot and a button's
    // own, a flyout element is content like any other element: it is mounted as itself, a target with its own flyout
    // (upstream's CreateFlyoutFromElement).
    private static FlyoutElement? FlyoutOf(Slot slot, Element? spec) => slot == Slot.Attached ? spec as FlyoutElement : null;

    private static MenuFlyoutElement? MenuFlyoutOf(Slot slot, Element? spec) => slot == Slot.Attached ? spec as MenuFlyoutElement : null;

    // Whether the attached slot's element is a flyout element around the control, not the .AttachedFlyout(...) modifier's (#250).
    private static bool IsWrapper(Slot slot, Element? spec) => FlyoutOf(slot, spec) is not null || MenuFlyoutOf(slot, spec) is not null;

    /// <summary>A menu flyout is described by its items; any other element is a flyout's content.</summary>
    private static bool IsMenu(Slot slot, Element spec) => spec is MenuFlyoutContentElement || MenuFlyoutOf(slot, spec) is not null;

    /// <summary>The content of a flyout of elements: a flyout's, a content flyout's, else the element itself (upstream's).</summary>
    private static Element ContentOf(Slot slot, Element spec) => (FlyoutOf(slot, spec), spec) switch
    {
        ({ } f, _) => f.Content ?? throw new ArgumentException("A Flyout's Content can't be null.", nameof(spec)),
        (_, ContentFlyoutElement c) => c.Content ?? throw new ArgumentException("A ContentFlyout's Content can't be null.", nameof(spec)),
        _ => spec,
    };

    private static MenuFlyoutItemBase[] ItemsOf(Element spec) => spec switch
    {
        MenuFlyoutElement m => m.Items ?? throw new ArgumentException("A MenuFlyout's Items can't be null.", nameof(spec)),
        MenuFlyoutContentElement c => c.Items ?? throw new ArgumentException("MenuItems' Items can't be null.", nameof(spec)),
        _ => throw new InvalidOperationException(spec.GetType().Name + " isn't a menu."),
    };

    private static PlacementMode? PlacementOf(Slot slot, Element? spec) => (FlyoutOf(slot, spec), spec) switch
    {
        ({ } f, _) => f.Placement,
        (_, ContentFlyoutElement c) => c.Placement,
        (_, MenuFlyoutContentElement m) => m.Placement,
        _ => null,
    };

    /// <summary>
    /// Makes the flyout <paramref name="newSpec"/> describes the content of <paramref name="control"/>'s
    /// <paramref name="slot"/>: made on first use, updated in place, and taken off when <paramref name="newSpec"/> is null.
    /// <paramref name="oldSpec"/> is the last render's element (for a replaced target, the replaced one's), for the one-shot
    /// <see cref="FlyoutElement.IsOpen"/>; the content is diffed against what the slot holds, which a mount of the same
    /// control may have written already (a handler that replaced its control).
    /// </summary>
    internal static void Apply(Reconciler reconciler, Control control, Slot slot, Element? oldSpec, Element? newSpec, Action requestRerender)
    {
        var property = PropertyOf(slot);
        var installed = control.GetValue(property);
        if (newSpec is null)
        {
            if (installed is not null) Release(reconciler, control, slot);
            return;
        }
        if (slot == Slot.Own && !control.GetValue(OwnSlotWatchedProperty)) WatchOwn(control);
        var menu = IsMenu(slot, newSpec);
        if (installed is not null && (installed.IsMenu != menu || IsWrapper(slot, installed.Current) != IsWrapper(slot, newSpec)))
        {
            // Another kind of flyout in the slot, or the attached slot passing between a flyout element around the control
            // and the .AttachedFlyout(...) modifier (#250): the last one goes, with its content, so neither's state, setters
            // or callbacks carry over to the other's flyout.
            Release(reconciler, control, slot);
            installed = null;
        }
        // What the slot was last written with, for the content's diff and the placements to clear.
        var previous = installed?.Current ?? oldSpec;
        // The same menu again, still in its slot (or, for a button's own, out of it while another flyout holds it, which
        // the watch fills when it is emptied): nothing to write (the context menu's skip, #26).
        if (installed is not null && menu && ReferenceEquals(previous, newSpec) && newSpec is MenuFlyoutContentElement
            && (slot == Slot.Own || ReferenceEquals(SlotFlyout(control, slot), installed.Flyout)))
            return;
        if (menu)
        {
            var items = ItemsOf(newSpec);
            if (installed is null)
            {
                installed = Create(new MenuFlyout(), slot);
                control.SetValue(property, installed);
            }
            MenuItemsSync.Sync(ItemsList.Of(((MenuFlyout)installed.Flyout).Items), items);
        }
        else
        {
            var newContent = ContentOf(slot, newSpec);
            if (installed is null)
            {
                // The content first: content that fails to mount leaves nothing in the slot.
                var mounted = reconciler.ReconcileFlyoutContent(control, null, newContent, null, requestRerender);
                installed = Create(new Flyout(), slot);
                installed.Content = mounted;
                ((Flyout)installed.Flyout).Content = mounted;
                control.SetValue(property, installed);
            }
            else
            {
                // Nothing to diff the content against when the last element was another kind's (or there was none).
                var oldContent = installed.Content is not null && previous is not null && !IsMenu(slot, previous) ? ContentOf(slot, previous) : null;
                var next = reconciler.ReconcileFlyoutContent(control, oldContent, newContent, installed.Content, requestRerender);
                if (!ReferenceEquals(next, installed.Content))
                {
                    installed.Content = next;
                    ((Flyout)installed.Flyout).Content = next;
                }
            }
        }
        installed.Current = newSpec;
        if (slot == Slot.Own)
        {
            // Written before the modifiers and the setters, whose flyouts win and keep the slot: the button's own takes
            // another flyout's place only when it comes (on mount, or after a render without one), and never an open one,
            // since Avalonia hides an open flyout when the slot changes. An emptied slot is filled at once (WatchOwn).
            var current = SlotFlyout(control, slot);
            if (current is null || (oldSpec is null && !current.IsOpen)) Install(control, slot, installed.Flyout);
        }
        // As the other modifiers, it is written before the control's setters (#304), so a flyout a setter assigns wins. It
        // doesn't take the place of a setter's open one, since Avalonia hides an open flyout when the slot changes and the
        // setter would put it back closed: it goes in once that one closes, if the slot still holds it.
        else if (SlotFlyout(control, slot) is { } open && IsOpenAndNotOurs(open))
            InstallWhenClosed(open,
                () => ReferenceEquals(SlotFlyout(control, slot), open) && ReferenceEquals(InstalledOn(control, slot), installed),
                () => Install(control, slot, installed.Flyout));
        else Install(control, slot, installed.Flyout);
        if (installed.Flyout is PopupFlyoutBase popup)
        {
            if (PlacementOf(slot, newSpec) is { } placement)
            {
                if (popup.Placement != placement) popup.Placement = placement;
            }
            // Cleared only when the last render set it, so a placement a setter writes isn't cleared and written again.
            else if (PlacementOf(slot, previous) is not null) popup.ClearValue(PopupFlyoutBase.PlacementProperty);
            var showMode = FlyoutOf(slot, newSpec)?.ShowMode;
            if (showMode is { } mode)
            {
                if (popup.ShowMode != mode) popup.ShowMode = mode;
            }
            else if (FlyoutOf(slot, previous)?.ShowMode is not null) popup.ClearValue(PopupFlyoutBase.ShowModeProperty);
        }
        if (FlyoutOf(slot, newSpec) is { } flyout)
        {
            Reconciler.ApplySettersNow(flyout.Setters, (Flyout)installed.Flyout); // before it opens
            if (flyout.IsOpen && oldSpec is not FlyoutElement { IsOpen: true }) Open(control, slot, installed);
        }
        else if (MenuFlyoutOf(slot, newSpec) is { } menuFlyout)
            Reconciler.ApplySettersNow(menuFlyout.Setters, (MenuFlyout)installed.Flyout); // before it opens
    }

    private static Installed Create(FlyoutBase flyout, Slot slot)
    {
        var installed = new Installed(MarkCreated(flyout), slot);
        // Raised after what opened or closed the flyout, through the slot's element current then, and not once the flyout is
        // taken off: a render's IsOpen opens it during the render, and Avalonia closes it when its target leaves the tree,
        // which a render that unmounts the target does before it takes the flyout off.
        flyout.Opened += (_, _) => Dispatcher.UIThread.Post(() => installed.CurrentFlyout?.OnOpened?.Invoke());
        flyout.Closed += (_, _) => Dispatcher.UIThread.Post(() => installed.CurrentFlyout?.OnClosed?.Invoke());
        return installed;
    }

    /// <summary>
    /// Takes the flyout off <paramref name="control"/>'s <paramref name="slot"/>, when its element goes or the control is
    /// unmounted: closes it (without <c>OnClosed</c>), unmounts its content, and clears the slot if it still holds it.
    /// </summary>
    internal static void Release(Reconciler reconciler, Control control, Slot slot)
    {
        var property = PropertyOf(slot);
        if (control.GetValue(property) is not { } installed) return;
        control.ClearValue(property);
        installed.Current = null;
        if (installed.PendingOpen is { } pending)
        {
            control.Loaded -= pending;
            installed.PendingOpen = null;
        }
        if (installed.Flyout.IsOpen) installed.Flyout.Hide();
        if (installed.Content is { } content)
        {
            installed.Content = null;
            ((Flyout)installed.Flyout).Content = null;
            reconciler.UnmountFlyoutContent(content);
        }
        if (ReferenceEquals(SlotFlyout(control, slot), installed.Flyout)) ClearSlot(control, slot);
    }

    /// <summary>Takes all of <paramref name="control"/>'s flyouts off, when it is unmounted.</summary>
    internal static void ReleaseAll(Reconciler reconciler, Control control)
    {
        // A button's own first, so that releasing the attached slot's, which shares its property, doesn't put it back (the
        // reconciler releases a command bar flyout after this, for the same reason).
        Release(reconciler, control, Slot.Own);
        Release(reconciler, control, Slot.Attached);
        Release(reconciler, control, Slot.Context);
    }

    // A flyout element around the button (or a command bar flyout) is taken off after the button's update, as it is written
    // with the modifiers, and may be released while it is open, when the button's own flyout stepped aside for it: the
    // property is left empty, and a skipped render (the same element) wouldn't fill it. The button's own goes back as soon
    // as the property is emptied, while its element has one (#226).
    private static void WatchOwn(Control control)
    {
        control.SetValue(OwnSlotWatchedProperty, true);
        var property = OwnFlyoutProperty(control);
        control.PropertyChanged += (_, e) =>
        {
            if (e.Property == property && e.NewValue is null && control.GetValue(OwnSlotProperty) is { } installed)
                control.SetValue(property, installed.Flyout);
        };
    }

    // The Avalonia property a drop-down or split button's own flyout is written to.
    private static StyledProperty<FlyoutBase?> OwnFlyoutProperty(Control control) => control switch
    {
        Button => Button.FlyoutProperty,
        SplitButton => SplitButton.FlyoutProperty,
        _ => throw new InvalidOperationException(control.GetType().Name + " has no Flyout of its own."),
    };

    // The flyout in the slot now, whoever put it there. A button's own slot and the attached one are the same property.
    private static FlyoutBase? SlotFlyout(Control control, Slot slot) => slot switch
    {
        Slot.Context => control.ContextFlyout,
        _ => control switch
        {
            Button button => button.Flyout,
            SplitButton split => split.Flyout,
            _ => FlyoutBase.GetAttachedFlyout(control),
        },
    };

    // A button's own Flyout, which its click opens; else the attached flyout, which only IsOpen opens (upstream's slots);
    // or the context flyout. The own slot is only ever a button's.
    private static void Install(Control control, Slot slot, FlyoutBase flyout)
    {
        if (ReferenceEquals(SlotFlyout(control, slot), flyout)) return;
        switch (slot, control)
        {
            case (Slot.Context, _):
                control.ContextFlyout = flyout;
                break;
            case (_, Button button):
                button.Flyout = flyout;
                break;
            case (_, SplitButton split):
                split.Flyout = flyout;
                break;
            default:
                FlyoutBase.SetAttachedFlyout(control, flyout);
                break;
        }
    }

    private static void ClearSlot(Control control, Slot slot)
    {
        switch (slot, control)
        {
            case (Slot.Context, _):
                control.ClearValue(Control.ContextFlyoutProperty);
                break;
            case (_, Button button):
                button.ClearValue(Button.FlyoutProperty);
                break;
            case (_, SplitButton split):
                split.ClearValue(SplitButton.FlyoutProperty);
                break;
            default:
                control.ClearValue(FlyoutBase.AttachedFlyoutProperty);
                break;
        }
    }

    // Shown at the target now if it is loaded, else once it is, if the slot's element still asks for it then (a render in
    // between may have set IsOpen back to false, taken the flyout off, or unmounted the control).
    private static void Open(Control control, Slot slot, Installed installed)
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
            if (ReferenceEquals(control.GetValue(PropertyOf(slot)), installed) && installed.CurrentFlyout is { IsOpen: true })
                installed.Flyout.ShowAt(control);
        };
        installed.PendingOpen = onLoaded;
        control.Loaded += onLoaded;
    }
}

public sealed partial class Reconciler
{
    private sealed class FlyoutContentOwner;

    // On a flyout's content, the control the flyout is on: the content isn't that control's child (it is the flyout
    // presenter's while the flyout is open), so the walks that must see it as part of its control (the dirty path, the
    // context check) go through this, as an element tooltip's do (Reconciler.ToolTip.cs).
    private static readonly AttachedProperty<Control?> FlyoutContentOwnerProperty =
        AvaloniaProperty.RegisterAttached<FlyoutContentOwner, Control, Control?>("IsotopeFlyoutContentOwner");

    /// <summary>The content of the flyouts of elements this reconciler mounted on <paramref name="control"/>: none to three.</summary>
    internal static IEnumerable<Control> OwnedFlyoutContentsOf(UIElement control)
    {
        if (FlyoutSlots.InstalledOn(control, FlyoutSlots.Slot.Own)?.Content is { } own) yield return own; // #256
        if (FlyoutSlots.InstalledOn(control, FlyoutSlots.Slot.Attached)?.Content is { } attached) yield return attached;
        if (FlyoutSlots.InstalledOn(control, FlyoutSlots.Slot.Context)?.Content is { } context) yield return context;
    }

    /// <summary>
    /// Mounts, updates or replaces a flyout's content for <paramref name="owner"/>, as an element tooltip's slot, and
    /// returns the control it holds afterwards.
    /// </summary>
    internal Control? ReconcileFlyoutContent(Control owner, Element? oldContent, Element newContent, Control? existing, Action requestRerender)
    {
        var next = ReconcileSlot(existing is null ? null : oldContent, newContent, existing, requestRerender);
        if (!ReferenceEquals(existing, next))
        {
            existing?.ClearValue(FlyoutContentOwnerProperty);
            next?.SetValue(FlyoutContentOwnerProperty, owner);
        }
        return next;
    }

    /// <summary>Unmounts a flyout's content, when its flyout is taken off.</summary>
    internal void UnmountFlyoutContent(Control content)
    {
        content.ClearValue(FlyoutContentOwnerProperty);
        UnmountChild(content);
    }

    /// <summary>
    /// Writes the flyouts the modifiers describe (#225), after the control's other modifiers: the context flyout, and the
    /// flyout a <see cref="FlyoutElement"/> or <see cref="MenuFlyoutElement"/> around the element gives it, else the
    /// <c>.AttachedFlyout(...)</c> modifier's (#250). <paramref name="oldDecorator"/> is the last render's flyout element, also
    /// when the control is new because its target couldn't be updated.
    /// </summary>
    private void ApplyFlyouts(UIElement control, Element? oldDecorator, ElementModifiers? oldM, ElementModifiers? newM, Action requestRerender)
    {
        var oldContext = oldM?.ContextFlyout;
        var newContext = newM?.ContextFlyout;
        if (oldContext is not null || newContext is not null)
            FlyoutSlots.Apply(this, control, FlyoutSlots.Slot.Context, oldContext, newContext, requestRerender);
        var oldAttached = oldDecorator ?? AttachedFlyoutOf(oldM);
        var newAttached = newM?.DecoratorFlyout ?? AttachedFlyoutOf(newM);
        if (oldAttached is not null || newAttached is not null)
            FlyoutSlots.Apply(this, control, FlyoutSlots.Slot.Attached, oldAttached, newAttached, requestRerender);
    }

    /// <summary>
    /// What <c>.AttachedFlyout(...)</c> puts in the attached slot (#250), or null: nothing when a flyout element around the
    /// control (a flyout, a menu flyout or a command bar flyout) writes that slot, which wins. In the attached slot a flyout
    /// element describes the flyout itself, so one given to the modifier is put in a content flyout: it is the content, a
    /// target with a flyout of its own, as any other element there is (upstream's CreateFlyoutFromElement).
    /// </summary>
    private static Element? AttachedFlyoutOf(ElementModifiers? m) => m switch
    {
        null or { CommandBarFlyout: not null } or { DecoratorFlyout: not null } => null,
        { AttachedFlyout: { } flyout } when IsDecorator(flyout) => new ContentFlyoutElement(flyout),
        _ => m.AttachedFlyout,
    };

    /// <summary>The flyout element (a command bar flyout, a flyout or a menu flyout) a modifier set carries, or null.</summary>
    private static Element? DecoratorOf(ElementModifiers? m) => (Element?)m?.CommandBarFlyout ?? m?.DecoratorFlyout;

    /// <summary>The target a flyout element wraps.</summary>
    private static Element TargetOf(Element decorator) => decorator switch
    {
        CommandBarFlyoutElement cbf => cbf.Target ?? throw new ArgumentException("A CommandBarFlyout's Target can't be null.", nameof(decorator)),
        FlyoutElement f => f.Target ?? throw new ArgumentException("A Flyout's Target can't be null.", nameof(decorator)),
        MenuFlyoutElement m => m.Target ?? throw new ArgumentException("A MenuFlyout's Target can't be null.", nameof(decorator)),
        _ => throw new InvalidOperationException(decorator.GetType().Name + " isn't a flyout element."),
    };

    private static bool IsDecorator(Element element) => element is CommandBarFlyoutElement or FlyoutElement or MenuFlyoutElement;
}
