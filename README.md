# DVD Extras Ripper

A terminal app that names a disc's film and extras **before** you rip them. It looks the film up on
[dvdcompare.net](https://www.dvdcompare.net), lets you pick the titles you want, and has MakeMKV
rip only those, saving each one under its proper name, in Jellyfin's folder layout, straight to
your NAS.

It's the successor to [DVDExtrasRenamer](../DVDExtrasRenamer), which renamed files after
ripping. See [PLAN.md](PLAN.md) for the design and what's still to come.

## Status

Early, and not yet run against a real disc. The app can:

- remember your library folders (e.g. Movies and TV Shows), picked with Finder or File Explorer; press L when the app starts to switch
- find your disc and read its titles with MakeMKV, while you search dvdcompare.net for the film
- rank the film's editions by how many of their extras are on your disc
- show a checklist of the disc's titles, named and sorted into Jellyfin's folders, where you tick what to rip, rename, move or mark the film
- rip the ticked titles straight into the film's folder on your NAS, checking each file's length before naming it, and never replacing a file that's already there

```
The Northman (2022)/
├── The Northman (2022).mkv
├── deleted scenes/
│   └── Hel's Gate Open.mkv
└── featurettes/
    ├── An Ageless Epic.mkv
    └── The Faces of the Vikings.mkv
```

## Run it

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [MakeMKV](https://www.makemkv.com).
Quit the MakeMKV app first: it and this app can't use the drive at the same time.

```bash
dotnet run --project src/Extras.Cli
```

Options:

```bash
dotnet run --project src/Extras.Cli -- --library       # switch library folder without starting
dotnet run --project src/Extras.Cli -- --pick-folder   # try the folder window, changes nothing
dotnet run --project src/Extras.Cli -- --help
```

Settings are stored in `~/Library/Application Support/DvdExtrasRipper/settings.json` on macOS,
`%APPDATA%\DvdExtrasRipper` on Windows, and `~/.config/DvdExtrasRipper` on Linux. Set
`MakeMkvPath` there if MakeMKV isn't in its usual place. dvdcompare pages are cached for a week,
because the site refuses rapid repeat requests. MakeMKV's output for each scan and rip is kept in
the cache folder's `makemkv-logs` (on macOS, `~/Library/Caches/DvdExtrasRipper/makemkv-logs`).

## Build a standalone app

```bash
dotnet publish src/Extras.Cli -c Release -r osx-arm64   # or win-x64, linux-x64
```

This produces a single `dvd-extras` executable that doesn't need .NET installed.

## Project layout

| Folder | What's in it |
|---|---|
| `src/Extras.Core` | All logic, no UI: MakeMKV client, dvdcompare client and parser, matching titles to extras, the checklist, ripping and the library writer, Jellyfin layout and file naming, settings |
| `src/Extras.Cli` | The terminal UI (Spectre.Console) and the native folder picker |
| `tests/Extras.Core.Tests` | Unit tests (`dotnet test`) |

The dvdcompare test pages are made up but shaped like the real HTML, so tests never touch the
live site.
