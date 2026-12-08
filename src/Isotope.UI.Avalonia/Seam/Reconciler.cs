using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Microsoft.Extensions.Logging;

namespace Isotope.UI.Core;

/// <summary>
/// Turns elements into Avalonia controls and keeps them in step across renders. Written for Avalonia; the
/// members upstream's engine files call (<c>Mount</c>, <c>UpdateChildTracked</c>, <c>UnmountChild</c>,
/// <c>CanUpdate</c>, the skip and exit-transition members, component nodes) keep upstream's names and
/// contracts, so <c>ChildReconciler</c> and <c>KeyedListDiff</c> compile and run unmodified.
/// </summary>
/// <remarks>
/// A minimal reconciler: it mounts the elements in <c>Seam/Element.cs</c>, function, memo and class
/// components (each wrapped in a <see cref="Border"/>, as upstream does), and reconciles container children
/// through upstream's <c>ChildReconciler</c>. Exit transitions, ambient animations, flyouts, gestures and
/// hot reload are tier 3: their members answer "none".
/// </remarks>
public sealed partial class Reconciler
{
    internal readonly ILogger? _logger;
    private readonly ContextScope _contextScope = new();
    private readonly Dictionary<UIElement, ComponentNode> _componentNodes = new(ReferenceEqualityComparer.Instance);
    private readonly List<ComponentNode> _renderStack = new();

    // Controls still in a collection only while an exit transition plays. Exit transitions are tier 3,
    // so nothing adds to this yet; the members that read it keep upstream's contract.
#pragma warning disable CS0649 // never assigned until exit transitions land
    private HashSet<UIElement>? _exitingControls;
#pragma warning restore CS0649

    // The controls on the path from the root to each self-triggered component, and for each the child
    // (or children) the path continues through. Built at the start of a root pass (see Reconcile).
    private HashSet<UIElement>? _dirtyAncestorPath;
    private Dictionary<UIElement, object>? _dirtyPathChildren;

    /// <summary>Number of child elements skipped as unchanged (diagnostics).</summary>
    public int DebugElementsSkipped;

    public Reconciler(ILogger? logger = null) => _logger = logger;

    /// <summary>The host that renders this reconciler's content (an <c>IsotopeHostControl</c> sets itself), or null.</summary>
    internal IContentOwner? Owner { get; init; }

    /// <summary>
    /// Begins a host's root render on <paramref name="ctx"/>, with this reconciler's context scope and owner, as a
    /// component's render begins (the host then calls the root's render function and flushes its effects).
    /// </summary>
    internal void BeginRootRender(RenderContext ctx, Action requestRerender) =>
        ctx.BeginRender(requestRerender, _contextScope, Owner);

    // ════════════════════════════════════════════════════════════════════
    //  Root pass
    // ════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Reconciles a root: mounts <paramref name="newElement"/> when there is no existing control, updates
    /// <paramref name="existingControl"/> in place when it can, and otherwise unmounts the old control and mounts a
    /// replacement. Returns the control that now represents <paramref name="newElement"/>.
    /// </summary>
    public UIElement? Reconcile(Element? oldElement, Element newElement, UIElement? existingControl, Action requestRerender)
    {
        // #320: as upstream's, a frame of the validation render scope around the pass, so what a rule or a form field
        // changes while it mounts, updates or unmounts is announced once the pass is over, and the root render's claims
        // are consumed by the controls this pass mounts.
        using var validationScope = Isotope.UI.Controls.Validation.ValidationRenderScope.BeginReconcile();
        BuildDirtyAncestorPath();
        // A pass that throws tears down what it mounted but never attached (#28).
        var record = BeginRootPass();
        bool completed = false;
        try
        {
            var control = ReconcileSlot(oldElement, newElement, existingControl, requestRerender);
            completed = true;
            return control;
        }
        finally
        {
            try
            {
                EndRootPass(record, completed, existingControl);
            }
            finally
            {
                _dirtyAncestorPath = null;
                _dirtyPathChildren = null;
            }
        }
    }

    private void BuildDirtyAncestorPath()
    {
        foreach (var (control, node) in _componentNodes)
        {
            if (!node.SelfTriggered) continue;
            var path = _dirtyAncestorPath ??= new(ReferenceEqualityComparer.Instance);
            path.Add(control);
            var child = control;
            for (var parent = DirtyPathParent(control, out var viaSideOwner); parent is not null;
                 child = parent, parent = DirtyPathParent(parent, out viaSideOwner))
            {
                var edges = _dirtyPathChildren ??= new(ReferenceEqualityComparer.Instance);
                // An element tooltip (#29) isn't a child of its owner, nor a dialog's body (#144) of its placeholder, nor a
                // flyout's content (#225) of its control, nor (in general) a generated element slot's control (#295) of its
                // owner: the path goes on from the owner, with no edge. A slot isn't a children strategy, which is what
                // reads the edges; the owner's generated update reconciles it whenever the owner isn't skipped.
                if (!viaSideOwner) AddDirtyPathChild(edges, parent, child);
                if (!path.Add(parent)) break; // the rest of the path is already recorded
            }
        }
    }

    private static void AddDirtyPathChild(Dictionary<UIElement, object> edges, UIElement parent, UIElement child)
    {
        if (!edges.TryGetValue(parent, out var existing))
            edges[parent] = child;
        else if (existing is List<UIElement> list)
        {
            if (!list.Contains(child)) list.Add(child);
        }
        else if (!ReferenceEquals(existing, child))
            edges[parent] = new List<UIElement> { (UIElement)existing, child };
    }

    internal bool IsOnDirtyAncestorPath(UIElement? control) =>
        control is not null && _dirtyAncestorPath is { } set && set.Contains(control);

    /// <summary>
    /// The children of <paramref name="parentControl"/> that lead to a self-triggered component, which a
    /// reconcile of that container must descend into even when their elements are unchanged.
    /// </summary>
    internal DirtyChildIndices ResolveDirtyChildIndices(UIElement? parentControl, IChildCollection children)
    {
        if (_dirtyAncestorPath is not { Count: > 0 } path)
            return default;
        if (parentControl is null)
            return DirtyChildIndices.ProbeEachChild;
        if (!path.Contains(parentControl))
            return default;
        if (_dirtyPathChildren is null || !_dirtyPathChildren.TryGetValue(parentControl, out var recorded))
            return default;
        if (recorded is UIElement single)
        {
            int index = children.IndexOf(single);
            return index >= 0 ? DirtyChildIndices.At(index) : DirtyChildIndices.ProbeEachChild;
        }
        var many = (List<UIElement>)recorded;
        var indices = new int[many.Count];
        for (int k = 0; k < many.Count; k++)
        {
            int index = children.IndexOf(many[k]);
            if (index < 0) return DirtyChildIndices.ProbeEachChild;
            indices[k] = index;
        }
        return DirtyChildIndices.AtAll(indices);
    }

    // ════════════════════════════════════════════════════════════════════
    //  Skip decisions
    // ════════════════════════════════════════════════════════════════════

    /// <summary>
    /// True during a force pass: a resource-refresh pass (Theme.NotifyResourcesChanged, #41, Reconciler.Theme.cs). Hot
    /// reload's force pass is tier 3.
    /// </summary>
    internal bool ForceFullRenderActive => _resourceRefreshActive;

    /// <summary>
    /// Whether the child diff must take this element to <see cref="UpdateChildTracked"/> rather than skip it as unchanged:
    /// every element in a resource-refresh pass, and an element that carries a <c>.Validate(...)</c> (#320). An equal
    /// element still has the claim its render made, which only the update's own skip takes (TrackValidation); left behind,
    /// the pass would retire it and the field's verdict with it. A flyout wrapper needs no check: it is never equal to
    /// the last render's unless it is the same instance, which no render judged again. The container-level fast paths
    /// (a memo grid's unchanged cells, a list's unchanged source) skip only reused elements, whose claims weren't made
    /// again either.
    /// </summary>
    internal bool ForceRenderThroughWrapper(Element el)
        => _resourceRefreshActive || el.GetAttached<Isotope.UI.Controls.Validation.ValidationAttached>() is not null;

    // Depth of subtrees being reconciled under an element whose provided values changed since the last
    // pass (a provider added, removed or re-valued). A removed provider leaves the scope empty, so this is
    // what keeps the context checks on for its subtree.
    private int _providerChangeDepth;

    /// <summary>True while any provided context value is in scope, or a provider above changed.</summary>
    internal bool HasActiveContextValues => _contextScope.HasActiveValues || _providerChangeDepth > 0;

    /// <summary>
    /// Whether a structurally unchanged child must still be reconciled because a component under it read a
    /// context value that has changed since.
    /// </summary>
    internal bool ShouldDeclineSkip(UIElement control)
        => HasActiveContextValues && HasConsumedContextChangedInSubtree(control);

    /// <summary>Whether a context value <paramref name="node"/> read in its last render has changed since.</summary>
    private bool HasConsumedContextChanged(ComponentNode node)
    {
        var renderCtx = node.Component?.Context ?? node.Context;
        if (renderCtx is null) return false;
        foreach (var ctxHook in renderCtx.ContextHooks)
        {
            if (!Equals(_contextScope.Read(ctxHook.Context), ctxHook.LastValue))
                return true;
        }
        return false;
    }

    internal bool HasConsumedContextChangedInSubtree(UIElement control)
    {
        if (_componentNodes.TryGetValue(control, out var node) && HasConsumedContextChanged(node))
            return true;
        if (OwnedToolTipOf(control) is { } tip && HasConsumedContextChangedInSubtree(tip)) // #29
            return true;
        if (OwnedDialogBodyOf(control) is { } body && HasConsumedContextChangedInSubtree(body)) // #144
            return true;
        foreach (var content in OwnedFlyoutContentsOf(control)) // #225
            if (HasConsumedContextChangedInSubtree(content)) return true;
        // #295. A slot that is also a child the switch visits (a content control's Content) is walked twice: the answer is
        // the same, and slots are rare.
        foreach (var slotChild in SlotChildrenOf(control))
            if (HasConsumedContextChangedInSubtree(slotChild)) return true;
        switch (control)
        {
            case Avalonia.Controls.Panel panel:
                foreach (var child in panel.Children)
                    if (HasConsumedContextChangedInSubtree(child)) return true;
                return false;
            case Decorator { Child: { } child }:
                return HasConsumedContextChangedInSubtree(child);
            case ContentControl { Content: Control content }:
                return HasConsumedContextChangedInSubtree(content);
            case Avalonia.Controls.Primitives.Popup { Child: { } popupChild }: // #225
                return HasConsumedContextChangedInSubtree(popupChild);
            case TextBlock text: // #65: the controls in its inlines
                var changed = false;
                VisitInlineUI(text, child => changed = changed || HasConsumedContextChangedInSubtree(child));
                return changed;
            // #102: a list box's element items, mounted or still to be: those mounted read a value that changed, or the
            // providers the list box recorded for the items still to mount have changed.
            case Avalonia.Controls.ListBox list when list.GetValue(ReactorAttached.StateProperty)?.ListBoxItems is { } items:
                if (items.Context.IsStale(_contextScope)) return true;
                foreach (var slot in items.Slots)
                    if (slot.Control is { } item && HasConsumedContextChangedInSubtree(item)) return true;
                return false;
            // #121: a lazy stack's mounted rows, and the providers recorded for the rows still to mount.
            case Avalonia.Controls.ItemsControl lazy when lazy.GetValue(ReactorAttached.StateProperty)?.LazyStack is { } rows:
                if (rows.Context.IsStale(_contextScope)) return true;
                foreach (var mounted in rows.Mounted.Values)
                    if (mounted.Control is { } row && HasConsumedContextChangedInSubtree(row)) return true;
                return false;
            default:
                return false;
        }
    }

    /// <summary>Flyout decorators are tier 3: none.</summary>
    internal static bool IsFlyoutDecorator(Element element) => false;

    /// <summary>
    /// Whether a modifier set has a pan, pinch or rotate gesture (#180), a drag source or a drop target (#188). Their
    /// configs compare by reference, so a render with new ones is updated, not skipped; a skip keeps the same ones, which
    /// the control's recognizers already call.
    /// </summary>
    internal static bool HasGestureOrDragSlots(ElementModifiers? m) => m is not null
        && (m.Pan is not null || m.Pinch is not null || m.Rotate is not null || m.DragSource is not null || m.DropTarget is not null);

    /// <summary>Whether a skipped child's keyframe animations were rebuilt (upstream, #1710). Keyframes are tier 3: never.</summary>
    internal static bool KeyframesRebuiltOnSkip(Element oldEl, Element newEl) => false;

    /// <summary>Whether a skipped child's source stamp changed, so its mounted element must be refreshed.</summary>
    internal static bool CallSiteChangedOnSkip(Element oldEl, Element newEl) => oldEl.CallSite != newEl.CallSite;

    /// <summary>
    /// Refreshes a skipped child's mounted element, so event handlers dispatch through the current render's
    /// closures rather than the ones captured when the control was last updated. A wrapper (a flyout element whose callbacks
    /// make the child diff refresh it, #225) is unwrapped, as an update records the element it wraps.
    /// </summary>
    internal void RefreshSkippedChildState(FrameworkElement control, Element oldElement, Element newElement)
        => SetMountedElement(control, Unwrap(newElement, out _));

    // The elements' part of the skip test (UpdateChild): the same element, structurally, and the same modifiers. A skipped
    // element writes nothing to its control.
    private static bool SkipsUnchanged(Element oldInner, ElementModifiers? oldModifiers, Element newInner, ElementModifiers? newModifiers)
        => Element.CanSkipUpdate(oldInner, newInner) && Element.ModifiersEqual(oldModifiers, newModifiers);

    /// <summary>
    /// Whether an update from <paramref name="oldEl"/> to <paramref name="newEl"/> would be skipped as unchanged, by the
    /// elements alone (#311: a test that means to exercise the update path checks it). The reconciler may still update a
    /// skippable element, on a dirty component's path or while resources refresh, never the other way round.
    /// </summary>
    internal bool WouldSkip(Element oldEl, Element newEl)
    {
        if (!CanUpdate(oldEl, newEl)) return false;
        var oldInner = Unwrap(oldEl, out var oldModifiers);
        var newInner = Unwrap(newEl, out var newModifiers);
        return CanUpdateUnwrapped(oldInner, oldModifiers, newInner, newModifiers)
            && SkipsUnchanged(oldInner, oldModifiers, newInner, newModifiers);
    }

    internal bool CanUpdate(Element oldEl, Element newEl)
    {
        oldEl = Unwrap(oldEl, out var oldModifiers);
        newEl = Unwrap(newEl, out var newModifiers);
        // #149, #225: a flyout element (a command bar flyout, a flyout or a menu flyout) is updated as itself, as upstream's
        // decorator is: when its target can't be updated, UpdateChildTracked unmounts the old target and mounts the new one,
        // with the last render's flyout for the one-shot IsOpen.
        if (DecoratorOf(oldModifiers) is { } oldDecorator && DecoratorOf(newModifiers) is { } newDecorator
            && oldDecorator.GetType() == newDecorator.GetType() && oldEl.Key == newEl.Key)
            return true;
        return CanUpdateUnwrapped(oldEl, oldModifiers, newEl, newModifiers);
    }

    private static bool CanUpdateUnwrapped(Element oldEl, ElementModifiers? oldModifiers, Element newEl, ElementModifiers? newModifiers)
    {
        if (oldEl.GetType() != newEl.GetType()) return false;
        if (oldEl.Key != newEl.Key) return false;
        // #49: a panel mounted inside a chrome border, or no longer, is a different control in the slot.
        if (NeedsPanelChrome(oldEl, oldModifiers) != NeedsPanelChrome(newEl, newModifiers)) return false;
        // #91: an icon's data chooses its control (a path icon, a text block, a bitmap icon, an image): another kind is
        // another control in the slot, mounted afresh, as upstream's polymorphic descriptor rebuilds it.
        if (oldEl is IconElement oldIcon && newEl is IconElement newIcon
            && IconElement.KindOf(oldIcon.Data) != IconElement.KindOf(newIcon.Data)) return false;
        if (oldEl is ComponentElement oldComp && newEl is ComponentElement newComp)
            return oldComp.ComponentType == newComp.ComponentType;
        // #282: a function component is its render function's method, as a class component is its type and React's
        // component is its function: another method in the slot mounts afresh, with its own hooks, where upstream matches
        // by position and key only (and the second function ran on the first one's hook state). A lambda created on each
        // render is a new delegate of the same method, so it keeps its state.
        if (oldEl is FuncElement oldFunc && newEl is FuncElement newFunc)
            return SameRenderMethod(oldFunc.RenderFunc, newFunc.RenderFunc);
        if (oldEl is MemoElement oldMemo && newEl is MemoElement newMemo)
            return SameRenderMethod(oldMemo.RenderFunc, newMemo.RenderFunc);
        return true;
    }

    // Set once a delegate's method couldn't be read (trimmed or AOT metadata: the diagnostics' readers catch the same
    // exception): from then on function components match by position and key, as upstream's do. Process-wide, as a
    // fallback per pair would throw on every render of that component.
    private static bool s_renderMethodUnavailable;

    private static bool SameRenderMethod(Delegate oldRender, Delegate newRender)
    {
        if (ReferenceEquals(oldRender, newRender) || s_renderMethodUnavailable) return true;
        try { return RenderMethod(oldRender) == RenderMethod(newRender); }
        catch (NotSupportedException)
        {
            s_renderMethodUnavailable = true;
            return true;
        }
    }

    // A delegate made from another delegate (`pages[i].Invoke`, or `new Func<RenderContext, Element>(page)` from another
    // delegate type) is bound to that one's Invoke, the same method for every page: the function is the inner delegate's.
    private static System.Reflection.MethodInfo RenderMethod(Delegate render)
    {
        var method = render.Method;
        while (render.Target is Delegate inner && method.Name == "Invoke" && method.DeclaringType == inner.GetType())
        {
            render = inner;
            method = render.Method;
        }
        return method;
    }

    // ════════════════════════════════════════════════════════════════════
    //  Exit transitions (tier 3: none play, so removal is immediate)
    // ════════════════════════════════════════════════════════════════════

    internal bool HasExitingControls => _exitingControls is { Count: > 0 };

    internal bool IsExiting(UIElement control) => _exitingControls?.Contains(control) == true;

    internal bool HoldsExitingControlIn(IChildCollection children)
    {
        if (_exitingControls is not { Count: > 0 } exiting) return false;
        foreach (var control in exiting)
            if (children.IndexOf(control) >= 0) return true;
        return false;
    }

    /// <summary>Removes the child at <paramref name="index"/> and unmounts it.</summary>
    internal void RemoveChildWithExitTransition(IChildCollection children, int index)
    {
        var control = children.Get(index);
        children.RemoveAt(index);
        UnmountChild(control);
    }

    /// <summary>
    /// Replaces the child at <paramref name="index"/> with <paramref name="newControl"/> and unmounts the old
    /// one. Returns true only when an exit transition re-inserted the old control, which never happens yet.
    /// </summary>
    internal bool ReplaceChildWithExitTransition(IChildCollection children, int index, UIElement newControl)
    {
        var oldControl = children.Get(index);
        UnmountChild(oldControl);
        // An unmount can take its own control out of the panel (a library's descriptor, as upstream's Win2D canvas, #1742):
        // the new control then goes into the gap, and the sibling now at the index stays.
        children.ReplaceUnmounted(index, oldControl, newControl);
        return false;
    }

    /// <summary>Ambient enter animations are tier 3: nothing plays.</summary>
    internal static void ApplyAmbientEnterAnimation(UIElement container, AnimationKind kind, Reconciler? owner) { }

    // ════════════════════════════════════════════════════════════════════
    //  Diagnostics
    // ════════════════════════════════════════════════════════════════════

    private static long s_perfChanges;

    /// <summary>Counts UI changes for the perf provider's tally.</summary>
    internal static void CountPerfChanges(uint count = 1) => Interlocked.Add(ref s_perfChanges, count);

    /// <summary>
    /// The component whose render output is being rendered or reconciled, for diagnostics that name it
    /// (keyed-list warnings); null outside one. Upstream names it only while devtools publish sources.
    /// </summary>
    internal string? DiagnosticComponent =>
        _renderStack.Count == 0 ? null : Diagnostics.ComponentNames.For(_renderStack[^1].Component, _renderStack[^1].Element);

    /// <summary>A component's name on the perf spans.</summary>
    internal static string PerfComponentName(ComponentNode node, Element? element)
        => node.PerfName ??= Diagnostics.ComponentNames.For(node.Component, element ?? node.Element);

    // ════════════════════════════════════════════════════════════════════
    //  Per-control state
    // ════════════════════════════════════════════════════════════════════

    /// <summary>What the reconciler records on each control it mounts.</summary>
    internal sealed class ReactorState
    {
        /// <summary>The element the control currently represents.</summary>
        public Element? Element;

        /// <summary>The component diagnostic id mapped to this control (0: none).</summary>
        internal long ComponentDiagnosticId;

        /// <summary>Duplicate-key reports already made for this control.</summary>
        internal System.Collections.Concurrent.ConcurrentDictionary<long, int>? KeyedDiagnosticLedger;

        /// <summary>Echo-suppression tokens: change events of the engine's own writes still to drop.</summary>
        internal int EchoSuppressCount;

        /// <summary>Depth of setter scopes (ApplySetters) in which every change event is an echo.</summary>
        internal int EchoSuppressScopeDepth;

        /// <summary>A one-shot predicate that recognizes the echo of a value-diff controlled write.</summary>
        internal Func<object?, bool>? PendingEchoMatch;

        /// <summary>The per-control event payload box (V1 protocol trampolines).</summary>
        internal object? ControlEventState;

        /// <summary>The items-host strategy's state for this control.</summary>
        internal V1Protocol.ItemsHostState? ItemsHostState;

        /// <summary>A list box's element items, mounted as their containers are realised (#102).</summary>
        internal ListBoxItemsState? ListBoxItems;

        /// <summary>A lazy stack's rows, mounted as their containers are realised (#121).</summary>
        internal LazyStackState? LazyStack;

        /// <summary>The ref the element's <c>.Ref(...)</c> pointed at this control (#157), cleared when it unmounts.</summary>
        internal Isotope.UI.Input.ElementRef? Ref;

        /// <summary>The element's latest <c>.OnUnmount(...)</c> (#157), and the reconciler that recorded it.</summary>
        internal Action<UIElement>? UnmountAction;

        internal object? UnmountActionOwner;

        /// <summary>The control's input-event subscriptions (#172), while its element has a handler.</summary>
        internal InputEventHandlers? InputEvents;

        /// <summary>The transforms of the element's scale, rotation and translation (#235), while it has one.</summary>
        internal VisualChannels? Transforms;

        /// <summary>
        /// The verdict a <c>.Validate(field, value, …)</c> on this control's element put in a validation context (#320),
        /// withdrawn when the field moves or the control unmounts.
        /// </summary>
        internal ValidationBindings.AttachedBinding? ValidationAttached;

        /// <summary>
        /// The verdicts of the flyout wrappers' own <c>.Validate(...)</c> calls that the control's element doesn't hold in
        /// <see cref="ValidationAttached"/>, outermost first (#320).
        /// </summary>
        internal ValidationBindings.AttachedBinding?[]? ValidationWrapperAttached;

        /// <summary>The field a form field's editor marks touched when it loses focus (#320).</summary>
        internal ValidationBindings.TouchBinding? ValidationTouch;

        /// <summary>The element's declared opacity transition (#235), merged with the theme's on each attach.</summary>
        internal Avalonia.Animation.DoubleTransition? OpacityTransition;

        /// <summary>The Transitions collection Isotope last wrote on the control (#235), while it holds one.</summary>
        internal Avalonia.Animation.Transitions? WrittenTransitions;

        /// <summary>The control's Transitions under <see cref="WrittenTransitions"/> (#235): its theme's, or its own.</summary>
        internal Avalonia.Animation.Transitions? UnderTransitions;

        /// <summary>Whether <see cref="UnderTransitions"/> is the control's own local value (a <c>.Set(...)</c>'s).</summary>
        internal bool UnderIsLocal;

        /// <summary>The control's own RenderTransform (a local value) that the transforms replaced (#235).</summary>
        internal Avalonia.Media.ITransform? UnderRenderTransform;

        /// <summary>Whether the control's attach event merges its Transitions again (#235).</summary>
        internal bool TransitionsHooked;

        /// <summary>The values the control's table of sources wrote last (#305, Reconciler.Sources.cs).</summary>
        internal WrittenValues? Written;
    }

    internal sealed class ReactorAttached : AvaloniaObject
    {
        internal static readonly AttachedProperty<ReactorState?> StateProperty =
            AvaloniaProperty.RegisterAttached<ReactorAttached, Control, ReactorState?>("ReactorState");
    }

    internal static ReactorState GetOrCreateReactorState(UIElement fe)
    {
        if (fe.GetValue(ReactorAttached.StateProperty) is { } state)
            return state;
        state = new ReactorState();
        fe.SetValue(ReactorAttached.StateProperty, state);
        return state;
    }

    internal static bool TryGetReactorState(FrameworkElement fe, [NotNullWhen(true)] out ReactorState? state)
    {
        state = fe.GetValue(ReactorAttached.StateProperty);
        return state is not null;
    }

    /// <summary>The element <paramref name="control"/> was last mounted or updated with.</summary>
    internal static Element? GetMountedElement(UIElement control)
        => control.GetValue(ReactorAttached.StateProperty)?.Element;

    // ════════════════════════════════════════════════════════════════════
    //  Mount
    // ════════════════════════════════════════════════════════════════════

    // #304: the element a handler's update is about to remount (UpdateChildTracked), whose Mount joins the update's frame.
    private Element? _remountForUpdate;

    // Set by the Mount that joined the update's frame: it left the ref and .OnMount to the update.
    private bool _remountJoined;

    /// <summary>Creates the Avalonia control tree for <paramref name="element"/>; null for an empty element.</summary>
    public UIElement? Mount(Element element, Action requestRerender)
    {
        // #149, #225: the flyout element of the control this mount replaces, for this element's own control only.
        var replacedFlyout = _replacedFlyout;
        _replacedFlyout = null;
        element = Unwrap(element, out var modifiers);
        // A mount outside any pass (#28): an exception propagated earlier is an ordinary error again.
        if (_boundaryMountRoots is null) _propagating = null;
        int pushed = PushContext(element);
        // While an error boundary records completed mounts (#25): where this mount's completed roots start.
        int boundaryRootsStart = BoundaryRootsMark;
        // #304: the element's setters run at the end of its own mount, unless this mount is a handler's remount during an
        // update, whose frame runs them after the update's own writes.
        bool joinsUpdate = ReferenceEquals(element, _remountForUpdate);
        if (joinsUpdate)
        {
            _remountForUpdate = null;
            _remountJoined = true;
        }
        int setters = joinsUpdate ? -1 : HoldSetters();
        try
        {
            UIElement? control = element switch
            {
                EmptyElement => null,
                ErrorBoundaryElement boundary => MountErrorBoundary(boundary, requestRerender),
                FuncElement func => MountFunc(func, requestRerender),
                MemoElement memo => MountMemo(memo, requestRerender),
                ComponentElement comp => MountComponent(comp, requestRerender),
                GroupElement => throw new NotSupportedException(
                    "A GroupElement is flattened into its container's children; it can't be mounted on its own."),
                // #65: an inline is not a control.
                InlineElement inline => throw new NotSupportedException(
                    $"{inline.GetType().Name} is an inline: it goes in a text block's inlines, TextBlock(Run(\"a \"), Bold(\"b\")), " +
                    "or a span's, not in a panel or a content slot."),
                // Controls: the handler registered for the element type (a generated descriptor, #12).
                _ when TryGetV1Handler(element.GetType(), out var entry) => entry.Mount(element, requestRerender, this),
                _ => throw new NotSupportedException(
                    $"{element.GetType().Name} has no Avalonia control yet (the element vocabulary is tier 3)."),
            };
            // #49: a panel with padding, a border or rounded corners goes inside a border that has them.
            if (control is not null && NeedsPanelChrome(element, modifiers))
                control = WrapInPanelChrome(control);
            if (control is not null)
            {
                try
                {
                    ApplyModifiers(control, null, null, element, modifiers);
                    ApplyRichToolTip(control, null, element, null, modifiers, requestRerender);
                    ApplyCommandBarFlyout(control, replacedFlyout as CommandBarFlyoutElement, modifiers?.CommandBarFlyout, requestRerender);
                    // #250: a handler's remount during an update leaves the flyouts to the update, which sees the wrappers
                    // around the element (this mount sees only its own modifiers), so a wrapper's slot never gets the
                    // .AttachedFlyout(...) modifier's flyout made and taken off again.
                    if (!joinsUpdate) ApplyFlyouts(control, replacedFlyout is CommandBarFlyoutElement ? null : replacedFlyout, null, modifiers, requestRerender);
                    ApplyEnabled(control, element, modifiers);
                    // #304: the setters have the last word of the writes; the element's input handlers are subscribed after
                    // them, so an event a setter raises on the mount doesn't reach them, as before.
                    RunHeldSetters(ref setters);
                    ApplyInputEventModifiers(control, modifiers); // #172
                    // #157: the ref, then .OnMount, last (Reconciler.Lifecycle.cs). A remount that joins an update leaves
                    // them to the update, which runs them after this element's setters.
                    if (!joinsUpdate) ApplyLifecycleModifiers(control, null, modifiers, mounting: true);
                }
                catch
                {
                    // The subtree mounted (a wrapper registered its node) but this mount fails: inside an error boundary,
                    // it is a completed subtree for the boundary to unmount.
                    NoteMountCompleted(boundaryRootsStart, control);
                    throw;
                }
                GetOrCreateReactorState(control).Element = element;
                TrackValidation(control, null, element); // #320
            }
            NoteMountCompleted(boundaryRootsStart, control);
            return control;
        }
        finally
        {
            ReleaseSetters(setters);
            PopContext(pushed);
        }
    }

    // ════════════════════════════════════════════════════════════════════
    //  Update
    // ════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Updates <paramref name="control"/> from <paramref name="oldEl"/> to <paramref name="newEl"/> in place and
    /// returns null, or returns a new control when it had to build one (the caller unmounts the old control,
    /// unless <paramref name="unmountedByUpdate"/>, and puts the new one in its slot).
    /// </summary>
    // childIndex: upstream passes the child's new panel index for a parent .Stagger() (upstream 561c5573). Stagger isn't
    // on Avalonia yet (#235 brought the basic transitions only), so it is accepted for parity and unused.
    internal UIElement? UpdateChildTracked(Element oldEl, Element newEl, UIElement control, Action requestRerender,
        out bool unmountedByUpdate, int childIndex = -1)
    {
        unmountedByUpdate = false;
        if (!CanUpdate(oldEl, newEl))
            return Mount(newEl, requestRerender);
        var oldInner = Unwrap(oldEl, out var oldModifiers);
        var newInner = Unwrap(newEl, out var newModifiers);
        if (!CanUpdateUnwrapped(oldInner, oldModifiers, newInner, newModifiers))
        {
            // #149, #225: a flyout element whose target can't be updated: the old target is unmounted first, as upstream's
            // UpdateFlyoutElement does (#284), and the new one is mounted with its flyout written against the last render's,
            // so a flyout whose IsOpen didn't go from false to true isn't shown again.
            unmountedByUpdate = true;
            return ReplaceUnmountingFirst(control, newEl, requestRerender, replacedFlyout: DecoratorOf(oldModifiers));
        }
        int pushed = PushContext(newInner);
        bool providerChanged = !Element.ContextValuesEqual(oldInner.ContextValues, newInner.ContextValues);
        if (providerChanged) _providerChangeDepth++;
        int setters = HoldSetters(); // #304
        try
        {
            if (SkipsUnchanged(oldInner, oldModifiers, newInner, newModifiers)
                && !IsOnDirtyAncestorPath(control) && !ShouldDeclineSkip(control) && !_resourceRefreshActive)
            {
                DebugElementsSkipped++;
                SetMountedElement(control, newInner);
                // #320: an element equal to the last render's still has this render's claim to take, if .Validate ran; a
                // reused element (a memo's) keeps the verdict its control holds.
                TrackValidation(control, oldInner, newInner);
                return null;
            }
            switch (newInner)
            {
                case FuncElement func:
                    ReconcileFunc(func, (Border)control, requestRerender);
                    break;
                case MemoElement memo:
                    ReconcileMemo(memo, (Border)control, requestRerender);
                    break;
                case ComponentElement comp:
                    ReconcileComponent(comp, (Border)control, requestRerender);
                    break;
                case ErrorBoundaryElement boundary:
                    UpdateErrorBoundary(boundary, (Border)control, requestRerender);
                    break;
                default:
                    // Controls: the registered handler updates the control in place. It returns another control only
                    // when the slot held a control of the wrong type, which it has mounted afresh.
                    if (TryGetV1Handler(newInner.GetType(), out var entry))
                    {
                        // #49: the handler updates the panel inside a chrome border.
                        var target = HandlerControl(control);
                        // #304: a handler that mounts afresh (a control of the wrong type) mounts newInner through Mount,
                        // whose setters then run in this frame, after the wrapper's modifiers below.
                        var outerRemount = _remountForUpdate;
                        _remountForUpdate = newInner;
                        _remountJoined = false;
                        UIElement updated;
                        bool joined;
                        try { updated = entry.Update(oldInner, newInner, target, requestRerender, this); }
                        finally
                        {
                            joined = _remountJoined;
                            _remountJoined = false;
                            _remountForUpdate = outerRemount;
                        }
                        if (!ReferenceEquals(updated, target))
                        {
                            // Mount already put a panel that needs one in its chrome border.
                            if (updated is not PanelChrome && NeedsPanelChrome(newInner, newModifiers))
                            {
                                // #172: Mount subscribed the element's own input handlers on the panel; the chrome takes
                                // them below, so the panel's go, or each event would call a handler twice. #225: so do the
                                // flyouts it wrote on the panel, which the chrome takes too.
                                ReleaseInputEventModifiers(updated);
                                FlyoutSlots.ReleaseAll(this, updated);
                                updated = WrapInPanelChrome(updated);
                            }
                            // The adapter mounted the unwrapped element: give the new control the wrapper's modifiers too.
                            ApplyModifiers(updated, null, null, newInner, newModifiers);
                            ApplyRichToolTip(updated, null, newInner, null, newModifiers, requestRerender);
                            ApplyCommandBarFlyout(updated, oldModifiers?.CommandBarFlyout, newModifiers?.CommandBarFlyout, requestRerender);
                            // #225: the flyouts on the new control. The adapter's remount mounts newInner itself, so its Mount
                            // joined this frame and left them here (#250); a Mount that didn't join wrote them, and they are
                            // diffed against what it wrote.
                            ApplyFlyouts(updated, oldModifiers?.DecoratorFlyout, null, newModifiers, requestRerender);
                            ApplyEnabled(updated, newInner, newModifiers);
                            RunHeldSetters(ref setters); // #304: the setters have the last word
                            ApplyInputEventModifiers(updated, newModifiers); // #172
                            // #157: the ref and .OnMount, after the setters. A Mount of newInner that joined this frame (#304)
                            // left them here: the merged ref is written and the mount action run. Otherwise the handler's
                            // Mount wrote the element's own ref and ran its own .OnMount: a wrapper's (a flyout decorator's)
                            // is written here, and only a mount action Mount didn't run is run. The caller unmounts the old
                            // control, which keeps the ref only while it still holds the old control.
                            ApplyLifecycleModifiers(updated, null, newModifiers,
                                mounting: joined || !ReferenceEquals(newModifiers?.OnMountAction, newInner.Modifiers?.OnMountAction));
                            // A chrome border records the element as a mounted control does (the handler tagged the panel).
                            if (updated is PanelChrome) GetOrCreateReactorState(updated).Element = newInner;
                            return updated;
                        }
                    }
                    break;
            }
            ApplyModifiers(control, oldInner, oldModifiers, newInner, newModifiers);
            ApplyRichToolTip(control, oldInner, newInner, oldModifiers, newModifiers, requestRerender);
            ApplyCommandBarFlyout(control, oldModifiers?.CommandBarFlyout, newModifiers?.CommandBarFlyout, requestRerender);
            ApplyFlyouts(control, oldModifiers?.DecoratorFlyout, oldModifiers, newModifiers, requestRerender); // #225
            ApplyEnabled(control, newInner, newModifiers);
            RunHeldSetters(ref setters); // #304: the setters have the last word
            ApplyInputEventModifiers(control, newModifiers); // #172
            ApplyLifecycleModifiers(control, oldModifiers, newModifiers, mounting: false); // #157
            GetOrCreateReactorState(control).Element = newInner;
            TrackValidation(control, oldInner, newInner); // #320
            return null;
        }
        finally
        {
            ReleaseSetters(setters);
            if (providerChanged) _providerChangeDepth--;
            PopContext(pushed);
        }
    }

    /// <summary>
    /// One slot that holds at most one control (a root, a component's output): mount, update, replace or
    /// remove. Returns the control the slot holds afterwards.
    /// </summary>
    private UIElement? ReconcileSlot(Element? oldElement, Element newElement, UIElement? existing, Action requestRerender)
    {
        if (existing is null)
            return Mount(newElement, requestRerender);
        if (oldElement is null)
        {
            // A control with no element to diff against: tear it down and start afresh.
            return ReplaceUnmountingFirst(existing, newElement, requestRerender);
        }
        if (newElement is EmptyElement)
        {
            UnmountChild(existing);
            return null;
        }
        if (CanUpdate(oldElement, newElement))
        {
            var replacement = UpdateChildTracked(oldElement, newElement, existing, requestRerender, out var unmountedByUpdate);
            if (replacement is null) return existing;
            if (!unmountedByUpdate) UnmountChild(existing);
            return replacement;
        }
        // As upstream's single slot (ReconcileImperative), the old control goes first (#284). A child list mounts the
        // replacement first, as upstream's does.
        return ReplaceUnmountingFirst(existing, newElement, requestRerender);
    }

    /// <summary>
    /// Unmounts <paramref name="existing"/>, then mounts <paramref name="newElement"/> in its place (#284): the old
    /// control's cleanups and <c>.OnUnmount</c> run before the replacement mounts. If the mount throws, the old control,
    /// still where it was but already torn down, is recorded, so whatever discards the failed tree (a boundary, the host)
    /// doesn't run its teardown again. <paramref name="replacedFlyout"/> is the old target's flyout, which the new target's
    /// flyout is written against (#149, #225).
    /// </summary>
    private UIElement? ReplaceUnmountingFirst(UIElement existing, Element newElement, Action requestRerender,
        Element? replacedFlyout = null)
    {
        UnmountChild(existing);
        try
        {
            _replacedFlyout = replacedFlyout;
            return Mount(newElement, requestRerender);
        }
        catch
        {
            _tornDownBySlot.AddOrUpdate(existing, s_tornDown);
            _tornDownBySlotRecorded = true;
            throw;
        }
    }

    // The controls torn down before a replacement that failed to mount (#284); they are never reconciled again. The flag
    // spares every unmount the table's lookup until something is recorded; it stays set after, as more than one teardown
    // (a boundary's, then the host's) may reach a recorded control.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, object> _tornDownBySlot = new();
    private static readonly object s_tornDown = new();
    private bool _tornDownBySlotRecorded;

    /// <summary>
    /// The element a (possibly nested) chain of flyout decorators wraps (a <see cref="CommandBarFlyoutElement"/>, #149; a
    /// <see cref="FlyoutElement"/> or <see cref="MenuFlyoutElement"/>, #225), and the modifiers that apply to its control:
    /// each wrapper's, with inner ones winning, and the flyout. The result carries the outermost key and every wrapper's
    /// provided context values, since the child diff and the context scope see the wrapper, not what it wraps. (Upstream's
    /// legacy ModifiedElement wrapper went with its #1820, and Isotope's with #300.)
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Element[], Element[]> s_flattened = new();

    /// <summary>
    /// A container's children with <see cref="GroupElement"/>s flattened into them, as upstream's container
    /// factories do (there are none here yet), with each child's slot registered in <see cref="ChildSlots"/>
    /// so a group that grows or shrinks doesn't shift its siblings onto other controls. The same input array
    /// always gives the same output array, so a reused children array still compares equal.
    /// </summary>
    internal static Element[] Flatten(Element[] children)
    {
        if (!Array.Exists(children, static c => c is GroupElement)) return children;
        return s_flattened.GetValue(children, static source =>
        {
            var flat = new List<Element>();
            var slots = new List<long>();
            for (int i = 0; i < source.Length; i++)
            {
                if (source[i] is GroupElement group)
                {
                    var inner = Flatten(group.Children);
                    var innerSlots = ChildSlots.Get(inner);
                    for (int j = 0; j < inner.Length; j++)
                    {
                        flat.Add(inner[j]);
                        slots.Add(innerSlots is null ? ChildSlots.ForGroupChild(i, j) : ChildSlots.Nest(i, innerSlots[j]));
                    }
                }
                else
                {
                    flat.Add(source[i]);
                    slots.Add(ChildSlots.ForIndex(i));
                }
            }
            var result = flat.ToArray();
            ChildSlots.Set(result, slots.ToArray());
            return result;
        });
    }

    private static Element Unwrap(Element element, out ElementModifiers? modifiers)
    {
        if (!IsDecorator(element))
        {
            modifiers = element.Modifiers;
            return element;
        }
        var outerKey = element.Key;
        ElementModifiers? wrapped = null;
        Element? flyout = null;
        Dictionary<ContextBase, object?>? provided = null;
        Dictionary<string, ThemeRef>? themeBindings = null;
        Isotope.UI.Elements.ResourceOverrides? resourceOverrides = null;
        List<Isotope.UI.Controls.Validation.ValidationAttached>? validations = null;
        while (IsDecorator(element))
        {
            // #320: a .Validate(...) on a wrapper is the target control's, as the wrapper's modifiers are: the control takes
            // the claim of each, outermost first.
            if (element.GetAttached<Isotope.UI.Controls.Validation.ValidationAttached>() is { } wrapperValidation)
                (validations ??= []).Add(wrapperValidation);
            // #149, #225: a flyout element wraps its target, which is mounted as itself; the flyout goes on the target's
            // control with the modifiers. Of nested ones, the outermost is the flyout, as upstream's nested flyout
            // decorators share a target and attach the outermost.
            flyout ??= element;
            var inner = TargetOf(element);
            // The wrapper's own modifiers (set through WithModifiers) apply to the target's control.
            if (element.Modifiers is not null) wrapped = wrapped is null ? element.Modifiers : wrapped.Merge(element.Modifiers);
            AddProvided(ref provided, element.ContextValues);
            if (element.ThemeBindings is { Count: > 0 } wrapperTokens)
            {
                themeBindings ??= new Dictionary<string, ThemeRef>(StringComparer.Ordinal);
                foreach (var (k, v) in wrapperTokens) themeBindings[k] = v;
            }
            // #200: and their resource overrides, inner ones winning by key.
            resourceOverrides = Isotope.UI.Elements.ResourceOverrides.Merge(resourceOverrides, element.ResourceOverrides);
            element = inner;
        }
        modifiers = element.Modifiers is null ? wrapped : wrapped is null ? element.Modifiers : wrapped.Merge(element.Modifiers);
        if (flyout is CommandBarFlyoutElement cbf) modifiers = (modifiers ?? ElementModifiers.Empty) with { CommandBarFlyout = cbf };
        else if (flyout is not null) modifiers = (modifiers ?? ElementModifiers.Empty) with { DecoratorFlyout = flyout };
        if (provided is not null) AddProvided(ref provided, element.ContextValues);
        // The outer key wins; with none, the inner element keeps its own (as upstream's wrapper-key rule does).
        var key = outerKey ?? element.Key;
        if (key != element.Key || provided is not null)
            element = element with { Key = key, ContextValues = provided ?? element.ContextValues };
        // #41: the wrappers' theme tokens apply to the control too, inner ones winning.
        if (themeBindings is not null)
        {
            if (element.ThemeBindings is { } own) foreach (var (k, v) in own) themeBindings[k] = v;
            element = element with { ThemeBindings = themeBindings };
        }
        if (resourceOverrides is not null)
            element = element with { ResourceOverrides = Isotope.UI.Elements.ResourceOverrides.Merge(resourceOverrides, element.ResourceOverrides) };
        if (validations is not null)
        {
            // The target's own .Validate(...) keeps its slot; with none, the outermost wrapper's takes it. The rest have the
            // wrapper slots, in order.
            if (element.GetAttached<Isotope.UI.Controls.Validation.ValidationAttached>() is null)
            {
                element = element.SetAttached(validations[0]);
                validations.RemoveAt(0);
            }
            if (validations.Count > 0) element = element.SetAttached(new WrapperValidation([.. validations]));
        }
        return element;
    }

    // Inner values shadow outer ones, as nested providers do.
    private static void AddProvided(ref Dictionary<ContextBase, object?>? into, IReadOnlyDictionary<ContextBase, object?>? values)
    {
        if (values is not { Count: > 0 }) return;
        into ??= new Dictionary<ContextBase, object?>();
        foreach (var (k, v) in values) into[k] = v;
    }

    private int PushContext(Element element)
    {
        if (element.ContextValues is not { Count: > 0 } values) return 0;
        _contextScope.Push(values);
        return values.Count;
    }

    private void PopContext(int count)
    {
        if (count > 0) _contextScope.Pop(count);
    }

    // ════════════════════════════════════════════════════════════════════
    //  Modifiers
    // ════════════════════════════════════════════════════════════════════

    private static void ApplyModifiers(UIElement control, Element? oldEl, ElementModifiers? oldM, Element newEl, ElementModifiers? newM)
    {
        // #305: the control's table of sources; each property below is written as one value from its sources.
        var table = new SourceTable(control);
        // #199: the subtree's theme variant first, so the tokens below resolve for it from the start.
        ApplyRequestedThemeVariant(ref table, newM);
        // #41: the element's theme tokens (Reconciler.Theme.cs), below the modifiers' own brushes.
        ApplyThemeBindings(control, newEl.ThemeBindings);
        // #200: its resource overrides, in the control's resources (Reconciler.Resources.cs).
        ApplyResourceOverrides(control, newEl.ResourceOverrides);
        // Background has two sources on a Border element, its own and the modifier (upstream folds them in Border's
        // descriptor).
        if (BackgroundProperty(control) is { } background)
            table.WriteRef(background, RankedRef((newEl as BorderElement)?.Background, newM?.Background));
        // #42: the text modifiers, and on a text block its font members, which apply without modifiers too.
        ApplyTextModifiers(control, ref table, oldM, newEl, newM);
        // #49: the layout modifiers, and on a Border element its own padding, border and corners.
        ApplyLayoutModifiers(ref table, control, oldEl, oldM, newEl, newM);
        // The text tooltip has two sources too, the modifier and a button's command description (#29), the modifier's
        // first. An element tooltip owns the tip while either side has one (ApplyRichToolTip).
        if (oldM?.RichToolTip is null && newM?.RichToolTip is null)
            table.WriteRef<object?>(ToolTip.TipProperty, TextToolTipOf(newEl, newM), OtherWriters.KeepOnClear);
        // #115: so has the help text, the modifier's first. When the modifier goes, the command's description comes back
        // only over the modifier's own value, and neither clears a value something else wrote.
        table.WriteRef(AutomationProperties.HelpTextProperty, newM?.HelpText ?? CommandBindings.CommandOf(newEl)?.Description,
            newM?.HelpText is null && oldM?.HelpText is not null ? OtherWriters.Keep : OtherWriters.KeepOnClear);
        if (oldM is null && newM is null) return;
        table.Write(Layoutable.MarginProperty, newM?.Margin);
        table.Write(Layoutable.WidthProperty, newM?.Width);
        table.Write(Layoutable.HeightProperty, newM?.Height);
        table.Write(Layoutable.HorizontalAlignmentProperty, newM?.HorizontalAlignment);
        table.Write(Layoutable.VerticalAlignmentProperty, newM?.VerticalAlignment);
        // #235: the opacity, the transform channels, their pivot and their transitions (Reconciler.Animation.cs).
        ApplyVisualModifiers(control, ref table, oldM, newM);
        table.WriteRef(AutomationProperties.NameProperty, newM?.AutomationName);
        // #115: the automation id, landmark, live setting and accessibility view.
        ApplyAccessibilityModifiers(ref table, newM);
        // #26: the tooltip's placement (its text is written above). The context flyout is written with the other flyouts
        // (ApplyFlyouts, #225), as its content may be elements.
        table.Write(ToolTip.PlacementProperty, newM?.ToolTipPlacement);
        // #180: a mouse hold on the control itself, or not (false keeps an outer element's from it); the controls inside
        // are its input events' (Reconciler.Gestures.cs).
        table.Write(InputElement.IsHoldWithMouseEnabledProperty, newM?.IsHoldWithMouseEnabled);
    }

    // IsEnabled has two sources, the element's own (ButtonElement.IsEnabled) and the modifier: either one
    // disables. Written as one value so neither overwrites the other.
    private static void ApplyEnabled(UIElement control, Element element, ElementModifiers? modifiers)
    {
        bool? enabled = element is ButtonElement { IsEnabled: false } ? false : modifiers?.IsEnabled;
        if (enabled is { } value)
        {
            if (control.IsEnabled != value || !control.IsSet(InputElement.IsEnabledProperty))
                control.SetValue(InputElement.IsEnabledProperty, value);
        }
        else if (control.IsSet(InputElement.IsEnabledProperty))
            control.ClearValue(InputElement.IsEnabledProperty);
    }

    private static AvaloniaProperty<Avalonia.Media.IBrush?>? BackgroundProperty(UIElement control) => control switch
    {
        Avalonia.Controls.Panel => Avalonia.Controls.Panel.BackgroundProperty,
        Border => Border.BackgroundProperty,
        TemplatedControl => TemplatedControl.BackgroundProperty,
        TextBlock => TextBlock.BackgroundProperty,
        _ => null,
    };

    // Writes a modifier that is set, and clears one that is no longer set.
    private static void Set<T>(AvaloniaObject control, AvaloniaProperty<T> property, T? oldValue, T? newValue) where T : struct
    {
        if (newValue is { } v)
        {
            if (!Equals(oldValue, newValue)) control.SetValue(property, v);
        }
        else if (oldValue is not null)
            control.ClearValue(property);
    }

    private static void SetRef<T>(AvaloniaObject control, AvaloniaProperty<T> property, T? oldValue, T? newValue) where T : class?
    {
        if (newValue is not null)
        {
            if (!Equals(oldValue, newValue)) control.SetValue(property, newValue);
        }
        else if (oldValue is not null)
            control.ClearValue(property);
    }

    // ════════════════════════════════════════════════════════════════════
    //  Components
    // ════════════════════════════════════════════════════════════════════

    internal sealed class ComponentNode
    {
        /// <summary>The class component instance (null for function components).</summary>
        public Component? Component { get; set; }
        /// <summary>The render context of a function or memo component (null for class components).</summary>
        public RenderContext? Context { get; set; }
        /// <summary>The element the last render returned.</summary>
        public Element? RenderedElement { get; set; }
        /// <summary>The component, function or memo element that created this node.</summary>
        public Element? Element { get; set; }
        /// <summary>Props at the last render (class components).</summary>
        public object? PreviousProps { get; set; }
        /// <summary>Dependencies at the last memo render.</summary>
        public object?[]? MemoDependencies { get; set; }
        private volatile bool _selfTriggered;
        /// <summary>Set when the component's own state changed and a re-render is queued.</summary>
        public bool SelfTriggered { get => _selfTriggered; set => _selfTriggered = value; }
        public long DiagnosticId => (Component?.Context ?? Context)?.DiagnosticId ?? 0;
        public long EnsureDiagnosticId() => (Component?.Context ?? Context)?.EnsureDiagnosticId() ?? 0;
        /// <summary>The component's name on the perf spans, once resolved.</summary>
        public string? PerfName { get; set; }
    }

    /// <summary>The number of mounted components (diagnostics and tests).</summary>
    internal int ComponentNodeCount => _componentNodes.Count;

    /// <summary>Tries to find the component node a wrapper control belongs to.</summary>
    internal bool TryFindComponentNode(UIElement control, [NotNullWhen(true)] out ComponentNode? node)
        => _componentNodes.TryGetValue(control, out node);

    [ThreadStatic]
    private static int t_rerenderDepth;

    private const int MaxRerenderReentrancy = 50;

    // A state change marks the node and asks the parent's rerender, so every component above it is on
    // the next root pass's dirty-ancestor path. As upstream's: re-entrancy is bounded (a setter called
    // synchronously from a render loops otherwise), and a call off the UI thread is moved onto it.
    private static Action CreateComponentRerender(ComponentNode node, Action requestRerender) => () =>
    {
        if (t_rerenderDepth >= MaxRerenderReentrancy)
            throw new InvalidOperationException(
                "Render loop detected: requestRerender re-entered more than " +
                $"{MaxRerenderReentrancy} times. Likely cause: setState called " +
                "synchronously inside Render() or effect cleanup.");

        var ui = Isotope.UI.IsotopeApp.UIDispatcher;
        if (ui is not null && !ui.HasThreadAccess)
        {
            ui.TryEnqueue(() =>
            {
                node.SelfTriggered = true;
                InvokeRerenderTracked(requestRerender);
            });
            return;
        }

        // On the UI thread, or no UI dispatcher was captured (headless/test host): run inline.
        node.SelfTriggered = true;
        InvokeRerenderTracked(requestRerender);
    };

    private static void InvokeRerenderTracked(Action requestRerender)
    {
        t_rerenderDepth++;
        try { requestRerender(); }
        finally { t_rerenderDepth--; }
    }

    private Border MountNode(ComponentNode node, RenderContext ctx, Action requestRerender, Func<Element> render)
    {
        var wrapper = new Border();
        var componentRerender = CreateComponentRerender(node, requestRerender);
        _renderStack.Add(node);
        try
        {
            // Outside every error boundary, a render or effect that throws gives the fallback for it here (#28).
            var child = RenderComponent(node, ctx, componentRerender, render);
            wrapper.Child = Mount(child, componentRerender);
            node.RenderedElement = child;
        }
        catch
        {
            // Its render (and effects) ran, but no node is registered: the enclosing error boundary (#25), or else the
            // root pass (#28), runs its cleanups when it discards what failed.
            NoteAbandonedNode(node);
            throw;
        }
        finally
        {
            _renderStack.RemoveAt(_renderStack.Count - 1);
        }
        // Registered once the subtree mounted: a mount that throws leaves no node behind. The enclosing error boundary,
        // or else the root pass, discards what a failed subtree left (the subtrees mounted before the failure, the
        // cleanups of the components whose mount failed).
        _componentNodes[wrapper] = node;
        return wrapper;
    }

    private UIElement MountFunc(FuncElement func, Action requestRerender)
    {
        var ctx = new RenderContext();
        var node = new ComponentNode { Context = ctx, Element = func };
        return MountNode(node, ctx, requestRerender, () => func.RenderFunc(ctx));
    }

    private UIElement MountMemo(MemoElement memo, Action requestRerender)
    {
        var ctx = new RenderContext();
        var node = new ComponentNode { Context = ctx, Element = memo, MemoDependencies = memo.Dependencies };
        return MountNode(node, ctx, requestRerender, () => memo.RenderFunc(ctx));
    }

    private UIElement MountComponent(ComponentElement comp, Action requestRerender)
    {
        var component = comp.CreateInstance();
        if (component is IPropsReceiver receiver && comp.Props is not null)
            receiver.SetProps(comp.Props);
        var node = new ComponentNode { Component = component, Element = comp, PreviousProps = comp.Props };
        return MountNode(node, component.Context, requestRerender, component.Render);
    }

    private void RerenderNode(ComponentNode node, RenderContext ctx, Border wrapper, Action requestRerender, Func<Element> render)
    {
        var componentRerender = CreateComponentRerender(node, requestRerender);
        _renderStack.Add(node);
        try
        {
            var child = RenderComponent(node, ctx, componentRerender, render);
            var existing = wrapper.Child;
            var next = ReconcileSlot(node.RenderedElement, child, existing, componentRerender);
            if (!ReferenceEquals(next, existing)) wrapper.Child = next;
            node.RenderedElement = child;
        }
        finally
        {
            _renderStack.RemoveAt(_renderStack.Count - 1);
        }
    }

    // The node's previous output, walked against itself: reaches a self-triggered component further down
    // without re-running this one.
    private void DescendOnly(ComponentNode node, Border wrapper, Action requestRerender)
    {
        if (node.RenderedElement is { } rendered && wrapper.Child is { } child
            && (IsOnDirtyAncestorPath(wrapper) || ShouldDeclineSkip(child)))
            ReconcileSlot(rendered, rendered, child, CreateComponentRerender(node, requestRerender));
    }

    private void ReconcileFunc(FuncElement func, Border wrapper, Action requestRerender)
    {
        var node = _componentNodes[wrapper];
        node.SelfTriggered = false;
        node.Element = func;
        var ctx = node.Context!;
        RerenderNode(node, ctx, wrapper, requestRerender, () => func.RenderFunc(ctx));
    }

    private void ReconcileMemo(MemoElement memo, Border wrapper, Action requestRerender)
    {
        var node = _componentNodes[wrapper];
        bool selfTriggered = node.SelfTriggered;
        node.SelfTriggered = false;
        node.Element = memo;
        var oldDeps = node.MemoDependencies;
        var newDeps = memo.Dependencies;
        bool depsChanged = oldDeps is null && newDeps is null
            ? false // both null: render once, never re-render from the parent
            : oldDeps is null || newDeps is null || !RenderContext.DepsEqual(oldDeps, newDeps);
        if (!selfTriggered && !depsChanged && !HasConsumedContextChanged(node) && !_resourceRefreshActive)
        {
            DescendOnly(node, wrapper, requestRerender);
            return;
        }
        node.MemoDependencies = newDeps;
        var ctx = node.Context!;
        RerenderNode(node, ctx, wrapper, requestRerender, () => memo.RenderFunc(ctx));
    }

    private void ReconcileComponent(ComponentElement comp, Border wrapper, Action requestRerender)
    {
        var node = _componentNodes[wrapper];
        bool selfTriggered = node.SelfTriggered;
        node.SelfTriggered = false;
        node.Element = comp;
        var component = node.Component!;
        if (!selfTriggered && !_resourceRefreshActive)
        {
            bool propsChanged = component is IPropsComparable comparable
                ? comparable.CompareProps(node.PreviousProps, comp.Props)
                : component.ShouldUpdate();
            if (!propsChanged && !HasConsumedContextChanged(node))
            {
                // Refresh live props so handlers that read Props at dispatch time see the current ones.
                if (component is IPropsReceiver skipReceiver && comp.Props is not null)
                {
                    skipReceiver.SetProps(comp.Props);
                    node.PreviousProps = comp.Props;
                }
                DescendOnly(node, wrapper, requestRerender);
                return;
            }
        }
        if (component is IPropsReceiver receiver && comp.Props is not null)
            receiver.SetProps(comp.Props);
        node.PreviousProps = comp.Props;
        RerenderNode(node, component.Context, wrapper, requestRerender, component.Render);
    }

    // ════════════════════════════════════════════════════════════════════
    //  Unmount
    // ════════════════════════════════════════════════════════════════════

    private Action<Exception>? _unmountCleanupFailures;

    /// <summary>
    /// Until the returned scope is disposed, a cleanup that throws during an unmount goes to
    /// <paramref name="onFailure"/> and the teardown goes on, so every cleanup runs (upstream's member, used by its
    /// hosts when they release a tree).
    /// </summary>
    internal IDisposable IsolateUnmountCleanupFailures(Action<Exception> onFailure)
    {
        var previous = _unmountCleanupFailures;
        _unmountCleanupFailures = onFailure;
        return new UnmountIsolation(this, previous);
    }

    private sealed class UnmountIsolation(Reconciler owner, Action<Exception>? previous) : IDisposable
    {
        public void Dispose() => owner._unmountCleanupFailures = previous;
    }

    /// <summary>
    /// Tears down the subtree under <paramref name="control"/>: runs effect cleanups (a component before its
    /// children, as upstream does) and forgets the component nodes. Does not detach it from its parent.
    /// </summary>
    public void UnmountChild(UIElement control)
    {
        // Already torn down by a slot whose replacement then failed to mount (#284).
        if (_tornDownBySlotRecorded && _tornDownBySlot.TryGetValue(control, out _)) return;
        // Already torn down by a control teardown that failed part-way and is being recovered (isolated teardown only).
        if (SkipOrTrackIsolatedTeardown(control)) return;
        CountPerfChanges();
        _exitingControls?.Remove(control);
        // #172: its input events first, so an .OnUnmount that throws doesn't leave them subscribed.
        ReleaseInputEventModifiers(control);
        // #157: its ref is cleared and its .OnUnmount runs before its component's cleanups and its children, as upstream's.
        ReleaseLifecycleModifiers(control);
        _errorBoundaryNodes.Remove(control);
        ValidationBindings.Withdraw(control); // #320: a .Validate(...) verdict goes with its control
        if (_componentNodes.Remove(control, out var node))
        {
            if (_unmountCleanupFailures is { } onFailure)
            {
                node.Component?.Context.RunCleanupsIsolated(onFailure);
                node.Context?.RunCleanupsIsolated(onFailure);
            }
            else
            {
                node.Component?.Context.RunCleanups();
                node.Context?.RunCleanups();
            }
        }
        UnmountOwnedToolTip(control);
        // #256: the flyout slots first, so a button's own flyout is off before a command bar flyout around it empties the
        // button's Flyout (which would otherwise put the own one back for the moment between).
        FlyoutSlots.ReleaseAll(this, control); // #225
        CommandBarFlyoutSync.Release(this, control); // #149
        // #49: a panel's chrome border holds the element's modifiers only; the panel inside it is the handler's.
        if (control is PanelChrome { Child: { } panel })
        {
            UnmountChild(panel);
            return;
        }
        // A control a handler mounted: the handler tears down what it owns (its children strategy, its unmount
        // hooks) and says whether the generic walk below still visits the children (a panel strategy's). Inside an
        // isolated teardown, a handler that throws is reported and the children it didn't reach are torn down (#28).
        if (GetMountedElement(control) is { } mounted && TryGetV1Handler(mounted.GetType(), out var entry))
        {
            V1Protocol.V1UnmountDisposition disposition;
            if (!IsolatesUnmountCleanupFailures)
                disposition = entry.Unmount(control, this);
            else if (!RunIsolatedTeardown(control, entry, out disposition))
                return;
            if (disposition != V1Protocol.V1UnmountDisposition.ContinueDefaultTraversal)
                return;
        }
        UnmountChildren(control);
    }

    // The generic walk over a control's children: a panel's, a decorator's child, a content control's content, a popup's child.
    private void UnmountChildren(UIElement control)
    {
        switch (control)
        {
            case Avalonia.Controls.Panel panel:
                foreach (var child in panel.Children.ToArray()) UnmountChild(child);
                break;
            case Decorator { Child: { } child }:
                UnmountChild(child);
                break;
            case ContentControl { Content: Control content }:
                UnmountChild(content);
                break;
            case Avalonia.Controls.Primitives.Popup { Child: { } popupChild }: // #225
                UnmountChild(popupChild);
                break;
            // #65: the controls in a text block's inlines. Its handler's unmount hook tears them down; this walk reaches
            // them when that hook failed in an isolated teardown (RunIsolatedTeardown's recovery).
            case TextBlock text:
                VisitInlineUI(text, UnmountChild);
                break;
        }
    }
}
