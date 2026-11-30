using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;

namespace Isotope.UI.Devtools;

/// <summary>
/// Input through Avalonia's own input system, as a user's (the headless platform's pointer and keyboard), so the real
/// input path runs: hit testing, routing, focus, the controls' own handlers. Nothing calls a handler directly. UI thread only.
/// </summary>
internal static class Input
{
    /// <summary>
    /// The point a click on <paramref name="target"/> lands on, in its window's coordinates, checked as a user would see
    /// it: the control must be visible, enabled and inside the window, and the topmost thing at the point must be it or a
    /// control inside <paramref name="within"/> (default: the target). The centre first; where something else is on top
    /// there (another control, or the parent, when a text block's text is narrower than its bounds), the first point of a
    /// grid over the control (5 rows, a column every 16 px or so) that is the control's. None: the click would land on
    /// something else, so it is an error naming what is at the centre.
    /// </summary>
    public static Point ClickPoint(TreeWalk walk, WalkedNode target, WalkedNode? within = null)
    {
        var v = target.Visual;
        if (!v.IsEffectivelyVisible) throw NotInteractable(target, "it is hidden");
        if (v is InputElement { IsEffectivelyEnabled: false }) throw NotInteractable(target, "it is disabled");
        var rect = NodeJson.WindowRect(v, walk.Window);
        if (rect.Width <= 0 || rect.Height <= 0) throw NotInteractable(target, "it has no size");
        var window = new Rect(walk.Window.ClientSize);
        var centre = rect.Center;
        if (!window.Contains(centre))
            throw new DevtoolsException("offscreen", $"'{target.Id}' is outside the window (its centre is at {Describe(centre)}).",
                new JsonObject { ["id"] = target.Id, ["at"] = At(centre) });
        var owner = within ?? target;
        WalkedNode? Hit(Point p) => walk.NodeOf(walk.Window.InputHitTest(p) as Visual);
        var atCentre = Hit(centre);
        if (atCentre is not null && owner.Contains(atCentre)) return centre;
        int columns = Math.Clamp((int)Math.Ceiling(rect.Width / 16), 5, 64), rows = 5;
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                var p = new Point(rect.X + rect.Width * (column + 0.5) / columns, rect.Y + rect.Height * (row + 0.5) / rows);
                if (window.Contains(p) && Hit(p) is { } hit && owner.Contains(hit)) return p;
            }
        throw new DevtoolsException("obscured",
            $"A click on '{target.Id}' would land on {(atCentre is null ? "nothing" : "'" + atCentre.Id + "'")}: it is covered, " +
            "clipped or scrolled out of view (scroll it into view with scroll's 'to').",
            new JsonObject { ["id"] = target.Id, ["hit"] = atCentre?.Id, ["at"] = At(centre) });
    }

    /// <summary>A press and release at <paramref name="point"/>, after moving the pointer there.</summary>
    public static void Click(TopLevel window, Point point, MouseButton button = MouseButton.Left)
    {
        window.MouseMove(point);
        window.MouseDown(point, button);
        window.MouseUp(point, button);
    }

    /// <summary>A key press and release.</summary>
    public static void Key(TopLevel window, Key key, RawInputModifiers modifiers, string? symbol = null)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, symbol);
        window.KeyRelease(key, modifiers, PhysicalKey.None, symbol);
    }

    /// <summary>The platform's gesture for a text command (select all, end of document), or <paramref name="fallback"/>.</summary>
    public static void Gesture(TopLevel window, Func<Avalonia.Input.Platform.PlatformHotkeyConfiguration, List<KeyGesture>> pick, KeyGesture fallback)
    {
        var config = Application.Current?.PlatformSettings?.HotkeyConfiguration;
        var gesture = config is null ? fallback : pick(config).FirstOrDefault() ?? fallback;
        Key(window, gesture.Key, (RawInputModifiers)(int)gesture.KeyModifiers);
    }

    public static JsonObject At(Point p) => new() { ["x"] = NodeJson.Round(p.X), ["y"] = NodeJson.Round(p.Y) };

    private static string Describe(Point p) => $"{NodeJson.Round(p.X)}, {NodeJson.Round(p.Y)}";

    public static DevtoolsException NotInteractable(WalkedNode node, string why) =>
        new("not-interactable", $"'{node.Id}' can't take input: {why}.", new JsonObject { ["id"] = node.Id, ["reason"] = why });

    private static readonly Dictionary<string, Key> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Esc"] = Avalonia.Input.Key.Escape, ["Return"] = Avalonia.Input.Key.Enter, ["Del"] = Avalonia.Input.Key.Delete,
        ["Backspace"] = Avalonia.Input.Key.Back, ["Ins"] = Avalonia.Input.Key.Insert, ["Spacebar"] = Avalonia.Input.Key.Space,
        ["ArrowUp"] = Avalonia.Input.Key.Up, ["ArrowDown"] = Avalonia.Input.Key.Down, ["ArrowLeft"] = Avalonia.Input.Key.Left,
        ["ArrowRight"] = Avalonia.Input.Key.Right, ["PgUp"] = Avalonia.Input.Key.PageUp, ["PgDn"] = Avalonia.Input.Key.PageDown,
        ["PageDown"] = Avalonia.Input.Key.PageDown, ["PageUp"] = Avalonia.Input.Key.PageUp,
    };

    /// <summary>
    /// A key by Avalonia's <see cref="Avalonia.Input.Key"/> name (<c>Enter</c>, <c>Tab</c>, <c>Escape</c>, <c>Down</c>, <c>F2</c>),
    /// a common alias (<c>Esc</c>, <c>ArrowDown</c>, <c>Backspace</c>), or one letter or digit; with the text it types, if any.
    /// </summary>
    public static (Key Key, string? Symbol) ParseKey(string? name)
    {
        var text = name?.Trim() ?? "";
        if (text.Length == 1 && char.IsAsciiLetterOrDigit(text[0]))
            return (char.IsAsciiDigit(text[0]) ? Avalonia.Input.Key.D0 + (text[0] - '0') : Avalonia.Input.Key.A + (char.ToUpperInvariant(text[0]) - 'A'), text);
        if (Aliases.TryGetValue(text, out var alias)) return (alias, Symbol(alias));
        // By name only (Enum.TryParse would take "42" too), and each name: several share a value (Enter and Return).
        foreach (var n in Enum.GetNames<Key>())
            if (n.Equals(text, StringComparison.OrdinalIgnoreCase))
            {
                var k = Enum.Parse<Key>(n);
                return (k, Symbol(k));
            }
        throw new DevtoolsException("unknown-key", $"'{name}' is not a key: use Avalonia's Key names (Enter, Tab, Escape, Down, F2, A), or one letter or digit.");
    }

    private static string? Symbol(Key k) => k switch
    {
        Avalonia.Input.Key.Enter => "\r",
        Avalonia.Input.Key.Tab => "\t",
        Avalonia.Input.Key.Space => " ",
        _ => null,
    };

    /// <summary>Modifier names (<c>Control</c>/<c>Ctrl</c>, <c>Shift</c>, <c>Alt</c>, <c>Meta</c>/<c>Cmd</c>/<c>Win</c>) as input modifiers.</summary>
    public static RawInputModifiers ParseModifiers(IEnumerable<string>? names)
    {
        var mods = RawInputModifiers.None;
        foreach (var n in names ?? [])
        {
            mods |= n.Trim().ToLowerInvariant() switch
            {
                "control" or "ctrl" => RawInputModifiers.Control,
                "shift" => RawInputModifiers.Shift,
                "alt" or "option" => RawInputModifiers.Alt,
                "meta" or "cmd" or "command" or "win" or "super" => RawInputModifiers.Meta,
                _ => throw new DevtoolsException("unknown-key", $"'{n}' is not a modifier: use Control, Shift, Alt or Meta."),
            };
        }
        return mods;
    }

    public static MouseButton ParseButton(string? name) => (name?.Trim().ToLowerInvariant() ?? "left") switch
    {
        "" or "left" => MouseButton.Left,
        "right" => MouseButton.Right,
        "middle" => MouseButton.Middle,
        _ => throw DevtoolsException.InvalidArgument($"'{name}' is not a mouse button: use left, right or middle."),
    };
}
