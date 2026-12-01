using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;
using AvButton = Avalonia.Controls.Button;
using AvComboBox = Avalonia.Controls.ComboBox;
using AvScrollViewer = Avalonia.Controls.ScrollViewer;
using AvSlider = Avalonia.Controls.Slider;
using AvTextBlock = Avalonia.Controls.TextBlock;
using AvTextBox = Avalonia.Controls.TextBox;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Reactor's common members Isotope lacked (#223): a header on a slider and a combo box (shown above the control's own
/// template, inside the control), a slider's step (Avalonia's snapping to ticks, and its SmallChange), a scroll viewer's
/// scroll modes (a Disabled one is the axis's scroll bar, Disabled), the subtle button (its brushes set on the button)
/// and the text box's AcceptsReturn and TextWrapping modifiers.
/// </summary>
public sealed class CommonMemberTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var window in _windows) window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Window Show(TestHost host)
    {
        if (TopLevel.GetTopLevel(host.Root) is Window shown) return shown;
        var window = new Window { Width = 300, Height = 200, Content = host.Root, RequestedThemeVariant = ThemeVariant.Light };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Rerender(TestHost host)
    {
        host.Render();
        Dispatcher.UIThread.RunJobs();
    }

    // The header's text block: in the control's template, above the rest of it.
    private static AvTextBlock HeaderOf(TemplatedControl control)
    {
        var header = ControlHeader.HeaderOf(control) ?? throw new InvalidOperationException("no header");
        Assert.Same(control, header.TemplatedParent);
        Assert.Contains(header, control.GetVisualDescendants());
        return header;
    }

    private static double Top(Visual visual, Visual relativeTo) => visual.TranslatePoint(default, relativeTo)!.Value.Y;

    private static IEnumerable<string?> Texts(Visual control) =>
        control.GetVisualDescendants().OfType<AvTextBlock>().Select(t => t.Text);

    [AvaloniaFact]
    public void A_slider_s_header_is_above_its_track_and_changes_and_goes_with_the_element()
    {
        string? header = "Volume";
        var host = new TestHost(() => Slider(30, 0, 100) with { Header = header });
        Show(host);
        var slider = host.All<AvSlider>().Single();
        var text = HeaderOf(slider);
        Assert.Equal("Volume", text.Text);
        var track = slider.GetVisualDescendants().OfType<Track>().Single();
        Assert.True(Top(text, slider) + text.Bounds.Height <= Top(track, slider), "the header is above the track");
        Assert.True(text.Bounds.Height > 0);
        // WinUI's header: the primary text colour (not the slider's own foreground), not hit-testable, and the slider's label.
        Assert.Equal(Token("TextFillColorPrimaryBrush", slider), ColorOf(text.Foreground));
        Assert.False(text.IsHitTestVisible);
        Assert.Same(text, global::Avalonia.Automation.AutomationProperties.GetLabeledBy(slider));

        header = "Level";
        Rerender(host);
        Assert.Same(slider, host.All<AvSlider>().Single());
        Assert.Same(text, HeaderOf(slider));
        Assert.Equal("Level", text.Text);

        slider.IsEnabled = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Token("TextFillColorDisabledBrush", slider), ColorOf(text.Foreground));

        header = null;
        Rerender(host);
        Assert.Null(ControlHeader.HeaderOf(slider));
        Assert.DoesNotContain("Level", Texts(slider));
        Assert.Single(slider.GetVisualDescendants().OfType<Track>());
        Assert.Null(global::Avalonia.Automation.AutomationProperties.GetLabeledBy(slider));
    }

    [AvaloniaFact]
    public void A_header_keeps_a_label_the_app_gave_and_follows_a_class_that_switches_the_template()
    {
        var label = new AvTextBlock { Text = "Loudness" };
        var compact = new FuncControlTemplate<AvSlider>((_, _) => new Border { Name = "CompactRoot" });
        var host = new TestHost(() => Slider(30, 0, 100).Header("Volume")
            .Set(s => global::Avalonia.Automation.AutomationProperties.SetLabeledBy(s, label)));
        var window = Show(host);
        window.Styles.Add(new Style(x => x.OfType<AvSlider>().Class("compact")) { Setters = { new Setter(TemplatedControl.TemplateProperty, compact) } });
        Dispatcher.UIThread.RunJobs();
        var slider = host.All<AvSlider>().Single();
        Assert.Same(label, global::Avalonia.Automation.AutomationProperties.GetLabeledBy(slider));

        slider.Classes.Add("compact"); // a style gives the slider another template, with no property change after
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Volume", HeaderOf(slider).Text);
        Assert.Contains(slider.GetVisualDescendants(), v => v is Border { Name: "CompactRoot" });
        Assert.Empty(slider.GetVisualDescendants().OfType<Track>());
    }

    [AvaloniaFact]
    public void A_template_the_element_s_setters_give_the_control_is_shown_under_the_header()
    {
        var own = false;
        var template = new FuncControlTemplate<AvSlider>((_, _) => new Border { Name = "OwnRoot" });
        var host = new TestHost(() => own ? Slider(30, 0, 100).Header("Volume").Set(s => s.Template = template) : Slider(30, 0, 100).Header("Volume"));
        Show(host);
        var slider = host.All<AvSlider>().Single();

        own = true;
        Rerender(host);
        Assert.Equal("Volume", HeaderOf(slider).Text);
        Assert.Contains(slider.GetVisualDescendants(), v => v is Border { Name: "OwnRoot" });
    }

    [AvaloniaFact]
    public void A_slider_s_header_stays_when_its_orientation_changes_its_template()
    {
        var orientation = Orientation.Horizontal;
        var host = new TestHost(() => Slider(30, 0, 100).Header("Volume") with { Orientation = orientation });
        Show(host);
        var slider = host.All<AvSlider>().Single();
        Assert.Equal(Orientation.Horizontal, slider.GetVisualDescendants().OfType<Track>().Single().Orientation);

        orientation = Orientation.Vertical;
        Rerender(host);
        Assert.Equal("Volume", HeaderOf(slider).Text);
        var track = slider.GetVisualDescendants().OfType<Track>().Single();
        Assert.Equal(Orientation.Vertical, track.Orientation);
        Assert.True(Top(HeaderOf(slider), slider) < Top(track, slider));
    }

    [AvaloniaFact]
    public void A_combo_box_s_header_is_above_the_box_which_still_selects()
    {
        string? header = "Colour";
        int? selected = null;
        string[] items = ["Red", "Green"]; // the same items each render, so only the header changes
        var host = new TestHost(() => ComboBox(items, 0, i => selected = i) with { Header = header });
        Show(host);
        var combo = host.All<AvComboBox>().Single();
        var text = HeaderOf(combo);
        Assert.Equal("Colour", text.Text);
        var box = combo.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Background"); // the Fluent box
        Assert.True(Top(text, combo) + text.Bounds.Height <= Top(box, combo), "the header is above the box");

        var window = TopLevel.GetTopLevel(combo)!;
        var onHeader = text.TranslatePoint(new Point(4, text.Bounds.Height / 2), window)!.Value;
        window.MouseDown(onHeader, MouseButton.Left);
        window.MouseUp(onHeader, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(combo.IsDropDownOpen, "a click on the header isn't on the box");

        combo.SelectedIndex = 1; // as the user's pick does
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, selected);

        header = null;
        Rerender(host);
        Assert.Null(ControlHeader.HeaderOf(combo));
        Assert.DoesNotContain("Colour", Texts(combo));
    }

    [AvaloniaFact]
    public void A_slider_s_step_moves_the_arrow_keys_and_a_click_on_the_track_in_whole_steps()
    {
        var reported = new List<double>();
        var host = new TestHost(() => Slider(40, 0, 100, reported.Add).StepFrequency(10).Header("Step by 10"));
        var window = Show(host);
        var slider = host.All<AvSlider>().Single();

        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(50, slider.Value);

        // A press a third of the way along the track: 33 moves freely; with the step, 30.
        var track = slider.GetVisualDescendants().OfType<Track>().Single();
        var thumb = track.Thumb!.Bounds.Width;
        var point = track.TranslatePoint(new Point(thumb / 2 + (track.Bounds.Width - thumb) / 3, track.Bounds.Height / 2), window)!.Value;
        TestHost.HoldOffRepeat(slider);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(30, slider.Value);
        Assert.Equal([50, 30], reported);
    }

    [AvaloniaFact]
    public void A_slider_s_step_is_its_snapping_and_small_change_and_its_own_tick_frequency_wins()
    {
        var (step, ticks) = (5.0, 0.0);
        var host = new TestHost(() => Slider(0, 0, 100) with { StepFrequency = step, TickFrequency = ticks });
        var slider = host.All<AvSlider>().Single();
        Assert.Equal((true, 5.0, 5.0), (slider.IsSnapToTickEnabled, slider.TickFrequency, slider.SmallChange));

        ticks = 20;
        Rerender(host);
        Assert.Equal((true, 20.0, 5.0), (slider.IsSnapToTickEnabled, slider.TickFrequency, slider.SmallChange));
        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        Assert.Equal(20, slider.Value); // the ticks win: the next tick, not one step

        (step, ticks) = (0, 0);
        Rerender(host);
        Assert.Equal((false, 0.0, 1.0), (slider.IsSnapToTickEnabled, slider.TickFrequency, slider.SmallChange));
        Assert.False(slider.IsSet(AvSlider.IsSnapToTickEnabledProperty));
        Assert.False(slider.IsSet(RangeBase.SmallChangeProperty));

        step = double.PositiveInfinity; // not a step: an infinite one would make Avalonia's snapping NaN
        Rerender(host);
        Assert.Equal((false, 0.0, 1.0), (slider.IsSnapToTickEnabled, slider.TickFrequency, slider.SmallChange));
    }

    [AvaloniaFact]
    public void A_disabled_scroll_mode_turns_its_axis_off_and_the_content_fits_the_view()
    {
        var (horizontal, vertical) = (ScrollMode.Disabled, ScrollMode.Auto);
        Element content = TextBlock(new string('x', 200)).TextWrapping(); // the same content each render
        var host = new TestHost(() => ScrollViewer(content) with
        {
            HorizontalScrollMode = horizontal, VerticalScrollMode = vertical, VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
        });
        Show(host);
        var viewer = host.All<AvScrollViewer>().Single();
        var block = host.All<AvTextBlock>().Single();
        Assert.Equal((ScrollBarVisibility.Disabled, ScrollBarVisibility.Visible), (viewer.HorizontalScrollBarVisibility, viewer.VerticalScrollBarVisibility));
        Assert.True(block.Bounds.Width <= viewer.Viewport.Width, "the text wraps in the view");

        (horizontal, vertical) = (ScrollMode.Enabled, ScrollMode.Disabled);
        Rerender(host);
        Assert.Equal((ScrollBarVisibility.Auto, ScrollBarVisibility.Disabled), (viewer.HorizontalScrollBarVisibility, viewer.VerticalScrollBarVisibility));
        Assert.True(block.Bounds.Width > viewer.Viewport.Width, "the text runs past the view, which scrolls");

        vertical = ScrollMode.Auto;
        Rerender(host);
        Assert.Equal(ScrollBarVisibility.Visible, viewer.VerticalScrollBarVisibility);
    }

    [AvaloniaFact]
    public void The_scroll_mode_modifiers_set_the_members()
    {
        var viewer = ScrollViewer(TextBlock("a")).HorizontalScrollMode(ScrollMode.Disabled).VerticalScrollMode(ScrollMode.Enabled);
        Assert.Equal((ScrollMode.Disabled, ScrollMode.Enabled), (viewer.HorizontalScrollMode, viewer.VerticalScrollMode));
        Assert.Equal((ScrollMode.Auto, ScrollMode.Auto), (ScrollViewer(TextBlock("a")).HorizontalScrollMode, ScrollViewer(TextBlock("a")).VerticalScrollMode));
    }

    private static ContentPresenter Presenter(AvButton button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static Color Token(string key, Control scope) => ColorOf(ThemeRef.Resolve(key, scope));

    private static void SetState(AvButton button, string pseudoClass, bool on)
    {
        ((IPseudoClasses)button.Classes).Set(pseudoClass, on);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_subtle_button_has_no_fill_at_rest_and_the_subtle_fills_under_the_pointer_and_pressed()
    {
        var enabled = true;
        var host = new TestHost(() => Button("Cancel").SubtleButton().IsEnabled(enabled));
        Show(host);
        var button = host.All<AvButton>().Single();
        var presenter = Presenter(button);
        Assert.Equal(0, ColorOf(presenter.Background).A);
        Assert.Equal(Token("TextFillColorPrimaryBrush", button), ColorOf(presenter.Foreground));
        Assert.Equal(0, ColorOf(presenter.BorderBrush).A);

        SetState(button, ":pointerover", true);
        Assert.Equal(Token("SubtleFillColorSecondaryBrush", button), ColorOf(presenter.Background));
        SetState(button, ":pressed", true);
        Assert.Equal(Token("SubtleFillColorTertiaryBrush", button), ColorOf(presenter.Background));
        Assert.Equal(Token("TextFillColorSecondaryBrush", button), ColorOf(presenter.Foreground));
        SetState(button, ":pressed", false);
        SetState(button, ":pointerover", false);

        enabled = false;
        Rerender(host);
        Assert.Equal(0, ColorOf(presenter.Background).A);
        Assert.Equal(Token("TextFillColorDisabledBrush", button), ColorOf(presenter.Foreground));
    }

    [AvaloniaFact]
    public void The_look_named_last_wins_and_swapping_looks_swaps_the_brushes_on_the_same_button()
    {
        Assert.Equal((true, (AccentButtonLook?)null), (Button("a").AccentButton().SubtleButton().Subtle, Button("a").AccentButton().SubtleButton().Accent));
        var accent = Button("a").SubtleButton().AccentButton(AccentButtonLook.Brushes);
        Assert.Equal((false, (AccentButtonLook?)AccentButtonLook.Brushes), (accent.Subtle, accent.Accent));

        string look = "subtle";
        var host = new TestHost(() => look switch
        {
            "subtle" => Button("Save").SubtleButton(),
            "accent" => Button("Save").AccentButton(AccentButtonLook.Brushes),
            _ => Button("Save"),
        });
        Show(host);
        var button = host.All<AvButton>().Single();
        Assert.True(ButtonLookBrushes.Subtle.Has(button));
        Assert.Single(button.Styles);

        look = "accent";
        Rerender(host);
        Assert.Same(button, host.All<AvButton>().Single());
        Assert.False(ButtonLookBrushes.Subtle.Has(button));
        Assert.True(ButtonLookBrushes.Accent.Has(button));
        Assert.Single(button.Styles);
        Assert.Equal(ColorOf(ThemeRef.Resolve(Theme.Accent.ResourceKey, button)), ColorOf(Presenter(button).Background));

        look = "none";
        Rerender(host);
        Assert.False(ButtonLookBrushes.Accent.Has(button));
        Assert.Empty(button.Styles);
        Assert.Empty(button.Classes);

        look = "subtle"; // only the subtle look differs from the last render's
        Rerender(host);
        Assert.True(ButtonLookBrushes.Subtle.Has(button));
    }

    [AvaloniaFact]
    public void A_text_box_s_AcceptsReturn_and_TextWrapping_modifiers_write_the_control()
    {
        var host = new TestHost(() => TextBox("a").AcceptsReturn().TextWrapping());
        var box = host.All<AvTextBox>().Single();
        Assert.Equal((true, TextWrapping.Wrap), (box.AcceptsReturn, box.TextWrapping));
        var off = TextBox("a").AcceptsReturn(false).TextWrapping(TextWrapping.NoWrap);
        Assert.Equal((false, TextWrapping.NoWrap), (off.AcceptsReturn, off.TextWrapping));
    }

    [AvaloniaFact]
    public void The_guide_s_settings_panel_shows_its_headers_and_steps_its_volume()
    {
        var host = new TestHost(() => Component(CommonMemberExamples.SettingsPanel));
        Show(host);
        Assert.Equal("Volume", HeaderOf(host.All<AvSlider>().Single()).Text);
        Assert.Equal("Theme", HeaderOf(host.All<AvComboBox>().Single()).Text);
        Assert.Equal(ScrollBarVisibility.Disabled, host.All<AvScrollViewer>().Single().HorizontalScrollBarVisibility);
        var box = host.All<AvTextBox>().Single();
        Assert.Equal((true, TextWrapping.Wrap), (box.AcceptsReturn, box.TextWrapping));
        var slider = host.All<AvSlider>().Single();
        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left });
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Assert.Equal(45, slider.Value);
        var reset = host.All<AvButton>().Single();
        Assert.True(ButtonLookBrushes.Subtle.Has(reset));
        TestHost.Click(reset);
        host.Flush();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(50, slider.Value);
    }
}
