using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Hooks;
using Isotope.UI.Input;
using Isotope.UI.Layout;
using static Isotope.UI.Factories;
// Isotope.UI.Hooks has a FocusManager too (UseFocus's, as upstream's): this file's is the element refs' one.
using FocusManager = Isotope.UI.Input.FocusManager;

namespace Isotope.UI.Samples;

/// <summary>
/// The sample app: one page per area (#30), chosen from a list beside it (#96), so a real-window run can check what
/// headless tests can't (menus opened with the mouse, hover tooltips, right-click menus, the look of the list and the
/// split view). UI as a function of state: each page is a C# function of its hooks' state, and the root holds the
/// selected page and the tooltip switch.
/// </summary>
public static class SampleApp
{
    /// <summary>The accent behind the todo title, provided by the Basics page.</summary>
    public static readonly Context<IBrush?> Accent = new(null);

    /// <summary>Whether the pages put tooltips on their controls (the View menu's "Show tooltips").</summary>
    public static readonly Context<bool> ShowTips = new(true);

    /// <summary>
    /// The window's size, as Program opens it. 860 wide (#96): beside the list, the Icons page wants 727 with
    /// ubuntu-latest's default font (641 on Windows, measured headless), more than 820 left it.
    /// </summary>
    public const double WindowWidth = 860, WindowHeight = 680;

    /// <summary>The width of the page list beside the pages: "Split view", its longest name, wants 83 on Windows.</summary>
    public const double PaneWidth = 120;

    /// <summary>The pages, in list order: each item of the list and of the Go menu, and each page shown, comes from this list.</summary>
    public static readonly (string Name, Func<RenderContext, Element> Render)[] Pages =
    [
        ("Basics", Basics),
        ("Buttons", ButtonsPage.Render),
        ("Menus", MenusPage.Render),
        ("Flyouts", FlyoutsPage.Render),
        ("Commands", CommandBarPage.Render),
        ("Dialogs", DialogsPage.Render),
        ("Inputs", InputsPage.Render),
        ("Numbers", NumbersPage.Render),
        ("Forms", FormsPage.Render),
        ("Focus", FocusPage.Render),
        ("Pointer", PointerPage.Render),
        ("Panels", PanelsPage.Render),
        ("Split view", SplitViewPage.Render),
        ("Rich text", RichTextPage.Render),
        ("Icons", IconsPage.Render),
        ("Theme", ThemePage.Render),
        ("Animation", AnimationPage.Render),
        ("Lists", ListsPage.Render),
        ("Long lists", LongListsPage.Render),
        ("Collections", CollectionsPage.Render),
        ("Navigation", NavigationPage.Render),
        ("Async data", AsyncDataPage.Render),
        ("Windows", WindowsPage.Render),
        ("Errors", ErrorsPage.Render),
    ];

    public static Element Root(RenderContext ctx)
    {
        var (page, setPage) = ctx.UseState(0);
        var (tips, setTips) = ctx.UseState(true);
        // The theme chosen from the View menu: null until one is, so the app starts as Program set it up (the system's).
        var (theme, setTheme) = ctx.UseState<ThemeVariant?>(null);
        // Setting the app's theme is a side effect of the state, so it runs after the render that chose it.
        ctx.UseEffect(() =>
        {
            if (theme is not null && Application.Current is { } app) app.RequestedThemeVariant = theme;
        }, theme);
        MenuFlyoutItemBase ThemeItem(string header, ThemeVariant variant) =>
            RadioMenuItem(header, "theme", (theme ?? ThemeVariant.Default) == variant, () => setTheme(variant));
        return FlexColumn(
            // The Go menu and the list show one state: choosing from either moves both.
            MenuBar(
                Menu("Go", Pages.Select((p, i) => (MenuFlyoutItemBase)RadioMenuItem(p.Name, "page", i == page, () => setPage(i))).ToArray()),
                Menu("View",
                    ToggleMenuItem("Show tooltips", tips, setTips),
                    MenuSeparator(),
                    ThemeItem("System theme", ThemeVariant.Default),
                    ThemeItem("Light theme", ThemeVariant.Light),
                    ThemeItem("Dark theme", ThemeVariant.Dark))),
            (SplitView(
                // AlwaysSelected: a Ctrl+click on the selected page can't leave the list with nothing selected.
                ListBox(Pages.Select(p => p.Name).ToArray(), page, i => { if (i >= 0) setPage(i); }) with
                {
                    SelectionMode = SelectionMode.AlwaysSelected,
                },
                // Every page stays mounted, in one cell, and only the selected one is shown: each keeps its state, and a
                // hidden page stays live (its effects and timers run on).
                Grid([GridSize.Star()], [GridSize.Star()],
                    Pages.Select((p, i) => (Element?)Component(p.Render).IsVisible(i == page)).ToArray()))
            with
            {
                DisplayMode = SplitViewDisplayMode.Inline,
                OpenPaneLength = PaneWidth,
            })
                .Provide(ShowTips, tips)
                // Fills the height under the menu bar, and no more: with no basis and no min height, the list's own height
                // (every page's name) would stretch it past the window's bottom edge.
                .Flex(grow: 1, basis: 0, minHeight: 0));
    }

    /// <summary>A row of controls, eight apart and centred on one line.</summary>
    public static FlexElement Row(params Element?[] children) =>
        FlexRow(children) with { ColumnGap = 8, AlignItems = FlexAlign.Center };

    /// <summary>Puts a tooltip on <paramref name="el"/> when <paramref name="on"/> (read from <see cref="ShowTips"/>).</summary>
    public static T Tip<T>(this T el, bool on, string tip) where T : Element => on ? el.ToolTip(tip) : el;

    /// <summary>The counter and the todo app of the guide ("Writing components"), one above the other, with element refs between.</summary>
    public static Element Basics(RenderContext ctx) =>
        FlexColumn(
            TextBlock("Counter"),
            Component(Counter),
            TextBlock("Refs"),
            Component(Refs),
            TextBlock("Todo"),
            Component(TodoApp).Provide(Accent, Brushes.LightSteelBlue).Flex(grow: 1))
        with { RowGap = 8, FlexPadding = new Thickness(12) };

    public static Element Counter(RenderContext ctx)
    {
        var (count, setCount) = ctx.UseState(0);
        return VStack(
            TextBlock($"Clicked {count} times"),
            Button("Click", () => setCount(count + 1)));
    }

    /// <summary>Element refs (#157): one button focuses the note box through its ref, another reads its size.</summary>
    public static Element Refs(RenderContext ctx)
    {
        var box = ctx.UseElementRef<TextBox>();
        var (note, setNote) = ctx.UseState("");
        var (size, setSize) = ctx.UseState("");
        return VStack(8,
            TextBox(note, setNote, placeholderText: "A note").Ref(box),
            Row(
                Button("Focus the note", () => FocusManager.Focus(box)),
                Button("Measure it", () => setSize(box.Current is { } c ? $"The note is {c.Bounds.Width:F0} × {c.Bounds.Height:F0}" : "")),
                TextBlock(size)));
    }

    public sealed record Todo(int Id, string Title, bool Done);

    private enum TodoAction { Add, Toggle, Remove, Reverse }

    private sealed record TodoCommand(TodoAction Action, int Id = 0, string Title = "");

    private sealed record TodoState(Todo[] Items, int NextId);

    private static TodoState Reduce(TodoState s, TodoCommand c) => c.Action switch
    {
        TodoAction.Add => s with { Items = [.. s.Items, new Todo(s.NextId, c.Title, false)], NextId = s.NextId + 1 },
        TodoAction.Toggle => s with { Items = s.Items.Select(t => t.Id == c.Id ? t with { Done = !t.Done } : t).ToArray() },
        TodoAction.Remove => s with { Items = s.Items.Where(t => t.Id != c.Id).ToArray() },
        TodoAction.Reverse => s with { Items = Enumerable.Reverse(s.Items).ToArray() },
        _ => s,
    };

    public static Element TodoApp(RenderContext ctx)
    {
        var (draft, setDraft) = ctx.UseState("");
        var (state, dispatch) = ctx.UseReducer<TodoState, TodoCommand>(Reduce, new TodoState([], 1));
        var left = ctx.UseMemo(() => state.Items.Count(t => !t.Done), (object)state.Items);
        var accent = ctx.UseContext(Accent);

        void Add()
        {
            if (draft.Trim().Length == 0) return;
            dispatch(new TodoCommand(TodoAction.Add, Title: draft.Trim()));
            setDraft("");
        }

        return FlexColumn(
            TextBlock("Todos").Background(accent),
            FlexRow(
                TextBox(draft, setDraft, placeholderText: "What needs doing?").Flex(grow: 1),
                Button("Add", Add)) with { ColumnGap = 8 },
            VStack(4, state.Items
                .Select(t => (Element)Component(c => TodoRow(c, t, dispatch)).WithKey("todo-" + t.Id))
                .ToArray()).Flex(grow: 1),
            FlexRow(
                TextBlock($"{left} of {state.Items.Length} left").Flex(grow: 1),
                Button("Reverse", () => dispatch(new TodoCommand(TodoAction.Reverse))))
                with { ColumnGap = 8, AlignItems = FlexAlign.Center })
            with { RowGap = 8 };
    }

    private static Element TodoRow(RenderContext ctx, Todo todo, Action<TodoCommand> dispatch)
    {
        var (toggles, setToggles) = ctx.UseState(0);
        return FlexRow(
            TextBlock((todo.Done ? "[x] " : "[ ] ") + todo.Title).Flex(grow: 1),
            TextBlock($"toggled {toggles}"),
            Button(todo.Done ? "Undo" : "Done", () =>
            {
                setToggles(toggles + 1);
                dispatch(new TodoCommand(TodoAction.Toggle, todo.Id));
            }),
            Button("Remove", () => dispatch(new TodoCommand(TodoAction.Remove, todo.Id))))
            with { ColumnGap = 8, AlignItems = FlexAlign.Center };
    }
}
