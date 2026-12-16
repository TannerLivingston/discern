# Roadmap

What comes after the current build ([PLAN.md](PLAN.md), Phases 1 and 2), roughly in order of value.
Media-server profiles, TV series discs, renaming existing rips and a double-click launcher are now
built (2026-12-16); what's left of each is below. Homebrew and winget are prepared but not
published, and adding discs to TheDiscDB is on hold.

## Try what's built on real discs and libraries

Most of the newest work has only met made-up discs and files. In rough order of value:

- **A DVD:** the DVD fingerprint, a DVD's title order, and the scan time are still unseen.
- **A PAL DVD:** that MakeMKV reports PAL as "25" fps is assumed; only 23.976 has been seen.
- **A TV disc:** DVD title order, real play-all lengths, multi-season box sets.
- **A folder ripped by the MakeMKV app:** how close its files' sizes come to TheDiscDB's, and a
  move onto the NAS from another drive.
- **An Emby, Plex or Kodi library:** check the saved files show up as films, versions and extras.
- **Windows:** free space on a mapped drive and on a `\\nas\share` path, the Start menu shortcut,
  and the classic console's plain-symbol fallback.

## Media-server profiles: Jellyfin, Plex, Emby, Kodi

**Built (2026-12-15).** Discern asks once which media server the library is for, shows it at the
start, and S (or `discern --server`) changes it. Each server's rules, with their sources, are in
[docs/media-servers.md](docs/media-servers.md). The server is one setting for the whole app;
whether a library folder holds films or TV shows is remembered per folder. Left:

- One media server per library folder, if anyone keeps two servers.
- Plex editions (`{edition-Extended Cut}`) as an option for Plex Pass owners. It needs a folder per
  cut, since Plex only shows extras when each edition has its own folder.
- Kodi 22's `[edition=…]` file names, once Kodi 22 is released.
- Converting a library that's already laid out for one server to another (out of scope at first).

## TV series discs

**Built (2026-12-16), not yet tried with a real TV disc.** TheDiscDB names a series disc's
episodes; otherwise TVmaze gives the show and season, and episodes are numbered in disc order.
Laid out per server ([docs/media-servers.md](docs/media-servers.md)). Next:

- Episode-level extras (Plex `-deleted` suffixes, per-episode folders), and date-based and absolute
  (anime) numbering.
- Specials from another source: TVmaze doesn't number them, so `Season 00` numbers would come from
  TheTVDB or TMDB.
- A `.nomedia` file in Kodi's TV `Extras` folder, so Kodi never takes an extra for an episode
  (needs a `LibraryWriter` method).
- Renaming already-ripped TV episodes (the rename feature, with `EpisodeLayout`).

## Send confirmed names to TheDiscDB

When a disc isn't in TheDiscDB yet, Discern names its titles another way (dvdcompare, or the
user typing names), and the user confirms every name before ripping. That's exactly what
TheDiscDB is missing for that disc.

**Built so far (2026-12-15): a pointer to the site.** After ripping a disc TheDiscDB said it
doesn't have, Discern asks once whether to open thediscdb.com/contribute, where the site reads the
disc in the browser and walks the user through adding it. Nothing is sent from Discern.

**Set aside until about March 2027.** Doing more depends on TheDiscDB: its only sign-in is GitHub,
and it has no API a third-party app can use on its own. A fuller version (the confirmed names
listed with TheDiscDB's types, to identify the titles by on the site) was built and set aside.
How TheDiscDB takes contributions, the fuller version's rules, the questions for TheDiscDB's
maintainers and what to do when picking this up again are all in
[docs/thediscdb-contributions.md](docs/thediscdb-contributions.md).

## Install with Homebrew and winget

**Prepared (2026-12-16), not published.** `packaging/` makes the Homebrew formula and the winget
manifests for each release from its SHA256SUMS.txt, and the release workflow attaches them to the
draft (`homebrew-discern.rb`, `winget-manifests.zip`). `homebrew-tap.yml` puts the formula in
`TannerLivingston/homebrew-tap` when a release is published, once a `HOMEBREW_TAP_TOKEN` secret
exists, then installs and tests it on Mac and Linux. winget submission is by hand for now. The
steps are in [docs/packaging.md](docs/packaging.md). Still to do, by the repository's owner:

- Create the tap repository, add the secret, and run the workflow for v0.2.0.
- Scan the Windows build with an online virus scanner, then submit the first winget manifest.
- Later: automate winget updates (`wingetcreate` from the release workflow).
- Maybe a Linux `.desktop` launcher, and having Discern itself pause before closing when it was
  started by double-click (which would make the Windows shortcut's `cmd /k` unnecessary).

Background, from the research before building it:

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

**Built (2026-12-16):** `discern --rename`, or R at the start, names a folder of MKVs ripped with
the MakeMKV app, using TheDiscDB (matched by the files' lengths and sizes) or dvdcompare, and moves
them into the library. See [docs/existing-rips.md](docs/existing-rips.md). Films only for now.
Later, maybe: TV discs' files, and remembering the last folder renamed from.
