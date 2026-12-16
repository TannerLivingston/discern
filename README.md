# Discern

Rips discs with MakeMKV, then names and files every title.

A terminal app that works out what every title on a disc is **before** you rip it: the film, its
other cuts, and each extra. It looks the disc up on [TheDiscDB](https://thediscdb.com), which
names every title of the discs it knows, and otherwise matches the disc's titles by length to the
film's extras on [dvdcompare.net](https://www.dvdcompare.net). Then it lets you pick the titles
you want and has MakeMKV rip only those, saving each one under its proper name, in Jellyfin's
folder layout, straight to your NAS.

It's the successor to [DVDExtrasRenamer](../DVDExtrasRenamer), which renamed files after
ripping. See [PLAN.md](PLAN.md) for the design, and [ROADMAP.md](ROADMAP.md) for what may come
later, such as laying files out for Plex instead of Jellyfin.

## Status

Early, but it has ripped real discs: E.T.'s 2022 4K disc on a Mac and The Shining's 4K disc on
Windows, the film and its extras, named by TheDiscDB and saved straight to a NAS. DVDs haven't
been tried yet. The app can:

- remember your library folders (e.g. Movies and TV Shows), picked with Finder or File Explorer; press F when the app starts to switch
- keep only the audio and subtitle languages you want (press L when the app starts, e.g. English and French) to save space, with a per-disc change in the checklist
- find your disc and read its titles with MakeMKV
- look the disc up on TheDiscDB by its fingerprint (the sizes of its video files), and name the film and every extra from its entry
- for discs TheDiscDB doesn't know (or if you'd rather), search dvdcompare.net for the film while the disc is read, and rank the film's editions by how many of their extras are on your disc
- after ripping a disc TheDiscDB doesn't know, offer to open TheDiscDB's site in your browser so you can add it there (nothing is sent from Discern)
- show a checklist of the disc's titles, named and sorted into Jellyfin's folders, where you tick what to rip, rename, move or mark the film
- rip the ticked titles straight into the film's folder on your NAS, checking each file's length before naming it, and never replacing a file that's already there; titles already in the folder, the film included, start unticked and are marked "already saved"
- stop MakeMKV and delete unfinished files however it's closed (Ctrl+C, closing the window, logging out); after a force-quit, the next rip of that film offers to delete what was left

```
The Northman (2022)/
├── The Northman (2022).mkv
├── deleted scenes/
│   └── Hel's Gate Open.mkv
└── featurettes/
    ├── An Ageless Epic.mkv
    └── The Faces of the Vikings.mkv
```

## Install

**Mac or Linux:** open Terminal, paste this line and press Return. Then open a new Terminal
window and type `discern`.

```bash
curl -fsSL https://github.com/TannerLivingston/discern/releases/latest/download/install.sh | sh
```

**Windows:** open PowerShell (type PowerShell in the Start menu), paste this line and press
Enter. Then type `discern`.

```powershell
irm https://github.com/TannerLivingston/discern/releases/latest/download/install.ps1 | iex
```

The installer downloads the build for your computer from the
[latest release](https://github.com/TannerLivingston/discern/releases/latest), checks it against
the release's checksums, and adds it to your PATH, so from then on you start Discern by typing
`discern`. It needs no administrator password. When a newer version is out, Discern says so at
the start: press **U** to update it there, or run `discern --update`. Running the same line again
updates it too. Each release
is installed with these lines on fresh Mac, Linux and Windows machines once it's published
([`check-release.yml`](.github/workflows/check-release.yml)).

Discern is a single program that needs nothing else installed except
[MakeMKV](https://www.makemkv.com). Quit the MakeMKV app before starting Discern: they can't both
use the drive. While it rips, Discern keeps the computer from going to sleep.

| | Installed in | To remove it |
|---|---|---|
| Mac, Linux | `~/.local/bin/discern` | Delete that file (and the PATH line the installer added to `~/.zshrc` or your shell's profile, if you like) |
| Windows | `%LOCALAPPDATA%\Programs\Discern\discern.exe` | Delete that folder |

The install scripts are [`install/install.sh`](install/install.sh) and
[`install/install.ps1`](install/install.ps1), if you'd like to read them first.

## Run from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [MakeMKV](https://www.makemkv.com).

```bash
dotnet run --project src/Extras.Cli
```

Options:

```bash
dotnet run --project src/Extras.Cli -- --library       # switch library folder without starting
dotnet run --project src/Extras.Cli -- --pick-folder   # try the folder window, changes nothing
dotnet run --project src/Extras.Cli -- --help
```

Settings are stored in `~/Library/Application Support/Discern/settings.json` on macOS,
`%APPDATA%\Discern` on Windows, and `~/.config/Discern` on Linux. Set
`MakeMkvPath` there if MakeMKV isn't in its usual place. dvdcompare pages are cached for a week,
because the site refuses rapid repeat requests. MakeMKV's output for each scan and rip is kept in
the cache folder's `makemkv-logs` (on macOS, `~/Library/Caches/Discern/makemkv-logs`).

To know when a newer version is out, Discern asks GitHub for its latest release at most once a
day, when it starts. The request names only Discern and its version, it gives up after 3 seconds,
and it's skipped when you're offline or running from source. Set `"CheckForUpdates": false` in
settings.json to turn it off; `discern --update` still works. An update downloads the build for
your computer from the release, checks it against the release's `SHA256SUMS.txt`, makes sure it
starts, then replaces the program. On Windows the running `discern.exe` is renamed to
`discern.old.exe` to make way, and deleted the next time Discern starts. A copy installed by
Homebrew or winget is left to them: Discern shows their update command instead.

## Make a release

Push a version tag:

```bash
git tag v0.2.0
```

```bash
git push origin v0.2.0
```

GitHub then runs the tests on Mac, Windows and Linux, builds a single executable for each
(`.github/workflows/release.yml`), installs each one with its install script and the one-line
command the notes give, and creates a **draft** release with the builds, the install scripts,
install steps and checksums. Open it under Releases, add what's new, and publish it; nothing is public until then.
Publishing it runs `check-release.yml`, which installs it from GitHub with the README's lines.
A tag with a hyphen, such as `v0.2.0-beta.1`, is marked as a pre-release. To build without
releasing, run the Release workflow by hand from the Actions tab.

To build one executable on your own computer:

```bash
dotnet publish src/Extras.Cli -c Release -r osx-arm64   # or osx-x64, win-x64, linux-x64
```

## Project layout

| Folder | What's in it |
|---|---|
| `src/Extras.Core` | All logic, no UI: MakeMKV client, TheDiscDB client and disc fingerprint, dvdcompare client and parser, matching titles to names, the checklist, ripping and the library writer, Jellyfin layout and file naming, settings |
| `src/Extras.Cli` | The terminal UI (Spectre.Console) and the native folder picker |
| `tests/Extras.Core.Tests` | Unit tests (`dotnet test`) |

The dvdcompare test pages are made up but shaped like the real HTML. The TheDiscDB tests use a
real scan of E.T.'s 2022 4K disc and TheDiscDB's real answer for it, saved as fixtures
([TheDiscDB's data](https://github.com/thediscdb/data) is MIT-licensed). No test touches a live
site.

## Licence

Discern is free software under the [GNU General Public License v3.0](LICENSE): you may use,
change and share it, and anything you share that's built from it must be under the same licence,
with its source code.

It uses [Spectre.Console](https://spectreconsole.net) (MIT),
[HtmlAgilityPack](https://html-agility-pack.net) (MIT) and
[TagLibSharp](https://github.com/mono/taglib-sharp) (LGPL-2.1), and the release builds include
the .NET runtime (MIT). [MakeMKV](https://www.makemkv.com) is a separate program under its own
licence: Discern runs it but doesn't include it.
