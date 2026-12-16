# Discern: name a disc's titles before you rip them

The app was called DVD Extras Ripper while this plan was written; it was renamed Discern on 2026-12-14.

## Verdict

**This will work, and it won't be hacky.** MakeMKV ships an official command-line tool, `makemkvcon`, with a documented machine-readable "robot" mode. It's built for exactly this kind of automation. One command scans a disc and lists every title with its length, chapter count, size, and the filename MakeMKV will use. A second command rips one chosen title. That's everything this idea needs:

1. Scan the disc with `makemkvcon` (no ripping).
2. Match each title's length against the extras listed on dvdcompare.net (your existing matching logic, pointed at the scan instead of at ripped files).
3. Show a checklist of **named** titles, so you tick only the ones you want.
4. Rip only those, one title at a time, and save each file under its matched name.

Renaming is no longer a guess after the fact. Each rip produces exactly one known file for one known title, so the name gets applied deterministically.

The rough edges are small and have known workarounds (see [Gotchas](#makemkvcon-gotchas-and-how-we-handle-each)). Several established tools already drive `makemkvcon` this way: Automatic Ripping Machine, jlesage/docker-makemkv, and Engram.

---

## What I verified (on this Mac, 2026-12-14)

| Check | Result |
|---|---|
| MakeMKV installed | `/Applications/MakeMKV.app`, **v1.18.3** (MakeMKV reports that 2.1.0 is available) |
| CLI present | `/Applications/MakeMKV.app/Contents/MacOS/makemkvcon`. Commands: `info`, `mkv`, `backup`, `f`, `reg` |
| Robot mode works | `makemkvcon -r --cache=1 info disc:9999` produced parseable `MSG`/`DRV`/`TCOUNT` lines |
| Drive detected | `disc:0` = **HL-DT-ST BD-RE BU40N** (no disc was inserted, so no title scan yet) |
| Your MakeMKV settings | No minimum title length set, so MakeMKV's **120-second default** applies. Extras under 2 minutes would be hidden unless we override it (we will). |
| Output format stability | MakeMKV's docs say the attribute IDs in robot output "will not change in future versions" |
| Attribute IDs | Confirmed from MakeMKV's open-source `apdefs.h` (table below) |

Since verified with real discs (2026-12-15): the rip-and-rename loop end to end, with E.T.'s 2022 4K disc on this Mac and The Shining's 4K disc on Windows, each film and its extras named by TheDiscDB and saved straight to the NAS. Still not verified: the title list and scan time of a real DVD (see [Phase 0](#phase-0-spike-with-real-discs)).

---

## How the MakeMKV interface works

### The three commands we need

```bash
MKV=/Applications/MakeMKV.app/Contents/MacOS/makemkvcon

# 1. Which drives exist, and is a disc inserted?  (DRV lines; state 2 = disc inserted)
"$MKV" -r --cache=1 info disc:9999

# 2. Scan the disc: every title, with lengths etc. (no ripping)
"$MKV" -r --progress=-same --minlength=0 info disc:0

# 3. Rip ONE title (by its index from step 2) into a folder
"$MKV" -r --progress=-same --minlength=0 mkv disc:0 7 /path/to/staging/7/
```

Sources can also be `file:/path/to/VIDEO_TS-parent`, `iso:/path/file.iso`, or `dev:/dev/...`. That makes testing against saved disc backups easy.

### Output we read from the scan

Each line is `PREFIX:fields`, with strings quoted. Title lines look like `TINFO:<title>,<attr>,<code>,"<value>"`.

| Attr | Name | Use |
|---|---|---|
| 8 | ChapterCount | Spot "play all" titles and grouped scenes |
| 9 | Duration (`h:mm:ss`) | **The matching key** |
| 11 | DiskSizeBytes | Display and disk-space check (10 is the human-readable form) |
| 16 | SourceFileName | Stable title identity (for TheDiscDB, and to detect index shifts) |
| 24 | OriginalTitleId | DVD's own title number |
| 25 / 26 | SegmentsCount / SegmentsMap | Detect duplicate and "play all" titles |
| 27 | OutputFileName | The exact file `mkv` will create, e.g. `title_t07.mkv` |

Disc-level `CINFO:2` (name) and `CINFO:32` (volume label, e.g. `THE_NORTHMAN`) let us pre-fill the dvdcompare search. Stream-level `SINFO` gives resolution and frame rate, which we use to detect PAL discs.

Progress arrives as `PRGV:current,total,max`. `max` is 65536, not 100.

### makemkvcon gotchas, and how we handle each

| Gotcha | Handling |
|---|---|
| **Title numbering depends on `--minlength`.** MakeMKV skips titles shorter than the minimum and numbers the rest, so a different minimum shifts every index. | Always pass the same explicit `--minlength` to both `info` and `mkv`. Never rely on the GUI's setting. |
| **Default minimum is 120 s** and hides short extras like trailers. | Use `--minlength=0` (or a small value such as 5) and filter junk in our own UI. |
| **`mkv` rips one title or `all`**, not a list. Each call rescans the disc. | Loop over the selected titles and accept the rescan; Phase 0 measures how long it takes. The faster alternative (copy the whole disc with `backup`, then rip from the copy) writes the entire disc an extra time, so it's a last resort. |
| **You can't choose the output filename per title.** There's only a global template (`app_DefaultOutputFileName`), and changing it would also change your GUI's behaviour. | Rip each title into a hidden staging folder **inside the destination**, then rename the single file that appears there. The rename happens on the same drive, so nothing is copied (see [Writing straight to the NAS](#writing-straight-to-the-nas)). |
| **The exit code is 0 even on failure.** | Decide success by parsing `MSG` codes (`5010` = failed to open disc; `2003` = read error) plus the completion message, and by checking the output file. |
| **Fields contain commas and colons.** | Quote-aware parser; split the prefix on the first `:` only. |
| **MakeMKV GUI open at the same time** can fight over the drive. | Detect a running MakeMKV GUI and warn before scanning. |
| **Beta builds expire.** An expired MakeMKV refuses to run. | Show MakeMKV's own message verbatim, with a link to update. |
| **makemkvcon lives in a different place on each OS.** | Probe the defaults (macOS: inside the `.app`; Windows: `C:\Program Files (x86)\MakeMKV\makemkvcon64.exe`; Linux: `makemkvcon` on PATH). Allow an override in settings. |

### Licensing

The app calls your own MakeMKV install and doesn't bundle or redistribute it. MakeMKV's DVD features are free, and `makemkvcon` uses the same install and key as the GUI.

---

## The new workflow (what you'd see)

This is what the app now does (built 2026-12-14; used to rip real 4K discs on macOS and Windows on 2026-12-15).

1. **Library folder and languages.** Shown at the start; Enter to continue, F to switch folder, L to choose the languages whose audio and subtitles are kept (none ticked keeps every language).
2. **Insert the disc.** The app finds the drive with a disc in it and shows the volume label. With no disc, a live line shows what the drive reports ("no disc", "tray open", "loading the disc (0:24)"), checked every 3 seconds, and the app carries on by itself once the disc has loaded.
3. **Look the disc up on TheDiscDB.** The app finds where the system mounted the disc, reads its fingerprint (an MD5 of its video files' sizes; nothing is read from inside them) and asks TheDiscDB for that exact disc. If it's there, the app shows the film, the release and how many extras it names, and Enter uses its names (D goes to dvdcompare instead). Once the scan finishes, each title is paired with the entry by its playlist, size and length, never by title number, since this scan skips titles under 10 seconds that the entry may list. If the entry doesn't line up with the scan (its film isn't found), the app says so and goes to dvdcompare. If the disc isn't in TheDiscDB, can't be fingerprinted, or TheDiscDB can't be reached, it goes straight to dvdcompare.
4. **Otherwise, find the film on dvdcompare** while the disc is read in the background. The search is pre-filled from the label (`THE_NORTHMAN` becomes "The Northman"), so Enter is often enough. If the film isn't there, or dvdcompare is down, you can carry on and name the titles yourself. Esc on the list of matches (or "Search again" at its top) goes back to the search.
5. **Pick the edition.** Every edition on the page is matched against the disc's title lengths, and the best matches are listed first with "8 of 16 extras found on this disc". Esc goes back to pick a different film.
6. **Review the checklist.** The film and found extras are ticked. Start-up trailers, play-alls, same-length copies of the film, and unidentified titles are unticked and labelled; short unidentified titles (menus, logos) are hidden. From the menu you can tick and untick titles, rename one, move it to another Jellyfin folder, mark it as the film or another cut, or change where it's saved. Titles already in the folder, the film included, are unticked and marked "already saved", with a line saying so above the checklist; ticking the film again asks whether to keep both or replace it. A line under the checklist says which languages are kept and roughly what leaving the others out saves, and "Audio and subtitle languages…" changes them for this disc.
7. **Confirm.** A tree of exactly what will be saved, and the total size.
8. **Rip.** One progress bar per title. Each file is checked (its length matches the scan) and then moved to its final name; a file whose length doesn't match is saved as `other/Unidentified title N` for you to check instead of being misnamed. Ctrl+C stops after abandoning the current title.
9. **Summary**: what was saved, and where. MakeMKV's output for the scan and every rip is kept in the app's cache folder (`makemkv-logs`) for troubleshooting.

### The checklist (from a test run with a stand-in for MakeMKV)

```
What's on the disc
Saving to /Volumes/media/movies/The Northman (2022)
Found 8 of the 16 extras dvdcompare lists for DISC ONE (Blu-ray 4K).
╭───┬─────┬─────────┬───────────────────────────────────┬──────────────────────────────────────╮
│ # │ Rip │  Length │ What it is                        │ Saved as                             │
├───┼─────┼─────────┼───────────────────────────────────┼──────────────────────────────────────┤
│ 0 │  ✓  │ 2:16:53 │ The film                          │ The Northman (2022).mkv              │
│ 1 │  ·  │   12:28 │ Play all: Deleted and Extended Sc │ deleted scenes/Deleted and Extended… │
│ 2 │  ✓  │    0:48 │ Fjlnir and Hallgrmr at the Sla… ⚠ │ deleted scenes/Fjlnir and Hallgrmr…  │
│ 4 │  ✓  │   11:17 │ An Ageless Epic                   │ featurettes/An Ageless Epic.mkv      │
╰───┴─────┴─────────┴───────────────────────────────────┴──────────────────────────────────────╯
  #1: Plays the 9 items listed under it, which were also found on their own.
⚠ dvdcompare lost some letters in these names (accents, curly apostrophes). Use Rename to fix them.
What next?
> Rip the 8 ticked titles (41.1 GB)
  Choose which titles to rip…
  Rename a title, change its folder, or mark the film…
  Show 1 short unidentified title
  Change where it's saved…
  Quit without ripping
```

The checklist uses menus rather than single-key shortcuts (`f`, `e`): they're easier to discover, and Spectre.Console's prompts handle them well.

---

## Tech: a .NET console app (no GUI for now)

**Why .NET/C#:** your existing dvdcompare client and HTML parser, title cleanup, and duration matching are the hardest-won parts, and they port over directly. Your release workflow already builds for macOS, Windows, and Linux.

**Why a console app works here:**

- **Spectre.Console** (a .NET library) covers the whole workflow and stays readable for a non-technical user: colour tables, checkbox lists (`MultiSelectionPrompt`), text prompts for editing names, and progress bars.
- The one GUI-style moment, choosing a folder, opens the operating system's own folder picker from the console app (see [Choosing the destination](#choosing-the-destination)).
- Editing names is the clunkiest part of a terminal UI, so it takes one keypress per row (`e`), and only for the rows you want to change.

All logic lives in a UI-free core library, so a GUI stays possible later without a rewrite, if you ever want one.

### Solution layout

```
Discern.slnx
├─ src/
│  ├─ Extras.Core/                 # no UI; all logic, fully unit-tested
│  │  ├─ MakeMkv/
│  │  │  ├─ MakeMkvLocator         # find makemkvcon per OS, plus override (MakeMkvPath)
│  │  │  ├─ RobotLineParser        # quote-aware MSG/DRV/TCOUNT/CINFO/TINFO/SINFO/PRG*
│  │  │  ├─ MakeMkvClient          # info disc:9999 (drives), info disc:N (scan), mkv (rip one title)
│  │  │  └─ DiscLabel              # volume label → search text
│  │  ├─ TheDiscDb/
│  │  │  ├─ DiscMount              # device → mounted folder (mount table, drive letter, label)
│  │  │  ├─ DiscFingerprint        # TheDiscDB's content hash: MD5 of the video files' sizes
│  │  │  └─ TheDiscDbClient        # GraphQL lookup by hash; answers for known discs cached
│  │  ├─ DvdCompare/
│  │  │  ├─ DvdCompareClient       # ported; one shared HttpClient, local page cache
│  │  │  └─ DvdCompareParser       # ported; keeps "sub-item" nesting for grouped scenes
│  │  ├─ Matching/
│  │  │  ├─ TheDiscDbMatcher       # pairs scan titles with the entry by playlist, size, length
│  │  │  └─ TitleMatcher           # dvdcompare: one-to-one by length; also ranks editions
│  │  ├─ Planning/
│  │  │  └─ RipPlan                # the checklist: ticks, names, roles, paths
│  │  ├─ Output/
│  │  │  ├─ FileNamer              # ported CleanupExtrasTitle, safe file names
│  │  │  ├─ JellyfinLayout         # keyword → extras folder
│  │  │  ├─ MovieLayout            # film, cut and extra paths inside one movie folder
│  │  │  └─ LibraryWriter          # the only code that changes the library: staging, no-replace moves
│  │  ├─ Ripping/RipSession        # per title: staging → rip → verify length → place
│  │  └─ Diagnostics/RunLog        # makemkvcon output saved to the cache folder
│  └─ Extras.Cli/                  # Spectre.Console front end
│     └─ FolderPicker              # Finder / File Explorer / zenity, typed-path fallback
└─ tests/
   └─ Extras.Core.Tests/
      └─ Fixtures/                 # a real E.T. 4K scan and TheDiscDB's answer for it
```

Recorded `makemkvcon` output from real discs serves as test fixtures. Almost everything can then be tested without a drive, and matching bugs found on one disc become permanent regression tests.

### Code to port from `../DVDExtrasRenamer`

| From | To | Changes |
|---|---|---|
| `Models/DvdDotComClient.cs` | `DvdCompareClient` | Reuse one `HttpClient` (the search currently creates a new one per call). Add a small on-disk cache of fetched pages. Use a generic User-Agent. |
| `Models/DvdDotComParser.cs` | `DvdCompareParser` | **Remove the debug dump that writes `dvdcompare_debug.html` to your Desktop on every lookup.** Keep indentation and "sub-item" structure instead of stripping leading dashes, so grouped scenes can be summed. Remove the duplicated parse functions. |
| `CleanupExtrasTitle` | `FileNamer` | As is, plus collision suffixes such as ` (2)`. |
| `FileHandler` matching | `TitleMatcher` | Replace per-file matching with global assignment (below). Keep the TagLib duration read as a **post-rip check**. |

---

## Matching improvements (now that we match before ripping)

1. **One-to-one assignment.** Today each file is matched on its own, so two files can claim the same extra. Instead, solve titles × extras as one assignment that minimises total time difference (greedy by smallest difference is fine at this size). Flag real ties as "pick one".
2. **Tolerance.** `makemkvcon` reports whole seconds, and dvdcompare lists `mm:ss`. Start at ±2 s and tune it with data from Phase 0.
3. **Automatic release pick.** Score each release on the page by how many titles it matches, and choose the best. This replaces the manual release dropdown and catches wrong-region editions.
4. **PAL speed-up.** If the disc is 25 fps and nothing matches well, retry with durations scaled by 25/23.976 ≈ 1.043, since PAL releases of film content run about 4% shorter.
5. **"Play all" detection.** A title whose length roughly equals the sum of two or more other titles, or that has many chapters made of other titles' segments, is labelled play-all and unticked.
6. **Grouped scenes.** A title whose length roughly equals the sum of a run of nested dvdcompare sub-items (deleted scenes, for example) takes the group's name.
7. **Junk.** Unmatched titles under about 15 s are labelled "probably logo or menu" and unticked.
8. **Main feature.** If dvdcompare lists the film's running time ("* Extended Cut (2:28:10)"), match the title by it. Otherwise the longest title over 60 minutes is the film. If several long titles are different cuts, each is named as a Jellyfin version (see below), using dvdcompare's cut names when it lists them, or asking you when it doesn't. A second identical copy (e.g. a full-frame version) is unticked.

---

## Choosing the destination

A console app can open the native folder picker. It asks the operating system for the same dialog a GUI app would show, waits for your choice, and gets the path back.

| OS | How | Notes |
|---|---|---|
| macOS | `osascript -e 'POSIX path of (choose folder with prompt "Where should the extras go?")'` | The standard Finder folder dialog, with mounted network shares in the sidebar. Cancelling returns error -128, which the app treats as "go back". |
| Windows | The modern File Explorer folder dialog (`IFileOpenDialog` in pick-folders mode), called through COM interop | About 60 lines of C# with no WinForms dependency. Runs on its own STA thread. The built-in PowerShell's `FolderBrowserDialog` would show the old tree-view dialog instead, so it isn't used. |
| Linux | `zenity --file-selection --directory`, or `kdialog --getexistingdirectory` on KDE | Used if installed. |
| Any (fallback) | Type or paste a path, or drag a folder onto the terminal window | macOS Terminal, iTerm, and Windows Terminal all paste the path of a dragged folder. Used automatically over SSH or when no picker is available. |

**You'd rarely see the picker.** The first time, you pick your library folder (e.g. `/Volumes/media/Movies`) and the app remembers it. Every run starts by showing it, so switching (e.g. between Movies and TV Shows) needs no command-line options:

```
✓ Saving under /Volumes/media/Movies
✓ Keeping English and French audio and subtitles; other languages are left out
  Press Enter to continue, F to change library folder, or L to choose languages.
```

F lists the last five library folders used (marking any whose NAS share isn't connected), then "Browse for another folder…" and "Keep using …". The folder window opens one level up from the current library, so sibling folders are one click away. The same switch is offered at the end, beside the film folder's name, in case you only notice there. Picking a folder named like a TV library (tv, shows, series) warns that discs are still laid out as films.

For each disc it proposes `<library>/<Film (Year)>/`, using the film you picked on dvdcompare:

```
 Save to  /Volumes/media/Movies/Example Film (2022)/
          Use this folder · Change the film folder's name · Use a different library folder… · Browse for any folder…
```

## Output naming: Jellyfin's layout

Every disc is saved in the layout Jellyfin expects, including the film itself. The rules below come from Jellyfin's own source code (`Emby.Naming/Common/NamingOptions.cs` and `Emby.Naming/Video/VideoListResolver.cs`), not from memory.

```
Movies/                                         ← your library folder, picked once
  The Northman (2022)/                          ← one folder per film: "Title (Year)"
    The Northman (2022).mkv                     ← the film, named exactly like its folder
    deleted scenes/Hel's Gate Open.mkv          ← extras, one subfolder per kind
    featurettes/An Ageless Epic.mkv
    trailers/Theatrical Trailer.mkv
```

- **The film** is named exactly like its folder. If the folder is renamed, the film's file follows.
- **Several cuts on one disc** (e.g. theatrical and extended) are named `<folder> - <cut>.mkv`, e.g. `The Northman (2022) - Extended Cut.mkv`, and the plain cut keeps the plain name. Jellyfin groups files named `<folder> - anything` into one film with a version picker. Any other name beside the film, even `The Northman (2022) (2).mkv`, would show up as a separate movie, so a second unnamed cut becomes `<folder> - Version 2`. This only applies to cuts on the same disc. A 4K + Blu-ray combo pack lists "* The Film (2160p)" and "* The Film (1080p)", but that's one film per disc, so it's named plainly.
- **The film is already in the folder** (e.g. you ripped the 4K disc of a combo pack, and now the Blu-ray): the app asks whether to skip the film (the default), replace it, or keep both as Jellyfin versions labelled by resolution, e.g. `Apollo 13 (1995) - 1080p.mkv`. It never falls back to `(2)`.
- **Extras** go in subfolders whose names Jellyfin recognises exactly: `behind the scenes`, `deleted scenes`, `featurettes`, `interviews`, `scenes`, `shorts`, `trailers`, `clips`, `other`. Extras never go beside the film, where Jellyfin would take them for versions of it.
- **Which folder** is suggested from keywords, checked in this order:

  | Folder | Keywords |
  |---|---|
  | deleted scenes | deleted, extended scene, alternate ending/opening/scene, unused footage |
  | trailers | trailer, teaser, TV spot, radio spot |
  | interviews | interview, in conversation, conversation with, Q&A, press conference |
  | behind the scenes | behind the scenes, making of, a title starting with "Making", on (the) set, production/video diary, B-roll, gag reel, bloopers, outtakes |
  | shorts | short film, animated short |
  | clips | clip |
  | featurettes | anything else (the most common kind of disc extra) |
  | other | start-up trailers, which advertise other films |

  The extra's own title is checked first, then the heading it's nested under (so each deleted scene follows "Deleted and Extended Scenes"), then its section heading. You can move any row to a different folder in the checklist.

**Rip loop for each ticked title** (all file changes go through `LibraryWriter`):

1. Run `mkv disc:N <index> <title folder>/` with the same `--minlength` as the scan. The title folder is new and empty: `.ripping/<this run>/title-<index>/`, where the run folder is unique to this run, and a retry gets another new folder. So a file left by an earlier or crashed run is never picked up.
2. Expect exactly one `.mkv` there. None, or more than one, stops that title without renaming anything.
3. Read its duration with TagLib and check it's within tolerance of the scan. This catches any index mix-up before anything gets a wrong name. TagLib reads only a small part of the file, so this is cheap over the network.
4. Rename it to its final path, never replacing anything:
   - **An extra** goes to `<kind folder>/<name>.mkv`. If that name is taken (in any capitalisation the NAS treats as the same), it becomes `<name> (2).mkv`, and so on.
   - **The film** goes to `<folder>.mkv` only if that name is free. If it's taken, the rip waits in staging and the app asks: skip it (the default), keep both (the new one becomes `<folder> - <label>.mkv`, a Jellyfin version), or replace. Replace moves the old film aside, puts the new one in place, and only then deletes the old one. If the new one can't be placed, the old one is put back; if even that fails, it's left in `.ripping/<this run>/replaced/` and the app says where.
5. If you cancel, kill the process; the partial file stays in this run's staging. When the session ends, delete the files left in this run's title folders, then each folder if it's empty. Other runs' folders, placed files, and anything in `replaced/` are never touched, and no folder is ever deleted with things still inside it.

A test reads the app's source and fails if any code other than `LibraryWriter` moves, deletes, copies or writes files (the settings file, the dvdcompare and TheDiscDB caches, and the MakeMKV logs are listed exceptions). Another fails if `LibraryWriter` ever allows overwriting or deletes folders recursively. The one gap: on a network share, checking a name and renaming may be two separate steps, so another program would have to create that exact name in between.

### Writing straight to the NAS

Nothing large is ever written to the computer's own drive:

- MakeMKV writes each file **once, directly to the NAS**. `makemkvcon` accepts any folder the OS can write to, including a mounted SMB share (`/Volumes/...` on macOS) or a mapped drive on Windows.
- The staging folder is a hidden `.ripping` folder **inside the destination**, on the same share. Moving a file out of it to its final name, or into a Jellyfin subfolder, is a rename the NAS does itself. It's instant, and no data crosses the network again.
- Staging still pays for itself. A half-written file never appears in your library under its final name, and a failed rip leaves only a hidden folder, which the app cleans up.
- The whole-disc-copy fallback from the gotchas table would break this rule, so it stays opt-in and off by default.

---

## Phases

### Phase 0: spike with real discs

Goal: retire the remaining unknowns before writing real code. You insert discs and the scan output gets recorded.

- [ ] Insert 3–5 varied DVDs (ideally one with a "play all" option, one with deleted scenes grouped into a single title, and one PAL disc if you have any).
- [ ] For each disc, save the output of `info` with `--minlength=0` as a fixture, and time the scan.
- [x] Rip titles with `mkv`, confirming the index matches and the duration is right: done with whole 4K discs (E.T. on macOS, The Shining on Windows, 2026-12-15), each file checked against the scanned length before it was named.
- [ ] Note the completion message codes (expected to be around `5036`/`5037`; confirm them) and how progress lines arrive through a pipe.
- [ ] Measure the time differences between dvdcompare and `makemkvcon` for these discs, to set the tolerance.
- [ ] Save each matching dvdcompare page as a fixture.
- [x] Rip straight to the NAS: done from macOS (E.T.) and Windows (The Shining) on 2026-12-15. On Windows, whichever of a mapped drive letter or a `\\nas\share` path wasn't used is still untried. The move out of `.ripping/` is confirmed to be a rename on the NAS from macOS (see Phase 1); on Windows the files were placed, but whether it was a rename or a copy wasn't measured.
- [ ] Open the Finder folder picker from Terminal with `osascript` and check that it appears in front.

**Done when:** we have real fixtures, numbers for scan time and tolerance, and no surprises in the index → file mapping.

### Phase 1: core + CLI, minimum viable version

- [x] `RobotLineParser` and `MakeMkvClient` (drives, scan, rip, progress, MakeMKV's messages explained), tested with a recording of this Mac's drive list and synthetic scans. Real 4K scans work (E.T., The Shining); DVD scans are still to record (Phase 0).
- [x] Port the dvdcompare client and parser (with the cleanups above), with tests on made-up pages shaped like dvdcompare's HTML. Checked against the live site on 2026-12-14.
- [x] `TitleMatcher`: one-to-one assignment within 2 seconds, the best-matching disc heading, play-alls (nested extras and segment maps), the film and its timed cuts, same-length duplicates of the film. Editions are ranked by how many of their extras are found.
- [x] Jellyfin layout: film and cut naming, extras folders, keyword suggestions (`JellyfinLayout`, `MovieLayout`), shown as a preview tree before ripping. dvdcompare's "*" lines are read as the film and its cuts, not as extras.
- [x] Checklist (`RipPlan` plus menus): tick and untick, rename, move to another Jellyfin folder, mark as the film or another cut, change the destination. Already-saved titles, the film included, are unticked and labelled; ticking an already-saved film asks keep both or replace.
- [x] Updates (2026-12-15): at most once a day Discern asks GitHub's API for the latest release (3-second limit, quiet offline, never from source, off with `"CheckForUpdates": false`) and says at the start when it's newer; U there, or `discern --update`, downloads the build for this computer, checks it against `SHA256SUMS.txt`, runs it with `--version`, then swaps it in (a rename on Mac and Linux; on Windows the running exe is renamed to `discern.old.exe` first and deleted on the next start). Copies from Homebrew, winget or Scoop show their own update command. Tried on this Mac with real 0.1.1 and 0.2.0 builds, through `--update` and through U in a terminal; `tests.yml` does the same on Mac, Linux and Windows.
- [x] Keep the computer awake while ripping (2026-12-15): `caffeinate -w` on macOS, `SetThreadExecutionState` on Windows, `systemd-inhibit` on Linux. Tested on the Mac; the Windows call runs in the tests on GitHub's Windows runner.
- [x] Audio and subtitle languages (2026-12-15): preferred languages chosen at startup and remembered, changeable per disc. Passed to makemkvcon as a profile (`--profile=`) whose selection rule keeps those languages, MakeMKV's defaults otherwise; a title whose audio is all in other languages keeps its audio. Checked on the E.T. 4K disc: English and French kept, Spanish left out, and "fre" matches the disc's "fra".
- [x] `LibraryWriter`: per-run staging, no-replace moves, confirmed film replace that restores on failure, cleanup limited to its own files, and a source test that keeps it the only way into the library. Tested on the Mac's own drive and on the TrueNAS SMB share (2026-12-14): all 23 writer tests passed there, the share treats names differing only in capitals as the same, and moving a file out of `.ripping/` kept the same file (same inode and creation time, about 0.1 s), so it's a rename on the NAS, not a copy. To repeat it on another share, set `EXTRAS_TEST_FOLDER` to an empty folder there and run the `LibraryWriterTests`.
- [x] `RipSession`: rip into `LibraryWriter`'s title folders, check the length with TagLib (a mismatch is saved as `other/Unidentified title N`), place, Ctrl+C to stop. Run end to end with a stand-in makemkvcon that writes real MKVs, and with real discs (2026-12-15): E.T.'s 4K disc on this Mac and The Shining's 4K disc on Windows, the film and extras ripped straight to the NAS.
- [x] Folder picker (Finder, File Explorer, zenity/kdialog, typed-path fallback) and a remembered library folder. The Windows and Linux pickers compile but haven't been run on those systems yet.
- [x] Switch library folder without options: Enter or F at startup, the last five remembered, and a switch at the destination step.
- [x] TheDiscDB first (2026-12-14): fingerprint the mounted disc, look it up, pair its titles with the scan by playlist, size and length, and name the film, cuts and extras from the entry, with deleted scenes and trailers in their folders. Falls back to dvdcompare when the disc isn't known, can't be fingerprinted, or doesn't line up. Checked end to end against the real E.T. 2022 4K disc: TheDiscDB found it by its fingerprint, and all 18 extras it names were paired with MakeMKV's titles. The Shining's 4K disc was also found and ripped this way, on Windows (2026-12-15). The DVD fingerprint follows TheDiscDB's and ShelfRip's definition but hasn't been checked against a real DVD yet.
- [x] Pointing to TheDiscDB (2026-12-15): after ripping a disc TheDiscDB doesn't have, Discern asks once whether to open thediscdb.com/contribute, where the site reads the disc and walks the user through adding it (Don't ask again turns it off). Nothing is sent. A fuller version is set aside: see [docs/thediscdb-contributions.md](docs/thediscdb-contributions.md).
- [x] Spectre.Console flow: library → drive → TheDiscDB, or search (while the disc is read) → edition → checklist → confirm → rip → summary. MakeMKV's output is saved to `makemkv-logs` in the cache folder.
- [x] Clear messages for: no disc (with the drive's live state), MakeMKV not found, expired beta, read errors, and MakeMKV already running (the MakeMKV app, or a rip left running by a force-quit), shown as a warning at the disc step.
- [x] Closing the app at any point (Ctrl+C, closing the terminal window, logging out, a crash) stops every makemkvcon it started and deletes this run's unfinished files. A force-quit or power cut can't be handled in the moment, so the next rip of that film offers to delete what it left (files untouched for 2 minutes only). makemkvcon gets its own input, not the terminal, so it can't take keys typed at the app's prompts. Tested with a slow stand-in for MakeMKV: stopping four ways during the disc read and mid-rip leaves nothing running and nothing behind, except the force-quit case before the next run.

**Done when:** you insert a DVD and, without opening the MakeMKV GUI, end up with the film and only the extras you chose, correctly named and laid out for Jellyfin, on the NAS, with nothing large written to the computer's drive. Met with 4K discs on macOS and Windows (2026-12-15); a DVD hasn't been tried yet.

### Phase 2: polish

- [ ] PAL fallback and grouped-scene detection (extras authored as chapters of one title). Editions are already ranked by match, and play-alls detected.
- [ ] More settings (minlength, tolerance). The library folder and `MakeMkvPath` are already in settings.json.
- [ ] Before ripping, check that the destination is reachable (NAS mounted) and has enough free space. Retry and skip for titles that fail.
- [x] Packaging: on a version tag, `.github/workflows/release.yml` runs the tests on Mac, Windows and Linux (`tests.yml`, which also runs on every push to main), builds one self-contained executable each for Mac (Apple silicon, Intel), Windows and Linux, checks it starts and reports the tag's version and that the Mac builds are signed, installs each build with its install script through the one-line command (`curl … | sh` on Mac and Linux, `irm … | iex` in Windows PowerShell 5.1 and PowerShell 7), checks `discern` then runs in a new shell and that a second install doesn't add it to PATH twice, and drafts a GitHub release with the builds, the install scripts, install steps and SHA-256 checksums. The installers put Discern in the user's own folder (`~/.local/bin`, `%LOCALAPPDATA%\Programs\Discern`) and add it to PATH, with no administrator password. The build steps and the Mac installer were run on this Mac (2026-12-14). The workflow has since built and published 0.1.0 and 0.2.0 (2026-12-15), `check-release.yml` installed each from GitHub, and the Windows one-line install was used for real to rip The Shining. Homebrew and winget are in [ROADMAP.md](ROADMAP.md).
- [ ] A `.command` launcher on macOS so double-clicking opens Discern in Terminal.

### Later

Ideas past Phase 2, including laying files out for Plex, Emby or Kodi instead of Jellyfin, are in
[ROADMAP.md](ROADMAP.md). Blu-ray already works, since the same MakeMKV commands handle both.

---

## Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| Per-title rescans make multi-extra rips slow | Medium | Measure in Phase 0. The disc-copy fallback costs a full extra write of the disc, so it stays opt-in. |
| The app is closed mid-rip | Medium | Every makemkvcon it started is stopped and the unfinished file deleted, whether by Ctrl+C, closing the window, logging out or a crash. After a force-quit or power cut, the next rip of that film offers to delete the partial file. |
| NAS drops off mid-rip | Low | MakeMKV reports a write error. The partial file stays in this run's staging and is deleted at the end; finished files are kept, and the app offers to retry that title. |
| A file in the library gets overwritten | Very low | Only `LibraryWriter` can change the library, enforced by a test; every move refuses an existing name; the film is only replaced when you choose to. |
| dvdcompare HTML changes break the parser | Medium (it already happened once) | Saved-page fixtures. The parser fails loudly, and you can still name titles by hand in the checklist. |
| TheDiscDB's entry for a disc is wrong or incomplete | Low–medium (it's community-made) | Every name shows in the checklist before anything is ripped, and can be changed there. An entry that doesn't line up with the scan isn't used, and D at the lookup goes to dvdcompare instead. |
| TheDiscDB changes or closes its GraphQL endpoint | Low–medium | The lookup is a first stop only: any failure falls back to dvdcompare with a plain-words warning. |
| Copy-protected DVDs with dozens of decoy titles of similar length | Low–medium | MakeMKV filters most of them. Segment maps and the one-to-one assignment cut false matches; ambiguous rows get flagged rather than guessed. |
| Extras authored as chapters inside one title | Medium | Grouped-scene matching names the whole title. Splitting by chapter is out of scope at first. |
| MakeMKV changes its robot output | Low | The vendor commits to stable IDs, and the parser ignores unknown lines. |

---

## Open decisions

Decided (2026-12-14):

- Console app only, no GUI for now.
- Rip straight to the NAS, with no large temporary files on the computer's drive.
- A new solution in this folder, with code ported from `../DVDExtrasRenamer`.
- Name the film too, and lay everything out the way Jellyfin expects. The film is ticked by default, and you can untick it.

Nothing is open right now.

---

## References

- MakeMKV CLI usage and robot mode: https://www.makemkv.com/developers/usage.txt
- Attribute IDs (`apdefs.h`, from MakeMKV's open-source package): mirrored at https://github.com/earlye/makemkv-oss/blob/master/makemkvgui/inc/lgpl/apdefs.h
- Field notes on robot mode (exit codes, drive states, progress scale), verified on 1.18.3: https://github.com/jstormes/media-backup4/tree/main/docs/makemkv
- Engram, a similar tool using `makemkvcon` and TheDiscDB, including the minlength index-shift lesson: https://github.com/Jsakkos/engram
- TheDiscDB data (MIT): https://github.com/thediscdb/data
- Jellyfin's naming rules: extras folders in https://github.com/jellyfin/jellyfin/blob/master/Emby.Naming/Common/NamingOptions.cs and version grouping in https://github.com/jellyfin/jellyfin/blob/master/Emby.Naming/Video/VideoListResolver.cs
