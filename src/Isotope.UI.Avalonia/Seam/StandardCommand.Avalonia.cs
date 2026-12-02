using Avalonia.Input;
using Avalonia.Input.Platform;
using Isotope.UI.Hosting;

namespace Isotope.UI.Core;

// The Avalonia half of upstream's StandardCommand (#193): src/Reactor/Core/StandardCommand.cs is vendored (tier 2), and
// the transform rules standard-command-* (tools/sync/transforms.json) point its WinUI key modifiers and symbol icons
// here. Upstream's Ctrl is the platform's command modifier (Cmd on macOS), and each symbol is the glyph WinUI draws.

/// <summary>
/// The preset commands' shortcuts on the running platform: the command modifier of Avalonia's
/// <see cref="PlatformHotkeyConfiguration"/>, which its own text box shortcuts use: Ctrl on Windows and Linux, Cmd
/// (<see cref="KeyModifiers.Meta"/>) on macOS. Before Avalonia is set up, or off the UI thread (a preset made by a
/// background task), the app isn't read (PlatformView.App, as elsewhere in the library): then it is Cmd on macOS and Ctrl
/// elsewhere, as Avalonia's own platforms set it.
/// </summary>
internal static class StandardCommandKeys
{
    /// <summary>Upstream's Ctrl: the platform's command modifier, read on each call (a preset is made in a render).</summary>
    internal static KeyModifiers CommandModifiers =>
        CommandModifiersOf(PlatformView.App?.PlatformSettings?.HotkeyConfiguration, OperatingSystem.IsMacOS());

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
    internal const string Cut = "\uE8C6";
    internal const string Copy = "\uE8C8";
    internal const string Paste = "\uE77F";
    internal const string Undo = "\uE7A7";
    internal const string Redo = "\uE7A6";
    internal const string Delete = "\uE74D";
    internal const string Save = "\uE74E";
    internal const string OpenFile = "\uE8E5";
    internal const string Share = "\uE72D";
    internal const string Play = "\uE768";
    internal const string Pause = "\uE769";
    internal const string Stop = "\uE71A";
    internal const string Forward = "\uE72A";
    internal const string Back = "\uE72B";
}
