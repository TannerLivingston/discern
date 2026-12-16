# Roadmap

What comes after the current build ([PLAN.md](PLAN.md), Phases 1 and 2), roughly in order of value.
Nothing here is started. (TheDiscDB lookup, once listed here, is now built: see PLAN.md.)

## Media-server profiles: Jellyfin, Plex, Emby, Kodi

Today every disc is laid out the way Jellyfin expects. A setup step, and a setting, would let you
pick the media server your library is for, and the app would name and arrange files for that one
instead.

**What changes from one server to another:** the extras folder names (or file name suffixes), how
a second cut of the film is named, and which kinds of extra exist. **What doesn't:** ripping,
naming titles (TheDiscDB, dvdcompare), the checklist, and `LibraryWriter`'s rules about never replacing
files.

**How it fits the code:**

- `JellyfinLayout` and `MovieLayout` become one implementation of a layout interface, along the
  lines of `ILibraryLayout`: the extras folder for a kind of extra, the file name for the film and
  for a cut, and the full path for an extra.
- `RipPlan`, the checklist and the "already saved" checks ask the layout instead of calling
  Jellyfin's rules directly.
- Settings gain a `MediaServer` value, defaulting to Jellyfin. It belongs to a library folder
  rather than to the whole app, since the app already remembers several folders, and one could be
  for Jellyfin and another for Plex.
- The first time a library folder is used, the app asks which server it's for. You can change it
  later from the same place you switch library folders.
- The Jellyfin layout tests become that profile's tests. Each new profile gets its own, written
  from that server's documentation or source.

**Differences to confirm before building each one:**

- **Plex:** extras go in folders (`Behind The Scenes`, `Deleted Scenes`, `Featurettes`,
  `Interviews`, `Scenes`, `Shorts`, `Trailers`, `Other`), or get a file name suffix
  (`-behindthescenes`, `-deleted`, `-featurette`, and so on). A second cut of the film is an
  "edition", marked `{edition-Extended Cut}` in the file name.
- **Emby:** shares Jellyfin's roots, so it's probably closest to the current layout; check its
  extras folders and how it groups versions.
- **Kodi:** check how, and whether, it picks up local extras.

**Out of scope at first:** converting a library that's already laid out for one server to
another. The profile applies to new rips.

## TV series discs

The app handles films. You also keep a TV Shows library, and today the app only warns when you
point it there. A TV mode would match a disc's titles to episodes (by running time, against a TV
database such as TheTVDB or TMDB) and save them as `Show (Year)/Season 01/Show S01E01.mkv`, with
each server's layout for specials and extras.

## Send confirmed names to TheDiscDB

When a disc isn't in TheDiscDB yet, Discern names its titles another way (dvdcompare, or the
user typing names), and the user confirms every name in the checklist before ripping. That's
exactly what TheDiscDB is missing, so the app could offer to send it once the rip succeeds:
"This disc isn't in TheDiscDB yet. Share these names so the next person gets them
automatically?"

**What TheDiscDB needs for a disc** (from its data repository, `thediscdb/data`): MakeMKV's
machine-readable scan of the disc (the same `TINFO`/`CINFO` lines Discern already saves to
`makemkv-logs` for every scan), plus, for each title worth keeping, its type (main movie, extra,
deleted scene, trailer) and its name. Discern has all of that once the checklist is confirmed.

**How it could work:**

- Only ever with the user's say-so, asked once per disc after a successful rip, and never for a
  disc TheDiscDB already knows.
- Today TheDiscDB takes contributions through its website ("Scan your disc with MakeMKV, upload
  the log, and label the titles"; it needs Chrome or Edge). It publishes no submission API that
  I've found. So the first version would save a contribution folder (the scan log, the disc's
  content hash, and the confirmed names as a ready-to-copy list) and open the contribute page,
  saying which file to upload and pasting the names in the order the site asks for them.
- If TheDiscDB offers a submission API later, send it directly instead, still asking first.

**To check before building:**

- Whether TheDiscDB wants the scan with MakeMKV's minimum title length at 0. Its logs list
  7-second clips, while Discern scans with `--minlength=10`, so a contribution might need a
  second, quick scan.
- How it records the release (edition, region, UPC) and the disc's position in the set, which
  Discern doesn't ask about today.
- Ask TheDiscDB's maintainers (`web@thediscdb.com`, or the TheDiscDb GitHub discussions)
  whether app-assisted contributions are welcome and in what form, before shipping anything that
  sends data.

## Install with Homebrew and winget

Releases are on GitHub for now, with install scripts: one line pasted into Terminal or PowerShell
installs Discern so typing `discern` starts it, and Discern updates itself (U at the start, or
`discern --update`). Package managers
would add updates alongside everything else (`brew upgrade`, `winget upgrade`), and the trust of
a catalogue people already use.

- **Homebrew (Mac and Linux):** a tap, a separate repository named `homebrew-tap` holding a
  `discern.rb` formula that downloads the release archives, with checksums from the release's
  `SHA256SUMS.txt`. Then `brew install TannerLivingston/tap/discern` and `brew upgrade`. Homebrew downloads
  don't get macOS's "can't be checked" block, so no Privacy & Security step. The formula's notes
  must send people to makemkv.com for MakeMKV: Homebrew disabled its MakeMKV cask on 2026-09-01
  because MakeMKV isn't notarized. The release workflow could update the formula on each release
  (it needs a token that can write to the tap).
- **Homebrew's main catalogue (`homebrew/core`), later:** no review of the app itself is needed
  for a tap, but the main catalogue only takes software with public interest beyond its author.
  Submitting it yourself needs 225 stars, 90 forks or 90 watchers on GitHub; someone else
  submitting it needs 75 stars, 30 forks or 30 watchers; and the repository must be at least 30
  days old. Otherwise Discern fits: open source, stable tagged releases, and .NET 10 apps are
  accepted (DiscordChatExporter, undercutf1), as are ripping tools (dvdbackup, libdvdcss, libaacs).
  Homebrew would build it from source with its own .NET (the SDK is about 650 MB), not use the
  release executable. Its `test` block should exercise something real, not only `--version`.
  Casks are no route: open-source command-line tools belong in core, and casks must be notarized.
  (Checked 2026-12-14 in Homebrew's Package Acceptance Policy and Acceptable Formulae pages.)
- **winget (Windows):** a manifest for the release zip, as a portable app so `discern` works in
  any terminal, submitted as a pull request to `microsoft/winget-pkgs`. There's no popularity bar
  and authors submit their own apps (after signing Microsoft's contributor agreement). Each
  submission is checked automatically: valid manifest, a download from the project's own releases,
  malware scans, and a test install; then a volunteer moderator approves it. Anything a scan flags
  is refused, however legitimate, so check the executable with an online virus scanner first;
  unsigned single-file apps can trip antivirus heuristics. MakeMKV itself is in winget. Tools
  such as `wingetcreate` can submit each new version from the release workflow.
- **Maybe:** `dotnet tool install -g discern` from NuGet (a 2 MB build, for people who already have
  .NET), and Linux and Windows builds for ARM.
- **Signing, if the warnings put people off:** Apple's notarization (Apple Developer Program,
  $99 a year) lets a browser download open normally; a Windows code-signing service removes the
  "Windows protected your PC" step. Neither is needed for Homebrew or for the Terminal install line.
- **Smaller downloads:** trimming unused code takes the download from about 29 MB to 7 MB, but first
  the settings and TheDiscDB code must switch to JSON handling that survives trimming, and the
  Windows folder picker and TagLibSharp's length check must be tested in a trimmed build.

## Rename existing rips

The old app's job, kept for discs already ripped with the MakeMKV app: point it at a folder of
MKVs, and it matches, names and files them. Nearly free, since the matcher and the MKV length
reader already exist.
