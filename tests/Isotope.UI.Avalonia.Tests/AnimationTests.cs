using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Isotope.UI;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The examples of docs/guide/animation.md (#235): each region is a snippet of the page (DocSnippetTests checks they
/// match), and AnimationTests runs them.
/// </summary>
internal static class AnimationExamples
{
    #region animation-reveal
    public static Element Reveal(RenderContext ctx)
    {
        var (open, setOpen) = ctx.UseState(false);
        return VStack(8,
            Button(open ? "Hide details" : "Show details", () => setOpen(!open)),
            Border(TextBlock("Details"))
                // Faded out and 20 px up while closed; the transitions animate each change.
                .Opacity(open ? 1 : 0)
                .Translation(0, open ? 0 : -20)
                .OpacityTransition()
                .TranslationTransition(TimeSpan.FromMilliseconds(200), new CubicEaseOut()));
    }
    #endregion

    #region animation-pivot
    public static Element Needle(double degrees) =>
        Rectangle()
            .Fill(Brushes.OrangeRed)
            .Size(4, 60)
            // Turns about the middle of its bottom edge, not its centre.
            .RenderTransformOrigin(new RelativePoint(0.5, 1, RelativeUnit.Relative))
            .Rotation(degrees)
            .RotationTransition();
    #endregion
}

/// <summary>
/// Basic animation (#235), headless: the opacity, scale, rotation and translation modifiers, their transitions, and the
/// reconciler's five rules (spike L, docs/spikes/L-animation.md, sections 4.3 and 5).
/// </summary>
/// <remarks>
/// Headless time is real time: Avalonia's animation clock reads a stopwatch on each frame the dispatcher renders, and a
/// transition's time 0 is the first frame after the write that started it. So a test doesn't expect a value at a fixed sleep: it measures the elapsed time around the ticks
/// (<see cref="Track"/>) and checks the progress read against the range of progress that time allows, with a margin. A
/// slow runner that stalls widens the range (past the end, any progress up to 1 passes), so a stall can't fail a test; a
/// broken rule still fails on a run that isn't stalled, since its value is off the range.
/// </remarks>
public sealed class AnimationTests : IDisposable
{
    // Linear, so the progress read is the progress of the time; long enough for a mid-flight read on a slow runner.
    private static readonly TimeSpan D = TimeSpan.FromMilliseconds(600);
    private const double Margin = 0.1;
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Pump();
    }

    // A running transition asks for its next frame through a dispatcher timer (Avalonia's MediaContext, every 16 ms), and
    // the dispatcher fires a due timer only after it runs a job: on an empty queue, RunJobs runs nothing, the frame never
    // comes and the animation clock stands still (a test-only stall; an app's dispatcher fires its timers itself). So
    // each pump posts an empty job first.
    private static void Pump()
    {
        Dispatcher.UIThread.Post(static () => { });
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The time of a transition started by the writes just before <see cref="Start"/>, in bounds.</summary>
    private sealed class Track
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private readonly double _firstEnd;

        private Track()
        {
            Pump(); // the transition's first tick: its time 0, between 0 and _firstEnd on the watch
            _firstEnd = _watch.Elapsed.TotalMilliseconds;
        }

        public static Track Start() => new();

        /// <summary>The time on the watch since the start, in milliseconds.</summary>
        public double Now => _watch.Elapsed.TotalMilliseconds;

        /// <summary>The time on the watch just before the last <see cref="At"/>'s tick, in milliseconds.</summary>
        public double LastTick { get; private set; }

        /// <summary>
        /// Waits until <paramref name="ms"/> after the start and ticks; returns the progress of a linear
        /// <see cref="D"/>-long transition that this tick's time allows, from the least to the most.
        /// </summary>
        public (double Least, double Most) At(double ms)
        {
            while (_watch.Elapsed.TotalMilliseconds < ms) Thread.Sleep(2);
            var before = _watch.Elapsed.TotalMilliseconds;
            LastTick = before;
            Pump();
            var after = _watch.Elapsed.TotalMilliseconds;
            return (Math.Clamp((before - _firstEnd) / D.TotalMilliseconds, 0, 1), Math.Clamp(after / D.TotalMilliseconds, 0, 1));
        }
    }

    private static void AssertOnTrack(string what, double from, double to, double value, (double Least, double Most) allowed)
    {
        var progress = (value - from) / (to - from);
        Assert.True(progress >= allowed.Least - Margin && progress <= allowed.Most + Margin,
            $"{what}: progress {progress:F3} (value {value:F3}), where the time allows {allowed.Least:F3} to {allowed.Most:F3}");
    }

    // A host in a window: the reconciler's tree under its root border, re-rendered by Render().
    private TestHost Show(Func<Element> render)
    {
        var host = new TestHost(render);
        var window = new Window { Width = 600, Height = 400, Content = host.Root };
        _windows.Add(window);
        window.Show();
        Pump();
        return host;
    }

    private static Element Box(string name) => Border(null).Width(40).Height(40).Background(Brushes.Red)
        .HorizontalAlignment(HorizontalAlignment.Left).AutomationName(name);

    private static Border Named(TestHost host, string name)
        => host.All<Border>().Single(b => global::Avalonia.Automation.AutomationProperties.GetName(b) == name);

    private static ScaleTransform ScaleOf(Control c) => (ScaleTransform)((TransformGroup)c.RenderTransform!).Children[0];
    private static RotateTransform RotateOf(Control c) => (RotateTransform)((TransformGroup)c.RenderTransform!).Children[1];
    private static TranslateTransform TranslateOf(Control c) => (TranslateTransform)((TransformGroup)c.RenderTransform!).Children[2];

    // A new easing object on every call, as a render that writes new LinearEasing() does: equal by type, so it keeps the
    // running transitions.
    private static T Linear<T>(T el, bool opacity = false, bool scale = false, bool rotation = false, bool translation = false) where T : Element
    {
        if (opacity) el = el.OpacityTransition(D, new LinearEasing());
        if (scale) el = el.ScaleTransition(D, new LinearEasing());
        if (rotation) el = el.RotationTransition(D, new LinearEasing());
        if (translation) el = el.TranslationTransition(D, new LinearEasing());
        return el;
    }

    [AvaloniaFact]
    public void Each_channel_animates_a_change_with_its_transition_and_ends_at_its_target()
    {
        var moved = false;
        var host = Show(() => VStack(
            Linear(Box("opacity").Opacity(moved ? 0 : 1), opacity: true),
            Linear(Box("scale").Scale(moved ? 2 : 1), scale: true),
            Linear(Box("rotation").Rotation(moved ? 90 : 0), rotation: true),
            Linear(Box("translation").Translation(moved ? 200 : 0, 0), translation: true)));
        var (opacity, scale, rotation, translation) = (Named(host, "opacity"), Named(host, "scale"), Named(host, "rotation"), Named(host, "translation"));
        Assert.Equal(1, opacity.Opacity);
        Assert.Equal(1, ScaleOf(scale).ScaleX);

        moved = true;
        host.Render();
        var track = Track.Start();
        var mid = track.At(D.TotalMilliseconds / 2);
        AssertOnTrack("opacity", 1, 0, opacity.Opacity, mid);
        AssertOnTrack("scale x", 1, 2, ScaleOf(scale).ScaleX, mid);
        AssertOnTrack("scale y", 1, 2, ScaleOf(scale).ScaleY, mid);
        AssertOnTrack("rotation", 0, 90, RotateOf(rotation).Angle, mid);
        AssertOnTrack("translation", 0, 200, TranslateOf(translation).X, mid);
        // The animated transform is the control's: its matrix moves with it.
        AssertOnTrack("the render transform's offset", 0, 200, translation.RenderTransform!.Value.M31, mid);

        track.At(D.TotalMilliseconds + 100);
        Assert.Equal(0, opacity.Opacity);
        Assert.Equal((2.0, 2.0), (ScaleOf(scale).ScaleX, ScaleOf(scale).ScaleY));
        Assert.Equal(90, RotateOf(rotation).Angle);
        Assert.Equal((200.0, 0.0), (TranslateOf(translation).X, TranslateOf(translation).Y));
    }

    [AvaloniaFact]
    public void Only_the_channels_with_a_transition_animate()
    {
        var moved = false;
        var host = Show(() => Linear(Box("box").Opacity(moved ? 0 : 1).Scale(moved ? 2 : 1).Rotation(moved ? 90 : 0)
            .Translation(moved ? 200 : 0, 0), scale: true));
        var box = Named(host, "box");

        moved = true;
        host.Render();
        var mid = Track.Start().At(D.TotalMilliseconds / 2);
        AssertOnTrack("scale", 1, 2, ScaleOf(box).ScaleX, mid);
        Assert.Equal(0, box.Opacity);
        Assert.Equal(90, RotateOf(box).Angle);
        Assert.Equal(200, TranslateOf(box).X);
    }

    [AvaloniaFact]
    public void A_mount_shows_its_values_at_once_with_their_transitions_declared()
    {
        Element Animated(string name) => Linear(Box(name).Opacity(0.4).Scale(1.5).Rotation(30).Translation(50, 10),
            opacity: true, scale: true, rotation: true, translation: true);
        var second = false;
        // The first one mounts before its host is in the window; the second in a later render, under an attached parent.
        var host = Show(() => second ? VStack(Animated("first"), Animated("second")) : VStack(Animated("first")));
        second = true;
        host.Render();
        Pump();
        foreach (var name in new[] { "first", "second" })
        {
            var box = Named(host, name);
            Assert.Equal(0.4, box.Opacity);
            Assert.Equal((1.5, 1.5), (ScaleOf(box).ScaleX, ScaleOf(box).ScaleY));
            Assert.Equal(30, RotateOf(box).Angle);
            Assert.Equal((50.0, 10.0), (TranslateOf(box).X, TranslateOf(box).Y));
        }
    }

    [AvaloniaFact]
    public void A_value_declared_in_the_same_render_as_its_transition_animates()
    {
        var moved = false;
        var host = Show(() => VStack(
            // An opacity and a transform the control has already, then given a transition with their new values.
            moved ? Linear(Box("existing").Opacity(0).Scale(2), opacity: true, scale: true) : Box("existing").Opacity(1).Scale(1),
            // A first transform: the render that creates the transforms also declares the transition.
            moved ? Linear(Box("fresh").Translation(200, 0), translation: true) : Box("fresh")));
        Assert.Null(Named(host, "fresh").RenderTransform);

        moved = true;
        host.Render();
        var mid = Track.Start().At(D.TotalMilliseconds / 2);
        AssertOnTrack("opacity", 1, 0, Named(host, "existing").Opacity, mid);
        AssertOnTrack("scale", 1, 2, ScaleOf(Named(host, "existing")).ScaleX, mid);
        AssertOnTrack("first translation", 0, 200, TranslateOf(Named(host, "fresh")).X, mid);
    }

    [AvaloniaFact]
    public void A_render_with_the_same_values_and_equal_transitions_keeps_the_running_animation()
    {
        var moved = false;
        var margin = 0.0;
        // Each render makes new easing objects (Linear), and the third changes another modifier, so the reconciler
        // compares the channels themselves rather than skipping the element.
        var host = Show(() => Linear(Box("box").Opacity(moved ? 0 : 1).Translation(moved ? 200 : 0, 0).Margin(margin),
            opacity: true, translation: true));
        var box = Named(host, "box");
        var opacityTransition = box.Transitions!.Single(t => t is DoubleTransition { Property.Name: "Opacity" });
        var translateTransitions = TranslateOf(box).Transitions;

        moved = true;
        host.Render();
        var track = Track.Start();
        track.At(D.TotalMilliseconds / 3);
        host.Render(); // equal: the element is skipped
        track.At(D.TotalMilliseconds / 2);
        margin = 1;
        host.Render(); // another modifier changed: the channels are compared, and nothing of theirs is written
        Assert.Same(opacityTransition, box.Transitions!.Single(t => t is DoubleTransition { Property.Name: "Opacity" }));
        Assert.Same(translateTransitions, TranslateOf(box).Transitions);
        // Read late, where a restart from the middle would lag the original track by about 0.17.
        var late = track.At(D.TotalMilliseconds * 0.85);
        AssertOnTrack("opacity", 1, 0, box.Opacity, late);
        AssertOnTrack("translation", 0, 200, TranslateOf(box).X, late);
    }

    [AvaloniaFact]
    public void A_changed_transition_is_rebuilt_which_ends_the_running_one_at_its_target()
    {
        var moved = false;
        var duration = D;
        var host = Show(() => Box("box").Opacity(moved ? 0.2 : 1).OpacityTransition(duration, new LinearEasing()));
        var box = Named(host, "box");
        var before = box.Transitions!.Single(t => t is DoubleTransition { Property.Name: "Opacity" });

        moved = true;
        host.Render();
        var track = Track.Start();
        track.At(D.TotalMilliseconds / 4);
        duration = D * 2;
        host.Render();
        Pump();
        var after = Assert.IsType<DoubleTransition>(box.Transitions!.Single(t => t is DoubleTransition { Property.Name: "Opacity" }));
        Assert.NotSame(before, after);
        Assert.Equal(D * 2, after.Duration);
        Assert.Equal(0.2, box.Opacity);
    }

    [AvaloniaFact]
    public void A_retarget_continues_from_the_current_value()
    {
        // A jump back to 0 would move by the whole distance covered so far (about 100 px). Continuing, the box moves at
        // most as fast as the first transition did (200 px over D) for the time that passed since the read's tick, which
        // a busy machine stretches (#322): so the bound is that, and never under 20 px, the most a frame or two moves. A
        // run stalled so long that the bound reaches half the distance can't tell the two apart: it is tried again, and
        // skipped (not passed) if every try stalls.
        string? stalled = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var target = 0.0;
            var host = Show(() => Linear(Box("box").Translation(target, 0), translation: true));
            var box = Named(host, "box");

            target = 200;
            host.Render();
            var track = Track.Start();
            track.At(D.TotalMilliseconds / 2);
            var before = TranslateOf(box).X;
            target = 0;
            host.Render();
            Pump();
            var after = TranslateOf(box).X;
            var elapsed = track.Now - track.LastTick;
            var allowed = Math.Max(20, 200 / D.TotalMilliseconds * elapsed + 5);
            var what = $"retarget: {before:F1} before, {after:F1} on the next frame, {elapsed:F0} ms later (allowed {allowed:F1})";
            if (allowed >= Math.Abs(before) / 2)
            {
                stalled = what;
                continue;
            }
            Assert.True(Math.Abs(after - before) < allowed, what);
            return;
        }
        Assert.Skip($"stalled on every try, so a jump couldn't be told from a continuation; last {stalled}");
    }

    [AvaloniaFact]
    public void A_transition_taken_off_mid_flight_leaves_the_target_value()
    {
        var moved = false;
        var declared = true;
        var host = Show(() =>
        {
            var box = Box("box").Opacity(moved ? 0.2 : 1).Translation(moved ? 200 : 0, 0);
            return declared ? Linear(box, opacity: true, translation: true) : box;
        });
        var box = Named(host, "box");

        moved = true;
        host.Render();
        Track.Start().At(D.TotalMilliseconds / 2);
        declared = false;
        host.Render();
        Pump();
        Assert.Equal(0.2, box.Opacity);
        Assert.Equal(200, TranslateOf(box).X);
        Assert.Null(TranslateOf(box).Transitions);
    }

    [AvaloniaFact]
    public void A_channel_taken_off_goes_back_to_its_identity_and_all_off_clears_the_render_transform()
    {
        var stage = 0;
        var host = Show(() => stage switch
        {
            0 => Box("box").Scale(2, 3).Rotation(45).Translation(10, 20).RenderTransformOrigin(RelativePoint.TopLeft),
            1 => Box("box").Rotation(45),
            _ => Box("box"),
        });
        var box = Named(host, "box");
        var group = box.RenderTransform;
        Assert.Equal(RelativePoint.TopLeft, box.RenderTransformOrigin);

        stage = 1;
        host.Render();
        Assert.Same(group, box.RenderTransform);
        Assert.Equal((1.0, 1.0), (ScaleOf(box).ScaleX, ScaleOf(box).ScaleY));
        Assert.Equal(45, RotateOf(box).Angle);
        Assert.Equal((0.0, 0.0), (TranslateOf(box).X, TranslateOf(box).Y));
        // The pivot is Avalonia's default again: the centre.
        Assert.Equal(RelativePoint.Center, box.RenderTransformOrigin);

        stage = 2;
        host.Render();
        Assert.Null(box.RenderTransform);
        Assert.False(box.IsSet(Visual.RenderTransformProperty));
    }

    [AvaloniaFact]
    public void A_buttons_theme_transitions_stay_beside_its_opacity_transition()
    {
        var declared = true;
        var faded = false;
        var host = Show(() =>
        {
            var button = Button("theme", () => { }).Opacity(faded ? 0 : 1);
            return declared ? Linear(button, opacity: true) : button;
        });
        var button = host.All<Button>().Single();
        string Names() => string.Join(", ", button.Transitions?.Select(t => (t as TransitionBase)?.Property?.Name) ?? []);
        // The Fluent theme animates a Button's RenderTransform (its press): that transition stays.
        Assert.Equal("RenderTransform, Opacity", Names());

        faded = true;
        host.Render();
        var mid = Track.Start().At(D.TotalMilliseconds / 2);
        AssertOnTrack("button opacity", 1, 0, button.Opacity, mid);

        declared = false;
        host.Render();
        Assert.Equal("RenderTransform", Names());
    }

    [AvaloniaFact]
    public void A_transform_on_a_shown_button_takes_effect_on_the_next_frame_and_its_theme_transition_comes_back_after()
    {
        var scaled = false;
        var host = Show(() => scaled ? Button("theme", () => { }).Scale(2) : Button("theme", () => { }));
        var button = host.All<Button>().Single();
        string Names() => string.Join(", ", button.Transitions?.Select(t => (t as TransitionBase)?.Property?.Name) ?? []);
        Assert.Equal("RenderTransform", Names());

        // The theme's RenderTransform transition animates TransformOperations only: it would hold an identity transform
        // in the group's place for its 75 ms. It is left out while the group is the button's transform.
        scaled = true;
        host.Render();
        Pump();
        Assert.IsType<TransformGroup>(button.RenderTransform);
        Assert.Equal(2, ScaleOf(button).ScaleX);
        Assert.Equal("", Names());

        scaled = false;
        host.Render();
        Pump();
        Assert.IsNotType<TransformGroup>(button.RenderTransform);
        Assert.Equal("RenderTransform", Names());
    }

    [AvaloniaFact]
    public void A_transitions_collection_written_on_mount_stays_under_the_opacity_transition()
    {
        var mine = new Transitions { new DoubleTransition { Property = Layoutable.WidthProperty, Duration = D } };
        var declared = true;
        var faded = false;
        var host = Show(() =>
        {
            var box = Border(null).OnMount(b => b.Transitions = mine).Width(40).Height(40).Opacity(faded ? 0 : 1).AutomationName("box");
            return declared ? Linear(box, opacity: true) : box;
        });
        var box = Named(host, "box");
        string Names() => string.Join(", ", box.Transitions!.Select(t => ((TransitionBase)t).Property!.Name));
        // Mounted, then attached (the merge runs again then), then rendered again (the action writes its own again).
        Assert.Equal("Width, Opacity", Names());
        faded = true;
        host.Render();
        Assert.Equal("Width, Opacity", Names());
        var mid = Track.Start().At(D.TotalMilliseconds / 2);
        AssertOnTrack("opacity", 1, 0, box.Opacity, mid);

        declared = false;
        host.Render();
        Assert.Same(mine, box.Transitions);
    }

    [AvaloniaFact]
    public void A_setter_that_writes_Transitions_on_every_render_owns_them_so_an_opacity_change_does_not_fade()
    {
        // #304: the setter runs after the opacity transition is merged in and the value written, and replaces them.
        var mine = new Transitions { new DoubleTransition { Property = Layoutable.WidthProperty, Duration = D } };
        var faded = false;
        var host = Show(() => Linear(Border(null).Set(b => b.Transitions = mine).Width(40).Height(40).Opacity(faded ? 0 : 1)
            .AutomationName("box"), opacity: true));
        var box = Named(host, "box");
        Assert.Equal(2, box.Transitions!.Count); // merged when it was attached, after the mount's setters

        faded = true;
        host.Render();
        Assert.Same(mine, box.Transitions);
        Track.Start().At(D.TotalMilliseconds / 2);
        Assert.Equal(0, box.Opacity);
    }

    [AvaloniaFact]
    public void A_transform_added_or_taken_off_mid_flight_keeps_the_running_opacity_animation()
    {
        // A Button: its theme's RenderTransform transition is left out while the transforms are set, so its Transitions
        // are rebuilt both times, and the opacity transition must stay in them.
        var stage = 0;
        var host = Show(() =>
        {
            var button = Linear(Button("b", () => { }).Opacity(stage == 0 ? 1 : 0), opacity: true);
            return stage == 1 ? button.Scale(1.1) : button;
        });
        var button = host.All<Button>().Single();

        stage = 1; // the fade starts, and the first transform comes
        host.Render();
        var track = Track.Start();
        track.At(D.TotalMilliseconds / 4);
        stage = 2; // the last transform goes
        host.Render();
        Assert.IsNotType<TransformGroup>(button.RenderTransform);
        var late = track.At(D.TotalMilliseconds * 0.6);
        AssertOnTrack("opacity", 1, 0, button.Opacity, late);
    }

    [AvaloniaFact]
    public void A_transform_the_control_set_itself_comes_back_when_the_transform_modifiers_go()
    {
        var skew = new SkewTransform(10, 0);
        var turned = false;
        var host = Show(() =>
        {
            var box = Box("box").OnMount(c => c.RenderTransform = skew);
            return turned ? box.Rotation(5) : box;
        });
        var box = Named(host, "box");
        Assert.Same(skew, box.RenderTransform);

        turned = true;
        host.Render();
        Assert.IsType<TransformGroup>(box.RenderTransform);

        turned = false;
        host.Render();
        Assert.Same(skew, box.RenderTransform);
    }

    [AvaloniaFact]
    public void A_paths_own_transform_comes_back_when_the_transform_modifiers_go()
    {
        var own = new ScaleTransform(2, 2);
        var turned = true;
        var host = Show(() =>
        {
            var path = Path2D("M 0 0 L 10 10") with { RenderTransform = own };
            return turned ? path.Rotation(45) : path;
        });
        var path = host.All<global::Avalonia.Controls.Shapes.Path>().Single();
        Assert.IsType<TransformGroup>(path.RenderTransform);

        turned = false;
        host.Render();
        Assert.Same(own, path.RenderTransform);
    }

    [AvaloniaFact]
    public void The_reveal_example_fades_and_slides_the_details_in_and_out()
    {
        var host = Show(() => new FuncElement(AnimationExamples.Reveal));
        var details = host.All<Border>().Single(b => b.Child is TextBlock { Text: "Details" });
        Assert.Equal(0, details.Opacity);
        Assert.Equal(-20, TranslateOf(details).Y);

        TestHost.Click(host.All<Button>().Single());
        host.Flush();
        // Past the longer of the two transitions: the opacity's default 300 ms.
        Track.Start().At(400);
        Assert.Equal(1, details.Opacity);
        Assert.Equal(0, TranslateOf(details).Y);
        Assert.Equal("Hide details", host.All<Button>().Single().Content);
    }

    [AvaloniaFact]
    public void The_pivot_example_turns_the_needle_about_the_middle_of_its_bottom_edge()
    {
        var degrees = 0.0;
        var host = Show(() => AnimationExamples.Needle(degrees));
        var needle = host.All<Rectangle>().Single();
        Assert.Equal(new RelativePoint(0.5, 1, RelativeUnit.Relative), needle.RenderTransformOrigin);
        var transitions = RotateOf(needle).Transitions!;
        var transition = Assert.IsType<DoubleTransition>(Assert.Single(transitions));
        // Reactor's defaults: 300 ms along the curve (0.8, 0, 0.2, 1).
        Assert.Equal(TimeSpan.FromMilliseconds(300), transition.Duration);
        var spline = Assert.IsType<SplineEasing>(transition.Easing);
        Assert.Equal((0.8, 0.0, 0.2, 1.0), (spline.X1, spline.Y1, spline.X2, spline.Y2));

        degrees = 90;
        host.Render();
        Track.Start().At(400);
        Assert.Equal(90, RotateOf(needle).Angle);
        Assert.Same(transitions, RotateOf(needle).Transitions);
    }
}

/// <summary>The modifiers' records (#235): equality of declared transitions, and merging an outer element's.</summary>
public class AnimationModifierTests
{
    [Fact]
    public void Transitions_compare_by_duration_and_easing_value()
    {
        var d = TimeSpan.FromMilliseconds(250);
        Assert.Equal(new TransitionTiming(d, new SplineEasing(0.1, 0.2, 0.3, 0.4)), new TransitionTiming(d, new SplineEasing(0.1, 0.2, 0.3, 0.4)));
        Assert.NotEqual(new TransitionTiming(d, new SplineEasing(0.1, 0.2, 0.3, 0.4)), new TransitionTiming(d, new SplineEasing(0.1, 0.2, 0.3, 0.5)));
        Assert.Equal(new TransitionTiming(d, new SpringEasing(1, 2, 3, 4)), new TransitionTiming(d, new SpringEasing(1, 2, 3, 4)));
        Assert.NotEqual(new TransitionTiming(d, new SpringEasing(1, 2, 3, 4)), new TransitionTiming(d, new SpringEasing(1, 2, 3, 5)));
        Assert.Equal(new TransitionTiming(d, new CubicEaseOut()), new TransitionTiming(d, new CubicEaseOut()));
        Assert.NotEqual(new TransitionTiming(d, new CubicEaseOut()), new TransitionTiming(d, new CubicEaseIn()));
        Assert.NotEqual(new TransitionTiming(d, new LinearEasing()), new TransitionTiming(d * 2, new LinearEasing()));
        // Another type, even one derived from Avalonia's, may hold values of its own: the same object only.
        var mine = new MyEasing();
        Assert.Equal(new TransitionTiming(d, mine), new TransitionTiming(d, mine));
        Assert.NotEqual(new TransitionTiming(d, new MyEasing()), new TransitionTiming(d, new MyEasing()));
        // So two renders that declare the default transition have equal modifiers.
        Assert.True(Element.ModifiersEqual(Border(null).OpacityTransition().Modifiers, Border(null).OpacityTransition().Modifiers));
        Assert.False(Element.ModifiersEqual(Border(null).OpacityTransition().Modifiers, Border(null).ScaleTransition().Modifiers));
    }

    private sealed class MyEasing : LinearEasing;

    [Fact]
    public void Defaults_are_Reactors_and_a_negative_duration_is_refused()
    {
        var timing = Border(null).OpacityTransition().Modifiers!.Transitions!.Opacity!.Value;
        Assert.Equal(TimeSpan.FromMilliseconds(300), timing.Duration);
        var spline = Assert.IsType<SplineEasing>(timing.Easing);
        Assert.Equal((0.8, 0.0, 0.2, 1.0), (spline.X1, spline.Y1, spline.X2, spline.Y2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Border(null).ScaleTransition(TimeSpan.FromMilliseconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TransitionTiming(TimeSpan.FromMilliseconds(-1), null));
    }

    [Fact]
    public void An_outer_elements_transitions_merge_per_channel_with_the_inner_ones()
    {
        var inner = new ElementModifiers { Transitions = new VisualTransitions { Opacity = new(TimeSpan.FromSeconds(1), new LinearEasing()) } };
        var outer = new ElementModifiers
        {
            Scale = new Vector(2, 2),
            Transitions = new VisualTransitions
            {
                Opacity = new(TimeSpan.FromSeconds(2), new LinearEasing()),
                Scale = new(TimeSpan.FromSeconds(3), new LinearEasing()),
            },
        };
        var merged = outer.Merge(inner);
        Assert.Equal(TimeSpan.FromSeconds(1), merged.Transitions!.Opacity!.Value.Duration);
        Assert.Equal(TimeSpan.FromSeconds(3), merged.Transitions.Scale!.Value.Duration);
        Assert.Equal(new Vector(2, 2), merged.Scale);
    }
}
