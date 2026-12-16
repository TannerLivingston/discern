# Media servers: how each one wants a film laid out

Discern can save a disc for Jellyfin, Emby, Plex or Kodi. This page records each server's rules,
where they come from, and the choices Discern made where a server gives more than one way. Everything
was checked on 2026-12-15. The code is in `src/Extras.Core/Output/MediaServers/`, one profile per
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

## Not covered yet

- **TV series.** The profile is where a TV layout's rules would go (season folders, `S01E01`
  names, specials), with an `EpisodeLayout` asking it the way `MovieLayout` does. None of the
  servers' TV rules have been researched for this page.
- **One server per library folder.** The setting is global; ROADMAP.md suggested one per library
  folder (one library for Jellyfin, another for Plex).
- **Moving an existing library from one layout to another.**
- **Trailers beside the film.** Emby also takes a trailer saved beside the film as
  `<film>-trailer.ext`; Discern only files trailers in the trailers folder.
