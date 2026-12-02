using Avalonia.Controls;
using Avalonia.Threading;
using Isotope.UI.Core;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// A root host that schedules its renders on Avalonia's dispatcher, as an app host would (the real host is tier 3):
/// a state change asks for one root pass, posted once however many changes come before it runs.
/// </summary>
internal sealed class DispatcherHost
{
    private readonly Func<Element> _render;
    private Element? _last;
    private bool _queued;
    private bool _unmounted;

    public DispatcherHost(Func<Element> render)
    {
        _render = render;
        Render();
    }

    public Reconciler Reconciler { get; } = new();
    public Border Root { get; } = new();
    public int Renders { get; private set; }

    /// <summary>
    /// Tears the tree down as an app's host does when it goes: effect cleanups run (a fetch in flight is cancelled), and
    /// a state change after it renders nothing.
    /// </summary>
    public void Unmount()
    {
        if (_unmounted) return;
        _unmounted = true;
        if (Root.Child is { } child)
        {
            Reconciler.UnmountChild(child);
            Root.Child = null;
        }
    }

    private void RequestRender()
    {
        if (_queued || _unmounted) return;
        _queued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            if (!_unmounted) Render();
        });
    }

    private void Render()
    {
        var element = _render();
        var next = Reconciler.Reconcile(_last, element, Root.Child, RequestRender);
        if (!ReferenceEquals(next, Root.Child)) Root.Child = next;
        _last = element;
        Renders++;
    }
}
