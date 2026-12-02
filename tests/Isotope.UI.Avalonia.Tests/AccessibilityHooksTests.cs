using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Isotope.UI.Hosting;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The accessibility hooks of #231, headless: <c>UseReducedMotion</c> and <c>UseHighContrastScheme</c> read the
/// registered platform service for what Avalonia doesn't report (here a registered fake: headless has no OS to ask) on
/// the first render and follow it; <c>UseAnnounce</c>'s live region raises the automation name change a screen reader
/// announces. Hosts set the process-wide <see cref="IsotopeApp.UIDispatcher"/>, and the tests register a process-wide
/// service, so these run alone and restore both.
/// </summary>
[Collection(ReactorAppGlobals.Name)]
public sealed class AccessibilityHooksTests : IDisposable
{
    private readonly DispatcherQueue? _previousDispatcher = IsotopeApp.UIDispatcher;
    private readonly IAccessibilityPreferences _previousPreferences = IsotopePlatformServices.AccessibilityPreferences;
    private readonly List<Window> _windows = new();
    private readonly List<IsotopeHostControl> _hosts = new();

    public void Dispose()
    {
        foreach (var h in _hosts) h.Dispose();
        foreach (var w in _windows) w.Close();
        Pump();
        IsotopeApp.UIDispatcher = _previousDispatcher;
        IsotopePlatformServices.AccessibilityPreferences = _previousPreferences;
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    // A root component in a shown headless window; counts its renders.
    private sealed class Mounted
    {
        public required IsotopeHostControl Host;
        public int Renders;

        public string? Text => (Host.Child as TextBlock)?.Text;
    }

    private Mounted Mount(Func<RenderContext, Element> render, Action<IsotopeHostControl>? setUp = null)
    {
        Mounted? m = null;
        var host = new IsotopeHostControl(ctx =>
        {
            m!.Renders++;
            return render(ctx);
        });
        _hosts.Add(host);
        setUp?.Invoke(host);
        m = new Mounted { Host = host };
        var window = new Window { Width = 400, Height = 300, Content = host };
        _windows.Add(window);
        window.Show();
        Pump();
        return m;
    }

    private sealed class FakePreferences : IAccessibilityPreferences
    {
        private bool _reducedMotion;
        public readonly List<int> ReadOn = new(); // the threads ReducedMotion was read on

        public bool ReducedMotion
        {
            get
            {
                lock (ReadOn) ReadOn.Add(Environment.CurrentManagedThreadId);
                return _reducedMotion;
            }
            private set => _reducedMotion = value;
        }
        public string? HighContrastScheme { get; private set; }
        public int Handlers;
        public readonly List<TopLevel?> WatchedFrom = new();
        private readonly List<Action> _watchers = new();

        public IDisposable? Watch(TopLevel? topLevel, Action changed)
        {
            WatchedFrom.Add(topLevel);
            _watchers.Add(changed);
            Handlers++;
            return Subscriptions.Event(() => { }, () => { _watchers.Remove(changed); Handlers--; });
        }

        public FakePreferences With(bool reducedMotion = false, string? scheme = null)
        {
            ReducedMotion = reducedMotion;
            HighContrastScheme = scheme;
            return this;
        }

        public void Set(bool reducedMotion, string? scheme = null)
        {
            With(reducedMotion, scheme);
            foreach (var watcher in _watchers.ToArray()) watcher();
        }
    }

    private sealed class FakeColorValues : IColorValuesSource
    {
        public PlatformColorValues Values = new() { ThemeVariant = PlatformThemeVariant.Light };
        private EventHandler<PlatformColorValues>? _changed;

        public PlatformColorValues GetColorValues() => Values;

        public event EventHandler<PlatformColorValues>? ColorValuesChanged
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public void Set(ColorContrastPreference contrast, PlatformThemeVariant variant)
        {
            Values = Values with { ContrastPreference = contrast, ThemeVariant = variant };
            _changed?.Invoke(this, Values);
        }
    }

    // ── UseReducedMotion ──

    [AvaloniaFact]
    public void UseReducedMotion_reads_the_preference_on_the_first_render_follows_it_and_unsubscribes()
    {
        var prefs = new FakePreferences().With(reducedMotion: true);
        var m = Mount(ctx => TextBlock(ctx.UseReducedMotion() ? "still" : "moving"), h => IsotopePlatformServices.AccessibilityPreferences = prefs);
        Assert.Equal("still", m.Text);
        Assert.Equal(1, m.Renders);
        Assert.Equal(1, prefs.Handlers);

        prefs.Set(reducedMotion: false);
        Pump();
        Assert.Equal("moving", m.Text);
        Assert.Equal(2, m.Renders);

        // A signal with nothing changed doesn't render.
        prefs.Set(reducedMotion: false);
        Pump();
        Assert.Equal(2, m.Renders);

        m.Host.Dispose();
        Assert.Equal(0, prefs.Handlers);
    }

    [AvaloniaFact]
    public void The_watch_is_given_the_hosts_top_level()
    {
        var prefs = new FakePreferences();
        var m = Mount(ctx => TextBlock(ctx.UseReducedMotion().ToString()), h => IsotopePlatformServices.AccessibilityPreferences = prefs);
        Assert.Equal(TopLevel.GetTopLevel(m.Host), Assert.Single(prefs.WatchedFrom));
        Assert.NotNull(prefs.WatchedFrom[0]);
    }

    [AvaloniaFact]
    public void With_no_service_registered_nothing_is_reported()
    {
        // The default: the core reads no OS.
        IsotopePlatformServices.AccessibilityPreferences = null;
        Assert.IsType<NoAccessibilityPreferences>(IsotopePlatformServices.AccessibilityPreferences);
        var colors = new FakeColorValues();
        colors.Set(ColorContrastPreference.High, PlatformThemeVariant.Dark);
        var m = Mount(ctx => TextBlock($"{ctx.UseReducedMotion()} {ctx.UseHighContrastScheme() ?? "none"}"),
            h => h.ColorValuesOverride = colors);
        Assert.Equal("False High Contrast Black", m.Text);
    }

    [AvaloniaFact]
    public void Setting_null_restores_the_default()
    {
        IsotopePlatformServices.AccessibilityPreferences = new FakePreferences().With(reducedMotion: true);
        IsotopePlatformServices.AccessibilityPreferences = null;
        Assert.Same(IsotopePlatformServices.DefaultAccessibilityPreferences, IsotopePlatformServices.AccessibilityPreferences);
        var none = IsotopePlatformServices.DefaultAccessibilityPreferences;
        Assert.False(none.ReducedMotion);
        Assert.Null(none.HighContrastScheme);
        Assert.Null(none.Watch(null, () => { }));
    }

    [AvaloniaFact]
    public void A_signal_from_another_thread_is_handled_on_the_UI_thread()
    {
        var prefs = new FakePreferences();
        var renderThreads = new List<int>();
        var m = Mount(ctx =>
        {
            renderThreads.Add(Environment.CurrentManagedThreadId);
            return TextBlock(ctx.UseReducedMotion() ? "still" : "moving");
        }, h => IsotopePlatformServices.AccessibilityPreferences = prefs);
        Assert.Equal("moving", m.Text);

        // A thread of its own: Task.Run(...).Wait() may run the task inline, on this thread.
        var other = new Thread(() => prefs.Set(reducedMotion: true));
        other.Start();
        other.Join();
        Assert.Equal(1, m.Renders); // not read or rendered off the UI thread
        Pump();
        Assert.Equal("still", m.Text);
        Assert.Equal(2, m.Renders);
        Assert.All(renderThreads, id => Assert.Equal(renderThreads[0], id));
        // The preference itself is read on the UI thread only: the signal is moved there before the hook reads.
        lock (prefs.ReadOn) Assert.All(prefs.ReadOn, id => Assert.Equal(renderThreads[0], id));
    }

    [AvaloniaFact]
    public void A_component_keeps_following_the_service_it_watched()
    {
        var first = new FakePreferences().With(reducedMotion: true);
        var m = Mount(ctx => TextBlock(ctx.UseReducedMotion() ? "still" : "moving"),
            h => IsotopePlatformServices.AccessibilityPreferences = first);
        Assert.Equal("still", m.Text);
        // A service registered later is read at the next render, but the change signal still comes from the first.
        IsotopePlatformServices.AccessibilityPreferences = new FakePreferences();
        first.Set(reducedMotion: false);
        Pump();
        Assert.Equal("moving", m.Text);
        m.Host.Dispose();
        Assert.Equal(0, first.Handlers);
    }

    // ── UseHighContrastScheme ──

    [AvaloniaFact]
    public void UseHighContrastScheme_is_null_without_high_contrast_and_the_schemes_name_with_it()
    {
        var colors = new FakeColorValues();
        var prefs = new FakePreferences().With(scheme: "Night sky");
        var m = Mount(ctx => TextBlock(ctx.UseHighContrastScheme() ?? "none"), h =>
        {
            h.WatchesColorValues = false; // the host's own refresh off (#125): the hook has to follow by itself
            h.ColorValuesOverride = colors;
            IsotopePlatformServices.AccessibilityPreferences = prefs;
        });
        Assert.Equal("none", m.Text);

        colors.Set(ColorContrastPreference.High, PlatformThemeVariant.Dark);
        Pump();
        Assert.Equal("Night sky", m.Text);

        // Another scheme, with the contrast unchanged.
        prefs.Set(reducedMotion: false, scheme: "Desert");
        Pump();
        Assert.Equal("Desert", m.Text);

        colors.Set(ColorContrastPreference.NoPreference, PlatformThemeVariant.Light);
        Pump();
        Assert.Equal("none", m.Text);
    }

    [AvaloniaFact]
    public void UseHighContrastScheme_stands_in_upstreams_names_where_the_platform_names_none()
    {
        var colors = new FakeColorValues();
        colors.Set(ColorContrastPreference.High, PlatformThemeVariant.Dark);
        var m = Mount(ctx => TextBlock(ctx.UseHighContrastScheme() ?? "none"), h =>
        {
            h.ColorValuesOverride = colors;
            IsotopePlatformServices.AccessibilityPreferences = new FakePreferences();
        });
        Assert.Equal("High Contrast Black", m.Text);

        colors.Set(ColorContrastPreference.High, PlatformThemeVariant.Light);
        Pump();
        Assert.Equal("High Contrast White", m.Text);
    }

    [AvaloniaFact]
    public void Outside_a_host_the_accessibility_hooks_read_the_app_and_the_service()
    {
        var prefs = new FakePreferences().With(reducedMotion: true, scheme: "Desert");
        IsotopePlatformServices.AccessibilityPreferences = prefs;
        string? seen = null;
        var host = new TestHost(() => Component(ctx =>
        {
            seen = $"{ctx.UseReducedMotion()} {ctx.UseHighContrastScheme() ?? "none"}";
            return TextBlock(seen);
        }));
        // Headless platform settings report no contrast preference, so the scheme isn't read. Each hook watches, with no
        // top level to watch from.
        Assert.Equal("True none", seen);
        Assert.Equal([null, null], prefs.WatchedFrom);
        host.Unmount();
    }

    // ── Class components ──

    private sealed class AccessibilityProbe : Component
    {
        public static AnnounceHandle? LastHandle;

        public override Element Render()
        {
            var announce = UseAnnounce();
            LastHandle = announce;
            return VStack(announce.Region, TextBlock($"{UseReducedMotion()} {UseHighContrastScheme() ?? "none"}"));
        }
    }

    [AvaloniaFact]
    public void A_class_component_has_the_accessibility_hooks()
    {
        var colors = new FakeColorValues();
        colors.Set(ColorContrastPreference.High, PlatformThemeVariant.Dark);
        var prefs = new FakePreferences().With(reducedMotion: true, scheme: "Aquatic");
        var m = Mount(_ => new ComponentElement(typeof(AccessibilityProbe)), h =>
        {
            h.ColorValuesOverride = colors;
            IsotopePlatformServices.AccessibilityPreferences = prefs;
        });
        var texts = m.Host.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Contains("True Aquatic", texts);

        prefs.Set(reducedMotion: false, scheme: "Aquatic");
        Pump();
        texts = m.Host.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Contains("False Aquatic", texts);

        AccessibilityProbe.LastHandle!.Announce("From a class");
        Assert.Equal("From a class", Region(m.Host).Text);
    }

    // ── UseAnnounce ──

    // The live region in the host's tree: the text block with a live setting.
    private static TextBlock Region(Control root) => root.GetVisualDescendants().OfType<TextBlock>()
        .Single(t => AutomationProperties.GetLiveSetting(t) != AutomationLiveSetting.Off);

    private static List<(object? Old, object? New)> NameChanges(AutomationPeer peer)
    {
        var changes = new List<(object?, object?)>();
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty) changes.Add((e.OldValue, e.NewValue));
        };
        return changes;
    }

    [AvaloniaFact]
    public void Announce_sets_the_live_regions_text_which_its_automation_peer_reports_as_a_name_change()
    {
        AnnounceHandle? handle = null;
        var m = Mount(ctx =>
        {
            handle = ctx.UseAnnounce();
            return VStack(handle.Region, TextBlock("content"));
        });
        var region = Region(m.Host);
        var peer = ControlAutomationPeer.CreatePeerForElement(region);
        var changes = NameChanges(peer);

        handle!.Announce("Saved");
        Assert.Equal("Saved", peer.GetName());
        Assert.Equal(AutomationLiveSetting.Polite, peer.GetLiveSetting());
        Assert.Equal([("", (object?)"Saved")], changes);

        handle.Announce("Deleted", assertive: true);
        Assert.Equal("Deleted", peer.GetName());
        Assert.Equal(AutomationLiveSetting.Assertive, peer.GetLiveSetting());
        Assert.Equal(2, changes.Count);
    }

    [AvaloniaFact]
    public void The_same_message_twice_is_announced_twice()
    {
        AnnounceHandle? handle = null;
        var m = Mount(ctx =>
        {
            handle = ctx.UseAnnounce();
            return VStack(handle.Region);
        });
        var peer = ControlAutomationPeer.CreatePeerForElement(Region(m.Host));
        var changes = NameChanges(peer);

        handle!.Announce("Copied");
        handle.Announce("Copied");
        handle.Announce("Copied");
        Assert.Equal(3, changes.Count);
        // Read aloud, each is the message: only a zero-width space tells them apart.
        Assert.All(changes, c => Assert.Equal("Copied", ((string)c.New!).Replace("\u200B", "")));
    }

    [AvaloniaFact]
    public void The_region_is_hidden_but_left_in_the_automation_tree()
    {
        var m = Mount(ctx => VStack(ctx.UseAnnounce().Region, TextBlock("content")));
        var region = Region(m.Host);
        // Its automation peer exists from the mount, before any client asks: only a peer reports the text change.
        Assert.NotNull(ControlAutomationPeer.FromElement(region));
        Assert.Null(ControlAutomationPeer.FromElement(m.Host.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "content")));
        Assert.Equal(0, region.Bounds.Width);
        Assert.Equal(0, region.Bounds.Height);
        Assert.Equal(0, region.Opacity);
        Assert.False(region.IsHitTestVisible);
        Assert.False(region.Focusable);
        // Visible, so its automation peer is in the tree screen readers walk, and not reported offscreen.
        Assert.True(region.IsEffectivelyVisible);
        Assert.NotEqual(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(region));
        Assert.False(ControlAutomationPeer.CreatePeerForElement(region).IsOffscreen());
    }

    [AvaloniaFact]
    public void The_handle_and_its_region_are_the_same_on_every_render()
    {
        var handles = new List<AnnounceHandle>();
        Action<int>? setN = null;
        var m = Mount(ctx =>
        {
            var (n, set) = ctx.UseState(0);
            setN = set;
            var handle = ctx.UseAnnounce();
            handles.Add(handle);
            return VStack(handle.Region, TextBlock(n.ToString()));
        });
        var region = Region(m.Host);
        handles[0].Announce("Kept");

        setN!(1);
        Pump();
        Assert.Equal(2, handles.Count);
        Assert.Same(handles[0], handles[1]);
        // A re-render keeps the region's control, and doesn't reset the announcement's text.
        Assert.Same(region, Region(m.Host));
        Assert.Equal("Kept", region.Text);
    }

    [AvaloniaFact]
    public void Announcements_before_the_region_mounts_or_after_it_unmounts_are_ignored()
    {
        AnnounceHandle? handle = null;
        Action<bool>? setShow = null;
        var m = Mount(ctx =>
        {
            var (show, set) = ctx.UseState(false);
            setShow = set;
            handle = ctx.UseAnnounce();
            return VStack(show ? handle.Region : null, TextBlock("content"));
        });
        handle!.Announce("Too early");

        setShow!(true);
        Pump();
        var region = Region(m.Host);
        Assert.Equal("", region.Text);
        handle.Announce("Now");
        Assert.Equal("Now", region.Text);

        setShow(false);
        Pump();
        handle.Announce("Too late");
        Assert.Equal("Now", region.Text);
    }

    [AvaloniaFact]
    public void The_region_and_a_text_block_in_the_same_slot_are_never_one_control()
    {
        AnnounceHandle? handle = null;
        Action<bool>? setBusy = null;
        var m = Mount(ctx =>
        {
            var (busy, set) = ctx.UseState(false);
            setBusy = set;
            handle = ctx.UseAnnounce();
            return VStack(busy ? handle.Region : TextBlock("Ready"));
        });
        var ready = (TextBlock)((StackPanel)m.Host.Child!).Children[0];

        // The text block isn't turned into the region: the region mounts afresh, and announces.
        setBusy!(true);
        Pump();
        var region = Region(m.Host);
        Assert.NotSame(ready, region);
        handle!.Announce("Working");
        Assert.Equal("Working", region.Text);

        // Nor the region into the text block: it shows, and an announcement doesn't write over it.
        setBusy(false);
        Pump();
        var shown = (TextBlock)((StackPanel)m.Host.Child!).Children[0];
        Assert.NotSame(region, shown);
        Assert.Equal(1, shown.Opacity);
        handle.Announce("Done");
        Assert.Equal("Ready", shown.Text);
    }

    [AvaloniaFact]
    public void The_apps_own_mount_and_unmount_actions_on_the_region_dont_unhook_it()
    {
        AnnounceHandle? handle = null;
        Action<bool>? setShow = null;
        var mounts = 0;
        var m = Mount(ctx =>
        {
            var (show, set) = ctx.UseState(true);
            setShow = set;
            handle = ctx.UseAnnounce();
            var region = handle.Region.OnMount(_ => mounts++).OnUnmount(_ => { }).Margin(4);
            return VStack(show ? region : null, TextBlock("content"));
        });
        Assert.Equal(1, mounts);
        var control = Region(m.Host);
        Assert.Equal(0, control.Opacity);
        handle!.Announce("Still heard");
        Assert.Equal("Still heard", control.Text);

        setShow!(false);
        Pump();
        handle.Announce("Gone");
        Assert.Equal("Still heard", control.Text);
    }

    [AvaloniaFact]
    public void Announce_from_another_thread_is_posted_to_the_UI_thread()
    {
        AnnounceHandle? handle = null;
        var m = Mount(ctx =>
        {
            handle = ctx.UseAnnounce();
            return VStack(handle.Region);
        });
        var region = Region(m.Host);

        // A thread of its own: Task.Wait may run a task inline, on this (the UI) thread. A control touched from it throws.
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try { handle!.Announce("Downloaded"); }
            catch (Exception ex) { error = ex; }
        });
        worker.Start();
        worker.Join();
        Assert.Null(error);
        Assert.Equal("", region.Text);
        Pump();
        Assert.Equal("Downloaded", region.Text);
    }

    // ── The guide's examples ──

    [AvaloniaFact]
    public void Guide_reduced_motion_example_shows_a_still_text_when_less_motion_is_asked_for()
    {
        var prefs = new FakePreferences();
        var m = Mount(PlatformHookExamples.Loading, h => IsotopePlatformServices.AccessibilityPreferences = prefs);
        Assert.IsType<ProgressBar>(m.Host.Child);

        prefs.Set(reducedMotion: true);
        Pump();
        Assert.Equal("Loading...", m.Text);
    }

    [AvaloniaFact]
    public void Guide_service_example_reduces_motion_over_the_platform_and_follows_both()
    {
        var platform = new FakePreferences().With(scheme: "Desert");
        IsotopePlatformServices.AccessibilityPreferences = platform;
        var setting = PlatformHookExamples.RegisterMotionSetting();
        Assert.Same(setting, IsotopePlatformServices.AccessibilityPreferences);
        var m = Mount(PlatformHookExamples.Loading);
        Assert.IsType<ProgressBar>(m.Host.Child);
        Assert.Equal(1, platform.Handlers);

        setting.Set(reduce: true);
        Pump();
        Assert.Equal("Loading...", m.Text);

        setting.Set(reduce: false);
        Pump();
        Assert.IsType<ProgressBar>(m.Host.Child);

        platform.Set(reducedMotion: true, scheme: "Desert");
        Pump();
        Assert.Equal("Loading...", m.Text);
        Assert.Equal("Desert", setting.HighContrastScheme);

        m.Host.Dispose();
        Assert.Equal(0, platform.Handlers);
        setting.Set(reduce: true); // no watcher left: nothing to call
    }

    [AvaloniaFact]
    public void Guide_announce_example_announces_the_new_count()
    {
        var m = Mount(PlatformHookExamples.Inbox);
        var peer = ControlAutomationPeer.CreatePeerForElement(Region(m.Host));
        var refresh = m.Host.GetVisualDescendants().OfType<Button>().Single();

        refresh.RaiseEvent(new RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        Pump();
        Assert.Equal("1 new messages", peer.GetName());
        Assert.Contains(m.Host.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "1 new");
    }
}
