using System.Collections.Concurrent;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Isotope.UI.Core.V1Protocol.Descriptor;

namespace Isotope.UI.Core;

/// <summary>
/// Binds a <see cref="Command"/> to the button family (#29), as upstream's <c>Core/CommandBindings.cs</c> (tier 3: it
/// writes WinUI's keyboard accelerators and access keys), mapped to Avalonia's <see cref="ICommand"/>: the button's
/// <c>Command</c> is an adapter whose <see cref="ICommand.CanExecute"/> is <see cref="Command.IsEnabled"/>, so Avalonia
/// disables the button itself, and whose <see cref="ICommand.Execute"/> runs the current render's command.
/// </summary>
/// <remarks>
/// As upstream's: an explicit callback (<c>OnClick</c>, a toggle callback) wins over the command's action; the
/// command's <see cref="Command.Description"/> is the tooltip and help text, and its
/// <see cref="Command.Accelerator"/> the keyboard shortcut (<see cref="AcceleratorScope"/>: live only while the button is
/// on screen, run when the focused control doesn't use the key, and clicking the button, so a toggle toggles); the
/// metadata is written when it changes, never for a change of the delegates alone. Unlike upstream's: the access key isn't written (Avalonia's come
/// from an underscore in the content); the tooltip is written with the tooltip modifier, as one value whose modifier
/// wins (<c>Reconciler.ApplyModifiers</c>), so either can come and go; and only what the command wrote is cleared when
/// it goes.
/// <para>A control library's generated wrapper of a <see cref="Button"/>-derived control gets a <c>Command</c> too (#299, as
/// upstream's): its descriptor calls <see cref="BindCommand"/>, and its click handler <see cref="EffectiveCallback"/> and
/// <see cref="Invoke"/>.</para>
/// </remarks>
public static class CommandBindings
{
    /// <summary>
    /// Runs <see cref="Command.Execute"/>, or starts <see cref="Command.ExecuteAsync"/> without awaiting it. A command with
    /// neither does nothing. This is what a click on <c>Button(Command)</c> runs. It doesn't check
    /// <see cref="Command.IsEnabled"/>: a control bound with <see cref="BindCommand"/> is disabled while the command can't run.
    /// The task <see cref="Command.ExecuteAsync"/> returns isn't awaited, so an exception it ends with isn't observed:
    /// handle errors inside the command.
    /// </summary>
    /// <param name="cmd">The command to run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cmd"/> is <see langword="null"/>.</exception>
    public static void Invoke(Command cmd)
    {
        ArgumentNullException.ThrowIfNull(cmd);
        if (cmd.Execute is not null) cmd.Execute();
        else if (cmd.ExecuteAsync is not null) _ = cmd.ExecuteAsync();
    }

    /// <summary>A non-null delegate when <paramref name="cmd"/> has an action to run.</summary>
    internal static Delegate? Invokable(Command? cmd) =>
        cmd is null ? null : (Delegate?)cmd.Execute ?? cmd.ExecuteAsync;

    /// <summary>
    /// The callback a click runs: <paramref name="userCallback"/> when there is one, else the command's
    /// <see cref="Command.Execute"/> or <see cref="Command.ExecuteAsync"/>, else <see langword="null"/>. A command with neither
    /// only carries metadata, so it counts as no callback. Use it as the click event's subscription gate next to a handler
    /// that calls the user callback when there is one and <see cref="Invoke"/> otherwise, so the gate and the handler agree.
    /// </summary>
    /// <param name="userCallback">The element's own click callback, or <see langword="null"/>.</param>
    /// <param name="cmd">The element's command, or <see langword="null"/>.</param>
    /// <returns>The delegate a click runs, or <see langword="null"/> when a click does nothing.</returns>
    public static Delegate? EffectiveCallback(Delegate? userCallback, Command? cmd) =>
        userCallback ?? Invokable(cmd);

    /// <summary>Whether two commands render the same: every member but the delegates (upstream's comparison).</summary>
    internal static bool CommandsEqual(Command? a, Command? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return a.Label == b.Label
            && a.IsEnabled == b.IsEnabled
            && a.Description == b.Description
            && a.AccessKey == b.AccessKey
            && Equals(a.Icon, b.Icon)
            && Equals(a.Accelerator, b.Accelerator);
    }

    /// <summary>
    /// The command whose description an element's control shows (its tooltip and help text): that of an element whose
    /// descriptor has a <see cref="BindCommand"/> entry that applies the description, none for one whose entry doesn't
    /// (a record derived from a button's too), else a button-family element's. Otherwise null.
    /// </summary>
    internal static Command? CommandOf(Element? element)
    {
        if (element is null) return null;
        // No BindCommand yet: the common case costs nothing.
        if (!BoundCommands.IsEmpty && BoundCommandOf(element.GetType()) is { } getCommand) return getCommand(element);
        return BuiltInCommandOf(element);
    }

    private static Command? BuiltInCommandOf(Element element) => element switch
    {
        ButtonElement b => b.Command,
        ToggleButtonElement t => t.Command,
        RepeatButtonElement r => r.Command,
        HyperlinkButtonElement h => h.Command,
        SplitButtonElement s => s.Command,
        ToggleSplitButtonElement ts => ts.Command,
        _ => null,
    };

    // For each element type whose descriptor has a BindCommand entry, how to read the command whose description it shows:
    // NoDescription for an entry that doesn't apply it (#305: a record derived from a button's shows none either).
    private static readonly ConcurrentDictionary<Type, Func<Element, Command?>> BoundCommands = new();

    private static readonly Func<Element, Command?> NoDescription = static _ => null;

    // For each element type looked up, the entry of the nearest bound type it is or derives from (a record derived from a
    // bound one mounts through its base's descriptor), or null. Cleared when an entry changes.
    private static readonly ConcurrentDictionary<Type, Func<Element, Command?>?> ResolvedCommands = new();

    private static Func<Element, Command?>? BoundCommandOf(Type type) => ResolvedCommands.GetOrAdd(type, static t =>
    {
        for (var at = t; at is not null && at != typeof(Element); at = at.BaseType)
            if (BoundCommands.TryGetValue(at, out var getCommand)) return getCommand;
        return null;
    });

    /// <summary>
    /// Adds a descriptor entry that applies the element's <see cref="Command"/> to the button as <c>Button(Command)</c> does
    /// (#299, upstream's <c>BindCommand</c>): the button is disabled while <see cref="Command.IsEnabled"/> is false, the
    /// command's description is its tooltip and help text, and its accelerator is a keyboard shortcut. The adapter and the
    /// shortcut are written again only when a rendered member of the command changes, and the shortcut is cleared when it
    /// goes if nothing else replaced it. The tooltip and help text are written by the reconciler, each as one value with the
    /// <c>.ToolTip(...)</c> or <c>.HelpText(...)</c> modifier, the modifier's first: a value something else wrote is left
    /// in place when the command's would clear it, or come back in place of the modifier's.
    /// </summary>
    /// <remarks>
    /// The button is disabled through its <c>Command</c>, an adapter whose <see cref="ICommand.CanExecute"/> is
    /// <see cref="Command.IsEnabled"/> and whose <see cref="ICommand.Execute"/> does nothing. The click isn't part of this
    /// entry: wire the control's <c>Click</c> through <see cref="EffectiveCallback"/> and <see cref="Invoke"/>, as generated
    /// wrappers do. Unlike upstream's, no access key is written: Avalonia's come from an underscore in the content.
    /// <para>The adapter is the button's own <c>Command</c>, so while the element has a <see cref="Command"/>, an
    /// <see cref="ICommand"/> written to that property another way (a <c>.Set(...)</c>, or a member a
    /// <c>[WrapAlias]</c> maps to it) is replaced, or replaces the adapter: use one or the other. With no
    /// <see cref="Command"/>, nothing is written there.</para>
    /// <para>Whether the description is the tooltip is recorded for <typeparamref name="TElement"/> (and records derived
    /// from it), so the last <see cref="BindCommand"/> for an element type decides it for every descriptor of that type (a
    /// generated wrapper has one).</para>
    /// </remarks>
    /// <typeparam name="TElement">The element record type.</typeparam>
    /// <typeparam name="TControl">The button type.</typeparam>
    /// <param name="descriptor">The descriptor to add the entry to.</param>
    /// <param name="getCommand">Reads the command from the element; <see langword="null"/> when there is none.</param>
    /// <param name="applyDescription">When <see langword="false"/>, the command's description isn't the tooltip or help
    /// text. Pass <see langword="false"/> when the control already shows it.</param>
    /// <returns><paramref name="descriptor"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> or <paramref name="getCommand"/> is
    /// <see langword="null"/>.</exception>
    public static ControlDescriptor<TElement, TControl> BindCommand<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> descriptor,
        Func<TElement, Command?> getCommand,
        bool applyDescription = true)
        where TElement : Element
        where TControl : Button, new()
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(getCommand);
        // The tooltip and help text are written with the modifiers' (CommandOf), as a button's are.
        BoundCommands[typeof(TElement)] = applyDescription ? e => e is TElement t ? getCommand(t) : null : NoDescription;
        ResolvedCommands.Clear();
        return descriptor.OneWayCommand(Button.CommandProperty, getCommand, hasUserCallback: null);
    }

    /// <summary>Avalonia's gesture for an accelerator.</summary>
    internal static KeyGesture? Gesture(KeyboardAcceleratorData? accelerator) =>
        accelerator is null ? null : new KeyGesture(accelerator.Key, accelerator.Modifiers);

    /// <summary>
    /// The command entry of a button's descriptor: on mount, and on an update whose command renders differently, the
    /// control's <c>Command</c> adapter, its enabled state and the command's shortcut. <paramref name="hasUserCallback"/>
    /// says whether the element's own callback takes the click instead of the command's action.
    /// </summary>
    internal static ControlDescriptor<TElement, TControl> OneWayCommand<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> d,
        Func<TElement, Command?> getCommand,
        Func<TElement, bool> hasUserCallback)
        where TElement : Element
        where TControl : Button, new()
        => d.OneWayCommand(Button.CommandProperty, getCommand, hasUserCallback);

    /// <summary>
    /// The command entry of a split button's descriptor (#226), as a button's: Avalonia's <see cref="SplitButton"/> isn't a
    /// <see cref="Button"/>, but it has the same <c>Command</c> (run by its primary part, after its <c>Click</c>) and is
    /// disabled while that can't run.
    /// </summary>
    internal static ControlDescriptor<TElement, TControl> OneWaySplitButtonCommand<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> d,
        Func<TElement, Command?> getCommand,
        Func<TElement, bool> hasUserCallback)
        where TElement : Element
        where TControl : SplitButton, new()
        => d.OneWayCommand(SplitButton.CommandProperty, getCommand, hasUserCallback);

    // hasUserCallback null: the control's click handler runs the command, so the adapter only enables the control.
    private static ControlDescriptor<TElement, TControl> OneWayCommand<TElement, TControl>(
        this ControlDescriptor<TElement, TControl> d,
        StyledProperty<ICommand?> commandProperty,
        Func<TElement, Command?> getCommand,
        Func<TElement, bool>? hasUserCallback)
        where TElement : Element
        where TControl : Control, new()
        => d.ImperativeBridged(
            mount: (_, c, e) => Apply(c, commandProperty, null, getCommand(e), getCommand, hasUserCallback),
            update: (_, c, o, n) =>
            {
                var oldCmd = getCommand(o);
                var newCmd = getCommand(n);
                if (!CommandsEqual(oldCmd, newCmd))
                    Apply(c, commandProperty, oldCmd, newCmd, getCommand, hasUserCallback);
            });

    private sealed class CommandOwner;

    // The adapter this binding set as a button's Command.
    private static readonly AttachedProperty<ElementCommand?> AdapterProperty =
        AvaloniaProperty.RegisterAttached<CommandOwner, Control, ElementCommand?>("IsotopeCommand");

    private static void Apply<TElement>(Control c, StyledProperty<ICommand?> commandProperty, Command? oldCmd, Command? newCmd,
        Func<TElement, Command?> getCommand, Func<TElement, bool>? hasUserCallback) where TElement : Element
    {
        if (newCmd is null)
        {
            if (c.GetValue(AdapterProperty) is { } gone && ReferenceEquals(c.GetValue(commandProperty), gone)) c.ClearValue(commandProperty);
            c.ClearValue(AdapterProperty);
            ClearAccelerator(c, oldCmd);
            return;
        }
        if (c.GetValue(AdapterProperty) is not { } adapter)
        {
            adapter = new ElementCommand(c, e => e is TElement t ? getCommand(t) : null,
                hasUserCallback is null ? null : e => e is TElement t && hasUserCallback(t));
            c.SetValue(AdapterProperty, adapter);
        }
        // Its enabled state first: Avalonia asks CanExecute when the command is set.
        adapter.SetCanExecute(newCmd.IsEnabled);
        if (!ReferenceEquals(c.GetValue(commandProperty), adapter)) c.SetValue(commandProperty, adapter);

        // The shortcut fires only while the button is on screen (#196, AcceleratorScope).
        if (!Equals(oldCmd?.Accelerator, newCmd.Accelerator))
        {
            if (Gesture(newCmd.Accelerator) is { } gesture) AcceleratorScope.Set(c, gesture);
            else if (Equals(AcceleratorScope.Get(c), Gesture(oldCmd?.Accelerator))) AcceleratorScope.Set(c, null);
        }
        // The description is the tooltip and help text: the reconciler writes them with the modifiers of the same name
        // (CommandOf, #29, #305), as one value each.
    }

    // Clears only the shortcut the old command set, if nothing else has replaced it since.
    private static void ClearAccelerator(Control c, Command? oldCmd)
    {
        if (Gesture(oldCmd?.Accelerator) is { } gesture && Equals(AcceleratorScope.Get(c), gesture))
            AcceleratorScope.Set(c, null);
    }

    /// <summary>
    /// The <see cref="ICommand"/> a button with a <see cref="Command"/> holds: enabled while the command is, running the
    /// command its control's current element carries unless the element's own callback takes the click. With no
    /// <paramref name="hasUserCallback"/>, it runs nothing: the control's click handler runs the command (<see cref="BindCommand"/>).
    /// </summary>
    private sealed class ElementCommand(Control owner, Func<Element, Command?> getCommand, Func<Element, bool>? hasUserCallback) : ICommand
    {
        private bool _canExecute = true;

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => _canExecute;

        public void Execute(object? parameter)
        {
            if (hasUserCallback is null || Reconciler.GetMountedElement(owner) is not { } live || hasUserCallback(live)) return;
            if (getCommand(live) is { } cmd) Invoke(cmd);
        }

        internal void SetCanExecute(bool value)
        {
            if (_canExecute == value) return;
            _canExecute = value;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
