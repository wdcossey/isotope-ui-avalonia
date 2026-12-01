using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;

namespace Isotope.UI.Core;

// A button's look set on the button itself, so it shows under any theme: AccentButton's brushes (#119), not only a theme
// that styles the Fluent accent class, and SubtleButton's (#223), which the Fluent theme has no class for. Each state's
// brush is a theme token (Theme.Accent, AccentSecondary…), resolved for the button and again when its theme variant,
// resources or the contrast preference change (Reconciler.ApplyThemeBindings, on a holder object). Styles on the button
// point its template's content presenter at them at rest and for the pointer-over, pressed and disabled states, as the
// Fluent theme's own accent styles do with its resources, so they cover the element's own brushes in every state, as that
// class does. A template whose content presenter isn't named PART_ContentPresenter (Avalonia's themes name it so) doesn't
// show them.
internal sealed class ButtonLookBrushes
{
    private sealed class Owner;

    // Declared before the looks that use them: static fields are set in order.
    private static readonly AttachedProperty<Holder?> AccentHolderProperty =
        AvaloniaProperty.RegisterAttached<Owner, Button, Holder?>("IsotopeAccentBrushes");

    private static readonly AttachedProperty<Holder?> SubtleHolderProperty =
        AvaloniaProperty.RegisterAttached<Owner, Button, Holder?>("IsotopeSubtleBrushes");

    /// <summary>
    /// WinUI's AccentButtonStyle's resources, as theme tokens (ThemeTokens.cs resolves them under any theme). WinUI's
    /// border is a gradient (AccentControlElevationBorderBrush) at rest and pointer-over, and clear when pressed or
    /// disabled; the tokens are colours, so the border is clear in every state.
    /// </summary>
    internal static readonly ButtonLookBrushes Accent = new("isotope-accent-brushes-", AccentHolderProperty, new(StringComparer.Ordinal)
    {
        [nameof(Holder.Background)] = Theme.Accent,
        [nameof(Holder.PointerOverBackground)] = Theme.AccentSecondary,
        [nameof(Holder.PressedBackground)] = Theme.AccentTertiary,
        [nameof(Holder.DisabledBackground)] = Theme.AccentDisabled,
        [nameof(Holder.Foreground)] = new("TextOnAccentFillColorPrimaryBrush"),
        [nameof(Holder.PressedForeground)] = new("TextOnAccentFillColorSecondaryBrush"),
        [nameof(Holder.DisabledForeground)] = new("TextOnAccentFillColorDisabledBrush"),
        [nameof(Holder.BorderBrush)] = new("ControlFillColorTransparentBrush"),
    });

    /// <summary>
    /// WinUI's SubtleButtonStyle's resources (#223), as theme tokens: no fill and no border at rest, the subtle fills under
    /// the pointer and when pressed, and the text colours.
    /// </summary>
    internal static readonly ButtonLookBrushes Subtle = new("isotope-subtle-brushes-", SubtleHolderProperty, new(StringComparer.Ordinal)
    {
        [nameof(Holder.Background)] = new("SubtleFillColorTransparentBrush"),
        [nameof(Holder.PointerOverBackground)] = new("SubtleFillColorSecondaryBrush"),
        [nameof(Holder.PressedBackground)] = new("SubtleFillColorTertiaryBrush"),
        [nameof(Holder.DisabledBackground)] = new("SubtleFillColorDisabledBrush"),
        [nameof(Holder.Foreground)] = new("TextFillColorPrimaryBrush"),
        [nameof(Holder.PressedForeground)] = new("TextFillColorSecondaryBrush"),
        [nameof(Holder.DisabledForeground)] = new("TextFillColorDisabledBrush"),
        [nameof(Holder.BorderBrush)] = new("SubtleFillColorTransparentBrush"),
    });

    /// <summary>
    /// The start of the class that marks a button with this look's brushes. Each button's is its own (a number after it),
    /// so its styles reach it and not a button inside it, one with the same look included.
    /// </summary>
    internal readonly string ClassPrefix;

    private static long s_nextClass;

    private readonly AttachedProperty<Holder?> _holderProperty;

    private readonly Dictionary<string, ThemeRef> _tokens;

    private ButtonLookBrushes(string classPrefix, AttachedProperty<Holder?> holderProperty, Dictionary<string, ThemeRef> tokens)
    {
        ClassPrefix = classPrefix;
        _holderProperty = holderProperty;
        _tokens = tokens;
    }

    /// <summary>Gives <paramref name="button"/> this look's brushes, or takes them away.</summary>
    internal void Set(Button button, bool on)
    {
        var holder = button.GetValue(_holderProperty);
        if (on == holder is not null) return;
        if (on)
        {
            holder = new Holder { Class = ClassPrefix + Interlocked.Increment(ref s_nextClass) };
            button.SetValue(_holderProperty, holder);
            Reconciler.ApplyThemeBindings(holder, button, _tokens);
            holder.Styles = StylesFor(holder);
            button.Styles.Add(holder.Styles);
            button.Classes.Add(holder.Class);
        }
        else
        {
            button.Classes.Remove(holder!.Class);
            button.Styles.Remove(holder!.Styles!);
            Reconciler.ReleaseThemeBindings(holder);
            button.ClearValue(_holderProperty);
        }
    }

    /// <summary>
    /// Every update of the button: a resource-refresh pass (<c>Theme.NotifyResourcesChanged()</c>) resolves the tokens
    /// again, as it does an element's own theme bindings, since nothing on the button may have changed.
    /// </summary>
    internal void Refresh(Button button)
    {
        if (button.GetValue(_holderProperty) is { } holder) Reconciler.ApplyThemeBindings(holder, button, _tokens);
    }

    /// <summary>Tests only: whether the button has this look's brushes.</summary>
    internal bool Has(Button button) => button.GetValue(_holderProperty) is not null;

    private static Styles StylesFor(Holder holder)
    {
        // Every state is set on the template's presenter, as the Fluent theme's accent class does, so the accent covers a
        // background, foreground or border the element sets itself (a brush or a token) in every state alike.
        Selector Presenter(Selector? x, string? state)
        {
            var button = x.OfType<Button>().Class(holder.Class);
            if (state is not null) button = button.Class(state);
            return button.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        }
        Setter Bound(AvaloniaProperty property, StyledProperty<IBrush?> source) =>
            new(property, new UnsetIfNull(holder.GetObservable(source)).ToBinding());
        Style State(string? state, StyledProperty<IBrush?> background, StyledProperty<IBrush?> foreground) => new(x => Presenter(x, state))
        {
            Setters =
            {
                Bound(ContentPresenter.BackgroundProperty, background),
                Bound(ContentPresenter.BorderBrushProperty, Holder.BorderBrushProperty),
                Bound(ContentPresenter.ForegroundProperty, foreground),
            },
        };
        return new Styles
        {
            State(null, Holder.BackgroundProperty, Holder.ForegroundProperty),
            // In this order: pressed is pointer-over too, and disabled wins over both.
            State(":pointerover", Holder.PointerOverBackgroundProperty, Holder.ForegroundProperty),
            State(":pressed", Holder.PressedBackgroundProperty, Holder.PressedForegroundProperty),
            State(":disabled", Holder.DisabledBackgroundProperty, Holder.DisabledForegroundProperty),
        };
    }

    // A token that resolves to nothing leaves the theme's own brush, rather than setting none.
    private sealed class UnsetIfNull(IObservable<IBrush?> source) : IObservable<object?>
    {
        public IDisposable Subscribe(IObserver<object?> observer) => source.Subscribe(new Forward(observer));

        private sealed class Forward(IObserver<object?> observer) : IObserver<IBrush?>
        {
            public void OnNext(IBrush? value) => observer.OnNext(value ?? AvaloniaProperty.UnsetValue);
            public void OnError(Exception error) => observer.OnError(error);
            public void OnCompleted() => observer.OnCompleted();
        }
    }

    /// <summary>One button's brushes of a look, each bound to its token.</summary>
    internal sealed class Holder : AvaloniaObject
    {
        public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(Background));
        public static readonly StyledProperty<IBrush?> PointerOverBackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(PointerOverBackground));
        public static readonly StyledProperty<IBrush?> PressedBackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(PressedBackground));
        public static readonly StyledProperty<IBrush?> DisabledBackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(DisabledBackground));
        public static readonly StyledProperty<IBrush?> ForegroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(Foreground));
        public static readonly StyledProperty<IBrush?> PressedForegroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(PressedForeground));
        public static readonly StyledProperty<IBrush?> DisabledForegroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(DisabledForeground));
        public static readonly StyledProperty<IBrush?> BorderBrushProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(BorderBrush));

        public IBrush? Background => GetValue(BackgroundProperty);
        public IBrush? PointerOverBackground => GetValue(PointerOverBackgroundProperty);
        public IBrush? PressedBackground => GetValue(PressedBackgroundProperty);
        public IBrush? DisabledBackground => GetValue(DisabledBackgroundProperty);
        public IBrush? Foreground => GetValue(ForegroundProperty);
        public IBrush? PressedForeground => GetValue(PressedForegroundProperty);
        public IBrush? DisabledForeground => GetValue(DisabledForegroundProperty);
        public IBrush? BorderBrush => GetValue(BorderBrushProperty);

        /// <summary>The class that marks this holder's button.</summary>
        public required string Class { get; init; }

        /// <summary>The styles this holder's button was given, to take away again.</summary>
        public Styles? Styles { get; set; }
    }
}
