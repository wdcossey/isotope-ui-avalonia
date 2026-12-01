using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Isotope.UI.Core;
using Xunit;
using static Isotope.UI.Factories;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// TextBox's selection (#195): <c>SelectionStart</c> and <c>SelectionEnd</c> written after the text and only when they
/// differ from the last render's, and <c>OnSelectionChanged</c> called with Reactor's arguments for the user's changes,
/// once for each, and not for the selection the engine writes.
/// </summary>
public sealed class TextBoxSelectionTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Pump(TestHost host)
    {
        Dispatcher.UIThread.RunJobs();
        host.Flush();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Selection_is_written_at_the_mount()
    {
        var host = new TestHost(() => new TextBoxElement("hello world") { SelectionStart = 6, SelectionEnd = 11 });
        var box = host.All<TextBox>()[0];

        Assert.Equal(6, box.SelectionStart);
        Assert.Equal(11, box.SelectionEnd);
        Assert.Equal("world", box.SelectedText);
    }

    [AvaloniaFact]
    public void SelectionStart_or_SelectionEnd_alone_puts_the_caret_there()
    {
        var end = false;
        var host = new TestHost(() => end
            ? new TextBoxElement("hello") { SelectionEnd = 2 }
            : new TextBoxElement("hello") { SelectionStart = 4 });
        var box = host.All<TextBox>()[0];
        Assert.Equal((4, 4), (box.SelectionStart, box.SelectionEnd));

        end = true;
        host.Render();

        Assert.Equal((2, 2), (box.SelectionStart, box.SelectionEnd));
        Assert.Equal("", box.SelectedText);
    }

    [AvaloniaFact]
    public void Selection_equal_to_the_last_renders_is_not_written_again()
    {
        // The controlled-value rule: a selection the user makes stays across renders for other members, until the
        // element's selection changes.
        Action? bump = null;
        Action<(int, int)>? select = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (n, setN) = ctx.UseState(0);
            var (selection, setSelection) = ctx.UseState((1, 3));
            bump = () => setN(n + 1);
            select = setSelection;
            return new TextBoxElement("hello world", PlaceholderText: "render " + n)
            {
                SelectionStart = selection.Item1, SelectionEnd = selection.Item2,
            };
        }));
        var box = host.All<TextBox>()[0];
        Assert.Equal("el", box.SelectedText);

        box.SelectionStart = box.SelectionEnd = 8; // as a click does
        bump!();
        Pump(host);

        Assert.Equal("render 1", box.PlaceholderText);
        Assert.Equal((8, 8), (box.SelectionStart, box.SelectionEnd));

        select!((0, 5));
        Pump(host);

        Assert.Equal("hello", box.SelectedText);
    }

    [AvaloniaFact]
    public void A_user_selection_is_reported_once_with_the_text_first_index_and_length()
    {
        var reported = new List<(string, int, int)>();
        var host = new TestHost(() => new TextBoxElement("hello world")
        {
            OnSelectionChanged = (text, start, length) => reported.Add((text, start, length)),
        });
        var box = host.All<TextBox>()[0];
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(reported);

        box.SelectAll(); // moves SelectionStart and SelectionEnd, one at a time
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([("hello world", 0, 11)], reported);

        box.SelectionStart = 8; // a backward selection: Avalonia's SelectionStart is where it began
        box.SelectionEnd = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("llo wo", 2, 6), reported[^1]);

        box.CaretIndex = 4;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([("hello world", 0, 11), ("llo wo", 2, 6), ("", 4, 0)], reported);
    }

    [AvaloniaFact]
    public void Keystrokes_that_move_the_selection_are_reported()
    {
        var reported = new List<(string, int, int)>();
        var host = new TestHost(() => new TextBoxElement("abc")
        {
            SelectionStart = 3,
            OnSelectionChanged = (text, start, length) => reported.Add((text, start, length)),
        });
        var box = host.All<TextBox>()[0];
        var window = new Window { Width = 300, Height = 100, Content = host.Root };
        _windows.Add(window);
        window.Show();
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        reported.Clear();

        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("c", 2, 1), ("bc", 1, 2)], reported);
    }

    [AvaloniaFact]
    public void The_engines_own_selection_write_is_not_reported_and_the_next_user_change_is()
    {
        var reported = new List<(string, int, int)>();
        Action<(int, int)>? select = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (selection, setSelection) = ctx.UseState((0, 0));
            select = setSelection;
            return new TextBoxElement("hello world")
            {
                SelectionStart = selection.Item1, SelectionEnd = selection.Item2,
                OnSelectionChanged = (text, start, length) => reported.Add((text, start, length)),
            };
        }));
        var box = host.All<TextBox>()[0];
        Dispatcher.UIThread.RunJobs();

        select!((6, 11));
        Pump(host);
        Assert.Equal("world", box.SelectedText);
        Assert.Empty(reported);

        box.SelectionStart = box.SelectionEnd = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([("", 1, 0)], reported);
    }

    [AvaloniaFact]
    public void Text_and_selection_written_together_land_and_neither_is_reported()
    {
        var texts = new List<string>();
        var selections = new List<(string, int, int)>();
        Action? cut = null;
        Action? paste = null;
        Action? clear = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (text, setText) = ctx.UseState("hello world");
            var (caret, setCaret) = ctx.UseState<int?>(null);
            cut = () => { setText("hello"); setCaret(5); };
            // A caret past the old text's end: written before the text, Avalonia would clamp it, then move it back.
            paste = () => { setText("hello there"); setCaret(11); };
            // The text write alone moves the caret to the one asked for, so the selection isn't written: still no echo.
            clear = () => { setText(""); setCaret(0); };
            return new TextBoxElement(text, v => { texts.Add(v); setText(v); })
            {
                SelectionStart = caret,
                OnSelectionChanged = (t, s, l) => selections.Add((t, s, l)),
            };
        }));
        var box = host.All<TextBox>()[0];
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        selections.Clear();

        cut!();
        Pump(host);

        Assert.Equal("hello", box.Text);
        Assert.Equal((5, 5), (box.SelectionStart, box.SelectionEnd));

        paste!();
        Pump(host);

        Assert.Equal("hello there", box.Text);
        Assert.Equal((11, 11), (box.SelectionStart, box.SelectionEnd));

        clear!();
        Pump(host);

        Assert.Equal("", box.Text);
        Assert.Equal((0, 0), (box.SelectionStart, box.SelectionEnd));
        Assert.Empty(texts);
        Assert.Empty(selections);
    }

    [AvaloniaFact]
    public void A_text_write_that_moves_the_caret_is_reported()
    {
        // The app's text alone: Avalonia clamps the caret to the shorter text, a change the app didn't ask for.
        var reported = new List<(string, int, int)>();
        Action<string>? set = null;
        var host = new TestHost(() => Component(ctx =>
        {
            var (text, setText) = ctx.UseState("hello world");
            set = setText;
            return new TextBoxElement(text, setText)
            {
                OnSelectionChanged = (t, s, l) => reported.Add((t, s, l)),
            };
        }));
        var box = host.All<TextBox>()[0];
        box.CaretIndex = 11;
        Dispatcher.UIThread.RunJobs();
        reported.Clear();

        set!("");
        Pump(host);

        Assert.Equal([("", 0, 0)], reported);
    }

    [AvaloniaFact]
    public void A_backward_selection_echoed_back_by_the_state_keeps_its_direction()
    {
        // Fully controlled: the callback stores the selection and the render writes it. The box holds that selection
        // already, so it isn't written, and a backward selection keeps its caret at the start.
        var host = new TestHost(() => Component(ctx =>
        {
            var (selection, setSelection) = ctx.UseState<(int Start, int Length)>((0, 0));
            return new TextBoxElement("hello world")
            {
                SelectionStart = selection.Start, SelectionEnd = selection.Start + selection.Length,
                OnSelectionChanged = (_, start, length) => setSelection((start, length)),
            };
        }));
        var box = host.All<TextBox>()[0];
        Dispatcher.UIThread.RunJobs();

        box.SelectionStart = 8;
        box.SelectionEnd = 2;
        Pump(host);

        Assert.Equal((8, 2), (box.SelectionStart, box.SelectionEnd));
        Assert.Equal("llo wo", box.SelectedText);
    }

    [AvaloniaFact]
    public void Losing_focus_clears_the_selection_and_is_reported()
    {
        // Avalonia's TextBox clears its selection when it loses focus (ClearSelectionOnLostFocus, true by default),
        // unlike WinUI's, and that is a change the app didn't ask for.
        var reported = new List<(string, int, int)>();
        var host = new TestHost(() => VStack(
            new TextBoxElement("hello") { OnSelectionChanged = (t, s, l) => reported.Add((t, s, l)) },
            Button("other", () => { })));
        var box = host.All<TextBox>()[0];
        var window = new Window { Width = 300, Height = 100, Content = host.Root };
        _windows.Add(window);
        window.Show();
        box.Focus();
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        reported.Clear();

        host.All<Button>()[0].Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("", 0, 0)], reported);
    }

    [AvaloniaFact]
    public void A_box_set_to_keep_its_selection_on_lost_focus_keeps_it()
    {
        // The guide's way to keep it, as WinUI does: Avalonia's ClearSelectionOnLostFocus, through .Set.
        var reported = new List<(string, int, int)>();
        var host = new TestHost(() => VStack(
            new TextBoxElement("hello") { OnSelectionChanged = (t, s, l) => reported.Add((t, s, l)) }
                .Set(tb => tb.ClearSelectionOnLostFocus = false),
            Button("other", () => { })));
        var box = host.All<TextBox>()[0];
        var window = new Window { Width = 300, Height = 100, Content = host.Root };
        _windows.Add(window);
        window.Show();
        box.Focus();
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        reported.Clear();

        host.All<Button>()[0].Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("hello", box.SelectedText);
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_removed_box_losing_its_selection_is_not_reported()
    {
        var show = true;
        var reported = new List<(string, int, int)>();
        var host = new TestHost(() => VStack(
            show ? new TextBoxElement("hello") { OnSelectionChanged = (t, s, l) => reported.Add((t, s, l)) } : null,
            Button("other", () => { })));
        var box = host.All<TextBox>()[0];
        var window = new Window { Width = 300, Height = 100, Content = host.Root };
        _windows.Add(window);
        window.Show();
        box.Focus();
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        reported.Clear();

        show = false;
        host.Render(); // the focused box goes: it loses focus, and Avalonia clears its selection
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(host.All<TextBox>());
        Assert.Empty(reported);
    }

    [AvaloniaFact]
    public void A_selection_callback_that_comes_in_a_later_render_is_called()
    {
        // The text callback is there from the start; the selection's comes with an otherwise equal element, which
        // the update can't skip.
        var withSelection = false;
        var reported = new List<(string, int, int)>();
        Action<string> onText = _ => { };
        Action<string, int, int> onSelection = (t, s, l) => reported.Add((t, s, l));
        var host = new TestHost(() => new TextBoxElement("hello", onText)
        {
            OnSelectionChanged = withSelection ? onSelection : null,
        });
        var box = host.All<TextBox>()[0];

        withSelection = true;
        host.Render();
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("hello", 0, 5)], reported);
    }
}
