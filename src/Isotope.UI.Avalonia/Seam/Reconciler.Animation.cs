using Avalonia;
using Avalonia.Animation;
using Avalonia.Media;
using Avalonia.Diagnostics;
using Avalonia.VisualTree;

namespace Isotope.UI.Core;

// Basic animation (#235), as spike L recommends (docs/spikes/L-animation.md, section 5): Avalonia's property transitions,
// one transform per channel. The opacity is the control's own Opacity, animated by a DoubleTransition in its Transitions.
// The scale, rotation and translation are a ScaleTransform, a RotateTransform and a TranslateTransform in one
// TransformGroup, set once as the control's RenderTransform, each transform with its own Transitions, so only the
// channels whose transition is declared animate (Reactor's behaviour; one TransformOperations can't do that).

public sealed partial class Reconciler
{
    /// <summary>The transforms of a control's scale, rotation and translation, in the group set as its RenderTransform.</summary>
    internal sealed class VisualChannels
    {
        public ScaleTransform Scale { get; } = new();
        public RotateTransform Rotate { get; } = new();
        public TranslateTransform Translate { get; } = new();
        public TransformGroup Group { get; } = new();

        public VisualChannels()
        {
            // Scale, then rotation, around RenderTransformOrigin, then the translation: WinUI's order for a visual's
            // Scale, RotationAngle and Translation (a translation after the turn about the origin is the same one).
            Group.Children.Add(Scale);
            Group.Children.Add(Rotate);
            Group.Children.Add(Translate);
        }
    }

    // Whether the modifiers use the transform channels or any transition: the rest of this file runs only then.
    private static bool HasTransform(ElementModifiers? m)
        => m is not null && (m.Scale is not null || m.Rotation is not null || m.Translation is not null || m.Transitions is { HasTransform: true });

    private static bool Animates(ElementModifiers? m) => HasTransform(m) || m?.Transitions?.Opacity is not null;

    /// <summary>
    /// Writes the opacity, the transform channels, their pivot and their transitions (#235). The five rules of spike L
    /// (section 4.3), each measured to matter:
    /// <list type="number">
    /// <item>a value is written only when it differs from the last render's, as the other modifiers (an equal value
    /// written again doesn't restart a transition, but the transitions are kept on that rule too);</item>
    /// <item>a channel's transition objects are kept while its declaration is equal (<see cref="TransitionTiming"/>
    /// compares easings by value), because new ones cut a running animation to its end;</item>
    /// <item>on a control in the visual tree, the transitions are written before the values, so a value declared in the
    /// same render as its transition animates;</item>
    /// <item>on a control not in the tree yet (a mount), the values go first: a transform isn't a visual, so its
    /// transitions run while the control is detached and would animate the mount from the identity (the control's own
    /// transitions are off until it is attached, so either order mounts the opacity without animating);</item>
    /// <item>the opacity transition joins the transitions the control's theme gives it (a Button's on its RenderTransform)
    /// rather than replacing them, built again when the control is attached, which is when the theme's arrive; while the
    /// transforms are the control's RenderTransform, the theme's RenderTransform transition is left out.</item>
    /// </list>
    /// A channel whose modifier is taken off goes back to its identity (animated if its transition is still declared);
    /// with every transform modifier and transition off, the RenderTransform is cleared and the transforms dropped.
    /// </summary>
    private static void ApplyVisualModifiers(UIElement control, ref SourceTable table, ElementModifiers? oldM, ElementModifiers? newM)
    {
        table.Write(Visual.RenderTransformOriginProperty, newM?.RenderTransformOrigin);
        if (!Animates(oldM) && !Animates(newM))
        {
            table.Write(Visual.OpacityProperty, newM?.Opacity);
            return;
        }
        var state = GetOrCreateReactorState(control);
        bool attached = control.IsAttachedToVisualTree();
        // The element wrote its own Transitions over Isotope's since the last render (an .OnMount action, or a .Set(...),
        // which runs after the modifiers, #304): merged again on top of them, before any value is written. A setter that
        // writes them on every render replaces Isotope's after the values, which ends a transition just started.
        if ((state.WrittenTransitions is not null || state.Transforms is not null)
            && !ReferenceEquals(control.GetBaseValue(Animatable.TransitionsProperty).GetValueOrDefault(),
                state.WrittenTransitions ?? state.UnderTransitions))
            MergeTransitions(control, state);
        // A second mount pass on the same detached control (a handler's remount, then its wrapper's modifiers, against
        // none): its transforms' transitions, from the first pass, would animate the values written now. They are
        // taken off here, and WriteTransitions builds every declared one again after the values.
        if (!attached && oldM is null && state.Transforms is { } mounted)
            mounted.Scale.Transitions = mounted.Rotate.Transitions = mounted.Translate.Transitions = null;
        if (attached) WriteTransitions(control, state, oldM, newM);
        WriteValues(control, ref table, state, oldM, newM);
        if (!attached) WriteTransitions(control, state, oldM, newM);
        if (!HasTransform(newM) && state.Transforms is { } channels)
        {
            state.Transforms = null;
            if (ReferenceEquals(control.GetBaseValue(Visual.RenderTransformProperty).GetValueOrDefault(), channels.Group))
            {
                // The control's own transform comes back (a Path's, #227, or one an action set); else its theme's.
                if (state.UnderRenderTransform is { } own) control.RenderTransform = own;
                else control.ClearValue(Visual.RenderTransformProperty);
                state.UnderRenderTransform = null;
            }
            // After the clear, so the theme's RenderTransform transition, back now, doesn't animate it.
            MergeTransitions(control, state);
        }
    }

    private static void WriteValues(UIElement control, ref SourceTable table, ReactorState state, ElementModifiers? oldM,
        ElementModifiers? newM)
    {
        table.Write(Visual.OpacityProperty, newM?.Opacity);
        if (!HasTransform(newM)) return;
        // The transforms are new when the last render had no transform channel: its values were all null, so every
        // value set now differs from it and is written, and the unset ones are the new transforms' identity already.
        var channels = EnsureChannels(control, state);
        if (oldM?.Scale != newM!.Scale)
        {
            var scale = newM.Scale ?? new Vector(1, 1);
            channels.Scale.ScaleX = scale.X;
            channels.Scale.ScaleY = scale.Y;
        }
        if (oldM?.Rotation != newM.Rotation) channels.Rotate.Angle = newM.Rotation ?? 0;
        if (oldM?.Translation != newM.Translation)
        {
            var offset = newM.Translation ?? default;
            channels.Translate.X = offset.X;
            channels.Translate.Y = offset.Y;
        }
    }

    private static void WriteTransitions(UIElement control, ReactorState state, ElementModifiers? oldM, ElementModifiers? newM)
    {
        var oldT = oldM?.Transitions;
        var newT = newM?.Transitions;
        if (oldT?.Opacity != newT?.Opacity) SetOpacityTransition(control, state, newT?.Opacity);
        if (!HasTransform(newM)) return;
        var channels = EnsureChannels(control, state);
        if (oldT?.Scale != newT?.Scale)
            channels.Scale.Transitions = BuildTransitions(newT?.Scale, ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty);
        if (oldT?.Rotation != newT?.Rotation)
            channels.Rotate.Transitions = BuildTransitions(newT?.Rotation, RotateTransform.AngleProperty);
        if (oldT?.Translation != newT?.Translation)
            channels.Translate.Transitions = BuildTransitions(newT?.Translation, TranslateTransform.XProperty, TranslateTransform.YProperty);
    }

    // The group is set once, and again only if something else replaced it as the control's RenderTransform (a Path's own
    // transform written by its element, #227, or an action's): while a transform modifier is set, it is the control's
    // transform. A transform of the control's own (a local value, not its theme's) is kept to come back when the group
    // goes. The control's Transitions lose the theme's RenderTransform transition first (MergeTransitions).
    private static VisualChannels EnsureChannels(UIElement control, ReactorState state)
    {
        if (state.Transforms is null)
        {
            state.Transforms = new VisualChannels();
            MergeTransitions(control, state);
        }
        var channels = state.Transforms;
        var current = control.GetBaseValue(Visual.RenderTransformProperty).GetValueOrDefault();
        if (!ReferenceEquals(current, channels.Group))
        {
            state.UnderRenderTransform = current is not null
                && control.GetDiagnostic(Visual.RenderTransformProperty).Priority == Avalonia.Data.BindingPriority.LocalValue
                ? current : null;
            control.RenderTransform = channels.Group;
        }
        return channels;
    }

    private static Transitions? BuildTransitions(TransitionTiming? timing, params AvaloniaProperty[] properties)
    {
        if (timing is not { } t) return null;
        var list = new Transitions();
        foreach (var property in properties)
            list.Add(new DoubleTransition { Property = property, Duration = t.Duration, Easing = EasingOf(t) });
        return list;
    }

    // A default TransitionTiming has no easing: Reactor's curve then, as the modifiers give one left out.
    private static Avalonia.Animation.Easings.Easing EasingOf(TransitionTiming timing) => timing.Easing ?? TransitionTiming.DefaultEasing();

    private static void SetOpacityTransition(UIElement control, ReactorState state, TransitionTiming? timing)
    {
        state.OpacityTransition = timing is { } t
            ? new DoubleTransition { Property = Visual.OpacityProperty, Duration = t.Duration, Easing = EasingOf(t) }
            : null;
        MergeTransitions(control, state);
    }

    private static void OnAttachedMergeTransitions(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is UIElement control && control.GetValue(ReactorAttached.StateProperty) is { } state)
            MergeTransitions(control, state, rereadTheme: true);
    }

    /// <summary>
    /// The control's Transitions: those it has without Isotope's (its theme's, or the element's own from a
    /// <c>.Set(...)</c>), and the declared opacity transition, in a new collection, since the theme's is shared between
    /// controls. While the transform group is the control's RenderTransform, a RenderTransform transition under it is left
    /// out: the Fluent button family has one, and it would hold the group's place with an identity transform while it ran
    /// (it animates TransformOperations only). With neither to add or leave out, the control keeps its own.
    /// </summary>
    /// <remarks>
    /// The theme's styles reach the control when it is attached, so the theme's collection is read again then (with
    /// Isotope's taken off), and otherwise kept from the last read: taking Isotope's off on an attached control would
    /// drop the opacity transition, and Avalonia ends a transition's animation when it leaves the collection. The new
    /// collection holds the same transition object, so a change of the others neither restarts nor cuts it. A theme
    /// changed while the control stays attached isn't read again.
    /// </remarks>
    private static void MergeTransitions(UIElement control, ReactorState state, bool rereadTheme = false)
    {
        if (!state.TransitionsHooked && (state.Transforms is not null || state.OpacityTransition is not null))
        {
            state.TransitionsHooked = true;
            control.AttachedToVisualTree += OnAttachedMergeTransitions;
        }
        var current = control.GetBaseValue(Animatable.TransitionsProperty).GetValueOrDefault();
        bool ours = state.WrittenTransitions is { } written && ReferenceEquals(current, written);
        Transitions? under;
        bool cleared = false;
        if (!ours)
        {
            // Not Isotope's: the element's own (a .Set's local value, which a later render may write again) or the theme's.
            state.UnderIsLocal = current is not null
                && control.GetDiagnostic(Animatable.TransitionsProperty).Priority == Avalonia.Data.BindingPriority.LocalValue;
            under = current;
        }
        else if (rereadTheme && !state.UnderIsLocal)
        {
            control.ClearValue(Animatable.TransitionsProperty);
            cleared = true;
            under = control.Transitions;
        }
        else under = state.UnderTransitions;
        state.UnderTransitions = under;
        state.WrittenTransitions = null;
        bool dropTransform = state.Transforms is not null && under is not null && under.Any(IsRenderTransformTransition);
        if (state.OpacityTransition is null && !dropTransform)
        {
            // Nothing of Isotope's to add or leave out: the control's own again.
            if (ours && state.UnderIsLocal) control.Transitions = under;
            else if (ours && !cleared) control.ClearValue(Animatable.TransitionsProperty);
            return;
        }
        var list = new Transitions();
        if (under is not null)
            foreach (var transition in under)
                if (!(dropTransform && IsRenderTransformTransition(transition))) list.Add(transition);
        if (state.OpacityTransition is { } opacity) list.Add(opacity);
        control.Transitions = list;
        state.WrittenTransitions = list;
    }

    private static bool IsRenderTransformTransition(ITransition transition)
        => transition is TransitionBase { Property: { } property } && property == Visual.RenderTransformProperty;
}
