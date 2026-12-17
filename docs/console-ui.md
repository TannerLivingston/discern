# How Discern's screens look

The conventions for Discern's terminal screens, built with Spectre.Console 0.57.2 (the latest
stable release as of December 2026). Follow these when you add or change a screen. The shared
pieces are in `src/Extras.Cli/Theme.cs` (colours, symbols, start-up set-up), `Widgets.cs` (Discern's
own renderables), `Ui.cs` (the helpers screens call) and `Screen.cs` (drawing a step again in its
place). The tests are in `tests/Extras.Cli.Tests/RenderingTests.cs` and `ScreenTests.cs`.

**Readability comes first.** The users aren't technical, and the app runs in whatever terminal
they have: macOS Terminal (often black on white), Windows Terminal, the old Windows console,
80 columns or 200. Flash is welcome only where it costs nothing in legibility.

## Rules

1. **Colour is never the only signal.** Every coloured mark comes with a symbol or a word
   (✓ saved, ⚠ check this, ✗ failed, · not ticked). The app must read the same with `NO_COLOR` set.
   Spectre turns colour off for `NO_COLOR` by itself.
2. **Colour goes on symbols and short tags, not sentences.** Messages are in the terminal's own
   text colour, which always contrasts with its own background. `Ui.Warning` colours the ⚠ yellow
   and leaves the words alone, since a whole yellow line is hard to read on white.
3. **Fit 80 columns, use a wide window well.** Long lines wrap between words, under their own
   text (a hanging indent), never back to column 0 under a symbol. Step lines and panels stop at
   100 columns (`Widgets.MaxWidth`) so they stay easy to take in on a very wide window.
4. **Keys are always spelled out**, shown as key caps: `Press  Enter  to continue,  F  to …`.
5. **Nothing animates in a way that blocks input or slows the flow.** Spinners only run while
   something is being waited on anyway.
6. **Plain words.** Keep messages short and in the same voice as now.

## Colours (`Theme`)

| Name | Value | Used for |
|---|---|---|
| `Accent` | `#6366f1` (indigo, from the banner) | key caps and the menu highlight (white on indigo), progress bars, spinners, the "What will be saved" panel |
| `Ok` | terminal green | ✓, "Saved" panel border |
| `Warn` | terminal yellow | ⚠, ?, "paused", "stopped", "Saved 5 of 6" panel border |
| `Bad` | terminal red | ✗, the Problem panel |
| `Muted` | `grey50` (#808080) | hints, unticked rows, folder names before a file name, durations in the tree, table borders |
| `Gradient` | sky → indigo → violet → pink | the banner's wordmark and the line of each step heading |

- The accent is a mid indigo chosen to read on both black and white: white text on it is 4.5:1.
- Ok, Warn and Bad are the terminal's own green, yellow and red, so the user's theme tunes them for
  its background.
- **Muted is `grey50`, not `grey`.** Spectre's `grey` is the terminal's "bright black", which some
  themes make the same colour as the background (Solarized Dark). `grey50` is a fixed mid grey,
  about 4:1 on black and on white. Use it only for what the user can skip: never for something they
  must read to carry on. In markup, write `[grey50]` or `[{Theme.Muted}]`.
- The menu highlight is white on the accent, bold, with Spectre's `>` pointer, so the chosen line
  stands out without colour too. Spectre's default highlight, dark blue text, is hard to read on a
  dark background.

## Symbols

| Symbol | Meaning | Classic Windows console |
|---|---|---|
| ✓ | done, saved, ticked | √ |
| ⚠ | check this | ! |
| ✗ | failed, can't carry on | × |
| ? | could be swapped with another title | ? |
| · | not ticked, not ripped | · |
| › | being ripped now | › |
| → ← | saved as, back | → ← |
| ↺ | search again | « |

No emoji: their width varies from terminal to terminal, and they render as boxes in many fonts.

### The classic Windows console

PowerShell 5.1 or cmd outside Windows Terminal runs in the classic console window (conhost). Its
fonts (Consolas, Lucida Console) lack ✓, ⚠, ✗, the braille spinner and the heavy line Spectre
draws progress bars with, and it can't fall back to another font, so they showed as boxes.
`Theme.Configure`, called at the very start of `Program.cs`, detects it (the console window's
class is `ConsoleWindowClass`; Windows Terminal and VS Code use a hidden "pseudo console" window,
and set `WT_SESSION` or `TERM_PROGRAM`) and then:

- tells Spectre the console has no Unicode, so its spinners and progress bars use plain
  characters (its box borders stay: every console font has them);
- attaches `Theme.SimpleSymbols`, a render hook that swaps the symbols in the table above in
  everything written, prompts and progress displays included. Each replacement is one column
  wide, like the symbol it replaces, so tables stay aligned.

The banner stays full size there: its blocks and box lines are in every console font. Windows
10's console handles colour, so colour stays. (Windows 11 opens PowerShell in Windows Terminal by
default, which shows everything.)

## Layout

### Step headings

`Ui.Step(title, stage)` starts every step with a line in the banner's gradient:

```
── What's on the disc ─────────────────────────────── step 4 of 5 · Ctrl+C to quit ──
```

The main steps are numbered (`Ui.Stage`: Library, Disc, Names, Titles, Rip). Side steps (where
it's saved, languages, the film already saved, reading the disc, Done) have no number, so the
count never seems to go backwards. A narrow window drops the Ctrl+C hint first, then the count.

### Quitting

Ctrl+C is the way out at every point, so every heading says what it does there (`ctrlC`):
"Ctrl+C to quit", "Ctrl+C to stop" while ripping or copying, and nothing on Done. A single Q
can't work everywhere: at a typed answer it's a letter, and Esc already means "back" in menus.

- Outside ripping, Ctrl+C ends with a muted "Quit. Nothing was saved to your library." (or "What
  was saved stays in your library." once a rip or copy has started), so the app never seems to
  just vanish (`Shutdown`). It's written straight to the terminal, not through the app's console:
  a menu or tick list on screen catches anything written through the console and redraws itself
  below it, which left the goodbye above the list.
- Where the app waits for a single key (the start screen, "Found on TheDiscDB"), Q quits the same
  way (`Shutdown.Quit`), and the line listing the keys says so.
- Menus shown after a problem (no matches, can't reach the library, the disc can't be read) have
  a Quit choice. Pick lists (editions, seasons, languages) don't: the heading's hint covers them.

### Drawing a step again

Going back to a step draws it again in its place, not below. Examples are the checklist after
choosing languages or ticking titles, the start screen after S or L, and the film search after
"Search again". By the end each step is on screen once, as it was left, and scrolling up shows
every step in order.

- `Program.cs` swaps `AnsiConsole.Console` for a `Screen`, which writes to the terminal and keeps
  a copy of each renderable written. Cursor codes are not kept, and prompts and spinners clear
  themselves.
- `Ui.Step` with a heading already shown in the current main step (same title) means the step
  is drawn again. The screen clears the window and its scrollback, writes again what came before
  that heading, then the heading. Side steps and later steps of the same main step (the confirm
  step, back to the list) go with it. A new numbered stage starts a new main step.
- What was written after the user's last key press is the result of what they just did ("Still
  Jellyfin.", "Saving under …"), so it's written again under the new heading.
- So **call `Ui.Step` at the top of a step's loop**, not before it.
- A progress display that stays on screen (ripping, copying, updating) leaves a last frame that
  isn't kept. `Screen.Freeze()` before one stops steps being drawn again from then on.
- Without ANSI codes (outside Windows), clearing may not work, so steps are written below as
  before.
- Clearing takes the scrollback with it, so what was in the window before Discern started is
  cleared the first time a step is drawn again.

### A line or a panel?

- **A line** (`Ui.Info`, `Ui.Success`, `Ui.Warning`, `Ui.Error`) for what's happening and single
  facts. Most messages are lines.
- **`Ui.Hint`** (muted) for side remarks the user can skip, e.g. "It may appear behind this one".
- **`Ui.Note(marker, text)`** for notes about rows of a table ("#3 …"), indented, wrapping under
  their own text.
- **A panel** (`Widgets.Card`) only for a moment that sums something up or needs action:
  - `Ui.Found`: a find worth showing, e.g. the film TheDiscDB knows the disc as (green).
  - "What will be saved": the tree at the confirm step (accent).
  - The summary after ripping (green, yellow or red by how it went).
  - `Ui.Problem(text, whatToDo)`: something that stops the app or needs the user to act, with
    "What to do:" (red).
  - The update notice (accent).
- **`Widgets.Labelled(name, lines, note)`** for short lists that are kept or left out, such as
  the languages under the checklist. It gives one line per list: a green ✓ or a muted ·, a label
  and the list, separated by commas, which wraps under itself. A left-out line is muted
  throughout, so the kept languages stand out at a glance. The ✓ and · still say which is which
  without colour.
- **`Ui.Keys(markup)`** for key instructions, indented, with `Ui.Key("Enter")` for each key cap.

Paths: `Theme.PathMarkup(path)` mutes the folders and bolds the last part, so the film's folder
or file stands out, and wraps like any text. Spectre's `TextPath` was tried and isn't used for
paths the user needs: it shortens the middle of a long path to "…", hiding where things go.

### Menus

`Ui.Menu` shows the question in bold, wraps round at the ends, and can be searched by typing when
it has more than 10 choices ("(type to search)"; Spectre moves the highlight to the first match,
and Esc still does what it did). `Ui.TickList<T>()` is the tick-several list in the same style.

### Waiting and progress

- `Ui.Status()`: a spinner in the accent while waiting on something that can't report progress
  (TheDiscDB, dvdcompare, the drive).
- `Ui.Bar()`: a progress bar, accent while going, green when done, muted track.
- Ripping: each title's line starts with · (waiting), › (ripping), ✓, ⚠ or ✗, and a line above
  the bars says "Title 3 of 6 · 34.2 GB of 71.4 GB read (48%)" for the whole round. The bar is
  shorter below 110 columns so a line fits 80 columns.

### The checklist

The table's border is muted. Ticked titles have a green ✓; unticked ones a muted ·, and the
whole row muted. When "What it is" and "Saved as" fit side by side (or the window is at least 110
columns) they're two columns; otherwise "Saved as" goes on a second line under the name, after a
→, so a path never wraps word by word inside a narrow column. In "Saved as", the folder is muted
and the file name in the normal colour.

## Tried and not used

- **FigletText** for the banner: the hand-drawn block letters with their shadow edge, and the
  disc beside them, look better and are more compact than any Figlet font.
- **`TextPath`**: see Paths above.
- **The detailed disc in every terminal.** The banner's disc packs two pixels into each cell
  with ▀ and ▄. macOS Terminal draws block characters from the font (SF Mono by default), about
  a quarter of the cell short at the top and a little at the bottom. Every arrangement tried
  there still showed faint lines between rows:
  - ▀ on a background;
  - ▄ on a background;
  - edge cells filled whole;
  - inverted video for the half-filled cells.

  So the detailed disc is kept for terminals known to draw block characters themselves
  (`Theme.DrawsBlocks`). Each one is recognised by a variable it sets:
  - `TERM_PROGRAM` is `claude-desktop`, `vscode`, `iTerm.app`, `WezTerm`, `ghostty`, `Hyper` or
    `Tabby`;
  - `WT_SESSION` is set (Windows Terminal);
  - kitty, Alacritty, VTE (GNOME Terminal and others) and Konsole each set their own.

  Everywhere else gets `Banner.SimpleDisc`: 12 by 5 whole cells, spaces on a coloured background,
  which fill the cell in any font, with a hole one row tall. That includes macOS Terminal, the
  classic Windows console, and tmux or screen, which hide the terminal they run in. The letters
  are spaces on a background everywhere. Without colour (`NO_COLOR`), the detailed disc uses █, ▀
  and ▄, and the simple one uses █, with ▒ for the hub.
- **A full-screen `Layout` or `Live` display** for the whole flow: it fights with scrolling back,
  with prompts, and with resizing the window, and it hides the history the user may want to scroll
  back through.
- **Moving the cursor up to redraw a step** instead of clearing: a cursor can't move above the
  top of the window, and the checklist is often taller than the window, so a long step would
  still be repeated.
- **Editable defaults** (`TextPrompt.EditableDefaultValue`) for Rename and the film search:
  Spectre's text input has no cursor movement, so the user could only edit the end of a name, and
  typing a different film title would mean deleting the suggestion first.
- **Charts** (`BreakdownChart`, `BarChart`): nothing in the flow is a comparison the user acts
  on, and a chart says nothing without colour. The one worth adding is below.
- **`Decoration.Dim`** for muted text: it adapts to the background, but terminals dim by
  different amounts, and some barely at all.
- **Colouring whole warning or error lines**: yellow and red sentences are hard to read on white.

## Ideas for later

- A space bar at the confirm step, once the destination check reports it there: used, this rip and
  free on the library's drive, as a `BreakdownChart` with the sizes in words beside it (and left
  out without colour).
- A time-left estimate for the whole rip in the header line above the progress bars. Each title
  starts with a minute or so of MakeMKV reading the disc again, so a total estimate would jump
  about; it needs a sense of that pause first.
- `--help` as a Spectre grid of commands.
- A "high contrast" setting if anyone finds the muted grey too faint.
