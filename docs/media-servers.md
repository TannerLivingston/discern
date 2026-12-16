# Media servers: how each one wants a film or a TV show laid out

Discern can save a disc for Jellyfin, Emby, Plex or Kodi. This page records each server's rules,
where they come from, and the choices Discern made where a server gives more than one way. The film
rules were checked on 2026-12-15, the TV rules ([TV shows](#tv-shows), below) on 2026-12-16. The code is in `src/Extras.Core/Output/MediaServers/`, one profile per
server; each profile's tests are written from the sources below.

## At a glance

| | Jellyfin | Emby | Plex | Kodi |
|---|---|---|---|---|
| Film | `Title (Year)/Title (Year).mkv` | same | same | same |
| Several cuts on one disc | `Title (Year) - Extended Cut.mkv` beside the film, shown as versions with that label | same, label shown | same, grouped as versions, labelled by picture quality | same; Kodi asks on its next scan whether to keep it as a version |
| Extras | one folder per kind | one folder per kind | one folder per kind | everything in `Extras` |
| Folder names | `behind the scenes`, `deleted scenes`, `featurettes`, `interviews`, `scenes`, `shorts`, `trailers`, `clips`, `other` | `behind the scenes`, `deleted scenes`, `featurettes`, `interviews`, `scenes`, `shorts`, `trailers`, `extras` | `Behind The Scenes`, `Deleted Scenes`, `Featurettes`, `Interviews`, `Scenes`, `Shorts`, `Trailers`, `Other` | `Extras` |
| A kind with no folder | (none) | clips go in `scenes`; other in `extras` | clips go in `Scenes` | (all go in `Extras`) |
| How sure | high (source code) | high (official guide) | fairly high (see below) | high for Kodi 21 and 22 (source code) |

What doesn't change between servers: ripping, naming the titles (TheDiscDB, dvdcompare), the
keyword rules that suggest a kind for each extra (`ExtraClassifier`), the checklist, and
`LibraryWriter`'s rules. The server only decides folder and file names.

Choices common to all four:

- **Folders, not file name suffixes.** Every server here takes extras folders, so suffixes such as
  Plex's `-featurette` aren't used. (A suffix profile could override `ExtraPath`, but
  `LibraryWriter` numbers a clash as `name (2).mkv`, which would land after the suffix.)
- **Cuts are versions beside the film**, named `<folder> - <label>.mkv`. All four group such files
  with the film. Discern saves only inside the film's own folder, which rules out layouts that
  need a folder per cut (Plex editions, below).
- **The server is one setting for the whole app** (`"MediaServer"` in settings.json), asked once at
  the start, changed with S there or `discern --server`. A change only affects new rips; nothing
  already saved is moved.

## Jellyfin

From Jellyfin's source, `Emby.Naming/Common/NamingOptions.cs` (`VideoExtraRules`) and
`Emby.Naming/Video/VideoListResolver.cs`, last read at commit `eaa16a5` (2026-12-08):
<https://github.com/jellyfin/jellyfin/blob/master/Emby.Naming/Common/NamingOptions.cs>

- Extras folders (`ExtraRuleType.DirectoryName`): `trailers`, `backdrops` (theme videos),
  `theme-music`, `behind the scenes`, `deleted scenes`, `interviews`, `scenes`, `samples`,
  `shorts`, `featurettes`, `extras`, `extra`, `other`, `clips`. Discern uses nine of them, one per
  kind.
- Suffixes (`ExtraRuleType.Suffix`) also exist: `-trailer`, `-sample`, `-scene`, `-clip`,
  `-interview`, `-behindthescenes`, `-deleted`, `-deletedscene`, `-featurette`, `-short`,
  `-extra`, `-other`. Not used.
- Versions: files in the film's folder named `<folder> - anything` are grouped as one film with a
  version picker; any other name beside the film shows as a separate film. This is Discern's
  original layout, unchanged (PLAN.md, "Output naming").

## Emby

From Emby's movie naming guide, <https://emby.media/support/articles/Movie-Naming.html>, and its
trailer guide, <https://emby.media/support/articles/Trailers.html>, both read directly:

- Extras folders: `extras`, `specials`, `shorts`, `scenes`, `featurettes`, `behind the scenes`,
  `deleted scenes`, `interviews`, `trailers`. "Nested folders are not supported." All kinds show
  together in the film's Extras row. The guide's example:

  ```
  /Movies
     /Home Alone (1990)
        Home Alone (1990).mkv
        /extras
           deleted-scenes.mkv
        /behind the scenes
           video1.mkv
  ```

- Trailers can also sit beside the film as `<film>-trailer.ext`. Not used.
- Versions: "Multiple versions of the same content must be stored in a single movie folder", each
  beginning with the folder name followed by " - ", and "anything following the dash will be what
  you see in the Emby client app". Up to 8 versions are listed. Examples include
  `300 (2006) - extended edition.mp4` and `300 (2006) - directors cut.mp4`. The guide says the
  feature is meant mainly for qualities of one film and "may have limitations" for cuts.
- Emby lists no `clips` or `other` folder, so Discern puts clips in `scenes` and other extras
  (start-up trailers, titles it couldn't identify) in `extras`. Emby may well accept more names
  than it documents (Jellyfin started from Emby's code), but only documented names are used.

## Plex

Plex's support site (support.plex.tv) refuses automated reading (HTTP 403), so its articles were
read through copies and quotes, each checked against the others:

- Extras: "Local Files for Movie Trailers and Extras",
  <https://support.plex.tv/articles/local-files-for-trailers-and-extras/>. Its eight subfolders,
  `Behind The Scenes`, `Deleted Scenes`, `Featurettes`, `Interviews`, `Scenes`, `Shorts`,
  `Trailers`, `Other`, are quoted from the article on Plex's forum
  (<https://forums.plex.tv/t/local-media-subdirectories/521135>, January 2020), called "the eight
  recognized subdirectories" in another thread
  (<https://forums.plex.tv/t/local-extras-inline-vs-subfolders-which-do-you-prefer/591889>), and
  listed with the matching suffixes (`-behindthescenes`, `-deleted`, `-featurette`, `-interview`,
  `-scene`, `-short`, `-trailer`, `-other`, which must end the file name exactly) in a copy of
  Plex's TV extras rules
  (<https://github.com/WatsonKC/help-files/blob/master/Plex%20File%20Naming%20Rules.md>, 2022).
  A generic `Extras` folder is not recognised. Search-engine extracts of the live article on
  2026-12-15 agree.
- Versions: "Naming and organizing your Movie files",
  <https://support.plex.tv/articles/naming-and-organizing-your-movie-media-files/>. Its example,
  quoted on Plex's forum in May 2026
  (<https://forums.plex.tv/t/confused-by-plex-documentation-around-naming-for-version-and-version-edition/938890>):

  ```
  /Movies
    /Pulp Fiction (1994)
      Pulp Fiction (1994) - 1080p.mkv
      Pulp Fiction (1994) - SD.m4v
  ```

  Plex groups these as one film. Its version list shows each file's picture quality, not the text
  after the dash.
- Editions (`{edition-Director's Cut}` in the folder and/or file name),
  <https://support.plex.tv/articles/multiple-editions/>, show each cut as its own labelled entry.
  **Discern doesn't use them**, because:
  - they need Plex Pass on the server owner's account, and Plex Media Server 1.28.1 or newer
    (Plex's naming article, via search extracts);
  - for local extras, Plex's article says to give each edition its own folder and put the extras in
    whichever one is the "main" edition. With several editions in one folder, none of them shows
    its extras (Plex forum: <https://forums.plex.tv/t/multiple-editions-feedback-suggestions/805155>,
    <https://forums.plex.tv/t/cannot-get-extras-featurettes-to-work-with-multiple-versions-editions-of-a-film/885882>);
  - Discern only saves inside the one film folder (`LibraryWriter`), so a folder per edition would
    mean changing those rules.

  So two cuts on one disc become two versions of one Plex film, extras intact, but the cut's name
  isn't shown in Plex. Offering editions as an option for Plex Pass owners would need a
  second film folder per cut, with the extras kept in one of them.
- Plex has no clips folder, so Discern puts clips in `Scenes`.

How sure: the folder names and the version example each come from several sources that agree,
but not from reading Plex's own pages directly. Someone with Plex should confirm one ripped disc
shows its extras under the right headings, and that two cuts appear as versions.

## Kodi

From Kodi's source (github.com/xbmc/xbmc). Releases on 2026-12-15: 21.3 "Omega" (2025-10-31) is
the current one; 22.0 "Piers" is at release candidate 2 (2026-11-10).

- **Kodi 21 and later add local extras** from a folder named `extras`, in any capitalisation,
  beside the film:
  - Omega: `CFileItem::IsVideoExtras` compares the folder name to `extras` ignoring case
    (<https://github.com/xbmc/xbmc/blob/Omega/xbmc/FileItem.cpp>); `CVideoInfoScanner::AddVideoExtras`
    adds every video below it, subfolders included, to the film found in the same folder
    (<https://github.com/xbmc/xbmc/blob/Omega/xbmc/video/VideoInfoScanner.cpp>,
    <https://github.com/xbmc/xbmc/blob/Omega/xbmc/filesystem/Directory.cpp>).
  - Each extra is named by its path below the extras folder, minus the extension
    (`GenerateVideoExtra` in
    <https://github.com/xbmc/xbmc/blob/Omega/xbmc/video/dialogs/GUIDialogVideoManagerExtras.cpp>).
    So `Extras/Deleted Scenes/Hel's Gate Open.mkv` would show as "Deleted Scenes/Hel's Gate Open".
    Kodi has no kinds of extra, so **Discern puts every extra straight in `Extras`**, where it shows
    by its own name.
  - Piers (22) also takes `Bonus Disc(s)`, `Bonus Content` and `Bonus Feature(s)`
    (`VIDEO_EXTRAS_FOLDER_REGEXP`, case-insensitive, in
    <https://github.com/xbmc/xbmc/blob/Piers/xbmc/video/VideoFileItemClassify.cpp>), and only adds
    extras when the source is set to "Movies are in separate folders that match the movie title"
    (`settings.parent_name` in
    <https://github.com/xbmc/xbmc/blob/Piers/xbmc/video/VideoInfoScanner.cpp>). Discern always saves
    each film in its own folder, so that setting can be turned on.
  - Extras are skipped when Kodi's "Ignore video extras on scan" setting is on.
  - Kodi's wiki (<https://kodi.wiki/view/Video_extras>, refused automated reading; seen through
    search extracts) says the extras folder must sit beside the film's file, and mentions a Kodi 21
    bug with file hashes that may stop extras being scanned, fixed for 22.
  - **Kodi 20 and older don't show local extras** (the code above arrived in 21). How their scanner
    treats an `Extras` folder wasn't checked.
- **Versions** are kept in Kodi's library, not in file names (Kodi 21). When Kodi scans a second
  file of a film it already has (which a `<folder> - Extended Cut.mkv` beside the film is, when
  films are in their own folders), it asks whether to make it a version
  (`ProcessVideoVersion` in
  <https://github.com/xbmc/xbmc/blob/Omega/xbmc/video/dialogs/GUIDialogVideoManagerVersions.cpp>),
  unless "Ignore video versions on scan" is on. Versions can also be set by hand ("Manage versions").
  Kodi 22 adds an edition in the file name, `[edition=Director's Cut]`, and can merge versions
  without asking. Not used, since 22 isn't released; worth revisiting once it is.

How sure: high for the extras folder in Kodi 21 and 22, read from source. The version prompt was
read from source, not tried.

## TV shows

A TV disc is saved inside the show's folder, `Show (Year)`, in the library folder chosen for TV
shows. The code is `EpisodeLayout` (`src/Extras.Core/Output/EpisodeLayout.cs`), asking each
profile's TV rules (`SeasonFolder`, `EpisodeCode`, `EpisodeName`, `SeasonExtras`, `TvExtrasNote`);
the tests are `TvLayoutTests`, written from the examples below.

### At a glance

| | Jellyfin | Emby | Plex | Kodi |
|---|---|---|---|---|
| Show folder | `Show (Year)` | same | same | same |
| Season folder | `Season 01` | same | same | same (Kodi reads the season from the file name) |
| Episode | `Show (Year) S01E03 Title.mkv` | same | `Show (Year) - S01E03 - Title.mkv` | `Show (Year) S01E03 Title.mkv` |
| Title not known | `Show (Year) S01E03.mkv` | same | `Show (Year) - S01E03.mkv` | same as Jellyfin |
| Two episodes in one title | `S01E03-E04` | `S01E03-E04` | `S01E03-E04` | `S01E03E04` |
| Specials | `Season 00`, `S00E01` | same | same | same |
| A TV disc's extras | the season's folder if the disc is one season, else the show's | same | always the show's folder | the show's `Extras` folder, not shown by Kodi |
| Extras folder names | as for films | as for films | as for films | `Extras` |
| How sure | high (docs and source) | high (official guide) | fairly high (copies of Plex's articles) | high for episodes (source); extras aren't shown |

Choices common to all four:

- **Episode titles are kept in the file name** when known (from TheDiscDB or TVmaze). Every server
  reads the season and episode from `S01E03` and treats the rest as optional, and the title makes
  the folder readable. Jellyfin's and Kodi's patterns only read a second episode from `-E04`, `E04`
  or `-04` straight after the code, and Discern always puts a space there, so a title such as
  "24 Hours" isn't taken for an episode number. (Plex's own scanner wasn't checked for this.)
- **The year is in the show folder and every file name**, as Plex recommends for its TV agent and
  Jellyfin's examples show. It tells a show from its remake.
- **Specials go in `Season 00`**, which all four read as specials (Emby and Plex also take
  `Specials`). Discern only puts a title there when TheDiscDB says season 0 or the user types it:
  TVmaze doesn't number specials, so they're never guessed.
- **Extras keep the film extras' folder names and kinds**, since every server takes the same
  folders inside a show. When all the disc's episodes are from one season, the extras go in that
  season's folder on servers that show season extras (Jellyfin, Emby), so they appear with that
  season. A disc of several seasons, or no episodes, keeps them in the show's folder.
- **The writer is started on the show's folder**, with season folders and extras folders inside it,
  so `LibraryWriter`'s rules (no replacing, staging in the show's own `.ripping` folder, cleanup)
  are unchanged.
- **An episode counts as already saved** when any video in its season's folder has its `SxxEyy`
  (or `1x03`) in the name, whatever the rest of the name says, so earlier rips by other tools count
  too.

### Jellyfin

From Jellyfin's TV guide, <https://jellyfin.org/docs/general/server/media/shows/>, read directly,
and its source at commit `27d2979` (2026-12-15):

- Show folder `Series Name (year)`, year optional; season folders "should be named `Season *`",
  padded (`Season 05`), never `S01`. Mixing episodes beside season folders isn't supported.
- Episodes, with or without titles: `Series Name A (2021) S01E01 Title.avi`, `Series Name B S01E01.mkv`.
  `Emby.Naming/Common/NamingOptions.cs`'s first `EpisodeExpressions` entry reads `S01E01` anywhere
  in the name; `TvLayoutTests` runs it on Discern's names.
- Several episodes in one file: `Series Name A S01E01-E02.mkv`, shown as one entry. The last
  `MultipleEpisodeExpressions` entry reads `-E02`; tested the same way.
- Specials: "Show specials can be added in the `Season 00` folder." (`SeasonPathParser.cs` also
  takes `specials` as season 0.)
- Extras: the same folder names as for films (`behind the scenes`, `deleted scenes`, `interviews`,
  `scenes`, `samples`, `shorts`, `featurettes`, `clips`, `other`, `extras`, `trailers`, …), in the
  series folder or a season folder; the guide's examples include `Season 1/trailers`.

### Emby

From Emby's TV naming guide, <https://emby.media/support/articles/TV-Naming.html>, read directly:

- `Series (year)\Season #\Episode`; the year "helps tremendously with rebooted series".
- Episodes such as `show name S01E01 Episode Name.ext` (the guide says the name "should contain
  the show name, the season and the episode number").
- Several episodes: `S01E02E03 episode name.ext` or `S01E02-E03 episode name.ext`, all in one
  season. Discern uses the second.
- Specials: a season folder named `Season 0`, `Season 00` or `Specials`, e.g. `Glee S00E01.mp4`.
- Extras: the film extras folders (`extras`, `specials`, `shorts`, `scenes`, `featurettes`,
  `behind the scenes`, `deleted scenes`, `interviews`, `trailers`) at series level
  (`Fawlty Towers/interviews`) or season level (`Season 2/specials`). Emby has no clips or other
  folder, so, as for films, clips go in `scenes` and other extras in `extras`.

### Plex

support.plex.tv refuses automated reading (HTTP 403), so these are from copies:

- "Naming and organizing your TV show files",
  <https://support.plex.tv/articles/naming-and-organizing-your-tv-show-files/>, read through the
  Internet Archive's copy of 2026-01-08. It recommends the year in folder and file names for the
  Plex TV Series agent, e.g. `/Band of Brothers (2001)/Season 01/Band of Brothers (2001) - s01e01 - Currahee.mkv`;
  "use the English word Season"; specials "are always part of season zero" in `Season 00` or
  `Specials`; several episodes in one file as `ShowName – sXXeYY-eZZ – Optional_Info.ext`, e.g.
  `s02e18-e19`, which "will show up individually … but playing any of the represented episodes will
  play the full file". Text after the episode code is optional (and used as a matching hint).
- "Local Files for TV Show Trailers and Extras",
  <https://support.plex.tv/articles/local-files-for-tv-show-trailers-and-extras/>, read through a
  copy on GitHub (<https://github.com/WatsonKC/help-files/blob/master/Plex%20File%20Naming%20Rules.md>,
  last modified 2022-12-05 per the copy) and Plex forum threads. Show extras go in
  `TV Show (Release Date)/Extra_Directory_Type/Descriptive_name.ext`, with the same eight folder
  names as films (`Behind The Scenes`, `Deleted Scenes`, `Featurettes`, `Interviews`, `Scenes`,
  `Shorts`, `Trailers`, `Other`). Its table of apps says Plex Web, the desktop app, Apple TV and
  Android TV don't show season extras, so **a TV disc's extras always go in the show's folder**.
  Local TV extras need the Plex TV Series agent (the default).

How sure: fairly high. The episode rules come from the article itself (an archived copy); the extras
rules from a 2022 copy that forum posts agree with. Plex reads `s01e01` in either case, so Discern
writes `S01E01` like the other servers.

### Kodi

From Kodi's source (github.com/xbmc/xbmc, Omega and Piers branches, read 2026-12-16); Kodi's wiki
(<https://kodi.wiki/view/Naming_video_files/TV_shows>) refuses automated reading, so its examples
come from search extracts:

- Episodes: `m_tvshowEnumRegExps` in `xbmc/settings/AdvancedSettings.cpp` reads `s01e03`
  (any case) at the start of what's left of the name; `TvLayoutTests` runs it on Discern's names.
  The season comes from the file name, so the season folder is only for tidiness.
- Several episodes in one file: the wiki's example is `Angel (1999) S01E01E02E04.mkv`; after the
  first number, `m_tvshowMultiPartEnumRegExp` (`^[-_ex]+([0-9]+…)`, case-insensitive) reads each
  following `E02`. Discern writes `S01E03E04`.
- Specials: season 0 (`S00E01`), in `Season 00`.
- **Extras aren't shown for TV shows.** `CVideoInfoScanner::AddVideoExtras` only looks up a film
  (`CONTENT_MOVIES`) on Omega, and Piers only adds extras for films. So a TV disc's extras are saved
  in the show's `Extras` folder, where other apps can play them, and the checklist says Kodi won't
  show them. The scanner does look through every folder of a show for episodes, so an extra named
  like an episode (`… S01E02 …`, `… 1x02 …`, `Part 2`) could be taken for one; Discern's own extra
  names come from TheDiscDB and dvdcompare-style titles, and the user sees each before ripping.
  (A `.nomedia` file in the `Extras` folder would make Kodi skip it; not written, since only
  `LibraryWriter` writes in the library and it only places rips.)

How sure: high for episode names, read from the scanner's own patterns. Not tried in Kodi itself.

### Telling a TV disc from a film

- TheDiscDB says what the disc is: an entry whose type is `Series` is a TV disc.
- Otherwise the library folder decides. Each library folder is remembered as holding films or TV
  shows (`"LibraryKinds"` in settings.json), asked the first time a folder is used, with a guess
  from its name (`tv`, `shows`, `series` or `television` mean TV shows). It's changed from the list
  of library folders (F at the start, or `discern --library`).
- The media server stays one setting for the whole app.

### Naming episodes without TheDiscDB: TVmaze

TVmaze (<https://www.tvmaze.com/api>, read 2026-12-16) is free and needs no key. Its terms, and how
Discern follows them:

- **Licence: CC BY-SA.** Use is allowed "as long as TVmaze is properly credited as source and your
  usage complies with the ShareAlike provision". Discern shows "Show and episode names from TVmaze
  (tvmaze.com), shared under CC BY-SA." when the show is picked and above the checklist. Discern
  doesn't publish or share TVmaze's data; the names only end up in the user's own file names.
- **Rate limit: at least 20 calls every 10 seconds per address**, with HTTP 429 when exceeded.
  Discern makes about three calls per disc, spaces them at least half a second apart, and on a 429
  waits (5 seconds, or what `Retry-After` says) and tries twice more before saying so.
- **Caching:** TVmaze caches its answers for an hour. Discern keeps them on disk for a day in its
  cache folder (`tvmaze-*.json`), like the dvdcompare and TheDiscDB answers; empty answers aren't
  kept.
- **User agent:** TVmaze asks for one; Discern sends `Discern/0.1`, nothing about the user.
- **Running times aren't used to match**: TVmaze gives the broadcast slot (60 for a 43-minute
  episode). They're only a rough check: a warning when the disc's episodes are under half or over
  one and a half times the slot.

How the episodes are found, in `EpisodeMatcher.Assign`: titles under 5 minutes are left out; a
play-all (made of other titles' segments, or as long as two or more other titles in a row, to within
2 seconds a title) is marked and unticked; the episodes are then the biggest group of titles within
30% of each other's length (biggest by total running time, so four 22-minute episodes beat six
10-minute featurettes). They're numbered in disc order (MakeMKV's title order) from the first
episode of the season not already saved, which the user can change in the checklist.

## Not covered yet

- **One server per library folder.** The setting is global; ROADMAP.md suggested one per library
  folder (one library for Jellyfin, another for Plex). Whether a folder holds films or TV shows is
  remembered per folder, though.
- **Moving an existing library from one layout to another.**
- **Trailers beside the film.** Emby also takes a trailer saved beside the film as
  `<film>-trailer.ext`; Discern only files trailers in the trailers folder.
- **Episode extras** (Plex's `S01E01 - Title-deleted.mkv`, Jellyfin's and Emby's per-episode
  folders): a disc's extras are filed with the season or the show, never with one episode.
- **Date-based shows** (`Show - 2011-11-15`) and absolute (anime) numbering: episodes are always
  numbered by season.
- **Plex editions and Kodi 22's `[edition=…]`** for TV: not used.
