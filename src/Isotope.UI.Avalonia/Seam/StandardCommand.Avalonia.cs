using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace Isotope.UI.Core;

// The Avalonia half of upstream's StandardCommand (#193): src/Reactor/Core/StandardCommand.cs is vendored (tier 2), and
// the transform rules standard-command-* (tools/sync/transforms.json) point its WinUI key modifiers and symbol icons
// here. Upstream's Ctrl is the platform's command modifier (Cmd on macOS), and each symbol is the glyph WinUI draws.

/// <summary>
/// The preset commands' shortcuts on the running platform: the command modifier of Avalonia's
/// <see cref="PlatformHotkeyConfiguration"/>, which its own text box shortcuts use: Ctrl on Windows and Linux, Cmd
/// (<see cref="KeyModifiers.Meta"/>) on macOS. Before Avalonia is set up there is none: then it is Cmd on macOS and Ctrl
/// elsewhere.
/// </summary>
internal static class StandardCommandKeys
{
    /// <summary>Upstream's Ctrl: the platform's command modifier, read on each call (a preset is made in a render).</summary>
    internal static KeyModifiers CommandModifiers =>
        CommandModifiersOf(Application.Current?.PlatformSettings?.HotkeyConfiguration, OperatingSystem.IsMacOS());

    /// <summary>Upstream's Ctrl+Y, or Shift+Cmd+Z where the command modifier is Cmd (macOS's Redo).</summary>
    internal static KeyboardAcceleratorData Redo => RedoFor(CommandModifiers);

    internal static KeyModifiers CommandModifiersOf(PlatformHotkeyConfiguration? hotkeys, bool macOS) =>
        hotkeys?.CommandModifiers ?? (macOS ? KeyModifiers.Meta : KeyModifiers.Control);

    internal static KeyboardAcceleratorData RedoFor(KeyModifiers command) =>
        command.HasFlag(KeyModifiers.Meta) ? new(Key.Z, command | KeyModifiers.Shift) : new(Key.Y, command);
}

/// <summary>
/// The glyphs WinUI's SymbolIcon draws for the symbols the presets name (WinUI 3, Windows App SDK 1.5 and later): code
/// points of the Segoe Fluent Icons font that Windows installs, as the migration's symbol table has them
/// (src/Isotope.UI.Migration/Tables/winui-symbols.json, #150). Other systems lack the font (Isotope doesn't ship it).
/// </summary>
internal static class StandardCommandGlyphs
{
    internal const string Cut = "";
    internal const string Copy = "";
    internal const string Paste = "";
    internal const string Undo = "";
    internal const string Redo = "";
    internal const string Delete = "";
    internal const string Save = "";
    internal const string OpenFile = "";
    internal const string Share = "";
    internal const string Play = "";
    internal const string Pause = "";
    internal const string Stop = "";
    internal const string Forward = "";
    internal const string Back = "";
}
