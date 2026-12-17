# Contributing to Discern

Pull requests are welcome. The maintainer reviews and merges them. For anything bigger than a
small fix, open an issue first, so the approach can be agreed before you spend time on it.
[ROADMAP.md](ROADMAP.md) lists what's planned, and [PLAN.md](PLAN.md) explains how Discern works.

Reports from real discs are especially useful: which disc, which system, and what Discern got
right or wrong. MakeMKV's output for each scan and rip is saved in Discern's cache folder
(`makemkv-logs`). **Remove your drive's name and serial number before attaching a log:** MakeMKV
includes them.

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). Running Discern also needs
[MakeMKV](https://www.makemkv.com); the tests don't.

```bash
dotnet build
```

```bash
dotnet test
```

```bash
dotnet run --project src/Extras.Cli
```

`dotnet run --project src/Extras.Cli -- --help` lists the options. No test touches a live site
or needs a drive. Every pull request runs the tests on macOS, Windows and Linux
([`tests.yml`](.github/workflows/tests.yml)).

To run the `LibraryWriter` and free-space tests on a real network share, set `EXTRAS_TEST_FOLDER`
to an empty folder on it.

## Rules

- **No real drive names, serial numbers, disc device names or personal folder paths** in
  fixtures, tests, docs or commits. MakeMKV's output contains all of them; use made-up values such
  as `BD-RE EXAMPLE DRIVE` and `/Volumes/NAS/Movies`.
- **Only `LibraryWriter` changes files in the user's library.** `FileWriteRulesTests` reads the
  source and fails if any other file moves, deletes, copies or writes files. Add a file to its
  list only with a reason.
- **Don't automate TheDiscDB's site.** Discern only offers to open thediscdb.com/contribute; read
  [docs/thediscdb-contributions.md](docs/thediscdb-contributions.md) before changing anything there.
- **Screens follow [docs/console-ui.md](docs/console-ui.md):** colour is never the only signal,
  everything fits 80 columns, and keys are spelled out.
- **Each feature that needed research has a page in [docs/](docs/)** with its sources. Read it
  before changing that feature, and update it with what you change.

## Project layout

| Folder | What's in it |
|---|---|
| `src/Extras.Core` | All logic, no UI: MakeMKV, TheDiscDB, dvdcompare and TVmaze clients, matching, the checklist, ripping, moving existing rips, media-server layouts, the library writer, settings |
| `src/Extras.Cli` | The terminal UI (Spectre.Console), its theme and widgets, and the system folder picker |
| `tests/Extras.Core.Tests` | Unit tests |
| `tests/Extras.Cli.Tests` | Rendering tests for the UI's shared pieces, at 80 and 120 columns, with and without colour |
| `install/` | The one-line install scripts |
| `packaging/` | Scripts that make the Homebrew formula and winget manifests for a release |

The dvdcompare test pages and the TVmaze answers are made up but shaped like the real ones. The
TheDiscDB tests use a real scan of E.T.'s 2022 4K disc and TheDiscDB's answer for it
([TheDiscDB's data](https://github.com/thediscdb/data) is MIT-licensed).

## Releases

For the maintainer. Push a version tag:

```bash
git tag v0.3.0
```

```bash
git push origin v0.3.0
```

[`release.yml`](.github/workflows/release.yml) then runs the tests on macOS, Windows and Linux,
builds a self-contained executable for each, installs each one with its install script, and
creates a **draft** release with the builds, install scripts, checksums, a Homebrew formula and
winget manifests. Nothing is public until the draft is published. A tag with a hyphen, such as
`v0.3.0-beta.1`, is marked as a pre-release. To build without releasing, run the Release workflow
by hand from the Actions tab.

Publishing the release runs [`check-release.yml`](.github/workflows/check-release.yml), which
installs it from GitHub with the README's lines on fresh machines, and
[`homebrew-tap.yml`](.github/workflows/homebrew-tap.yml), which updates the Homebrew tap once a
`HOMEBREW_TAP_TOKEN` secret is set. Setting up the tap and submitting to winget is in
[docs/packaging.md](docs/packaging.md).

To build one executable locally:

```bash
dotnet publish src/Extras.Cli -c Release -r osx-arm64   # or osx-x64, win-x64, linux-x64
```

## Licence

By contributing, you agree that your contribution is licensed under the project's
[GNU General Public License v3.0](LICENSE).
