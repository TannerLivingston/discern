# Naming files you've already ripped

`discern --rename`, or R at the start, names a folder of MKVs ripped earlier with the MakeMKV app
and moves them into the library, laid out for the chosen media server. This page records how the
files are read, how they're identified without the disc, and how they're moved. Checked on
2026-12-16. The code is in `src/Extras.Core/Renaming/`, `LibraryWriter.Existing.cs` and
`src/Extras.Cli/MainFlow.Rename.cs`.

## Files as a disc

`RippedFolder.Read` turns each `.mkv` directly in the folder into a `DiscTitle`, so the matchers,
`RipPlan`, the checklist and the confirm tree are the same as for a disc:

| `DiscTitle` field | From the file |
|---|---|
| `Index` | MakeMKV's number in the name (`title_t07.mkv` is 7) when every file has a different one; otherwise the file's place in the list |
| `Duration` | The MKV header's length (TagLib, read only), rounded to whole seconds as MakeMKV reports them |
| `SizeBytes` | The file's size |
| `OutputFileName` | The file's name, shown in the checklist's first column instead of `#` |
| `VideoSize` | The video track's picture size, so a 720x576 file counts as PAL and a second copy of the film is labelled `1080p` |
| `SourceFile`, `Segments`, `Chapters`, `Tracks` | Empty: an MKV doesn't record its playlist or segment map, and audio and subtitle languages can't be changed after ripping |

Files are listed in the order people count (`title_t2` before `title_t10`). Hidden files (the
`._` files a Mac leaves on a NAS share) and files in folders inside it are skipped. A file whose
length can't be read (a rip cut short) is listed as such and left where it is.

The folder's name is MakeMKV's disc label, so `DiscLabel.ToSearchText` turns it into the search
text, as for a disc.

## TheDiscDB without a fingerprint

Without the disc there's no fingerprint, but TheDiscDB's GraphQL API (the same public endpoint as
for a disc) can search films by title:

```graphql
mediaItems(where: { title: { contains: $title }, type: { eq: "Movie" } }, first: 10)
```

`contains` ignores capitals (checked: "terrestrial" finds "E.T. the Extra-Terrestrial"), and the
answer has every disc of every release with each title's length and size, the same fields the
fingerprint lookup asks for. Punctuation does matter: "E T The Extra Terrestrial", from the label
`E_T_THE_EXTRA_TERRESTRIAL`, finds nothing, so when the whole text finds nothing Discern searches
again by its longest word (five letters or more). It searches by the folder's name first, and again
by the film's name once it's picked on dvdcompare.

**Pairing files with a disc's titles** (`TheDiscDbMatcher.PairFiles`): a file pairs with a title of
the same length (within the match tolerance, 2 seconds by default) when the file is at least half
the size TheDiscDB records for it and no more than 3% bigger. Both lengths come from MakeMKV, so they agree.
The sizes don't quite: TheDiscDB records MakeMKV's estimate for the whole title, and the MakeMKV
app leaves out audio and subtitles in other languages by default, so files are usually somewhat
smaller, never bigger. Closest size first, then titles somebody has named, so the film's file pairs
with the title TheDiscDB calls the film rather than an unnamed copy of it.

**When a disc is offered** (`TheDiscDbMatcher.MatchFiles`): at least one file pairs with a named
title, and at least half the files pair with the disc's titles. Unlike a disc scan, the film needn't
be among the files, since only extras may have been ripped. Discs are ranked by files paired, then
named titles paired, then how close the sizes are. Discern shows the best one with Enter to use its
names or D for dvdcompare, as for a disc.

Size is what tells a release's discs apart. In E.T.'s 2022 4K release, the Blu-ray and the 4K disc
share their extras, some within 0.1% of each other's size, but the film is 28.9 GB on one and
58.4 GB on the other, so a film file can only pair with one. A DVD of the same film has the same
lengths and a fraction of the size, so it pairs with neither.

**Not yet checked against real files:** how much smaller than TheDiscDB's size a real MakeMKV app
rip comes out with its default language selection. A film whose other-language tracks are more than
half its size (unlikely; video dominates) wouldn't pair, and dvdcompare would be used instead.

## Moving into the library

The user decided files are moved, not copied. `LibraryWriter.MoveIn` takes a file from outside the
film's folder (or from inside it, but never from staging) with the same rules as a rip: nothing is
replaced (extras get ` (2)`; the film is placed only at its exact name, or replaced only when the
user chose to), and nothing appears under its final name until it's complete.

- **Same drive or share** (`Volumes.Same`: the drive root on Windows; on Mac and Linux the mount
  point, with symbolic links followed): the file is renamed into a new `moving-N` folder in this
  run's staging, then into place. Two instant renames. If it can't be placed, it's renamed back.
  If the app is closed between the two, `Dispose` renames it back; after a force-quit, the next run
  of that film reports it as set aside and never deletes it, since it's the only copy.
- **Another drive or share:** the user is told first how much will be copied and that it takes a
  while, and asked. The file is copied into a new `copy-N` folder in staging, flushed to disk, its
  size checked, then renamed into place, and only then is the original deleted. Stopping part way
  (Ctrl+C, the NAS dropping, closing the app) deletes the partial copy and leaves the original. A
  force-quit leaves the partial copy in staging, which the next run of that film offers to delete
  like an unfinished rip. If the original can't be deleted afterwards, the summary says it's in
  both places.

If the guess about drives is wrong, it's only slower, never unsafe: a "rename" the system turns
into a copy still goes through staging, and the system deletes the original only once its copy is
whole.

Unticked files, and files whose length couldn't be read, stay where they are. The folder they came
from is never deleted; the summary says when nothing is left in it.
