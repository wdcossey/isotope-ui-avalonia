using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Hosting;

namespace Isotope.UI.Core;

// Theme bindings (tier 3, #41): an element's ThemeBindings (.Background(Theme.CardBackground), …) on its Avalonia control.

public sealed partial class Reconciler
{
    // By the object bound: a control, or an inline (#65).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, ThemeBindingSet> s_themeBindings = new();

    // The tokens Isotope writes on a control at another priority than an element's (#320: a form field's error border,
    // above the editor's own values; the parts a form field or a visualizer makes, as local values), by priority.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, ThemeBindingSet> s_themeBindingsLocal = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, ThemeBindingSet> s_themeBindingsAbove = new();

    // Theme.NotifyResourcesChanged() (upstream's resource refresh): the host's next root pass renders the whole tree,
    // past memoized components and the skip of unchanged elements, so a token a render resolves (ThemeRef.Resolve) is
    // resolved again everywhere. Requested from any thread; taken by the host's root pass, and put back when that pass
    // doesn't reconcile, so a request isn't lost.
    private int _resourceRefreshPending;
    private bool _resourceRefreshActive;

    /// <summary>Asks for a resource-refresh pass (upstream's member). Thread-safe.</summary>
    internal void RequestResourceRefresh() => Interlocked.Exchange(ref _resourceRefreshPending, 1);

    /// <summary>How many refresh passes have begun: a navigation host's cached page (#189), which no pass reaches, renders
    /// through its components when it comes back after one.</summary>
    internal long ResourceRefreshPasses { get; private set; }

    /// <summary>Called by a host before its root render: a requested refresh is this pass. UI thread.</summary>
    internal void BeginResourceRefreshPass()
    {
        _resourceRefreshActive = Interlocked.Exchange(ref _resourceRefreshPending, 0) != 0;
        if (_resourceRefreshActive) ResourceRefreshPasses++;
    }

    /// <summary>Ends a host's root pass; a refresh it took but didn't reconcile is requested again.</summary>
    internal void EndResourceRefreshPass(bool reconciled)
    {
        if (_resourceRefreshActive && !reconciled) RequestResourceRefresh();
        _resourceRefreshActive = false;
    }

    /// <summary>
    /// Applies an element's <see cref="Element.ThemeBindings"/> to its control (upstream's member): each property named
    /// is bound to its token's brush, resolved for the control (<see cref="ThemeRef.Resolve(string, FrameworkElement)"/>)
    /// and resolved again when the control's theme variant, the resources it sees or the platform's contrast preference
    /// change, with no re-render. Bound at style priority, as upstream's synthesized style is, so a brush the element sets
    /// itself (a modifier or a member) wins. A property the control doesn't have is skipped, as are properties whose
    /// type isn't a brush. Bindings equal to the last ones change nothing.
    /// </summary>
    internal static void ApplyThemeBindings(UIElement control, IReadOnlyDictionary<string, ThemeRef>? bindings)
        => ApplyThemeBindings(control, control, bindings);

    /// <summary>
    /// Applies an element's theme bindings to <paramref name="target"/>, resolved for <paramref name="scope"/> and again when
    /// its theme or resources change: a control's own, or an inline's (#65), whose scope is the text block that holds it (an
    /// inline is not a control, and its theme and resources are the text block's).
    /// </summary>
    internal static void ApplyThemeBindings(AvaloniaObject target, Control scope, IReadOnlyDictionary<string, ThemeRef>? bindings)
    {
        if (bindings is not { Count: > 0 } && !s_themeBindings.TryGetValue(target, out _)) return;
        s_themeBindings.GetValue(target, t => new ThemeBindingSet(t, scope)).Apply(bindings);
    }

    /// <summary>
    /// Binds <paramref name="control"/>'s brush properties to tokens at <paramref name="priority"/>, resolved again as
    /// <see cref="ApplyThemeBindings(UIElement, IReadOnlyDictionary{string, ThemeRef}?)"/>'s are, apart from the element's
    /// own theme bindings (#320): <c>LocalValue</c> for a part Isotope makes itself (a form field's error text), so no
    /// app style restyles it; <c>Animation</c> for what Isotope shows over the element's own brushes for a while (a form
    /// field's error border). Null or empty takes them off. Call it on each render: as the element's own, the bindings
    /// equal to the last ones are kept, and resolved again after <c>Theme.NotifyResourcesChanged()</c>.
    /// </summary>
    internal static void ApplyThemeBindings(Control control, IReadOnlyDictionary<string, ThemeRef>? bindings, BindingPriority priority)
    {
        var table = priority switch
        {
            BindingPriority.LocalValue => s_themeBindingsLocal,
            BindingPriority.Animation => s_themeBindingsAbove,
            _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, "LocalValue or Animation; an element's own are Style."),
        };
        if (bindings is not { Count: > 0 } && !table.TryGetValue(control, out _)) return;
        table.GetValue(control, t => new ThemeBindingSet(t, control, priority)).Apply(bindings);
    }

    /// <summary>Ends <paramref name="target"/>'s theme bindings: an inline the reconciler removed from a text block that stays (#65).</summary>
    internal static void ReleaseThemeBindings(AvaloniaObject target)
    {
        if (!s_themeBindings.TryGetValue(target, out var set)) return;
        set.Apply(null);
        s_themeBindings.Remove(target);
    }

    /// <summary>Tests only: the brush properties a control's (or an inline's) theme bindings drive now.</summary>
    internal static IReadOnlyCollection<string> BoundThemeProperties(AvaloniaObject target) =>
        s_themeBindings.TryGetValue(target, out var set) ? set.Properties : [];

    /// <summary>
    /// One object's theme bindings, and what makes them resolve again: on <paramref name="target"/>, resolved for and
    /// refreshed with <paramref name="control"/> (the same control, or the text block that holds an inline).
    /// </summary>
    private sealed class ThemeBindingSet(AvaloniaObject target, Control control, BindingPriority priority = BindingPriority.Style)
    {
        private readonly Dictionary<string, ThemeSlot> _slots = new(StringComparer.Ordinal);
        private IReadOnlyDictionary<string, ThemeRef>? _bindings;
        // The resolution generation the slots were last resolved under: Theme.NotifyResourcesChanged() (and any other
        // invalidation of ThemeRef's cache) moves it, so the next apply, which a resource-refresh pass reaches for every
        // element, resolves the tokens again even when they are unchanged.
        private int _generation = ThemeRef.ResolutionGenerationForTest;
        private bool _hooked;
        private IColorValuesSource? _colorValues;

        public IReadOnlyCollection<string> Properties => _slots.Keys;

        public void Apply(IReadOnlyDictionary<string, ThemeRef>? bindings)
        {
            if (Same(_bindings, bindings))
            {
                if (_generation != ThemeRef.ResolutionGenerationForTest) Refresh();
                return;
            }
            _bindings = bindings is null ? null : new Dictionary<string, ThemeRef>(bindings);
            foreach (var name in _slots.Keys.ToArray())
            {
                if (bindings is not null && bindings.ContainsKey(name)) continue;
                _slots[name].Dispose();
                _slots.Remove(name);
            }
            foreach (var (name, themeRef) in bindings ?? new Dictionary<string, ThemeRef>())
            {
                if (_slots.TryGetValue(name, out var slot))
                {
                    if (slot.Ref != themeRef)
                    {
                        slot.Ref = themeRef;
                        slot.Push(Resolve(themeRef));
                    }
                    continue;
                }
                if (BrushProperty(target, name) is not { } property) continue;
                slot = new ThemeSlot(themeRef, Resolve(themeRef));
                slot.Binding = target.Bind(property, slot, priority);
                _slots[name] = slot;
            }
            if (_slots.Count > 0) Hook();
            else Unhook();
        }

        private IBrush? Resolve(ThemeRef themeRef) => ThemeRef.Resolve(themeRef.ResourceKey, control);

        private void Refresh()
        {
            _generation = ThemeRef.ResolutionGenerationForTest;
            foreach (var slot in _slots.Values) slot.Push(Resolve(slot.Ref));
        }

        // The control's own events, which it alone holds; the platform's colour values only while the control is in a
        // visual tree, so an unmounted control isn't kept alive by them.
        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            control.ActualThemeVariantChanged += OnChanged;
            control.ResourcesChanged += OnResourcesChanged;
            control.AttachedToVisualTree += OnAttached;
            control.DetachedFromVisualTree += OnDetached;
            if (control.IsAttachedToVisualTree()) WatchColorValues();
        }

        private void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            control.ActualThemeVariantChanged -= OnChanged;
            control.ResourcesChanged -= OnResourcesChanged;
            control.AttachedToVisualTree -= OnAttached;
            control.DetachedFromVisualTree -= OnDetached;
            UnwatchColorValues();
        }

        private void OnChanged(object? sender, EventArgs e) => Refresh();

        private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => Refresh();

        private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            WatchColorValues();
            // The host (and so the colour values) may differ from where it was resolved.
            Refresh();
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => UnwatchColorValues();

        private void WatchColorValues()
        {
            UnwatchColorValues();
            _colorValues = ThemeRef.ColorValuesSource(control);
            if (_colorValues is not null) _colorValues.ColorValuesChanged += OnColorValuesChanged;
        }

        private void UnwatchColorValues()
        {
            if (_colorValues is not null) _colorValues.ColorValuesChanged -= OnColorValuesChanged;
            _colorValues = null;
        }

        private void OnColorValuesChanged(object? sender, PlatformColorValues e)
        {
            if (control.CheckAccess()) Refresh();
            else Dispatcher.UIThread.Post(Refresh);
        }

        private static bool Same(IReadOnlyDictionary<string, ThemeRef>? a, IReadOnlyDictionary<string, ThemeRef>? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
            if (a is null || b is null) return true;
            foreach (var (k, v) in a)
                if (!b.TryGetValue(k, out var other) || other != v) return false;
            return true;
        }

        // The target's brush property of that name (Background, Foreground, BorderBrush, PaneBackground, …).
        private static AvaloniaProperty? BrushProperty(AvaloniaObject target, string name) =>
            AvaloniaPropertyRegistry.Instance.FindRegistered(target, name) is { IsReadOnly: false } p
                && p.PropertyType == typeof(IBrush)
                ? p
                : null;
    }

    /// <summary>One bound property: the token and the brush it resolved to, pushed to the binding when it changes.</summary>
    private sealed class ThemeSlot(ThemeRef themeRef, IBrush? value) : IObservable<object?>, IDisposable
    {
        private IObserver<object?>? _observer;
        private IBrush? _value = value;

        public ThemeRef Ref = themeRef;
        public IDisposable? Binding;

        public void Push(IBrush? value)
        {
            if (Equals(value, _value)) return;
            _value = value;
            _observer?.OnNext(Boxed);
        }

        // No brush: no value at this priority, so the control's own (its theme's) shows.
        private object? Boxed => (object?)_value ?? AvaloniaProperty.UnsetValue;

        // The binding's subscription: undoing it detaches that observer only; the slot's own Dispose ends the binding.
        public IDisposable Subscribe(IObserver<object?> observer)
        {
            _observer = observer;
            observer.OnNext(Boxed);
            return new Detach(this, observer);
        }

        private sealed class Detach(ThemeSlot slot, IObserver<object?> observer) : IDisposable
        {
            public void Dispose()
            {
                if (ReferenceEquals(slot._observer, observer)) slot._observer = null;
            }
        }

        public void Dispose()
        {
            var binding = Binding;
            Binding = null;
            _observer = null;
            binding?.Dispose();
        }
    }
}
