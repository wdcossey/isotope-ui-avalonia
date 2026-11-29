using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;

namespace Isotope.UI.Core;

// AccentButton's brushes (#119): the accent look set on the button itself, so it shows under any theme, not only one that
// styles the Fluent accent class. Each state's brush is a theme token (Theme.Accent, AccentSecondary…), resolved for the
// button and again when its theme variant, resources or the contrast preference change (Reconciler.ApplyThemeBindings,
// on a holder object). Styles on the button point its template's content presenter at them for the pointer-over,
// pressed and disabled states, as the Fluent theme's own accent styles do with its resources; a template whose content
// presenter isn't named PART_ContentPresenter (Avalonia's themes name it so) shows the normal brushes in every state.
internal static class AccentButtonBrushes
{
    /// <summary>The class that marks a button with these brushes, so the styles reach it and not a button inside it.</summary>
    internal const string Class = "isotope-accent-brushes";

    private sealed class Owner;

    private static readonly AttachedProperty<Holder?> HolderProperty =
        AvaloniaProperty.RegisterAttached<Owner, Button, Holder?>("IsotopeAccentBrushes");

    // WinUI's AccentButtonStyle's resources, as theme tokens (ThemeTokens.cs resolves them under any theme).
    private static readonly Dictionary<string, ThemeRef> s_tokens = new(StringComparer.Ordinal)
    {
        [nameof(Holder.Background)] = Theme.Accent,
        [nameof(Holder.PointerOverBackground)] = Theme.AccentSecondary,
        [nameof(Holder.PressedBackground)] = Theme.AccentTertiary,
        [nameof(Holder.DisabledBackground)] = Theme.AccentDisabled,
        [nameof(Holder.Foreground)] = new("TextOnAccentFillColorPrimaryBrush"),
        [nameof(Holder.PressedForeground)] = new("TextOnAccentFillColorSecondaryBrush"),
        [nameof(Holder.DisabledForeground)] = new("TextOnAccentFillColorDisabledBrush"),
    };

    /// <summary>Gives <paramref name="button"/> the accent brushes, or takes them away.</summary>
    internal static void Set(Button button, bool on)
    {
        var holder = button.GetValue(HolderProperty);
        if (on == holder is not null) return;
        if (on)
        {
            holder = new Holder();
            button.SetValue(HolderProperty, holder);
            Reconciler.ApplyThemeBindings(holder, button, s_tokens);
            holder.Styles = StylesFor(holder);
            button.Styles.Add(holder.Styles);
            button.Classes.Add(Class);
        }
        else
        {
            button.Classes.Remove(Class);
            button.Styles.Remove(holder!.Styles!);
            Reconciler.ReleaseThemeBindings(holder);
            button.ClearValue(HolderProperty);
        }
    }

    /// <summary>Tests only: whether the button has the accent brushes.</summary>
    internal static bool Has(Button button) => button.GetValue(HolderProperty) is not null;

    private static Styles StylesFor(Holder holder)
    {
        Selector Marked(Selector? x) => x.OfType<Button>().Class(Class);
        Selector Presenter(Selector? x, string state) =>
            Marked(x).Class(state).Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        Setter Bound(AvaloniaProperty property, StyledProperty<IBrush?> source) => new(property, holder.GetObservable(source).ToBinding());
        Style State(string state, StyledProperty<IBrush?> background, StyledProperty<IBrush?> foreground) => new(x => Presenter(x, state))
        {
            Setters =
            {
                Bound(ContentPresenter.BackgroundProperty, background),
                Bound(ContentPresenter.BorderBrushProperty, background),
                Bound(ContentPresenter.ForegroundProperty, foreground),
            },
        };
        return new Styles
        {
            new Style(Marked)
            {
                Setters =
                {
                    Bound(TemplatedControl.BackgroundProperty, Holder.BackgroundProperty),
                    Bound(TemplatedControl.BorderBrushProperty, Holder.BackgroundProperty),
                    Bound(TemplatedControl.ForegroundProperty, Holder.ForegroundProperty),
                },
            },
            // In this order: pressed is pointer-over too, and disabled wins over both.
            State(":pointerover", Holder.PointerOverBackgroundProperty, Holder.ForegroundProperty),
            State(":pressed", Holder.PressedBackgroundProperty, Holder.PressedForegroundProperty),
            State(":disabled", Holder.DisabledBackgroundProperty, Holder.DisabledForegroundProperty),
        };
    }

    /// <summary>One button's accent brushes, each bound to its token.</summary>
    internal sealed class Holder : AvaloniaObject
    {
        public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(Background));
        public static readonly StyledProperty<IBrush?> PointerOverBackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(PointerOverBackground));
        public static readonly StyledProperty<IBrush?> PressedBackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(PressedBackground));
        public static readonly StyledProperty<IBrush?> DisabledBackgroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(DisabledBackground));
        public static readonly StyledProperty<IBrush?> ForegroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(Foreground));
        public static readonly StyledProperty<IBrush?> PressedForegroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(PressedForeground));
        public static readonly StyledProperty<IBrush?> DisabledForegroundProperty = AvaloniaProperty.Register<Holder, IBrush?>(nameof(DisabledForeground));

        public IBrush? Background => GetValue(BackgroundProperty);
        public IBrush? PointerOverBackground => GetValue(PointerOverBackgroundProperty);
        public IBrush? PressedBackground => GetValue(PressedBackgroundProperty);
        public IBrush? DisabledBackground => GetValue(DisabledBackgroundProperty);
        public IBrush? Foreground => GetValue(ForegroundProperty);
        public IBrush? PressedForeground => GetValue(PressedForegroundProperty);
        public IBrush? DisabledForeground => GetValue(DisabledForegroundProperty);

        /// <summary>The styles this holder's button was given, to take away again.</summary>
        public Styles? Styles { get; set; }
    }
}
