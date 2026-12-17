# Notes for agents working on Discern

Discern is a .NET 10 command-line app (Spectre.Console) that names a disc's film and extras
before ripping them with MakeMKV (or names files already ripped), and saves them in the layout of
the user's media server (Jellyfin, Emby, Plex or Kodi), films and TV series alike.

## Where things are written down

- [README.md](README.md): what the app does, for its users.
- [PLAN.md](PLAN.md): the design, how MakeMKV's output is read, and what has been tried on real
  hardware.
- [ROADMAP.md](ROADMAP.md): what comes next, roughly in order of value, starting with what still
  needs trying on real discs.
- [CONTRIBUTING.md](CONTRIBUTING.md): building, testing, the rules for contributors, and releases.
- [docs/](docs/): one reference per feature that needed research. Read the relevant one before
  changing that feature.
  [docs/console-ui.md](docs/console-ui.md) is the reference for how screens look (theme, symbols,
  step headings).

## Build and test

```bash
dotnet build
```

```bash
dotnet test
```

## Rules

- Never put real drive names, drive serial numbers, disc device names or personal folder paths in
  fixtures, tests, docs or commits. MakeMKV's output contains all of them; use made-up values.
  The repository is public, so docs also say nothing about one person's setup (their machine,
  NAS, share or folder names): write "on macOS", not "on this Mac".
- Only `LibraryWriter` changes files in the user's library. `FileWriteRulesTests` reads the source
  and fails if any file not on its list moves, deletes, copies or writes files; add one to the
  list only with a reason.
- **Adding discs to TheDiscDB is on hold until about March 2027.** Discern only offers to open
  thediscdb.com/contribute. Read [docs/thediscdb-contributions.md](docs/thediscdb-contributions.md)
  before changing anything there, and don't automate TheDiscDB's site.
