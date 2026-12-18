# How Discern works

The design: how Discern drives MakeMKV, how it names titles and where it saves them, and what has
been tried on real hardware. For what Discern does and how to use it, see the
[README](README.md); for what comes next, see [ROADMAP.md](ROADMAP.md). Each feature that needed
research has its own page in [docs/](docs/).

## The idea

MakeMKV ships a command-line tool, `makemkvcon`, with a documented machine-readable "robot" mode.
One command scans a disc and lists every title with its length, chapter count, size and the file
name MakeMKV will give it. Another rips one chosen title. That's all Discern needs:

1. Scan the disc with `makemkvcon` (no ripping).
2. Name each title: from [TheDiscDB](https://thediscdb.com), which knows every title of the discs
   in it, or by matching title lengths against the extras listed on dvdcompare.net.
3. Show a checklist of **named** titles, so only the wanted ones are ticked.
4. Rip only those, one title at a time, and save each file under its name.

Because each rip produces exactly one known file for one known title, naming is never a guess
after the fact. Other tools drive `makemkvcon` the same way: Automatic Ripping Machine,
jlesage/docker-makemkv and Engram.

Principles that shaped the rest:

- **A console app, with all logic in a UI-free library** (`Extras.Core`), so a GUI stays possible
  without a rewrite.
- **Rip straight into the library,** wherever it is: a local folder, an external drive or a NAS.
  Nothing large is written anywhere else first, so a NAS gets each file over the network once.
- **Nothing in the library is overwritten** unless the user chooses to replace it, and only one
  class, `LibraryWriter`, can change files there.
- **Every name is shown before anything is ripped,** and can be changed.
- **The film is named too,** and everything is laid out the way the user's media server expects.

Discern is written in C# because it grew out of
[DVDExtrasRenamer](https://github.com/TannerLivingston/DvdExtrasRenamer), which renamed files
after ripping. Its dvdcompare client and parser, title cleanup and length matching were ported,
with fixes: one shared `HttpClient`, a page cache, a generic User-Agent, no debug file written on
every lookup, and dvdcompare's nesting of sub-items kept so grouped scenes can be summed.

---

## Driving MakeMKV

### The three commands

```bash
MKV=/Applications/MakeMKV.app/Contents/MacOS/makemkvcon

# 1. Which drives exist, and is a disc inserted?  (DRV lines; state 2 = disc inserted)
"$MKV" -r --cache=1 info disc:9999

# 2. Scan the disc: every title, with lengths etc. (no ripping)
"$MKV" -r --progress=-same --minlength=10 info disc:0

# 3. Rip ONE title (by its index from step 2) into a folder
"$MKV" -r --progress=-same --minlength=10 mkv disc:0 7 /path/to/staging/7/
```

Sources can also be `file:/path/to/VIDEO_TS-parent`, `iso:/path/file.iso` or `dev:/dev/...`,
which makes testing against saved disc backups easy.

### What's read from the scan

Each line is `PREFIX:fields`, with strings quoted. Title lines look like
`TINFO:<title>,<attr>,<code>,"<value>"`. The attribute numbers come from MakeMKV's open-source
`apdefs.h`, and MakeMKV's documentation says they "will not change in future versions".

| Attr | Name | Use |
|---|---|---|
| 8 | ChapterCount | Spot "play all" titles and grouped scenes |
| 9 | Duration (`h:mm:ss`) | **The matching key** |
| 11 | DiskSizeBytes | Display and the free-space check (10 is the human-readable form) |
| 16 | SourceFileName | Stable title identity (for TheDiscDB, and to detect index shifts) |
| 24 | OriginalTitleId | The DVD's own title number |
| 25 / 26 | SegmentsCount / SegmentsMap | Detect duplicate and "play all" titles |
| 27 | OutputFileName | The exact file `mkv` will create, e.g. `title_t07.mkv` |

Disc-level `CINFO:2` (name) and `CINFO:32` (volume label, e.g. `THE_NORTHMAN`) pre-fill the
dvdcompare search. Stream-level `SINFO` gives resolution and frame rate, used to detect PAL discs.
Progress arrives as `PRGV:current,total,max`, where `max` is 65536, not 100.

### makemkvcon's gotchas

| Gotcha | How Discern handles it |
|---|---|
| **Title numbering depends on `--minlength`.** MakeMKV skips titles shorter than the minimum and numbers the rest, so a different minimum shifts every index. | The scan and every rip pass the same explicit `--minlength` (`MinLengthSeconds`, default 10). The MakeMKV app's own setting is never relied on. |
| **The default minimum is 120 s**, which hides short extras such as trailers. | As above. |
| **`mkv` rips one title or `all`**, not a list, and each call rescans the disc. | Discern loops over the ticked titles and accepts the rescan. Copying the whole disc first with `backup` would write it an extra time, so it isn't done. |
| **The output file name can't be chosen per title.** There's only a global template, and changing it would change the MakeMKV app's behaviour too. | Each title is ripped into its own new staging folder **inside the destination**, and the single file that appears is renamed. The rename happens on the same drive, so nothing is copied. |
| **The exit code is 0 even on failure.** | Success is decided from `MSG` codes (`5010` = failed to open disc; `2003` = read error), the completion message, and the output file. |
| **Fields contain commas and colons.** | A quote-aware parser that splits the prefix on the first `:` only. |
| **The MakeMKV app open at the same time** can fight over the drive. | Discern warns at the disc step when MakeMKV is already running. |
| **Beta builds expire,** and an expired MakeMKV refuses to run. | MakeMKV's own message is shown, with a link to update. |
| **makemkvcon is in a different place on each OS.** | The usual places are tried (macOS: inside the `.app`; Windows: `C:\Program Files (x86)\MakeMKV\makemkvcon64.exe`; Linux: on PATH), and `MakeMkvPath` in settings overrides them. |

Discern runs the user's own MakeMKV and doesn't bundle or redistribute it. MakeMKV's DVD features
are free, and `makemkvcon` uses the same installation and key as the app.

---

## The flow

1. **The library.** Shown at the start: Enter continues, F switches folder (or says whether it
   holds films or TV shows), S changes the media server (asked once, on the first run), L chooses
   the languages whose audio and subtitles are kept, and R names files already ripped with the
   MakeMKV app instead of a disc ([docs/existing-rips.md](docs/existing-rips.md)).
2. **Insert the disc.** Discern finds the drive with a disc in it and shows the volume label. With
   no disc, a live line shows what the drive reports ("no disc", "tray open", "loading the disc
   (0:24)"), checked every 3 seconds, and Discern carries on by itself once the disc has loaded.
3. **Look the disc up on TheDiscDB.** Discern finds where the system mounted the disc, reads its
   fingerprint (an MD5 of its video files' sizes; nothing inside them is read) and asks TheDiscDB
   for that exact disc. If it's there, Discern shows the film, the release and how many extras it
   names; Enter uses its names, D goes to dvdcompare instead. If the disc isn't in TheDiscDB,
   can't be fingerprinted, or TheDiscDB can't be reached, Discern goes straight to dvdcompare.
4. **Otherwise, find the film on dvdcompare** while the disc is read in the background. The
   search is pre-filled from the label (`THE_NORTHMAN` becomes "The Northman"), so Enter is often
   enough. If the film isn't there, or dvdcompare is down, the titles can be named by hand.
5. **Pick the edition.** Every edition on the page is matched against the disc's title lengths,
   and the best are listed first with "8 of 16 extras found on this disc".
6. **Review the checklist.** The film and found extras are ticked. Start-up trailers, play-alls,
   same-length copies of the film, and unidentified titles are unticked and labelled; unidentified
   titles under 2 minutes (menus, logos) are hidden, with a menu item to show them. From the menu,
   titles can be ticked, renamed, moved to another extras folder or marked as the film or another
   cut, and the destination can be changed. Titles already in the folder are unticked and marked
   "already saved". A line under the checklist says which languages are kept and roughly how much
   space leaving the others out saves.
7. **Confirm.** A tree of exactly what will be saved, and the total size. Discern then checks the
   destination is reachable and has room.
8. **Rip.** One progress bar per title. Each file's length is checked against the scan before
   it's given its name; a file that doesn't match is saved as `other/Unidentified title N` rather
   than misnamed.
9. **Summary:** what was saved, and where. After a disc TheDiscDB didn't have, Discern offers to
   open thediscdb.com/contribute so the user can add it
   ([docs/thediscdb-contributions.md](docs/thediscdb-contributions.md)).

A TV disc follows the same steps, with episodes named from TheDiscDB or TVmaze
([docs/media-servers.md](docs/media-servers.md#tv-shows)).

### The checklist at 80 columns

From a rendering test. In a window too narrow for two text columns, where a title is saved goes
on a second line, and unticked rows are muted. [docs/console-ui.md](docs/console-ui.md) sets out
how screens look.

```
── What's on the disc ─────────────────────────────────────────── step 4 of 5 ──
Saving to /Volumes/NAS/Movies/The Northman (2022)
Found 8 of the 16 extras dvdcompare lists for DISC ONE (Blu-ray 4K).
╭───┬─────┬─────────┬──────────────────────────────────────────────────────────╮
│ # │ Rip │  Length │ What it is → saved as                                    │
├───┼─────┼─────────┼──────────────────────────────────────────────────────────┤
│ 0 │  ✓  │ 2:16:53 │ The film                                                 │
│   │     │         │ → The Northman (2022).mkv                                │
│ 1 │  ·  │   12:28 │ Play all: Deleted and Extended Scenes                    │
│   │     │         │ → deleted scenes/Deleted and Extended Scenes.mkv         │
│ 4 │  ✓  │   11:17 │ An Ageless Epic                                          │
│   │     │         │ → featurettes/An Ageless Epic.mkv                        │
╰───┴─────┴─────────┴──────────────────────────────────────────────────────────╯
  #1 Plays the 9 items listed under it, which were also found on their own.
What next?
> Rip the 8 ticked titles (41.1 GB)
  Choose which titles to rip…
  Rename a title, change its folder, or mark the film…
  Show 1 short unidentified title
  Change where it's saved…
  Quit without ripping
```

The checklist uses menus rather than single-key shortcuts: they're easier to discover, and
Spectre.Console's prompts handle them well.

---

## Naming the titles

### From TheDiscDB

Each scanned title is paired with the entry's titles by playlist, size and length, never by title
number, since the scan skips titles under the minimum length that the entry may list. If the
entry doesn't line up with the scan (its film isn't found), Discern says so and goes to
dvdcompare. TheDiscDB's types (MainMovie, DeletedScene, Trailer, …) decide each extra's folder.

### From dvdcompare

1. **One-to-one assignment.** Titles and listed extras are paired as a whole, smallest
   difference first, so two titles never claim the same extra.
2. **Tolerance.** `makemkvcon` reports whole seconds and dvdcompare lists `mm:ss`, so a match may
   be 2 seconds out (`MatchToleranceSeconds`, 1 to 10).
3. **Editions are ranked** by how many of their extras are found on the disc, which also catches
   wrong-region editions.
4. **PAL discs.** A disc is PAL when most of its running time is 25 or 50 fps video, or 576 lines
   tall when MakeMKV gives no frame rate. Each edition is then matched with the listed times and
   with them × 23.976/25 (PAL plays about 4% faster), and whichever finds more extras is used. The
   checklist says when PAL times were used.
5. **Play-alls.** A title matching a listed heading whose nested items were also found, or as long
   as a run of such items, or made of other titles' segments, is labelled play-all and unticked.
6. **Grouped scenes.** A title as long as a run of the items nested under one heading, none of them
   found on their own, takes the heading's name and folder ("Holds the 6 deleted scenes listed
   under it, as one file"). The allowed difference grows with each item in the run. Splitting a
   title by chapter is out of scope.
7. **The film.** If dvdcompare lists the film's running time ("* Extended Cut (2:28:10)"), the
   title is matched by it; otherwise the longest title over 60 minutes is the film. Several long
   titles that are different cuts each become a version of the film, using dvdcompare's cut names
   when it has them. A second identical copy is unticked.

---

## Where files go

### The library folder

Discern asks for the library folder once, with the system's own folder window, and remembers it
(and the last five used). Every run starts by showing it, so switching between, say, Movies and TV
Shows needs no command-line options:

```
✓ Saving films under /Volumes/NAS/Movies
✓ Files are named and arranged for Jellyfin
✓ Keeping English and French audio and subtitles; other languages are left out

  Press Enter to rip a disc, R to name files you've already ripped with the MakeMKV app, or Q to quit.
  To change these, press F for the library folder, S for the media server or L for the languages.
```

F lists the remembered folders (marking any whose share isn't connected), "Browse for another
folder…" and a switch between films and TV shows. Whether a folder holds films or TV shows is
asked the first time it's used, with a guess from its name. For each disc, Discern proposes
`<library>/<Film (Year)>/`, and the folder's name or the library can be changed at the checklist.

| OS | Folder window | Notes |
|---|---|---|
| macOS | `osascript -e 'POSIX path of (choose folder …)'` | The standard Finder dialog, with mounted network shares in the sidebar. Cancelling returns error -128, read as "go back". |
| Windows | File Explorer's folder dialog (`IFileOpenDialog` in pick-folders mode), through COM | No WinForms dependency; runs on its own STA thread. PowerShell's `FolderBrowserDialog` would show the old tree-view dialog. |
| Linux | `zenity --file-selection --directory`, or `kdialog --getexistingdirectory` | Used if installed. |
| Any | Type or paste a path, or drag a folder onto the terminal window | Used over SSH or when no folder window is available. |

### Naming and layout

Jellyfin's layout is the default and is shown here. Emby, Plex and Kodi differ in their extras
folders and in how a second cut is labelled, and TV shows are saved by season; each server's
rules, with sources, are in [docs/media-servers.md](docs/media-servers.md).

```
Movies/                                         ← the library folder
  The Northman (2022)/                          ← one folder per film: "Title (Year)"
    The Northman (2022).mkv                     ← the film, named exactly like its folder
    deleted scenes/Hel's Gate Open.mkv          ← extras, one subfolder per kind
    featurettes/An Ageless Epic.mkv
    trailers/Theatrical Trailer.mkv
```

- **The film** is named exactly like its folder.
- **Several cuts on one disc** are named `<folder> - <cut>.mkv`, e.g.
  `The Northman (2022) - Extended Cut.mkv`. Jellyfin groups files named `<folder> - anything` into
  one film with a version picker; any other name beside the film, even `(2)`, would show as a
  separate film. A 4K and Blu-ray combo pack is one film per disc, so each is named plainly.
- **The film already in the folder** (the 4K disc of a combo pack ripped earlier, say): Discern
  asks whether to skip it (the default), replace it, or keep both as versions labelled by
  resolution, e.g. `Apollo 13 (1995) - 1080p.mkv`.
- **Extras** go in subfolders whose names the server recognises, never beside the film, where they
  would be taken for versions of it. The folder is suggested from keywords, checked in this order
  (`ExtraClassifier`), and can be changed in the checklist:

  | Kind | Keywords |
  |---|---|
  | deleted scenes | deleted, extended scene, alternate ending/opening/scene, unused footage |
  | trailers | trailer, teaser, TV spot, radio spot |
  | interviews | interview, in conversation, conversation with, Q&A, press conference |
  | behind the scenes | behind the scenes, making of, a title starting with "Making", on (the) set, production/video diary, B-roll, gag reel, bloopers, outtakes |
  | shorts | short film, animated short |
  | clips | clip |
  | featurettes | anything else (the most common kind of disc extra) |
  | other | start-up trailers, which advertise other films |

  The extra's own title is checked first, then the heading it's nested under (so each deleted
  scene follows "Deleted and Extended Scenes"), then its section heading.

### Ripping each title

All file changes go through `LibraryWriter`.

1. Run `mkv disc:N <index> <title folder>/` with the same `--minlength` as the scan. The title
   folder is new and empty: `.ripping/<this run>/title-<index>/`, and a retry gets another new
   folder, so a file left by an earlier or crashed run is never picked up.
2. Expect exactly one `.mkv` there. None, or more than one, stops that title without renaming
   anything.
3. Read its length with TagLib and check it against the scan. This catches an index mix-up before
   anything gets a wrong name. TagLib reads only a small part of the file, so it's cheap over the
   network.
4. Rename it to its final path, never replacing anything:
   - **An extra** goes to `<kind folder>/<name>.mkv`. If that name is taken (in any capitalisation
     the NAS treats as the same), it becomes `<name> (2).mkv`, and so on.
   - **The film** goes to `<folder>.mkv` only if that name is free. Otherwise the rip waits in
     staging and Discern asks: skip it, keep both, or replace. Replace moves the old film aside,
     puts the new one in place, and only then deletes the old one. If the new one can't be placed,
     the old one is put back; if even that fails, it's left in `.ripping/<this run>/replaced/` and
     Discern says where.
5. When the session ends, delete the files left in this run's title folders, then each folder if
   it's empty. Other runs' folders, placed files and anything in `replaced/` are never touched,
   and no folder is ever deleted with something still inside it.

`FileWriteRulesTests` reads the source and fails if any code other than `LibraryWriter` moves,
deletes, copies or writes files (the settings file, caches and MakeMKV logs are listed
exceptions), or if `LibraryWriter` ever allows overwriting or deletes folders recursively. The one
gap: on a network share, checking a name and renaming may be two separate steps, so another
program would have to create that exact name in between.

### Straight into the library

- MakeMKV writes each file **once, directly into the library folder**, local or on a NAS.
  `makemkvcon` accepts any folder the system can write to, including a mounted SMB share
  (`/Volumes/...` on macOS), a mapped drive or a `\\server\share` path on Windows.
- The staging folder is a hidden `.ripping` folder **inside the destination**, on the same share,
  so moving a file to its final name is a rename the NAS does itself: instant, and no data
  crosses the network again.
- A half-written file never appears in the library under its final name, and a failed rip leaves
  only a hidden folder, which Discern cleans up.

### Before and during the rip

- **Room and reachability.** After Start, `Destination.Check` looks for the film's folder or the
  library folder (read-only, giving up after 10 seconds) and compares its free space with the
  ticked titles' size: MakeMKV's estimate, less the languages saving, plus a 2% / 500 MB margin.
  Not enough offers Back or Rip anyway; free space that can't be read is reported without
  blocking. Free space comes from `DriveInfo` on macOS and Linux and `GetDiskFreeSpaceEx` on
  Windows, which also takes `\\server\share` paths.
- **Before each title** the same check runs again, pausing with Try again / Skip / Stop if the
  share has dropped or the title won't fit.
- **Failed titles** have their partial file deleted at once. At the end they're listed with
  MakeMKV's reason and can be tried again, each in a new staging folder.
- **Closing the app** at any point (Ctrl+C, Q at the start screen, closing the window, logging
  out, a crash) stops every `makemkvcon` Discern started and deletes this run's unfinished files. A force-quit or power cut
  can't be handled in the moment, so the next rip of that film offers to delete what was left
  (files untouched for 2 minutes only). `makemkvcon` gets its own input, not the terminal, so it
  can't take keys typed at Discern's prompts.
- **Sleep** is held off while ripping: `caffeinate -w` on macOS, `SetThreadExecutionState` on
  Windows, `systemd-inhibit` on Linux.

---

## Other parts

- **Languages.** The preferred audio and subtitle languages are chosen at the start, remembered,
  and changeable per disc. They're passed to `makemkvcon` as a profile (`--profile=`) whose
  selection rule keeps those languages and MakeMKV's defaults otherwise; a title whose audio is all
  in other languages keeps its audio. Both forms of a three-letter code match ("fre" and "fra").
- **Updates.** At most once a day, Discern asks GitHub's API for the latest release (giving up
  after 3 seconds, quiet offline, never when run from source, off with `"CheckForUpdates": false`).
  An update downloads the build for the computer, checks it against `SHA256SUMS.txt`, runs it with
  `--version`, then swaps it in: a rename on macOS and Linux; on Windows the running exe is first
  renamed to `discern.old.exe` and deleted on the next start. Copies installed by Homebrew, winget
  or Scoop show their own update command instead.
- **Existing rips** ([docs/existing-rips.md](docs/existing-rips.md)): a folder of MKVs is read as
  if it were a disc, so matching, the checklist and the confirm tree are reused.
- **Releases** ([CONTRIBUTING.md](CONTRIBUTING.md#releases)): a version tag builds, tests and
  installs a self-contained executable for each platform and drafts a GitHub release.
  [docs/packaging.md](docs/packaging.md) covers Homebrew and winget.

### Code layout

```
Discern.slnx
├─ src/
│  ├─ Extras.Core/                 # no UI; all logic, unit-tested
│  │  ├─ MakeMkv/                  # find makemkvcon, parse robot output, scan, rip, label → search text
│  │  ├─ TheDiscDb/                # find the mounted disc, fingerprint it, GraphQL lookup
│  │  ├─ DvdCompare/               # search and parse dvdcompare pages, keeping sub-item nesting
│  │  ├─ Matching/                 # TheDiscDbMatcher, TitleMatcher (dvdcompare), EpisodeMatcher (TV)
│  │  ├─ Planning/RipPlan          # the checklist: ticks, names, roles, paths
│  │  ├─ Output/
│  │  │  ├─ FileNamer, ExtraKinds  # safe file names; keyword → kind of extra
│  │  │  ├─ MediaServers/          # one profile each for Jellyfin, Emby, Plex, Kodi
│  │  │  ├─ MovieLayout, EpisodeLayout
│  │  │  ├─ Destination, Volumes   # reachable? enough room? same drive?
│  │  │  └─ LibraryWriter          # the only code that changes the library
│  │  ├─ Ripping/RipSession        # per title: staging → rip → check length → place
│  │  ├─ Renaming/                 # a folder of MKVs read as a disc, and moving them in
│  │  ├─ TvMaze/                   # show, season and episode names
│  │  ├─ Updates/                  # release check and self-update
│  │  ├─ Settings/, Paths/         # settings.json, cache and config folders, typed paths
│  │  └─ Diagnostics/RunLog        # makemkvcon output saved to the cache folder
│  └─ Extras.Cli/                  # the Spectre.Console front end, theme, widgets, folder picker
└─ tests/
   ├─ Extras.Core.Tests/           # fixtures: a real E.T. 4K scan and TheDiscDB's answer for it
   └─ Extras.Cli.Tests/            # rendering tests for the UI's shared pieces
```

Recorded `makemkvcon` output serves as test fixtures, so almost everything can be tested without
a drive, and a matching bug found on one disc becomes a permanent regression test.

---

## Tried on real hardware

| What | Result |
|---|---|
| E.T. (2022 4K UHD release), on macOS | Found on TheDiscDB by its fingerprint, all 18 extras it names paired with MakeMKV's titles; the film and extras ripped straight to a NAS over SMB. English and French kept, Spanish left out. |
| The Shining (4K UHD), on Windows | Installed with the PowerShell line; found on TheDiscDB; the film and extras ripped straight to a NAS. |
| `LibraryWriter` on an SMB share | All its tests pass there. The share treats names differing only in capitals as the same, and moving a file out of `.ripping/` keeps the same file (same inode, about 0.1 s), so it's a rename on the NAS, not a copy. To repeat it on another share, set `EXTRAS_TEST_FOLDER` to an empty folder there and run the `LibraryWriterTests`. |
| Free space on an SMB share, macOS | Matches `df`. |
| Updates | From real 0.1.1 to 0.2.0 builds on macOS, through `--update` and U. `tests.yml` does the same on macOS, Linux and Windows. |
| Releases | 0.1.0 and 0.2.0 built and published by the release workflow, and installed from GitHub by `check-release.yml`. |
| MakeMKV 1.18.3 | Robot output read as described above. |

Everything else has only met made-up discs and files so far. What's left to try is listed in
[ROADMAP.md](ROADMAP.md#try-whats-built-on-real-discs-and-libraries).

---

## Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| Per-title rescans make rips with many extras slow | Medium | Not yet measured on a DVD. A whole-disc copy first would cost a full extra write. |
| The app is closed mid-rip | Medium | Every `makemkvcon` is stopped and the unfinished file deleted; after a force-quit, the next rip of that film offers to delete it. |
| The NAS drops off mid-rip | Low | Checked before each title, with Try again / Skip / Stop; failed titles can be retried at the end. |
| The NAS runs out of space | Low | Checked before ripping and before each title. |
| A file in the library gets overwritten | Very low | Only `LibraryWriter` can change the library, enforced by a test; every move refuses an existing name; the film is only replaced when the user chooses to. |
| dvdcompare's HTML changes and breaks the parser | Medium (it has happened once) | Saved-page fixtures; the parser fails loudly, and titles can still be named by hand. |
| TheDiscDB's entry for a disc is wrong or incomplete | Low–medium (it's community-made) | Every name shows in the checklist before ripping; an entry that doesn't line up with the scan isn't used; D goes to dvdcompare. |
| TheDiscDB changes or closes its GraphQL endpoint | Low–medium | Any failure falls back to dvdcompare with a plain-words warning. |
| Copy-protected DVDs with dozens of decoy titles of similar length | Low–medium | MakeMKV filters most of them; segment maps and one-to-one assignment cut false matches. |
| Extras authored as chapters inside one title | Medium | Grouped-scene matching names the whole title. |
| MakeMKV changes its robot output | Low | MakeMKV commits to stable IDs, and the parser ignores unknown lines. |

---

## References

- MakeMKV's command-line usage and robot mode: https://www.makemkv.com/developers/usage.txt
- Attribute IDs (`apdefs.h`, from MakeMKV's open-source package), mirrored at
  https://github.com/earlye/makemkv-oss/blob/master/makemkvgui/inc/lgpl/apdefs.h
- Field notes on robot mode (exit codes, drive states, progress scale):
  https://github.com/jstormes/media-backup4/tree/main/docs/makemkv
- Engram, a similar tool using `makemkvcon` and TheDiscDB, including the minimum-length
  index-shift lesson: https://github.com/Jsakkos/engram
- TheDiscDB's data (MIT): https://github.com/thediscdb/data
- Jellyfin's naming rules: extras folders in
  https://github.com/jellyfin/jellyfin/blob/master/Emby.Naming/Common/NamingOptions.cs and version
  grouping in https://github.com/jellyfin/jellyfin/blob/master/Emby.Naming/Video/VideoListResolver.cs
