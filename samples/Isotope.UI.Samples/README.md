# The sample app

One window with a page per area, chosen from a list on the left (#96), written as Isotope function components (no
XAML). Run it from the repository root:

```sh
dotnet run --project samples/Isotope.UI.Samples
```

The headless tests (`SampleAppTests`) mount every page, click through its main interaction and render it to PNG. A real
window still has to show what they can't: hover tooltips appearing, menus opened with the mouse, right-click menus,
keyboard input, and how the page list and the split view look and animate. The checklist below is that run.

**Last run:** 2026-11-28, Fedora 44, Wayland (XWayland), KDE Plasma 6.8.2, at `0a65016` (#61): 54 of 54 lines passed,
the first run on Linux, and the first in a real window of the **Publish** accent line and the Icons page's shapes row
(#117). On Windows, the window and menu lines, the Lists page and the first three Basics lines last passed on
2026-11-26 at `512633f` (#100), the Rich text and Icons pages earlier that day at `cf10271` (#73, #92), and the rest on
2026-11-24 at `3678918` (#34), except #117's two lines, which haven't been run on Windows. macOS hasn't been run in a
real window yet. The Long lists page (#121), the first two window lines, which now name it, and the Icons page's bitmap
row, whose ring was drawn again (#98), haven't been run in a real window, nor have the Theme page, the View menu's
theme items and the Buttons page's **Send** line (#125, #119), nor the Dialogs page (#144), nor the Commands page (#147), nor the Basics page's two Refs lines (#157), nor the ten pages #238 added (Flyouts, Inputs, Focus,
Pointer, Panels, Animation, Collections, Navigation, Async data and Windows) and the window lines that name them, nor
the Theme page's three accessibility lines (#231), nor the Forms page (#333) and the window lines that name it.
Before a new run, clear the ticks.

## Checklist

Tick each line in a real window. "Shows" means on screen; the line after each arrow is what should happen.

**How to run the checklist:** ask Claude Code for a real-window run (the `real-window-run` skill launches the app,
serves this checklist and records the results), or from the repository root run
`node tools/real-window/checklist.mjs samples/Isotope.UI.Samples/README.md --clear` and open the page it prints
(`http://127.0.0.1:8765/`; `--port` picks another). Fill in the system (OS, display server, version) once, then click
**Pass**, **Fail** or **Skip** on each line (or press P, F or S on the focused line), with a note when there is
something to say. Each answer is saved as it is given, to `README.md.results.json` beside this file (git-ignored), so a
closed tab or a stopped tool loses nothing: run the command again to resume. **Finish** ticks the passed lines and unticks the failed ones, appends each note to its
line (`**Failed (<system>, <date>):** <note>` for a failure, `(<system>, <date>: <note>)` for a pass), leaves skipped
lines as they were, and prints a summary with a suggested "Last run" sentence for the paragraph above, which it
doesn't write. `--clear` unticks every line, as a new run needs; notes from earlier runs stay until removed by hand.

### The window and its menus

- [ ] The window opens titled "Isotope samples", with a menu bar (Go, View) above a list of the pages on the left, each
  name on one line and none cut off: Basics, Buttons, Menus, Flyouts, Commands, Dialogs, Inputs, Numbers, Forms,
  Focus, Pointer, Panels, Split view, Rich text, Icons, Theme, Animation, Lists, Long lists, Collections, Navigation, Async
  data, Windows, Errors. The list is longer than the window: it scrolls, and its last item, Errors, scrolls fully into
  view above the window's bottom edge (#238).
  Basics is selected, and its page fills the rest of the window; no page is cut off on the right or at the bottom.
- [ ] Click **Go** with the mouse → its menu drops down, listing the twenty-four pages with a radio mark on Basics.
- [x] Choose **Go > Numbers** → Numbers is selected in the list and its page shows. Click **Buttons** in the list, then
  open **Go** again → the radio mark is on Buttons.
- [x] Hover over the menu bar with Go open, then over View → the open menu follows the pointer. Esc or a click outside
  closes it.
- [ ] Open **View** → "Show tooltips" (checked), a separator, then "System theme" (with the radio mark), "Light theme"
  and "Dark theme". Choose **Dark theme** → the window turns dark: the page list, the pages, the menu bar and the
  menus, and tooltips when they show. Two fixed colours stay light, as a brush an element sets itself does: the Split
  view page's grey pane and the Basics page's blue "Todos" header. **Light theme** → all light; **System theme** →
  back to the system's theme, and the radio mark moves each time (#125).
- [x] Switch between pages → each page keeps what you did on it (a count, a typed draft, a deleted file).
- [x] Click a page in the list, then press Down and Up → the selection moves and its page shows. Press Tab → the focus
  moves into the page shown (its first control), never into a hidden page.

### Basics

- [x] Click **Click** three times → "Clicked 3 times".
- [ ] Under Refs, click **Focus the note** → the note box takes focus (its border turns to the accent colour) and typing
  goes into it.
- [ ] Click **Measure it** → "The note is W × H" beside it: the box's width and height in pixels, its width the page's.
  Make the window narrower and click it again → a smaller width (#157).
- [x] Type a todo and click **Add** (or a few) → each row shows "[ ] title", the box empties, "n of n left" counts.
- [x] **Done** on a row → "[x]", its "toggled" count goes up; **Reverse** reorders the rows and each keeps its count;
  **Remove** drops the row.

### Buttons

- [x] Hover each button for about a second → its tooltip appears ("A button whose content is a badge and a label",
  "Stays pressed until clicked again", and so on) and goes when the pointer leaves.
- [x] Choose **View > Show tooltips** (the check mark goes) → hovering shows no tooltips. Choose it again → they're back.
- [x] **Save** shows a blue "S" badge beside its label; a click → "Saved once", then "Saved 2 times".
- [ ] **Publish** is in the accent colour (filled, like a pressed **Bold**), the only button on the page with the Fluent
  theme's accent class (**Send**, below, is filled in the accent brushes); a click → "Published once", and its hover and
  pressed looks are the accent's lighter and darker shades.
- [ ] **Send** is filled with the accent too, in WinUI's shades of it, as Reactor's accent button is (its brushes are
  set on the button itself, #119): a darker blue than **Publish** with white text in a light theme; with **View > Dark
  theme**, a light blue with dark text, while **Publish** keeps its blue. Its hover and pressed looks are
  fainter shades of it; a click → "Sent once".
- [x] **Bold** → stays pressed (accent colour), "Bold: on"; again → released, "Bold: off".
- [x] **Filter** → each click moves "Filter:" on, mixed, off, with the button's look changing for each.
- [x] Hold **+** down → "Volume" keeps rising while held (from about a quarter of a second in), and stops at 100; hold
  **-** → it falls, stopping at 0.
- [x] The link-styled button looks like a link (underlined, link colour); a click → "Link clicked once", and no browser
  opens.

### Menus

- [x] Right-click **notes.txt** → a menu opens at the pointer: Open, Pinned, Label (a submenu), a line, Delete.
- [x] **Open** → "Last command: Opened notes.txt".
- [x] **Pinned** → the row reads "notes.txt (pinned)"; right-click it again → Pinned has a check mark; choose it →
  unpinned.
- [x] Hover **Label** → the submenu opens with none, red, green, blue, a radio mark on none. Choose **green** → the row
  ends in "[green]"; the next time, the mark is on green.
- [x] **Delete** → the row goes and "Last command: Deleted …". **Bring the files back** → all three return.
- [x] Esc, or a click outside, closes an open context menu without choosing anything.

### Flyouts

- [ ] Click **Filter** → a flyout opens below it with "Show" and an "Only unread" check box. Check it → the button
  reads "Filter: unread" while the flyout stays open. A click outside closes it.
- [ ] Click **Sort** → a menu: By name, By date, a line, Descending. **By date** → "Last: Sorted by date". Open it
  again and choose **Descending** → "Last: Descending", and next time it has a check mark.
- [ ] Right-click **notes.txt** → a flyout with a text box holding "notes.txt" and a **Rename** button. Type something,
  click outside, then right-click again → the box still holds what you typed (the flyout's component keeps its state).
  Type a new name and click **Rename** → the file reads the new name and "Last: Renamed to …".
- [ ] Click **Export** → a menu drops down (As PDF, As text); **As PDF** → "Last: Exported as PDF".
- [ ] Click the main part of **Send** → "Last: Sent"; click its arrow → a menu with "Send later".
- [ ] Click the main part of **Bold** → it stays pressed and "Last: Bold on"; again → "Bold off". Its arrow opens
  "Italic".
- [ ] Click the arrow of **Zoom 100%** → a flyout with a slider and **Actual size** (disabled). Drag the slider → the
  button's zoom follows while the flyout stays open, and **Actual size** turns on; click it → back to 100%. Click the
  main part → "Last: Zoomed to …".
- [ ] Click **Save** → a "Saved" box pops up under it. Click anywhere outside it → it closes; **Save** opens it again.

### Commands

- [ ] A grey bar across the page: "notes.txt" on the left; on the right **New**, **Save** and **Undo** with their icons
  above their labels, a thin line, **Bold** (a "B" icon), and a "..." button. **Undo** is greyed out. With **View > Dark
  theme**, the bar is dark and its icons and labels light.
- [ ] Hover **Save** for about a second → its tooltip, "Save the notes (Ctrl+S)". **New** → "Last command: New note",
  "Notes: 1", and **Undo** is enabled; **Undo** → "Undone", and it is greyed out again.
- [ ] **Bold** → it stays pressed (accent colour), "Last command: Bold on"; again → released, "Bold off".
- [ ] Click "..." → a menu drops down under it: **Word wrap** (pressed), a line, **Settings**, **Help**, each a label with
  no icon. **Settings** → "Last command: Settings", and the menu closes. Open it again and click outside it → it closes
  with nothing chosen.
- [ ] Press Ctrl+S anywhere on the page (with no text box focused) → "Last command: Saved".
- [ ] Pick **Labels beside the icons** → each label moves to the right of its icon, and the buttons get wider; **No labels**
  → icons only. Back to **Labels under the icons**.
- [ ] Tick **Menu open** → the overflow menu opens; choose **Help** → it closes and **Menu open** unticks itself. Click
  "..." → the box ticks itself; click outside the menu → it closes and the box unticks. Tick it again → the menu opens
  again.
- [ ] Tick **Keep it open**, then **Menu open** → the menu stays open when **Help** is chosen and when the page is
  clicked; "..." still closes it, and **Menu open** unticks. Untick **Keep it open**.
- [ ] Make the window narrow enough that the bar can't show all its commands → note what happens (Avalonia's dynamic
  overflow, which moves commands into the menu, is off unless `IsDynamicOverflowEnabled` is set, and the page doesn't).
- [ ] Click **Edit the note** → a command bar pops up under the button: **Cut**, **Copy** and **Paste**, each a label
  under its icon (scissors, two sheets, a clipboard), and a "..." button. Note how its box looks around the bar (an
  Avalonia flyout's padding and border, then the bar's own background).
- [ ] In it, click **Copy** → "Last edit: Copy", and the flyout stays open. Click "..." → a menu with **Select all** and
  **Print** drops down; **Print** → "Last edit: Print", and both the menu and the flyout close.
- [ ] Open the flyout again and click outside it → it closes with nothing chosen; open it again and press Escape → it
  closes. With **View > Dark theme**, the flyout and its bar are dark.

### Dialogs

- [ ] **Say hello** → a dialog in the middle of the window, the page dimmed behind it: a card with rounded corners and a
  thin border, "Hello" in larger text, the sentence under it, and **OK** on the right in the accent colour. With
  **View > Dark theme** the card is dark with light text; on Windows with high contrast on, it takes high-contrast
  colours. **OK** → it goes, and the page is as it was.
- [ ] With a dialog open, click a button on the page, an item in the page list or the menu bar, and scroll the wheel over
  the page → nothing happens, and the dialog stays. Press Tab a few times, and Shift+Tab → the focus moves between the
  dialog's controls only, never to the page behind.
- [ ] **Delete notes.txt** → **Delete**, **Archive** and **Cancel** on the right, **Cancel** in the accent. Each closes the
  dialog, and "Last answer:" names it. Open it again: Esc → "Cancel"; again, Enter → "Cancel" (the accent button).
- [ ] When a dialog closes, the focus is back on the button that opened it: press Space → it opens again.
- [ ] **Accept the terms** → **Accept** is disabled until "I have read the terms" is ticked, then enabled; **Accept** →
  "Terms: accepted". Open it again → the box is unticked and **Accept** disabled.
- [ ] **Settings**, then **Advanced...** → a second dialog over the first, which is dimmed behind it and takes no clicks.
  **Reset** → the second goes, the first says "Reset 1 times." and takes input again; Esc → the first goes too.
- [ ] Resize the window with a dialog open → the dialog stays in the middle, and the dim covers the whole window.

### Inputs

- [ ] Click **Select all** → the whole of "Hello, Isotope" is highlighted and the line under reads
  `Selected 0–14: "Hello, Isotope"`. Select part of it with the mouse or Shift+arrows → the line follows. **Select
  none** → nothing highlighted.
- [ ] Type in **Password** → dots, not the letters, and "The password has N characters".
- [ ] Type "ap" in **A fruit** → a drop-down suggests Apple and Apricot. Choose one with the mouse or the arrow keys
  and Enter → "Chosen: …".
- [ ] The date picker shows 24 December 2026 and the time picker 09:30. Change each with its pop-up → the line under
  follows ("Date 2026-12-24, time 09:30" to begin with).
- [ ] Click the pips under them → the dot moves and "Page N of 5" follows.
- [ ] Click **Arrival** (on the right) → a calendar drops down; pick a day → "Arrival: …".
- [ ] In the calendar below it, click one day and Shift+click a later one → the range is highlighted and "N days from
  …" (both ends counted). Scroll the page if the window is short: everything scrolls together.

### Numbers

- [x] The box shows 20 with up and down buttons; the slider's thumb is at 20; "Value: 20".
- [x] Click the up button → 25 in the box, the thumb moves, "Value: 25". Up and down arrow keys in the box do the same.
- [x] Type 42 in the box and press Enter → the slider follows, "Value: 42".
- [x] Drag the slider → the box follows, in whole numbers. **Reset** → back to 20.
- [x] Type 150 and press Enter → the box keeps the text 150 but its value doesn't take it: "Value:" and the slider stay
  where they were (Avalonia's NumericUpDown refuses typed text outside its range unless ClipValueToMinMax is on).
- [x] Empty the box and press Enter → the box stays empty; "Value:" and the slider keep the last number.

### Forms

- [ ] **Forms** shows Name, Email, Age, Password and Password again (each with a ` *`), Terms with an "I accept the
  terms" check box, **Sign up** and **Start again**, and "Not sent yet"; on the right, an "Avalonia's look" switch, off.
  No field shows a message yet: Email shows "We'll send the receipt here" under it and Password "A phrase you'll
  remember".
- [ ] Click in **Name**, then press Tab without typing → Name's border turns red, 2 px wide, and "Enter your name" shows
  under it in red. Type a letter → both go. In **Email**, type "ada@" and Tab → "That isn't an email address"; finish it
  as "ada@example.com" → the message goes and the description comes back.
- [ ] **Age** shows 16. Click in it and Tab out → a red border and "You must be 18 or over". Click its up button twice,
  to 18 → the message and border go. Empty the box and Tab out → "Enter your age"; **Start again** → 16 again.
- [ ] In **Password**, type "short" and Tab → red, "At least 8 characters". Make it "longer12" (8 characters) → a
  warning: the border turns the caution colour (dark amber) and "12 characters or more is safer" shows under it (in red, as
  Reactor shows any message under a field). Make it 12 characters or more → the warning goes. In **Password again**,
  type something else and Tab → "The passwords differ"; type the same → it goes.
- [ ] Click **Start again**, then **Sign up** with everything empty → every field shows its message in red (the check
  box too, with a red border; Password again "Type the password again"), a "To fix" list above the form names each
  error, and the line under the buttons reads "Fix the fields marked first". Fill in each field correctly, with a
  password of 8 to 11 characters, tick **I accept the terms**, and **Sign up** → "Signed up as …" with the name, and the
  list goes: the password's warning stays under its field but isn't listed. Change any field → the line goes back to
  "Not sent yet".
- [ ] Turn on **Avalonia's look**, click **Start again**, then **Sign up** → each text box shows its message in its own
  theme (a red border and the message under the box, a little larger than before), the number box shows its message
  under it, and no message shows twice. Email's and Password's descriptions stay under them in grey. The Terms check box
  keeps "Accept the terms to sign up" under the field. A password of 8 to 11 characters shows its warning under the
  field in the caution colour (dark amber), not in the box. Turn it off → back to the borders and the messages under the
  fields.
- [ ] With messages showing, choose **View > Dark theme** → the borders and messages take the dark theme's colours (a
  lighter red and amber); **Light theme** → back.

### Focus

- [ ] Click **Focus the name** → the caret is in **Name**. Type a name, press Enter → the caret moves to **Email**.
  Type an address, press Enter → "Signed up … <…>".
- [ ] Click **Delete…** → a panel opens with "Delete the file?" and the focus on **Cancel**. Press Tab and Shift+Tab
  several times → the focus goes between Cancel and Delete only, never out of the panel. Press Esc → the panel
  closes, "Answer: escaped", and the focus is back on **Delete…**. Open it again and click **Delete** → "Answer: deleted".
- [ ] Click in **Search mail** and press F5 → "Refreshed: mail"; click in **Search events** and press F5 → "Refreshed:
  calendar". With the focus elsewhere on the page, F5 does nothing.

### Pointer

- [ ] Press and hold on the grey **cell** → it turns lighter and reads "down"; release → back. Click → "Cell: Tapped";
  Shift+click → "Shift+tapped"; double-click → "Double-tapped"; right-click → "Right-tapped".
- [ ] Type in **Message, then Enter** and press Enter → the box clears and "Sent: …" lists it.
- [ ] Drag **Write** from "To do" onto the green **Done** column → it moves there. Drag the others too; **Reset** puts
  them back.
- [ ] Drag the blue **Drag me** card → it follows the pointer, and "Card at X, Y" counts; let go → it stays there. It
  can't go left of or above where it started. Start a drag and press Alt+Tab before letting go → the card goes back
  to where the drag started. Drag it far down or right, then click **Put the card back** → "Card at 0, 0". With a
  touch screen, drag it with a finger too.

### Panels

- [ ] The chart shows a grey base line, a blue line through four dots and "Sales" in its top-left corner.
- [ ] On the keypad, click 4, 2, then # → "Values: 20, 60, 40, 80, 42": a fifth dot appears at the right, at 42. Add
  another → the chart keeps the last five: it shifts left. * clears what was typed.
- [ ] The card shows a purple circle, "Ada" to its right with "Analyst" under it, and **Follow** at the card's
  right edge. Click **Follow** → "Following" and **Unfollow**.

### Split view

- [x] The pane (grey, with Inbox, Sent, Archive) is open on the left beside the content; **Pane** is pressed.
- [x] Click **Archive** → "Showing Archive".
- [x] Click **Pane** → the pane closes (watch the animation), the button is released, "Pane closed"; again → it opens.
- [x] Pick **Overlay** in the drop-down → the open pane now lies over the content. Click the content → the pane closes
  by itself (a light dismiss) and **Pane** is released: the state followed the control.
- [x] **Compact inline** and **Compact overlay** → a closed pane leaves a narrow strip.

### Rich text

- [x] The first line reads "Rich text is **bold**, *italic*, underlined, struck through and coloured, in one text block.",
  each word styled as it says (underlined underlined, struck through crossed out, coloured green).
- [x] The **Like** button sits in the second line of text, on its baseline; a click → "liked 1 times", and the button is
  still in place.
- [x] Tab to **Like** and press Space → the count goes up. (Avalonia lays the text out again when it changes, so the
  button loses keyboard focus after each press: note what happens.) On Windows, 2026-11-26: focus doesn't stay on the
  button after a press.
- [x] "Red Green Blue", each in its colour and bold. **Rotate the colours** → "Green Blue Red", then "Blue Red Green".
- [x] Drag over the two lines under the button → the text is selected across both lines; Ctrl+C copies it (paste it
  somewhere: two lines). The second line is smaller.

### Icons

- [x] The first row: a diamond in the text colour (20 by 20; black in a light theme, white in a dark one), a steel-blue
  tick (32) and a triangle in the accent colour (48), each crisp at its size. **Change the colour** → the tick turns sea
  green; again → steel blue. On Fedora 44, 2026-11-28: as described, in both the light and the dark theme.
- [x] The second row: "Aa" in the default font, and on Windows a star outline in steel blue (a glyph of Segoe Fluent
  Icons). On Linux or macOS the star is missing, a box or another font's glyph: note which. On Windows, 2026-11-26: the
  star is centred in its box. On Fedora 44, 2026-11-28: another font's glyph shows in its place (an alien), in steel
  blue.
- [ ] The third row: a steel-blue ring (the bitmap's shape in the foreground), the same ring in its own teal and orange,
  and a bigger teal and orange ring (an image), all three with smooth edges. **Change the colour** turns the first ring
  sea green. Before #98 the ring was a 24 by 24 bitmap with hard edges, and the first ring's edges weren't smooth (on
  Windows 2026-11-26, and a little blurry on Fedora 44 2026-11-28); it is now 48 by 48 with antialiased edges.
- [x] **Next kind** → the last icon shows a glyph ("Aa"), then the ring as a shape, then the ring in its colours, then the
  tick again, with the line above saying which. The row doesn't flicker or shift.
- [x] The last row: a square with rounded corners, a ring and a small dot, all steel blue, the shapes' edges smooth.
  **Change the colour** turns all three sea green.

### Theme

- [ ] The page says "Theme: light. High contrast: off." (or "dark", in a dark system theme), above a card with a thin
  border and two lines of text, and a strip in the accent colour saying "The accent, resolved in a render".
- [ ] **View > Dark theme** → "Theme: dark.", the card turns dark with light text, and the strip takes the dark theme's
  accent (lighter). **View > Light theme** → all back to light.
- [ ] On Windows, turn high contrast on (Left Alt + Left Shift + Print Screen, or Settings) → "High contrast: on.", and
  the card and the strip change to high-contrast colours; turn it off → back as before. On Linux or macOS, note whether
  the system has a contrast setting and whether the page follows it.
- [ ] Change the system's accent colour (on Windows, Settings > Personalization > Colors) → **Publish** and **Send** on
  the Buttons page take the new colour, and so does the Theme page's strip (resolved in a render: the host renders
  its whole tree once on an accent change, #125).
- [ ] Below the strip, the page says "Less motion: off. Contrast scheme: none." On Windows, turn **Animation effects**
  off (Settings > Accessibility > Visual effects) → "Less motion: on." without touching the app; turn it back on →
  "off". On Linux or macOS it stays "off" (no service reads it there yet).
- [ ] On Windows, turn a contrast theme on → "Contrast scheme:" names it (on Windows 11: Aquatic, Desert, Dusk or Night
  sky; on Windows 10, "High Contrast Black" and the like); switch to another → the new name; off → "none". On Linux
  or macOS, with the system's contrast setting on (if it has one) → "High Contrast Black" or "High Contrast White".
- [ ] With a screen reader on (Narrator: Ctrl+Win+Enter; or NVDA, Orca, VoiceOver), click **Announce** → it says "Hello
  from the Theme page", which the screen doesn't show; click again → it says it again. On Linux or macOS, note
  whether it does (Avalonia's Linux bridge doesn't pass the live setting; macOS hasn't been tried).

### Animation

- [ ] Click **Show details** → the details box fades in and slides down into place (about a fifth of a second);
  **Hide details** → it fades and slides back up.
- [ ] Click **+45°** → the red needle turns smoothly about its bottom end; **-45°** turns it back. The degrees follow.
- [ ] Click **Grow** → the blue box grows smoothly; **Move right** → it slides right. Click both again before they
  finish → each turns back from where it was, without a jump.

### Lists

- [x] Four fruit rows (Apple, Banana, Cherry, Damson), each with "counted 0" and a **+1** button. **+1** on Banana →
  "counted 1"; "Last clicked" still says "nothing yet" (the button's click isn't the item's).
- [x] **Reverse**, then **Rotate** → the rows move and Banana keeps "counted 1". **Add** → Elderberry joins at the end.
- [x] Click a row → it is highlighted, "Selected:" and "Last clicked:" name it. Reverse → the same fruit stays selected.
- [x] Pick **Multiple (Ctrl, Shift)** → a plain click selects one row; Ctrl+click adds one, Shift+click a range.
  **Toggle (each tap)** → each click selects or deselects its row.
- [x] Focus a row (click it, then the arrow keys) and press Enter or Space → "Last clicked" names it.
- [x] The thousand rows scroll smoothly to "Row 1000" (Avalonia realises only the rows in view).

### Long lists

- [ ] The hundred thousand rows scroll smoothly with the mouse wheel and by dragging the scroll bar's thumb, all the way
  to "99,999"; "Showing ... of 100,000" follows the rows in view as they scroll.
- [ ] **Middle** → "50,000" is the first row shown; **End** → the last row, "99,999", shows at the bottom; **Top** → back
  to "0".
- [ ] Tick the box on a row, scroll far away and back → it is still ticked, and the line above counts it as starred.
- [ ] **+1** on Task 1 → "counted 1". **Swap the first two** → Task 2 is first and Task 1 second, still "counted 1".
  Scroll the tasks down past Task 1 and back → Task 1 says "counted 0" (a row out of view is unmounted).
- [ ] The tags scroll sideways with Shift and the mouse wheel, or the horizontal scroll bar, to "tag 200".

### Collections

- [ ] The carousel shows one coloured photo, "Harbour", and "Photo 1 of 6". **Next** → the next photo shows and the
  line follows; **Previous** goes back; each is disabled at its end.
- [ ] Click a tile in the grid below → the carousel turns to that photo, and the tile is selected. The grid wraps its
  tiles onto rows and scrolls. Ctrl+click the selected tile → its highlight goes and the photo stays;
  click any tile → selected again.
- [ ] With a touch screen (or a touchpad that sends touch), pull the grid down from its top → a refresh indicator shows
  and "Reloaded 1 times". Skip this line without one.

### Navigation

- [ ] Click **Message 2** → its page slides in from the right; "Depth 2: message 2". **Back** → the inbox slides back,
  with "Message 2 (read)": the inbox kept its state.
- [ ] Click **New message**, type something, then **Back** → the page stays, with "There's a draft: clear it to
  leave." Clear the text, then **Back** → the inbox, "Depth 1: inbox".

### Async data

- [ ] When the page first shows, after under a second: "User 1: Ada", the list "Water the plants", and the long list
  filled with "Commit 1"… with "40 of 200 fetched" (0 until the first page arrives).
- [ ] **Next user** → "Loading the user…" for under a second, then "User 2: Grace". Click it quickly several times →
  only the last user shows (the fetches it no longer needs are cancelled).
- [ ] **Add a task** → "Adding…" (the button disabled), then the list reads "…, Task 2" (it shows "(updating)" while it
  is fetched again).
- [ ] Check **Make the server's next answer fail**, then **Add a task** → "Couldn't add: the server is down", and the
  box unchecks itself; the list is unchanged. The next add is "Task 3": a failed add takes no number. Check it again
  and click **Next user** → "Couldn't load the user: the server is down", and the box unchecks itself.
- [ ] Scroll the long list down → "Loading…" rows show briefly past each 40, then fill in, and the count rises to 200.

### Windows

- [ ] The lines show the window's size, "State Normal", its position, "active", "Not covered, covered 0 times so far"
  and each display with
  its size and DPI. Resize the window → the size follows, and the text in brackets changes as it crosses 900 wide.
  Move it → the position follows. Click another app → "not active"; back → "active".
- [ ] Maximize it → "State Maximized"; restore it. Minimize it and restore it → "Not covered, covered 1 times so far":
  the page saw it covered while it was minimized.
- [ ] Drag the **Drag this strip to move the window** strip → the window moves with the pointer.
- [ ] Check **Keep the window 4:3 while resizing**, then resize the window → it keeps a 4:3 shape. Uncheck it →
  resizing is free again.
- [ ] Check **Open a second window** → a small window "Second window" opens, and its button counts clicks. Uncheck it
  → that window closes. Check it again, then close the second window with its own close button → the box unchecks
  itself; check it → it opens again.

### Errors

- [x] Click **Click the panel** twice → "The panel works: clicked 2 times". Click **Click** under "Outside the
  boundary" → "Clicked 1 times".
- [x] **Throw** → the panel is replaced by "The panel failed: the Throw button was pressed" and **Retry**; "The panel
  has failed once"; the outside counter still says "Clicked 1 times" and still counts.
- [x] **Retry** → the panel is back with "clicked 0 times" (it was mounted again); the outside counter is unchanged.
- [x] The window never shows the host's full error panel (a stack trace) on this page.
