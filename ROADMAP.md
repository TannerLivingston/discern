# Roadmap

What comes next, roughly in order of value. How what's already built works is in
[PLAN.md](PLAN.md).

## Try what's built on real discs and libraries

Only 4K UHD discs have been ripped for real so far ([PLAN.md](PLAN.md#tried-on-real-hardware)).
Everything below has only met made-up discs and files:

- **DVDs:** the DVD fingerprint, a DVD's title list and order, and how long a scan and each
  title's rescan take. Save each disc's scan (`info` with `--minlength=0`) and its dvdcompare page
  as fixtures, with made-up drive names.
- **Match tolerance:** the real differences between dvdcompare's times and MakeMKV's, to confirm
  the 2-second default.
- **MakeMKV's messages:** the completion message codes (expected around `5036`/`5037`) and how
  progress lines arrive through a pipe.
- **A PAL DVD:** that MakeMKV reports PAL as "25" fps is assumed; only 23.976 has been seen.
- **A TV disc:** DVD title order, real play-all lengths, multi-season box sets.
- **A folder ripped by the MakeMKV app:** how close its files' sizes come to TheDiscDB's, and a
  move onto the NAS from another drive.
- **An Emby, Plex or Kodi library:** check the saved files show up as films, versions and extras.
- **Windows:** free space and ripping on both a mapped drive and a `\\nas\share` path; whether the
  move out of `.ripping` is a rename on the NAS; the folder window; the Start menu entry; and the
  classic console's plain-symbol fallback.
- **Linux:** a rip end to end, and the zenity and kdialog folder windows.
- **macOS:** that the Finder folder window opens in front of Terminal.

## Media servers

Jellyfin, Emby, Plex and Kodi are built ([docs/media-servers.md](docs/media-servers.md)). Left:

- One media server per library folder, if anyone keeps two servers.
- Plex editions (`{edition-Extended Cut}`) as an option for Plex Pass owners. It needs a folder per
  cut, since Plex only shows extras when each edition has its own folder.
- Kodi 22's `[edition=…]` file names, once Kodi 22 is released.
- Converting a library already laid out for one server to another.

## TV series discs

Built, but not yet tried with a real TV disc. Next:

- Episode-level extras (Plex `-deleted` suffixes, per-episode folders), and date-based and absolute
  (anime) numbering.
- Specials from another source: TVmaze doesn't number them, so `Season 00` numbers would come from
  TheTVDB or TMDB.
- A `.nomedia` file in Kodi's TV `Extras` folder, so Kodi never takes an extra for an episode
  (needs a `LibraryWriter` method).
- Renaming already-ripped TV episodes (the rename feature, with `EpisodeLayout`).

## Rename existing rips

Built for films ([docs/existing-rips.md](docs/existing-rips.md)). Later, maybe: TV discs' files,
and remembering the last folder renamed from.

## Send confirmed names to TheDiscDB

When a disc isn't in TheDiscDB, Discern names its titles another way and the user confirms every
name before ripping: exactly what TheDiscDB is missing for that disc. For now, Discern only offers
to open thediscdb.com/contribute after the rip, where the site reads the disc and walks the user
through adding it.

**Anything more is on hold until about March 2027.** It depends on TheDiscDB: its only sign-in is
GitHub, and it has no API a third-party app can use on its own. How TheDiscDB takes contributions,
a fuller version that was built and set aside, and the questions for its maintainers are in
[docs/thediscdb-contributions.md](docs/thediscdb-contributions.md).

## Homebrew and winget

The Homebrew tap is live (`brew install TannerLivingston/tap/discern`, since 0.3.0), and
`homebrew-tap.yml` updates it when each release is published. winget's first version, 0.3.0, is
submitted ([microsoft/winget-pkgs#510102](https://github.com/microsoft/winget-pkgs/pull/510102))
and waiting for a moderator. The maintainer's steps are in [docs/packaging.md](docs/packaging.md):

- Once the first winget pull request is merged, add the `WINGET_TOKEN` secret, so `winget.yml`
  submits each release.

Notes from the research:

- **Homebrew's main catalogue (`homebrew/core`)** only takes software with public interest beyond
  its author: 225 stars, 90 forks or 90 watchers to submit it yourself (75, 30 or 30 if someone
  else submits it), and a repository at least 30 days old. It would build Discern from source with
  its own .NET, and its `test` block should exercise something real, not only `--version`. Casks
  are no route: they must be notarized. (Homebrew's Acceptable Formulae page, December 2026.)
- **MakeMKV isn't in Homebrew:** its cask was disabled on 2026-09-01 because MakeMKV isn't
  notarized, so the formula's notes send people to makemkv.com.
- **winget** has no popularity bar, and authors submit their own apps. Each submission is
  checked automatically (manifest, download source, malware scans, a test install) and approved by
  a volunteer moderator. Anything a scan flags is refused, and unsigned single-file programs can
  trip antivirus heuristics.

## Smaller ideas

- A Linux `.desktop` launcher, and having Discern pause before closing when it was started by
  double-click (which would make the Windows shortcut's `cmd /k` unnecessary).
- `dotnet tool install -g discern` from NuGet (a 2 MB build, for people who already have .NET),
  and Linux and Windows builds for ARM.
- **Signing**, if the warnings put people off: Apple's notarization ($99 a year) lets a browser
  download open normally, and a Windows code-signing service removes the "Windows protected your
  PC" step. Neither is needed for Homebrew or the install lines.
- **Smaller downloads:** trimming unused code takes the download from about 29 MB to 7 MB, but the
  settings and TheDiscDB code must first switch to JSON handling that survives trimming, and the
  Windows folder window and TagLibSharp's length check must be tested in a trimmed build.
- Screen ideas are listed in [docs/console-ui.md](docs/console-ui.md#ideas-for-later).
