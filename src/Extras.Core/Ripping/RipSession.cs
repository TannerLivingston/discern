using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.Output.MediaServers;
using Extras.Core.Planning;

namespace Extras.Core.Ripping;

public enum RipOutcomeKind
{
    /// <summary>Saved under its planned name, or a numbered one if that was taken.</summary>
    Saved,

    /// <summary>Ripped, but its length didn't match the title asked for, so it was saved with the other extras to check.</summary>
    SavedForChecking,

    Failed,
}

public sealed record RipOutcome(PlannedTitle Title, RipOutcomeKind Kind, string? Path, string? Message);

/// <summary>
/// Rips one planned title at a time: into a fresh staging folder, checked, then moved into
/// place. Every file change goes through <see cref="LibraryWriter"/>.
/// </summary>
public sealed class RipSession(MakeMkvClient makeMkv, int driveIndex, Func<string, TimeSpan?>? readDuration = null)
{
    /// <summary>How far the saved file's length may be from the scanned title's.</summary>
    public static readonly TimeSpan LengthTolerance = TimeSpan.FromSeconds(3);

    private readonly Func<string, TimeSpan?> _readDuration = readDuration ?? MkvDuration.TryRead;

    /// <summary>Which audio and subtitle languages to keep. All of them unless set.</summary>
    public TrackLanguages Languages { get; set; } = TrackLanguages.All;

    /// <summary>The media server the library is for, for the names a rip picks itself (a file to check, a second copy of the film). Jellyfin unless set.</summary>
    public MediaServerProfile Profile { get; set; } = MediaServerProfile.Jellyfin;

    /// <summary>Raw makemkvcon output of the last rip, for the run log.</summary>
    public IReadOnlyList<string> LastOutput { get; private set; } = [];

    /// <summary>
    /// Rips <paramref name="title"/> and saves it at <paramref name="path"/>. Cancelling stops
    /// MakeMKV and throws <see cref="OperationCanceledException"/>; the partial file stays in
    /// staging, which the writer removes when it's disposed. A failed rip's file is deleted
    /// straight away, so trying the title again has the room. Each try rips into a new folder.
    /// </summary>
    public async Task<RipOutcome> RipAsync(
        LibraryWriter writer,
        PlannedTitle title,
        string path,
        bool replaceFilm,
        IProgress<RipProgress>? progress,
        CancellationToken cancellationToken)
    {
        string? folder = null;
        RipOutcome outcome;
        try
        {
            folder = writer.NewTitleFolder(title.Title.Index);
            outcome = await RipIntoAsync(writer, folder, title, path, replaceFilm, progress, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // E.g. the NAS share dropped, so the title's folder couldn't be made or read back.
            outcome = Failed(title, $"Couldn't save to {writer.MovieFolder}. If it's on a NAS or an external drive, check it's still connected.");
        }

        if (outcome.Kind == RipOutcomeKind.Failed && folder is not null)
            writer.ClearTitleFolder(folder);
        return outcome;
    }

    private async Task<RipOutcome> RipIntoAsync(
        LibraryWriter writer,
        string folder,
        PlannedTitle title,
        string path,
        bool replaceFilm,
        IProgress<RipProgress>? progress,
        CancellationToken cancellationToken)
    {
        var index = title.Title.Index;
        var run = await makeMkv.RipTitleAsync(driveIndex, index, folder, progress, cancellationToken, Languages.SelectionRuleFor(title.Title));
        LastOutput = run.Output;

        if (run.TitlesFailed > 0)
            return Failed(title, MakeMkvClient.ExplainFailure(run));

        string staged;
        try
        {
            staged = writer.SingleRipIn(folder);
        }
        catch (LibraryWriteException e)
        {
            return Failed(title, run.TitlesSaved == 0 ? MakeMkvClient.ExplainFailure(run) : e.Message);
        }

        try
        {
            // Titles are numbered by MakeMKV on each run. If the numbering ever shifted, the file
            // would be a different title: don't give it this title's name.
            var expected = title.Title.Duration;
            if (_readDuration(staged) is { } actual && (actual - expected).Duration() > LengthTolerance)
            {
                var checkPath = Path.Combine(writer.MovieFolder,
                    Profile.ExtraPath($"Unidentified title {index} ({Durations.Format(actual).Replace(':', '-')})", ExtraKind.Other) + ".mkv");
                var saved = writer.PlaceAvoidingClash(staged, checkPath);
                return new RipOutcome(title, RipOutcomeKind.SavedForChecking, saved,
                    $"It's {Durations.Format(actual)} long, but title {index} should be {Durations.Format(expected)}, so it wasn't named. Check it and rename it yourself.");
            }

            return title.Role == PlannedRole.Film
                ? PlaceFilm(writer, title, staged, path, replaceFilm)
                : PlaceOther(writer, title, staged, path);
        }
        catch (LibraryWriteException e)
        {
            return Failed(title, e.Message);
        }
        catch (IOException e)
        {
            return Failed(title, $"Couldn't save it: {e.Message}");
        }
    }

    private RipOutcome PlaceFilm(LibraryWriter writer, PlannedTitle title, string staged, string path, bool replaceFilm)
    {
        if (replaceFilm)
            return new RipOutcome(title, RipOutcomeKind.Saved, writer.ReplaceFilm(staged, path), "Replaced the film that was there.");

        if (writer.TryPlaceExactly(staged, path) is { } placed)
            return new RipOutcome(title, RipOutcomeKind.Saved, placed, null);

        // A film file appeared since the plan was checked. Keep both, as versions.
        var label = title.Title.Resolution ?? "Version 2";
        var versionPath = Path.Combine(Path.GetDirectoryName(path)!, Profile.VersionName(Path.GetFileNameWithoutExtension(path), label) + ".mkv");
        var saved = writer.PlaceAvoidingClash(staged, versionPath);
        return new RipOutcome(title, RipOutcomeKind.Saved, saved,
            $"A film was already saved as {Path.GetFileName(path)}, so this one was saved beside it as a version.");
    }

    private static RipOutcome PlaceOther(LibraryWriter writer, PlannedTitle title, string staged, string path)
    {
        var placed = writer.PlaceAvoidingClash(staged, path);
        var note = placed == path ? null : $"{Path.GetFileName(path)} was taken, so it's saved as {Path.GetFileName(placed)}.";
        return new RipOutcome(title, RipOutcomeKind.Saved, placed, note);
    }

    private static RipOutcome Failed(PlannedTitle title, string message) => new(title, RipOutcomeKind.Failed, null, message);
}
