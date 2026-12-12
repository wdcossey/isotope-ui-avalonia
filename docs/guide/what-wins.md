# What wins when two things set the same property

Most properties of a control can be set more than one way: a record's member and a modifier of the same name, a literal
brush and a theme token, a callback and a command, a setter and anything at all. This page lists each pair Isotope
knows of, what wins, and the test that pins it. **Tests** are in `tests/Isotope.UI.Avalonia.Tests`; a row with no test
says so. Where Reactor decides differently, the row says that too.

The safe rule for anything not listed: set a property one way only. [How Isotope renders](how-isotope-renders.md)
follows one element through the steps that write these values, in order.

**How Isotope writes them** (#305): each property a control's element sets through its members and modifiers has one row
in a table kept for that control (a button's `IsEnabled`, any source of which disables it, and an inline's properties
keep their own rules).
The row's sources (the record's member, a modifier, a button's command) give one value, the highest-ranked source's,
written when it differs from the
value the row wrote last and cleared when no source has one. So one source going and another taking over with the same
value writes nothing, and a value something else wrote in between (an `.OnMount` action's) stays until the row's value
changes. Two rows leave another writer's value alone when they would clear it: the text tooltip, and the help text, which
also leaves it when the modifier goes and the command's description would come back. A setter runs after the table, on every render (see [Setters](#setters-set)).

**The ranking**, lowest to highest: the control's default or its theme's, a theme token, the record's member, a modifier,
then a setter. A modifier wins over the record's member of the same name (#306), as a literal brush or a member wins over
a token. Reactor ranks a border's `.Background(brush)` and `.BorderBrush(brush)` that way; Isotope does it for each of
a border's members that a modifier shares, a font icon's font and size, and the fonts of a text block, a selectable text
block or an inline (and an inline's brushes)
([Migrating from Reactor](migrating-from-reactor.md#behaviour-that-differs-from-reactor)). `IsEnabled` is the exception:
any source that disables it wins.

- [Brushes, borders and themes](#brushes-borders-and-themes)
- [Text](#text)
- [Tooltips, help text and commands](#tooltips-help-text-and-commands)
- [Setters (`.Set(...)`)](#setters-set)
- [Content, flyouts and popups](#content-flyouts-and-popups)
- [Wrappers: flyouts around an element](#wrappers-flyouts-around-an-element)
- [Values the user edits](#values-the-user-edits)
- [Controls from other libraries](#controls-from-other-libraries)
- [Smaller ones](#smaller-ones)
- [Names that clash when you compile](#names-that-clash-when-you-compile)

## Brushes, borders and themes

| Two things | What wins | Tests |
|---|---|---|
| A `Border`'s own `Background`, `Padding`, `BorderBrush`, `BorderThickness` or `CornerRadius`, and the modifier of the same name | The modifier (#306). Both are written as one value, so when the modifier goes the member's comes back. Reactor ranks `.Background(brush)` and `.BorderBrush(brush)` the same way. A token modifier (`.Background(Theme.X)`) is under the member: see the token row below. ([ContainerElements.cs](../../src/Isotope.UI.Avalonia/Seam/ContainerElements.cs)) | `LayoutModifierTests.On_a_Border_element_the_modifiers_win_over_its_members_and_the_members_return_when_the_modifiers_go`, `ContainerControlTests.Border_background_and_the_background_modifier_are_written_as_one_value`, `SourceTableTests.A_property_is_written_when_its_effective_value_changes_not_when_its_sources_do` |
| `.WithBorder(token, thickness)` and a `Border`'s own `BorderThickness`, or a later `.BorderThickness(...)` | `WithBorder`'s width is the `BorderThickness` modifier, so it wins over the border's own member (#306), and a later `.BorderThickness(...)` replaces it. Its brush is a token, so the border's own `BorderBrush` wins over that. | `ThemeTokenTests.WithBorder_s_thickness_wins_over_a_border_s_own_and_a_later_thickness_modifier_replaces_it`, `ThemeTokenTests.A_border_s_own_brushes_win_over_token_modifiers_which_show_when_the_brushes_go` |
| A literal brush (a modifier such as `.Background(Brushes.Red)`, or a member) and a theme token | The literal, as a local value beats a style in Avalonia; when it goes, the token shows again. ([Theme tokens](theme-tokens.md)) | `ThemeTokenTests.A_brush_the_element_sets_wins_and_its_removal_shows_the_token`, `ThemeTokenTests.A_border_s_own_brushes_win_over_token_modifiers_which_show_when_the_brushes_go` |
| A button's `.AccentButton(AccentButtonLook.Brushes)` or `.SubtleButton()` and the element's own `Background` | The look, in every state: the exception to the row above. | `AccentButtonLookTests.Both_looks_cover_a_background_the_element_sets_itself_in_every_state` |
| `.AccentButton()` and `.SubtleButton()` on one button | The one named last, as Reactor's. | `CommonMemberTests.The_look_named_last_wins_and_swapping_looks_swaps_the_brushes_on_the_same_button` |
| Resource overrides (`.Resources(...)`) on an element and on an element around it | The inner one, key by key. For one key, a token wins over a literal, as Reactor's. An override takes away only the keys it wrote that still hold its value. | `ResourceOverrideTests.A_token_wins_over_a_literal_for_its_key_which_shows_while_the_token_resolves_to_nothing`, `ResourceOverrideTests.A_key_another_value_replaced_since_is_left_when_the_render_drops_it` |
| `.RequestedThemeVariant(...)` inside another | The innermost. | `RequestedThemeVariantTests.The_innermost_variant_wins_and_a_light_one_inside_a_dark_window_is_light` |

## Text

| Two things | What wins | Tests |
|---|---|---|
| An element's member or modifier and a named text style (`Title(...)`, `.ApplyStyle(...)`) | The element. Among styles, an app's theme of that key wins over Isotope's, and an app style for every `TextBlock` outranks the type ramp (WinUI does the reverse). ([Text styles](text-styles.md)) | `TextStyleTests.The_elements_members_and_modifiers_win_over_the_style`, `TextStyleTests.An_apps_style_for_every_text_block_wins_over_the_type_ramp` |
| A text block's own `FontSize`, `FontWeight` or `FontFamily`, and the font modifier of the same name | On a text block the modifiers set the member, so the last call wins (Reactor keeps them apart). A modifier set as such (a wrapper's, merged onto the text block) wins over the member (#306), written as one value with it. The same on an inline. | `TextStylingTests.On_a_text_block_the_modifier_wins_over_the_member_and_the_member_returns_when_the_modifier_goes`, `RichTextTests.An_inline_takes_the_element_wide_modifiers_over_its_members`, `TextStylingTests.The_last_font_call_wins_on_a_text_block_typed_as_Element_or_derived` |
| A font icon's own font and size, the font modifiers, and the defaults | The modifiers (#306), then the icon's own, then the defaults. | `IconTests.A_font_icons_font_and_size_modifiers_win_over_its_own_which_win_over_the_defaults` |
| A text block's text and its inlines | The inlines while there are any; switching from one to the other clears the first. | `RichTextTests.Text_and_inlines_replace_each_other_on_the_same_control` |
| A selectable text block's paragraphs, inlines and text | Paragraphs, then inlines, then text. | `RichTextTests.Paragraphs_win_over_inlines_and_text` |
| `.Underline()` or `.Strikethrough()` and `TextDecorations` | The decorators add to decorations set before them; `TextDecorations` set after them replaces what they added. | `RichTextTests.Underline_adds_to_set_decorations_and_TextDecorations_replaces_what_was_added` |

## Tooltips, help text and commands

| Two things | What wins | Tests |
|---|---|---|
| A `.ToolTip(...)` or `.HelpText(...)` modifier and a command's `Description` | The modifier; the description comes back when it goes. Reactor also lets help text win. | `CommandTests.A_tooltip_modifier_wins_over_the_command_description`, `AccessibilityModifierTests.HelpText_wins_over_a_command_description_and_gives_it_back_when_it_goes`, `SourceTableTests.A_command_s_description_and_the_help_text_modifier_are_one_row` |
| An element tooltip (`.WithToolTip(element)`), a text tooltip, and a setter's | The element tooltip while there is one; when it goes or renders nothing, the text one is back. A setter's tooltip is never taken for the element tooltip. | `ToolTipElementTests.A_setter_tip_is_never_taken_for_the_element_tooltip`, `SourceTableTests.The_text_tooltip_is_written_again_after_an_element_tooltip_held_the_slot` |
| An `OnClick` (or a toggle's callback) and a command's action | The callback, as Reactor's, for a click and for the command's shortcut alike. | `CommandTests.OnClick_wins_over_the_command`, `SplitButtonTests.The_callback_wins_over_the_command_and_the_Command_modifier_clears_it` |
| `.IsEnabled(...)` and a button's own `IsEnabled` | Either one disables it. | `ChildDiffTests.A_button_disabled_by_either_source_stays_disabled_across_updates` |
| `.IsEnabled(true)` and a command that can't run | The command: the button stays disabled. Avalonia disables a button whose `ICommand` can't run, so `IsEffectivelyEnabled` is false while `IsEnabled` still reads true. | `CommandTests.IsEnabled_true_does_not_enable_a_button_whose_command_cannot_run` |

## Setters (`.Set(...)`)

**A setter has the last word** (#304). It runs on the control on the mount and on every update, after everything else
Isotope writes to it: the record's members, its children, its modifiers, flyouts and enabled state. Reactor runs setters
before the children and modifiers; Isotope differs here ([Migrating from Reactor](migrating-from-reactor.md#behaviour-that-differs-from-reactor)).
An element that is skipped (equal to the last render's, with the same setter actions, as a memoized one is) runs no
setters, so the rows below hold for elements that render again. One exception: a form field's error border wins over a
setter's border while the error shows (its row below).

| Two things | What wins | Tests |
|---|---|---|
| A setter and a modifier writing the same property | The setter, on every render. | `SetModifierTests.A_setter_wins_over_a_modifier_on_every_render` |
| A setter and a record member | The setter, which runs after the members. | `SetModifierTests.Set_runs_after_the_record_s_members_and_in_order` |
| A flyout element's own setters (`Flyout(...).Set(f => ...)`) and its opening | The setters run on the flyout before `IsOpen` opens it, so what they set is in place when it shows. | `FlyoutTests.A_flyout_s_own_setters_run_before_IsOpen_opens_it` |
| A setter's content and a content control's declared element or text | The setter's: the children are reconciled before it runs. The declared element stays mounted, and a setter that writes `Content` on every render takes the slot from it each time, so it is attached and detached on each render: give one or the other. | `SetModifierTests.A_setter_s_content_wins_over_declared_content_and_text_content` |
| A setter and a control's children or enabled state | The setter sees them in place: it runs after the children are mounted and the enabled state written. A child's setters run before its parent's. | `SetModifierTests.A_setter_runs_after_the_children_are_mounted_and_after_the_enabled_state`, `SetModifierTests.A_setter_runs_after_a_nested_child_s_setter_and_once_per_render` |
| A setter writing `Transitions` and Isotope's opacity transition | **The setter's**, when it writes them on every render: an opacity change then doesn't animate on that control. Write your own `Transitions` once, in `.OnMount(...)`, and Isotope merges its own into them. | `AnimationTests.A_setter_that_writes_Transitions_on_every_render_owns_them_so_an_opacity_change_does_not_fade`, `AnimationTests.A_transitions_collection_written_on_mount_stays_under_the_opacity_transition` |
| A setter's placement and a popup's own | The setter's: the popup writes its placement first. | `PopupTests.Set_runs_on_the_popup_after_its_own_placement_so_it_can_place_it_elsewhere` |

## Content, flyouts and popups

| Two things | What wins | Tests |
|---|---|---|
| A button's own flyout, a setter's flyout, and a `Flyout(...)` or command bar flyout around the button | The setter's, then the wrapper's: the button's own is written first, and comes back as soon as the slot is empty. A setter's open flyout keeps the slot across renders, and the wrapper's goes in once it closes, if the slot still holds it. | `SplitButtonTests.A_setter_s_flyout_wins_over_a_flyout_element_around_the_button`, `SplitButtonTests.An_open_flyout_a_setter_put_in_the_slot_stays_open_when_a_wrapper_or_context_flyout_renders_again`, `SplitButtonTests.A_flyout_element_around_the_button_wins_and_when_it_goes_while_open_the_button_s_own_is_back_at_once`, `SplitButtonTests.An_open_flyout_a_setter_or_a_command_bar_flyout_put_in_the_slot_stays_open_across_renders` |
| `.AttachedFlyout(...)` and a `Flyout(...)`, `MenuFlyout(...)` or command bar flyout around the same control | The wrapper's: the modifier's flyout isn't made while a wrapper writes the slot, and goes in when the wrapper goes. | `AttachedFlyoutTests.A_flyout_element_around_the_control_wins_and_the_modifier_s_flyout_goes_back_in_when_it_goes`, `AttachedFlyoutTests.A_menu_flyout_wrapper_wins_over_a_content_flyout_modifier_and_the_modifier_s_goes_in_when_it_goes`, `AttachedFlyoutTests.A_command_bar_flyout_around_the_control_wins_over_the_modifier`, `AttachedFlyoutTests.When_a_command_bar_flyout_around_the_control_goes_the_modifier_s_flyout_goes_in`, `AttachedFlyoutTests.A_handler_s_remount_inside_a_wrapper_never_makes_the_modifier_s_flyout` |
| The slot passing between a wrapper's flyout and the modifier's | Each has a flyout of its own: the last one closes and goes with its content, so no state, setter or callback carries over. | `AttachedFlyoutTests.When_the_slot_passes_between_a_wrapper_and_the_modifier_each_gets_a_flyout_of_its_own` |
| `.AttachedFlyout(...)` and a drop-down or split button's own flyout | The modifier's, as a wrapper's does; the button's own comes back when the modifier goes. | `AttachedFlyoutTests.On_a_drop_down_or_split_button_the_modifier_wins_over_its_own_flyout_which_comes_back_when_the_modifier_goes` |
| `.AttachedFlyout(...)` and a setter's flyout | The setter's. A setter's open flyout keeps the slot, and the modifier's goes in once it closes. | `AttachedFlyoutTests.A_setter_s_flyout_wins_over_the_modifier_and_an_open_one_keeps_the_slot_until_it_closes` |
| `.ContextFlyout(...)` and a setter's context flyout | The setter's; the modifier leaves a flyout it didn't create alone and doesn't fill it. A setter's open flyout keeps the slot, and the modifier's goes in once it closes. | `SplitButtonTests.A_context_flyout_left_out_for_a_setter_s_open_one_goes_in_when_that_one_closes`, `MenuAndToolTipTests.A_setter_s_context_flyout_wins_over_the_modifier_which_leaves_it_alone` |

## Wrappers: flyouts around an element

A `Flyout(target, content)`, `MenuFlyout` or `CommandBarFlyout` wraps its target: the target is mounted as itself, and
the wrapper's modifiers go on the target's control.

| Two things | What wins | Tests |
|---|---|---|
| The wrapper's modifiers, theme tokens, resource overrides or provided values, and the target's | The target's (the inner one), key by key. For modifiers that holds on every update too, as at mount: the wrapper's shows while the target has no modifier of its own, and Reactor's wrapper modifier wins instead (upstream #1787 made its updates match its mounts). | `ChildDiffTests.A_flyout_wrapper_merges_its_modifiers_under_its_target_s`, `ChildDiffTests.A_flyout_wrapper_and_its_target_give_on_every_update_what_a_fresh_mount_gives`, `ThemeTokenTests.Tokens_on_a_flyout_wrapper_reach_its_target_s_control_inner_ones_winning` |
| The wrapper's modifier and the target's own member of the same name (`Flyout(Border(c) with { Padding = … }, f).Padding(…)`) | The wrapper's modifier, as any modifier wins over a member (#306); a modifier on the target itself would win over it. | `ChildDiffTests.A_flyout_wrapper_s_modifier_wins_over_its_target_s_member_and_yields_to_its_target_s_modifier` |
| The wrapper's key and the target's | The wrapper's, as Reactor's; with none, the target keeps its own. | `ChildDiffTests.A_wrapper_keeps_its_own_modifiers_and_an_inner_key` |
| Nested flyout wrappers | The outermost flyout is the one attached; every level's modifiers merge, the inner ones winning, on every update too. | `ChildDiffTests.Nested_flyout_wrappers_merge_every_level_and_provide_their_values`, `ChildDiffTests.Nested_flyout_wrappers_give_on_every_update_what_a_fresh_mount_gives` |

## Values the user edits

| Two things | What wins | Tests |
|---|---|---|
| A controlled value (`TextBox(value, onChanged)`) and the user's edit | The edit reaches the callback, and the state written back doesn't echo. If the callback doesn't take it, the edit stays until the element's value changes. With no value, the control keeps what the user typed. ([Controlled inputs](writing-components.md#children-components-and-controlled-inputs)) | `ControlTests.TextBox_rejected_edit_stays_until_the_controlled_value_changes`, `ControlTests.TextBox_with_no_value_keeps_what_the_user_typed_across_renders`, `ListBoxTests.A_controlled_selection_reports_the_user_s_choice_and_the_declared_index_wins` |
| A value a setter writes and the element's change callback | The setter's write doesn't call the callback. | `SetModifierTests.A_value_a_setter_writes_does_not_echo_through_the_element_s_callback` |

## Controls from other libraries

| Two things | What wins | Tests |
|---|---|---|
| A generated element slot (`[WrapElementSlot]`) and a value something else wrote in the property | The other value: the slot leaves it alone, and puts back the control's own value when it lets go. A binding comes back as its value (Reactor keeps the binding). ([Writing controls](writing-controls.md#not-covered-yet)) | `GeneratedSlotsTests.A_slot_leaves_alone_a_value_someone_else_put_in_the_property`, `GeneratedSlotsTests.A_slot_puts_back_a_default_the_control_set_with_SetCurrentValue` |
| A slot's element and its text | The element, while there is one. | `GeneratedSlotsTests.A_text_or_element_slot_writes_its_text_while_the_element_is_null` |
| A generated button's Reactor `Command` and an `ICommand` written to the button's own `Command` (a setter, or a `[WrapAlias]`) | **Neither:** both use the same property, so one replaces the other. Use one or the other. | No test. |
| `[WrapCommand]`'s label or description and the element's own value | The element's: the command fills only what the element leaves unset. | `GeneratedCommandTests.WrapCommand_shows_the_label_and_description_where_the_element_leaves_them_unset` |

## Smaller ones

| Two things | What wins | Tests |
|---|---|---|
| A form field's error border and its editor's own `BorderBrush` and `BorderThickness` (a member, a modifier or a setter) | The error border while the error shows: it is written above the editor's own values, and taken off when the error goes, so the editor's own border comes back. A setter doesn't have the last word here: the error always shows (decided 2026-12-06, to revisit if it gets in the way). Reactor writes it as the editor's local value and clears it, the editor's own with it. With `ValidationDisplay.UseDataValidationErrors` (#321) the field writes no border: the editor's theme shows the error. ([Forms and validation](forms-and-validation.md)) | `ValidationWiringTests.The_error_border_wins_over_the_editor_s_own_border_which_comes_back_when_the_error_goes` |
| `.WithErrorStyling(ctx, field)` and the element's own `BorderBrush` | The element's: `WithErrorStyling`'s brush is a theme token (its width is the `BorderThickness` modifier). Use `FormField` for an error border that wins. | `ValidationWiringTests.WithErrorStyling_s_brush_is_a_theme_token_so_the_element_s_own_brush_wins` |
| `.OnDrop<T>(...)` and `.OnDrop(...)` on one target | `OnDrop<T>` for a drag that carries its type; `OnDrop` for anything else. | `DragDropTests.A_typed_drop_wins_over_a_raw_one_on_the_same_target_and_other_data_reaches_the_raw_one` |
| A slider's `TickFrequency` and `.StepFrequency(...)` | The ticks. | `CommonMemberTests.A_slider_s_step_is_its_snapping_and_small_change_and_its_own_tick_frequency_wins` |
| `.Header(...)` and a label the app set with `LabeledBy` | The app's label is kept. | `CommonMemberTests.A_header_keeps_a_label_the_app_gave_and_follows_a_class_that_switches_the_template` |
| Two shortcuts on one key | The one that appeared first, not the one nearest the focus (WinUI picks the nearest); a `CommandHost`'s goes before the focused button's while the focus is inside the host. ([Known issues](../known-issues.md)) | `CommandHostTests.A_host_s_shortcut_wins_over_a_button_s_on_the_same_key_only_while_the_focus_is_inside_the_host` |
| A transform transition and `RenderTransform` | The transition takes over `RenderTransform`. ([Animation](animation.md)) A setter writing `Transitions` is under [Setters](#setters-set). | No test. |
| `UseWindowAspectRatio` in two components | The last one mounted; unmounting it gives back the one before. | `WindowHooksTests.UseWindowAspectRatio_last_mounted_wins_and_unmounting_restores_the_one_before` |

## Names that clash when you compile

| Two things | What happens | Where |
|---|---|---|
| A library's factory with the name and parameters of one of Isotope's (`Card`, `Border`, `Button`, `TextBlock`…), both imported with `using static` | CS0121, ambiguous. Check names with the MCP server's `search_api`. | [Writing controls](writing-controls.md#name-clashes); spike J's `NameClash` probe |
| A factory named after its control (`Button`, `Grid`, a library's `RatingBar`) and the control type | The factory hides the type in member access (`RatingBar.ValueProperty` is CS0119); a type position still names the control. Alias the type (`using AvButton = Avalonia.Controls.Button;`). | `FactoryTests.Factories_named_like_Avalonia_controls_are_the_factories_in_calls_and_the_controls_as_types` |
| `FocusManager` in `Isotope.UI.Input`, `Isotope.UI.Hooks` and `Avalonia.Input` | CS0104 when two are imported. Alias the one you mean. | No test. |
| A generated modifier and one of Isotope's of the same name (`HorizontalContentAlignment`), a record member, or an existing extension | The generated one isn't made (ISOTOPEGEN022, information). Use `[WrapAlias]` or write it by hand. | `GeneratorTests.A_full_wrapper_compiles_with_its_text_or_element_slots_and_fluent_modifiers` |
| A generated event modifier and the record's `On{Event}` property | The modifier takes the bare event name (`card.Click(...)`): `card.OnClick(h)` would call the property. | [Writing controls](writing-controls.md) |
| A library's factory class named `Factories` | Name it after the library (`VendorFactories`), so a file can name both classes. | [Writing controls](writing-controls.md#factories-and-modifiers) |
