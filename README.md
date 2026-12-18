# Discern

Rips discs with MakeMKV, then names and files every title.

Discern is a terminal app that works out what every title on a disc is **before** you rip it: the
film, its other cuts, and each extra. It looks the disc up on [TheDiscDB](https://thediscdb.com),
which names every title of the discs it knows; for other discs, it matches the titles by length
against the film's extras listed on [dvdcompare.net](https://www.dvdcompare.net). You tick the
titles you want, and MakeMKV rips only those, each saved under its proper name in the layout your
media server expects (Jellyfin, Emby, Plex or Kodi), straight into your library: a folder on
this computer, an external drive or a NAS.

```
The Northman (2022)/
├── The Northman (2022).mkv
├── deleted scenes/
│   └── Hel's Gate Open.mkv
└── featurettes/
    ├── An Ageless Epic.mkv
    └── The Faces of the Vikings.mkv
```

That's Jellyfin's layout; Emby, Plex and Kodi each get their own
([docs/media-servers.md](docs/media-servers.md)).

**Status:** early. It has ripped 4K UHD discs on macOS and Windows, named by TheDiscDB and saved
to a NAS. DVDs, TV discs, and Emby, Plex and Kodi libraries haven't been tried on real hardware
yet; see [ROADMAP.md](ROADMAP.md).

## What it does

- **Names every title** from TheDiscDB, or from dvdcompare, ranking the film's editions by how many
  of their extras are on your disc. It copes with PAL DVDs (which play about 4% faster) and with a
  title that holds several extras, such as all the deleted scenes.
- **Shows a checklist** of the disc's titles, named and sorted into folders, where you tick what to
  rip, rename titles, move them to another folder, or mark the film. Titles already in your
  library start unticked.
- **Rips straight into your library,** wherever it is, checking each file's length before naming it
  and never replacing a file that's already there. A NAS share works like any other folder, and
  each file crosses the network once. It checks the library can be reached and has room first,
  pauses if it disconnects, and offers to retry failed titles at the end. The computer is kept awake while it
  rips.
- **Keeps only the audio and subtitle languages you want,** to save space.
- **Handles TV series discs:** episodes are named from TheDiscDB, or from
  [TVmaze](https://www.tvmaze.com) and numbered in disc order, and saved by season.
- **Names discs you've already ripped** with the MakeMKV app, and moves them into your library.
- **Cleans up after itself:** however it's closed, it stops MakeMKV and deletes unfinished files.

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

**With Homebrew** (Mac or Linux), if you use it:

```bash
brew install TannerLivingston/tap/discern
```

The installer downloads the build for your computer from the
[latest release](https://github.com/TannerLivingston/discern/releases/latest), checks it against
the release's checksums, and adds it to your PATH. It needs no administrator password. On a Mac it
also puts **Discern.command** in the Applications folder in your home folder: double-click it to
start Discern, or drag it to the Dock. On Windows, Discern is also in the Start menu. The install
scripts are [`install/install.sh`](install/install.sh) and
[`install/install.ps1`](install/install.ps1), if you'd like to read them first.

Discern needs [MakeMKV](https://www.makemkv.com) and nothing else. Quit the MakeMKV app before
starting Discern, since they can't both use the drive. On Linux, where most software stores don't
have MakeMKV, [docs/linux.md](docs/linux.md) says where to get it and what Discern needs from it,
along with giving it the drive and, if your library is on one, mounting a NAS.

| | Installed in | To remove it |
|---|---|---|
| Mac, Linux | `~/.local/bin/discern` (and `~/Applications/Discern.command` on a Mac) | Delete those files, and the PATH line the installer added to `~/.zshrc` or your shell's profile if you like |
| Windows | `%LOCALAPPDATA%\Programs\Discern\discern.exe` | Delete that folder, and Discern in the Start menu |
| Homebrew | Homebrew's own folders | `brew uninstall discern` |

**Updates:** when a newer version is out, Discern says so at the start. Press **U** to update, or
run `discern --update`. Running the install line again works too. A copy from Homebrew updates
with `brew upgrade discern` instead.

## Using it

Start Discern and insert a disc. The first time, it asks where your library folder is and which
media server it's for. After that, every run starts by showing them:

| Key | Does |
|---|---|
| Enter | Carry on with this library |
| F | Switch library folder, or say whether it holds films or TV shows |
| S | Change the media server |
| L | Choose which audio and subtitle languages to keep |
| R | Name files you've already ripped with the MakeMKV app, instead of a disc |
| U | Update Discern, when a newer version is out |
| Q | Quit |

**Quitting.** Press **Ctrl+C** at any point to quit; each step's heading says so on the right.
Whatever MakeMKV was doing is stopped and unfinished files are deleted. While ripping, Ctrl+C
stops the rip instead, keeps the titles already finished, and shows what was saved. Where Discern
waits for a single key, Q quits too.

**TV shows.** Point Discern at your TV library. If TheDiscDB knows the disc, every episode is
named from it. Otherwise you find the show on TVmaze and pick the season, and Discern numbers the
episodes in disc order, starting after the last one you've already saved (you can change the
starting episode in the checklist). Episodes are saved as
`Show (2005)/Season 01/Show (2005) S01E03 Title.mkv`, with specials in `Season 00`.

**Files already ripped with the MakeMKV app.** Press **R**, choose the folder MakeMKV saved them in,
and Discern names them the same way it names a disc, then moves the ticked files into your
library. If the folder is on a different drive, it tells you first how much will be copied, and
deletes each original only once its copy is complete. Unticked files stay where they are. See
[docs/existing-rips.md](docs/existing-rips.md).

**After a disc TheDiscDB doesn't know,** Discern offers to open TheDiscDB's site so you can add it
there. Nothing is sent from Discern.

### Options

```bash
discern --library   # switch library folder, or say whether it holds films or TV shows
discern --server    # change the media server
discern --rename    # name and file MKVs already ripped with the MakeMKV app
discern --update    # update to the latest release
discern --help
```

### Settings

Settings are kept in `settings.json`, in `~/Library/Application Support/Discern` on macOS,
`%APPDATA%\Discern` on Windows and `~/.config/Discern` on Linux. Most are set from the app; these
can only be changed in the file:

| Setting | Default | What it does |
|---|---|---|
| `MakeMkvPath` | found by itself | Where `makemkvcon` is, if MakeMKV isn't in its usual place |
| `MinLengthSeconds` | 10 (0 to 600) | Titles shorter than this are left out. Set 0 to see every title, or raise it if a disc shows many short clips |
| `MatchToleranceSeconds` | 2 (1 to 10) | How far a title's length may be from a listed running time and still match. Widen it if an edition's times are a few seconds off; wrong matches become more likely |
| `CheckForUpdates` | `true` | Set `false` to stop the daily check for a new version; `discern --update` still works |

Changing the media server only affects new rips; files already saved aren't moved.

**What Discern sends over the internet:** the disc's fingerprint (the sizes of its video files)
to TheDiscDB, the film's name to dvdcompare.net, the show's name to TVmaze, and, at most once a
day, a request for the latest release to GitHub. None of them carries anything about you beyond
Discern's name and version. dvdcompare pages are cached for a week and TVmaze answers for a day.
MakeMKV's output for each scan and rip is kept in the cache folder's `makemkv-logs`
(`~/Library/Caches/Discern/makemkv-logs` on macOS), in case something goes wrong.

## Contributing

Pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) covers building from source,
running the tests, the project's rules and making a release. [PLAN.md](PLAN.md) explains how
Discern works.

Discern is the successor to [DVDExtrasRenamer](https://github.com/TannerLivingston/DvdExtrasRenamer),
which renamed files after ripping.

## Licence

Discern is free software under the [GNU General Public License v3.0](LICENSE): you may use,
change and share it, and anything you share that's built from it must be under the same licence,
with its source code.

It uses [Spectre.Console](https://spectreconsole.net) (MIT),
[HtmlAgilityPack](https://html-agility-pack.net) (MIT) and
[TagLibSharp](https://github.com/mono/taglib-sharp) (LGPL-2.1), and the release builds include
the .NET runtime (MIT). [MakeMKV](https://www.makemkv.com) is a separate program under its own
licence: Discern runs it but doesn't include it.

Show and episode names from [TVmaze](https://www.tvmaze.com) are shared under
[CC BY-SA](https://creativecommons.org/licenses/by-sa/4.0/); Discern says so whenever it uses them.
