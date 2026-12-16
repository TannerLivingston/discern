# Adding discs to TheDiscDB

Everything learned so far about helping Discern's users add discs to TheDiscDB, and where the
feature stands. Read this before changing anything in this area.

Researched on 2026-12-15 from TheDiscDB's source (`thediscdb/web` at commit `ac6377a`, 2026-12-13)
and its live site. Paths below in `code/...` are in that repository.

## Where it stands

**Built: a pointer to the site** (`src/Extras.Cli/MainFlow.Contribute.cs`). After a rip, Discern
asks "Open TheDiscDB in your browser?" (Open it, Not now, Don't ask again) when all of these hold:

- TheDiscDB answered the lookup at the start by saying it doesn't have the disc
  (`DiscLookup.NotInTheDiscDb`). Not when the lookup failed, the disc couldn't be fingerprinted,
  or the user chose dvdcompare over TheDiscDB's names.
- At least one title was saved, or was already in the library.
- The rip wasn't stopped.
- `OfferTheDiscDbContributions` is true in settings.json. "Don't ask again" sets it to false.

It tells the user what the site needs (a GitHub account, the disc's case, the disc left in the
drive) and opens https://thediscdb.com/contribute. The site does everything else. Nothing is sent
from Discern.

**Anything more is on hold until about March 2027** (the owner's decision, 2026-12-15). Helping
more than opening the page depends on TheDiscDB's maintainers (see
[Questions for TheDiscDB's maintainers](#questions-for-thediscdbs-maintainers)). Until then, don't:

- Drive TheDiscDB's site from Discern or a browser script (bookmarklet, extension, automation).
  Its contribution API is undocumented and internal, any change on the site would break it, and
  it would act through the user's signed-in session on someone else's site.
- Post to TheDiscDB's Engram endpoint. Discern would be posing as another app, the endpoint has
  no field for names, and it's marked as due for API keys.
- Open a pre-filled film search (`/contribute/movie?q=...`) instead of `/contribute`. It skips
  the disc-first start, so the disc has to be added later in a less direct way.

## How TheDiscDB takes contributions

### The disc-first flow

The live configuration has `Contributions:DiscFirstFlow` true and `DiscScanMode` "Default"
(`code/TheDiscDb/appsettings.json`, passed to the browser by `code/TheDiscDb/WasmConfigMiddleware.cs`).
The pages are in `code/TheDiscDb.Client/Pages/Contribute/`.

1. **Select a disc** (`/contribute`, `DiscScanStart.razor.cs`). A folder picker opens and the
   user picks the disc. Chrome and Edge read it directly; Safari and Firefox get a fallback
   folder chooser (`DiscFolderPickerFallback`). Only the files that describe the disc's layout
   (IFO, MPLS, CLPI) are read, never the video. The site works out the content hash, the same
   fingerprint Discern looks up, and keeps the scan in browser storage. No sign-in yet.
2. **Hash check.** A disc already in TheDiscDB goes to `/contribute/disc/<hash>/releases` to
   reuse it. Otherwise the site builds an Optical Disc Manifest (`.odm.json`) and goes to
   `/contribute/movie?discHash=<hash>`.
3. **Find the title** (`IdentifyTitle.razor.cs`): search TMDB, or paste a TMDB ID.
4. **Sign in** (`/Account/Login?ReturnUrl=/contribute/resume?draft=<id>`). The site then picks up
   where the user was.
5. **Release details** (`ReleaseDetailInput.razor`). UPC/EAN, release date, front cover, release
   title and release slug are required; the site suggests the title and slug. ASIN, back cover,
   locale and region are optional. Saving creates the contribution and the disc (`CreateContribution`
   and `CreateDisc`) and goes to `/contribution/<id>/discs/<discId>/identify`.
6. **Identify Disc Items** (`IdentifyDiscItems.razor`). A grid of the scanned titles (chapters,
   size, length, segment map, playlist, name, type) with a search box and no import. Each title
   is named in a dialog: type, Title (required) and Description (optional). Each is saved on its
   own by the signed-in `AddItemToDisc` mutation (contribution and disc ids, name, type,
   description, duration, size, chapter count, segment count, segment map, source playlist,
   season, episode).
7. **Submit,** after adding any other discs in the set. Volunteers review it before it's published.

The types, in the order the site offers them: MainMovie, Episode, Extra, DeletedScene, Trailer,
Featurette, Interview, Scene, Music, Short, Other. Discern's `KnownTitle.Types` holds the same
list with the site's labels, and `TheDiscDbMatcher.KindFor` turns them into Jellyfin folders when
ripping a disc TheDiscDB knows.

New contributions don't use a MakeMKV log. The "Advanced: MakeMKV log" upload
(`AdvancedMakeMkvUpload.razor`) remains for older contributions and boxsets; for those, the site
asks for `makemkvcon --minlength=0 --robot info disc:N`. TheDiscDB's own `thediscdb-scan`
command-line tool makes the same `.odm.json` file as the browser.

### Signing in

- **Every contribution needs a signed-in account:** a new release, adding a missing disc to an
  existing release, suggesting an edit to a listed disc (`EditSuggestionService.SubmitAsync`
  needs a user id), and finishing an Engram submission.
- **GitHub is the only sign-in on the live site** (checked 2026-12-15). `code/TheDiscDb/Program.cs`
  also supports Microsoft and Google, each added only when its keys are configured, and neither
  is switched on. This is the biggest hurdle for Discern's users, most of whom won't have a
  GitHub account.

### What a link can carry

| Route | Values it reads from the link |
|---|---|
| `/contribute` | none |
| `/contribute/{movie or series}` | `q` (fills in the film search), `discHash`, `boxsetId` |
| `/contribute/{movie or series}/{tmdbId}` | `discHash`, `boxsetId`, `fromMatches` |
| `/contribute/disc/{hash}` | `boxsetId`; forwards to `/contribute/movie?discHash=...` |
| `/contribute/disc/{hash}/releases` | `boxsetId` |
| `/contribute/discid` | `media`, `boxset`, `release`, `disc`, `index`, `returnUrl` |
| `/contribute/resume` | `draft` |
| `/contribute/engram/{releaseId}` | none |
| `/contribute/add-discs/{movie or series}/{slug}/{releaseSlug}` | none |
| `/contribute/my` | `status`, `page`, `count`, `discard` |
| `/contribution/{id}/discs/{discId}/identify` | none |

A `discHash` only helps in the browser that scanned the disc, or with a scan saved to the user's
account. In a route, a 32-character hex hash is used as it is, lowercased; any other hash becomes
`manual-` followed by its UTF-8 bytes in hex (`DiscScanDraft.EncodeHashForRoute`). Nothing in a
link can fill in release details or title names.

### APIs

- **Contribution mutations need the signed-in browser session.** API keys exist (sent as
  `Authorization: ApiKey <key>`), but only admins can create them (`GenerateApiKey` is
  `[Authorize("Admin")]`).
- **Two upload routes skip sign-in:** `/api/contribute/{contributionId}/discs/{discId}/logs` and
  `/manifest` (`code/TheDiscDb/Endpoints/ContributionEndpoints.cs`). They only reach a
  contribution a signed-in user has already created, and only a new-release one; existing-release
  contributions need their owner.
- **Engram's route** (`code/TheDiscDb/Endpoints/EngramEndpoints.cs`, under `/api/engram`):
  `POST disc`, `disc/{contentHash}/logs/scan` and `release/{releaseId}/images/front` and `/back`,
  marked "TODO: Add API key authentication". Each title carries a type, season, episode and
  source file, but no name. The user then finishes at `/contribute/engram/<releaseId>`
  (`code/TheDiscDb/Components/Pages/Contribute/EngramDetails.razor.cs`, signed in): they confirm
  the release details, and the contribution is created with an item for each title Engram
  flagged, matched to the scan log by segment map and then title number, and named after its
  source file or playlist. This is the closest thing on TheDiscDB to what Discern would want.

### MakeMKV logs

- TheDiscDB's `LogParser` reads only `#`, `DRV`, `MSG`, `TCOUNT`, `CINFO`, `TINFO` and `SINFO` lines.
- `LogParser.CleanLogs` hides the drive's name in `DRV` lines and in messages 1004, 2003 and 3338.
  It misses message 2010 ("Optical drive ... opened in OS access mode"), which carries the drive's
  name too, and on some drives that includes a serial number.

### How well the browser scan matches MakeMKV

TheDiscDB's own audit (`docs/audits/2026-10-30-disc-scan-parity/README.md` in its repository)
compared browser scans with MakeMKV logs. Of 3,339 titles contributors marked worth keeping, the
scan had 3,234 (96.86%). So now and then a title Discern ripped may be missing from the identify
page, or look different there.

## The fuller version that was set aside

Built on 2026-12-15 and removed before it was committed, so it isn't in git history. It's
described here so it can be rebuilt. After the rip, it:

- listed each confirmed title once, in MakeMKV's order: titles saved under their names, plus any
  already in the library. Each row had the playlist, length, size, TheDiscDB type and a readable
  name to identify it by on the site.
- showed the site's steps, and saved them with the list in
  `Documents/Discern/TheDiscDB/<Film (Year)> - <volume label>/names for TheDiscDB.txt`. Enter
  opened the site.
- on L, scanned the disc again with minimum length 0 and saved MakeMKV's log, cleaned, for the
  "Advanced: MakeMKV log" upload. The disc-first flow made this unnecessary for new contributions.

The rules it worked out, worth reusing:

- **Types.** The film is a MainMovie named for its cut, or else the film. Another cut is a
  MainMovie named for the cut. A second copy of the film kept beside one already saved (labelled
  by its resolution) is a MainMovie named like the original. Extras take their type from their
  Jellyfin folder:
  - deleted scenes, trailers, interviews, scenes, shorts and other become DeletedScene, Trailer,
    Interview, Scene, Short and Other;
  - start-up trailers, which Discern keeps in the other folder, become Trailer;
  - featurettes, behind the scenes and clips become plain Extra. Featurettes is only Discern's
    default folder, so it says nothing about the title, and TheDiscDB has no type for the other two.

  Extras with no name, or a placeholder name like "Title 12", are left out.
- **Names as people read them, not file names.** First choice: what the user typed, before it was
  made safe for a file name ("Marketing E.T." keeps its final dot, "Part 1: The Shark" its
  colon). Second: dvdcompare's listed title with only its wording tidied, unless dvdcompare lost
  letters in it. Last: the file name. This needed a `PlannedTitle.TypedName` property, and
  `FileNamer.CleanTitle` split into a wording step and a file-safe step.
- **Format.** DVD from the disc's layout, UHD if any title is 2160p, otherwise Blu-ray.
- **Sizes.** Use MakeMKV's own text (`TINFO` attribute 10) rather than working it out. MakeMKV
  mostly cuts sizes down to one decimal place, but not always: 471.0996 MB shows as 471.1 MB,
  while 49.3652 MB shows as 49.3 MB.
- **The minimum-length-0 scan** numbers titles differently from Discern's normal scan (which
  skips titles under 10 seconds), so it must never be used for ripping.
- **Log cleaning before saving.**
  - Keep only the line types TheDiscDB reads.
  - Replace with `***`: every drive name (from the `DRV` lines) wherever it appears, the device
    path in `DRV` lines, and the hidden values in messages 1004, 2003 and 3338.
  - Turn the home folder into `~`.

## Questions for TheDiscDB's maintainers

Contact: `web@thediscdb.com`, or a discussion at https://github.com/orgs/TheDiscDb/discussions.

- Are app-assisted contributions welcome, and is there a volume they'd want them kept under?
- Would they switch on the Google and Microsoft sign-in their code already supports?
- Could Discern use a route like Engram's, with a name per title and its own API key? Failing
  that, a way to paste a list into the identify page would help.
- For extras with no clear type, is plain "Extra" right, or would they prefer "Featurette"?
- Worth telling them: `CleanLogs` misses the drive's name in message 2010.

With a route like Engram's, Discern could send the confirmed names (only with the user's OK) and
open a link straight to a contribution ready to review and submit.

## When picking this up again

1. Check whether TheDiscDB has changed since commit `ac6377a`: the contribute pages, the sign-in
   options, and the Engram and contribution endpoints.
2. Get the maintainers' answers before building more.
3. Try the disc-first flow on a real disc TheDiscDB doesn't have.
4. Rebuild from [the fuller version](#the-fuller-version-that-was-set-aside) as far as the
   answers allow.

**Privacy.** MakeMKV's output can contain the drive's name and serial number, device paths and the
user's home folder. Never commit real ones in fixtures, tests or docs; use made-up values instead,
such as `BD-RE EXAMPLE DRIVE SERIAL12345`.
