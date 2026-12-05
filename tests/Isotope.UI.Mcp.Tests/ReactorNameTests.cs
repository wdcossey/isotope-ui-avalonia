using Isotope.UI.Migration;
using ModelContextProtocol;
using Xunit;

namespace Isotope.UI.Mcp.Tests;

/// <summary>map_reactor_name, from the migration's embedded tables (the rename table and its own two).</summary>
public class ReactorNameTests
{
    static MigrationTables Tables => MigrationTables.Default;

    [Theory]
    [InlineData("TabView", "Factory: `TabView` is `TabControl` in Isotope.")]
    [InlineData("HAlign", "Modifier: `HAlign` is `HorizontalAlignment` in Isotope.")]
    [InlineData("TabViewElement", "Type: `TabViewElement` is `TabControlElement` in Isotope.")]
    [InlineData("TextBlockElement.Content", "Member: `TextBlockElement.Content` is `TextBlockElement.Text` in Isotope.")]
    [InlineData("label", "Factory parameter: `Button(label: …)` is `Button(content: …)` in Isotope.")]
    [InlineData("VStack", "Factory: `VStack` keeps Reactor's name in Isotope.")]
    [InlineData("GridDefinition", "Type: `GridDefinition` has no counterpart in Isotope. Removed with GridElement.Definition")]
    [InlineData("PersonPicture", "Factory: `PersonPicture` is a WinUI control with no Isotope counterpart. Avalonia's core has no counterpart.")]
    // A factory mapped by its argument count (#142): both entries answer.
    [InlineData("ProgressRing", "Factory: `ProgressRing` with no argument is `ProgressIndeterminate` in Isotope. With no value: an indeterminate ProgressBar.")]
    [InlineData("ProgressRing", "Factory: `ProgressRing` with 1 argument is `ProgressBar` in Isotope. With a value")]
    [InlineData("ProgressRingElement", "Type: `ProgressRingElement` is `ProgressBarElement` in Isotope.")]
    [InlineData("IsActive", "Modifier: `IsActive` (on `ProgressRingElement`) is `IsVisible` in Isotope.")]
    [InlineData("Pivot", "Factory: `Pivot` has no Isotope factory yet.")]
    [InlineData("ContentDialog", "Factory: `ContentDialog` keeps Reactor's name in Isotope.")]
    [InlineData("Microsoft.UI.Xaml.Controls.ContentDialogResult", "WinUI type: `Microsoft.UI.Xaml.Controls.ContentDialogResult` is `Isotope.UI.Core.ContentDialogResult`")]
    // #147: the command bar's items take the names of Avalonia's controls; CommandBar keeps its own.
    [InlineData("AppBarButton", "Factory: `AppBarButton` is `CommandBarButton` in Isotope. WinUI's AppBarButton is Avalonia's CommandBarButton")]
    [InlineData("AppBarItemBase", "Type: `AppBarItemBase` is `CommandBarItemBase` in Isotope.")]
    [InlineData("AppBarButtonData.IconElement", "Member: `AppBarButtonData.IconElement` is `CommandBarButtonData.Icon` in Isotope.")]
    [InlineData("Microsoft.UI.Xaml.Controls.CommandBarDefaultLabelPosition", "WinUI type: `Microsoft.UI.Xaml.Controls.CommandBarDefaultLabelPosition` is `Avalonia.Controls.CommandBarDefaultLabelPosition` in Avalonia.")]
    // #149: the command bar flyout keeps Reactor's name; WinUI's type is Avalonia's Flyout.
    [InlineData("CommandBarFlyout", "Factory: `CommandBarFlyout` keeps Reactor's name in Isotope.")]
    [InlineData("Microsoft.UI.Xaml.Controls.CommandBarFlyout", "WinUI type: `Microsoft.UI.Xaml.Controls.CommandBarFlyout` is `Avalonia.Controls.Flyout` in Avalonia.")]
    // #161: the types that named Reactor take Isotope's prefix.
    [InlineData("ReactorApp", "Type: `ReactorApp` is `IsotopeApp` in Isotope.")]
    [InlineData("ReactorHostControl", "Type: `ReactorHostControl` is `IsotopeHostControl` in Isotope.")]
    [InlineData("ReactorSourceMap", "Type: `ReactorSourceMap` is `IsotopeSourceMap` in Isotope.")]
    // #167: the keyed interface and the wrapper attributes, by full and short name.
    [InlineData("IReactorKeyed", "Type: `IReactorKeyed` is `IIsotopeKeyed` in Isotope.")]
    [InlineData("GenerateReactorDescriptorAttribute", "Type: `GenerateReactorDescriptorAttribute` is `GenerateIsotopeDescriptorAttribute` in Isotope.")]
    [InlineData("GenerateReactorDescriptor", "Type: `GenerateReactorDescriptor` is `GenerateIsotopeDescriptor` in Isotope.")]
    [InlineData("GenerateReactorWrapper", "Type: `GenerateReactorWrapper` is `GenerateIsotopeWrapper` in Isotope.")]
    // #167: the wrappers generator's diagnostic IDs keep their number: REACTORGENnnn is ISOTOPEGENnnn.
    [InlineData("REACTORGEN009", "Diagnostic ID: the wrappers generator's `REACTORGEN009` is `ISOTOPEGEN009` in Isotope (the same number). The migration doesn't rewrite")]
    [InlineData(" reactorgen016 ", "Diagnostic ID: the wrappers generator's `REACTORGEN016` is `ISOTOPEGEN016` in Isotope (the same number).")]
    [InlineData("Microsoft.UI.Xaml.Thickness","WinUI type: `Microsoft.UI.Xaml.Thickness` is `Avalonia.Thickness` in Avalonia.")]
    [InlineData("Visibility", "WinUI type: `Microsoft.UI.Xaml.Visibility` has no Avalonia counterpart.")]
    [InlineData("Microsoft.UI.Reactor.Core", "`Microsoft.UI.Reactor.Core` is `Isotope.UI.Core`")]
    [InlineData("Microsoft.UI.Reactor.Factories.ScrollView", "Factory: `ScrollView` is `ScrollViewer` in Isotope.")]
    [InlineData("SpinButtons", "Modifier: `SpinButtons` has no counterpart in Isotope. No modifier: Avalonia's NumericUpDown shows its spinner by default")]
    [InlineData("NumberBoxElement.Range", "Modifier: `Range` has no counterpart in Isotope. No modifier: set the record's Minimum and Maximum")]
    [InlineData("NumberBox.header", "Factory parameter: `NumericUpDown(header: …)` has no counterpart in Isotope. Avalonia's NumericUpDown has no header")]
    [InlineData("TextBlockElement.IsTextSelectionEnabled", "Member: `TextBlockElement.IsTextSelectionEnabled` has no counterpart in Isotope. Avalonia's TextBlock can't be selected")]
    [InlineData("NumberBox", "It has no header (NumberBox's third argument): put a TextBlock label beside it")]
    // An Isotope-only member (#120) answers to its own name, and says Reactor never had it.
    [InlineData("ListBoxElement.MountAllItems", "Member: `ListBoxElement.MountAllItems` is Isotope's own: neither Reactor nor Avalonia has it.")]
    [InlineData("MountAllItems", "Member: `ListBoxElement.MountAllItems` is Isotope's own: neither Reactor nor Avalonia has it.")]
    [InlineData("ScrollView", "The migration writes `(ScrollViewer(...) with { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled })`")]
    // #172: the input-event modifiers. One named after an Avalonia event is Isotope's too; one whose counterpart takes another
    // handler is left for a hand fix.
    [InlineData("OnTapped", "modifier `static T ElementExtensions.OnTapped<T>(this T el, Action<object, TappedEventArgs> handler) where T : Element`")]
    [InlineData("OnLongPress", "Modifier: `OnLongPress` is `OnHolding` in Isotope. Avalonia's InputElement.Holding (#172)")]
    [InlineData("OnLongPress", "The migration leaves each call for a hand fix (ISOMIG007) instead of renaming it.")]
    // #174: the names a port of upstream's minesweeper sample needed by hand, with what to use.
    [InlineData("InputKeyboardSource", "WinUI type: `Microsoft.UI.Input.InputKeyboardSource` has no Avalonia counterpart. Avalonia has no query of the keyboard's state: read the modifier keys from the event's args")]
    [InlineData("CoreVirtualKeyStates", "WinUI type: `Windows.UI.Core.CoreVirtualKeyStates` has no Avalonia counterpart. Avalonia has no query of the keyboard's state")]
    [InlineData("LineStackingStrategy", "WinUI type: `Microsoft.UI.Xaml.LineStackingStrategy` has no Avalonia counterpart. Avalonia's TextBlock has no LineStackingStrategy: its LineHeight alone")]
    [InlineData("LineStackingStrategy", "WinUI member: `Microsoft.UI.Xaml.Controls.TextBlock.LineStackingStrategy` has no Avalonia counterpart.")]
    [InlineData("PointerCanceled", "WinUI member: `Microsoft.UI.Xaml.UIElement.PointerCanceled` has no Avalonia counterpart. Avalonia has no PointerCanceled: a cancelled pointer loses its capture, so handle PointerCaptureLost")]
    [InlineData("OnPointerCanceled", "Modifier: `OnPointerCanceled` is `OnPointerCaptureLost` in Isotope.")]
    [InlineData("KeyStatus", "WinUI member: `Microsoft.UI.Xaml.Input.KeyRoutedEventArgs.KeyStatus` has no Avalonia counterpart. Avalonia's KeyEventArgs has no KeyStatus")]
    [InlineData("Microsoft.UI.Xaml.Input.KeyRoutedEventArgs.OriginalKey", "WinUI member: `Microsoft.UI.Xaml.Input.KeyRoutedEventArgs.OriginalKey` has no Avalonia counterpart. Avalonia's KeyEventArgs has no original key")]
    [InlineData("PointerRoutedEventArgs", "WinUI type: `Microsoft.UI.Xaml.Input.PointerRoutedEventArgs` is `Avalonia.Input.PointerEventArgs` in Avalonia. Avalonia's pointer events have args of their own")]
    [InlineData("TappedRoutedEventArgs", "WinUI type: `Microsoft.UI.Xaml.Input.TappedRoutedEventArgs` is `Avalonia.Input.TappedEventArgs` in Avalonia. Members renamed: `PointerDeviceType` is `(none)`. `PointerDeviceType`: Avalonia's TappedEventArgs has the Pointer")]
    [InlineData("PointerPoint", "WinUI type: `Microsoft.UI.Input.PointerPoint` is `Avalonia.Input.PointerPoint` in Avalonia. A struct in Avalonia, a class in WinUI")]
    [InlineData("Backdrop", "Modifier: `Backdrop` has no counterpart in Isotope. Isotope has no window backdrop modifier (#174)")]
    [InlineData("BackdropKind", "Type: `BackdropKind` has no counterpart in Isotope. Isotope has no window backdrop modifier (#174)")]
    [InlineData("MicaBackdrop", "WinUI type: `Microsoft.UI.Xaml.Media.MicaBackdrop` has no Avalonia counterpart. Set the window's TransparencyLevelHint to [WindowTransparencyLevel.Mica]")]
    [InlineData("TitleBar", "set it on the Avalonia Window that UseWindow() returns, in an effect")]
    // One of Reactor's modifiers Isotope has none of (#173's table).
    [InlineData("CenterPoint", "Modifier: `CenterPoint` is Reactor's modifier (on any element), and Isotope has none by that name or another")]
    [InlineData("TextBoxElement.PlaceholderText", "Same name")]
    [InlineData("OriginalSource", "WinUI member: `Microsoft.UI.Xaml.RoutedEventArgs.OriginalSource` is `Avalonia.Interactivity.RoutedEventArgs.Source` in Avalonia.")]
    // #191, #194: Reactor's hooks and types Isotope lacks, from the migration's Reactor API table, with its notes.
    [InlineData("UseSystemBackButton", "Hook: `UseSystemBackButton` is Reactor's hook, and Isotope doesn't have it: not in Isotope yet: Avalonia has TopLevel.BackRequested")]
    [InlineData("RenderContext.UseIntl", "Hook: `UseIntl` is Reactor's hook, and Isotope doesn't have it: upstream's IntlAccessor isn't in Isotope")]
    [InlineData("Component.UseTrayIcon", "Hook: `UseTrayIcon` is Reactor's hook, and Isotope doesn't have it: not in Isotope yet: Avalonia has TrayIcon")]
    // #193: Isotope has StandardCommand, with Reactor's name.
    [InlineData("StandardCommand", "Same name: the rename table has no entry for `StandardCommand`, so Isotope keeps Reactor's name.")]
    [InlineData("StandardCommand.Copy", "member `static Command StandardCommand.Copy(Action execute, bool canExecute = true)`")]
    [InlineData("Microsoft.UI.Reactor.Core.SymbolIconData", "Type: `SymbolIconData` is Reactor's type, and Isotope has none by that name: WinUI's symbols are glyphs")]
    [InlineData("MaskedTextBoxElement", "Type: `MaskedTextBoxElement` is Reactor's type, and Isotope has none by that name")]
    [InlineData("InfoBarElement", "Type: `InfoBarElement` is Reactor's type, and Isotope has none by that name. The migration reports each use (ISOMIG018).")]
    // #197: by Reactor's record name or Isotope's.
    [InlineData("TabViewItemData.IsClosable", "Member: `TabViewItemData.IsClosable` has no counterpart in Isotope. Avalonia's TabItem has no close button")]
    [InlineData("TabItemData.IsClosable", "Member: `TabViewItemData.IsClosable` has no counterpart in Isotope. Avalonia's TabItem has no close button")]
    // #202.
    [InlineData("TextBox.header", "Factory parameter: `TextBox(header: …)` has no counterpart in Isotope. Avalonia's TextBox has no header")]
    public void A_Reactor_name_maps_to_Isotopes(string reactor, string expected) =>
        Assert.Contains(expected, IsotopeTools.MapReactorName(reactor));

    [Fact]
    public void A_Reactor_modifier_s_name_on_another_owner_is_not_called_a_modifier()
    {
        // #174 review: SomeType.Rotation asks about a member of something else; AcceptsReturn is TextBoxElement's member.
        Assert.DoesNotContain("Reactor's modifier", IsotopeTools.MapReactorName("Matrix.Rotation"));
        Assert.DoesNotContain("Reactor's modifier", IsotopeTools.MapReactorName("AcceptsReturn"));
        // A bare Control or Menu asks about the control, not VirtualKey's member (#217); a bare Shift, below, answers with
        // the key's note.
        Assert.DoesNotContain("VirtualKey.Control", IsotopeTools.MapReactorName("Control"));
        Assert.DoesNotContain("VirtualKey.Menu", IsotopeTools.MapReactorName("Menu"));
        // Asked by its type, it answers, with the note (#217).
        Assert.Contains("e.Key is Key.LeftCtrl or Key.RightCtrl", IsotopeTools.MapReactorName("VirtualKey.Control"));
        // A bare Shift isn't a control's name, so it answers with the key's note.
        Assert.Contains("e.Key is Key.LeftShift or Key.RightShift", IsotopeTools.MapReactorName("Shift"));
    }

    [Fact]
    public void A_hook_or_type_Isotope_has_is_not_called_missing()
    {
        Assert.DoesNotContain("Reactor's hook", IsotopeTools.MapReactorName("UseState"));
        Assert.DoesNotContain("Reactor's hook", IsotopeTools.MapReactorName("RenderContext.UseEffect"));
        Assert.DoesNotContain("Reactor's type", IsotopeTools.MapReactorName("Element"));
        Assert.DoesNotContain("Reactor's type", IsotopeTools.MapReactorName("TextBoxElement"));
        // A hook's name on another owner isn't asked as a hook.
        Assert.DoesNotContain("Reactor's hook", IsotopeTools.MapReactorName("SomeService.UseIntl"));
        // As the analyzer leaves them: renamed (ReactorApp is IsotopeApp), the hosting rules', Avalonia's (WindowState only
        // misses a using), and another namespace's type of a Reactor type's name.
        foreach (var name in new[] { "ReactorApp.Run", "ReactorHostControl.Root", "WindowIcon", "WindowSpec", "WindowState", "WindowState.Maximized", "Avalonia.Controls.Page.Content", "MyApp.Models.FormatResult" })
            Assert.DoesNotContain("Reactor's type", IsotopeTools.MapReactorName(name));
    }

    [Fact]
    public void A_name_the_table_does_not_rename_is_Isotopes_too()
    {
        var text = IsotopeTools.MapReactorName("UseState");
        Assert.Contains("Same name: the rename table has no entry for `UseState`, so Isotope keeps Reactor's name.", text);
        Assert.Contains("hook `(T Value, Action<T> Set) RenderContext.UseState<T>(", text);
        Assert.DoesNotContain("Same name", IsotopeTools.MapReactorName("TabView"));
    }

    [Fact]
    public void A_record_member_the_table_does_not_rename_is_found_on_its_record()
    {
        var text = IsotopeTools.MapReactorName("ButtonElement.OnClick");
        Assert.Contains("Same name: the rename table has no entry for `ButtonElement.OnClick`", text);
        Assert.Contains("member `Action? ButtonElement.OnClick { get; init; }`", text);
    }

    [Fact]
    public void A_record_member_neither_has_is_not_answered_with_another_records_member()
    {
        // SliderElement has no OnClick; ButtonElement's is another record's.
        var slider = IsotopeTools.MapReactorName("SliderElement.OnClick");
        Assert.Contains("Element record: `SliderElement` keeps its name in Isotope, and has no `OnClick`", slider);
        Assert.DoesNotContain("ButtonElement", slider);
        // NumberBoxElement has no Header; ExpanderElement's and ToggleSwitchElement's are other records' (#68).
        var header = IsotopeTools.MapReactorName("NumberBoxElement.Header");
        Assert.Contains("Element record: `NumberBoxElement` is `NumericUpDownElement` in Isotope, and has no `Header`", header);
        Assert.DoesNotContain("ExpanderElement", header);
        Assert.DoesNotContain("ToggleSwitchElement", header);
        // Inherited members and modifiers are not "missing" (#68 review): Element's Key, the Padding modifier.
        Assert.DoesNotContain("has no `Key`", IsotopeTools.MapReactorName("ButtonElement.Key"));
        Assert.DoesNotContain("has no `Padding`", IsotopeTools.MapReactorName("ButtonElement.Padding"));
        // Another record's modifier never answers: SliderElement.Range is not NumberBoxElement's Range.
        Assert.DoesNotContain("Minimum and Maximum", IsotopeTools.MapReactorName("SliderElement.Range"));
        // A modifier for any record still does.
        Assert.Contains("Modifier: `HAlign` is `HorizontalAlignment`", IsotopeTools.MapReactorName("TextBlockElement.HAlign"));
        // A member of Reactor's record that Isotope's renamed record has: found on it (what the Range note says to set).
        var minimum = IsotopeTools.MapReactorName("NumberBoxElement.Minimum");
        Assert.Contains("Element record: `NumberBoxElement` is `NumericUpDownElement` in Isotope.", minimum);
        Assert.Contains("member `double NumericUpDownElement.Minimum", minimum);
        Assert.Contains("has no `Header`", IsotopeTools.MapReactorName("global::Microsoft.UI.Reactor.NumberBoxElement.Header"));
        // Map reads the name as Lookup does: OnClick(), not a member named "OnClick()".
        Assert.Contains("and has no `OnClick`", IsotopeTools.MapReactorName("SliderElement.OnClick()"));
        // A member Isotope's renamed record has under Reactor's name is found on it.
        Assert.Contains("member `double NumericUpDownElement.Minimum", IsotopeTools.MapReactorName("NumericUpDownElement.Minimum"));
        // The last part alone still answers a factory or a type: Factories.Button is Button.
        Assert.Contains("factory `static ButtonElement Factories.Button(", IsotopeTools.MapReactorName("Factories.Button"));
    }

    [Fact]
    public void A_renamed_parameter_is_not_also_reported_as_a_same_named_modifier()
    {
        // "header" is ToggleSwitch's parameter, renamed; the Header modifier is another name.
        var text = IsotopeTools.MapReactorName("header");
        Assert.Contains("Factory parameter: `ToggleSwitch(header: …)`", text);
        Assert.DoesNotContain("Same name", text);
    }

    [Fact]
    public void An_unknown_name_says_so()
    {
        Assert.StartsWith("`NoSuchReactorThing` is not in the rename table", IsotopeTools.MapReactorName("NoSuchReactorThing"));
        Assert.Throws<McpException>(() => IsotopeTools.MapReactorName(" "));
    }

    // Every entry of the tables is answered, so the tool reads them rather than a copy.
    [Fact]
    public void Every_renamed_type_factory_and_modifier_maps_to_its_Isotope_name()
    {
        // An entry for one argument count is checked by its own InlineData rows (ProgressRing), with the literal wording.
        var entries = Tables.Renames.Types.Select(e => ("Type", e)).Concat(Tables.Renames.Factories.Where(e => e.Arguments is null).Select(e => ("Factory", e)))
            .Concat(Tables.Renames.Modifiers.Select(e => ("Modifier", e))).ToList();
        Assert.True(entries.Count > 40, entries.Count + " entries");
        foreach (var (what, e) in entries)
        {
            var text = IsotopeTools.MapReactorName(e.Reactor);
            var target = e.Target is null ? "" : $" (on `{e.Target}`)";
            var expected = e.Avalonia is null ? $"{what}: `{e.Reactor}` has no counterpart in Isotope."
                : e.Status == "kept" ? $"{what}: `{e.Reactor}` keeps Reactor's name in Isotope."
                : $"{what}: `{e.Reactor}`{target} is `{e.Avalonia}` in Isotope";
            Assert.True(text.Contains(expected, StringComparison.Ordinal), e.Reactor + ": expected\n" + expected + "\nin\n" + text);
        }
    }

    [Fact]
    public void An_Isotope_only_member_is_answered_once_by_its_own_name()
    {
        var text = IsotopeTools.MapReactorName("MountAllItems");
        Assert.Single(text.Split('\n'), l => l.Contains("is Isotope's own", StringComparison.Ordinal));
        Assert.DoesNotContain("Same name", text);
    }

    [Fact]
    public void Every_member_and_control_entry_is_answered()
    {
        foreach (var m in Tables.Renames.Members)
            if (m.Kind == "isotope-only") // by its own name, on Isotope's record (ListViewElement's is ListBoxElement's)
                Assert.Contains($".{m.Avalonia[0]}` is Isotope's own", IsotopeTools.MapReactorName(m.Record + "." + m.Avalonia[0]));
            else
                Assert.Contains($"Member: `{m.Record}.{m.Reactor}`", IsotopeTools.MapReactorName(m.Record + "." + m.Reactor));
        foreach (var c in Tables.Controls.Factories.Values)
            Assert.Contains($"Factory: `{c.Factory}`", IsotopeTools.MapReactorName(c.Factory));
        foreach (var t in Tables.WinUI.Types)
            Assert.Contains($"WinUI type: `{t.FullName}`", IsotopeTools.MapReactorName(t.FullName));
    }
}
