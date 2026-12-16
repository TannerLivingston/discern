using Extras.Core.Output;
using Extras.Core.Output.MediaServers;
using Extras.Core.Planning;
using Extras.Core.Ripping;

namespace Extras.Core.Renaming;

/// <summary>
/// Moves files ripped earlier into the film's folder under their planned names, one at a time.
/// The counterpart of <see cref="RipSession"/> for files that already exist: same outcomes, same
/// rules for the film, and every file change goes through <see cref="LibraryWriter.MoveIn"/>.
/// </summary>
/// <param name="folder">Where the files are now.</param>
/// <param name="copy">True when they're on another drive or share from the library, so each is copied, then the original deleted (see <see cref="Volumes.Same"/>).</param>
public sealed class MoveSession(RippedFolder folder, bool copy)
{
    /// <summary>The media server the library is for, for the name of a second copy of the film. Jellyfin unless set.</summary>
    public MediaServerProfile Profile { get; set; } = MediaServerProfile.Jellyfin;

    public bool Copies => copy;

    /// <summary>
    /// Moves <paramref name="title"/>'s file to <paramref name="path"/>. A film whose name is taken
    /// by then is saved beside it as a version, as for a rip. Stopping during a copy throws
    /// <see cref="OperationCanceledException"/>, and the file stays where it was.
    /// </summary>
    public RipOutcome Move(
        LibraryWriter writer,
        PlannedTitle title,
        string path,
        bool replaceFilm,
        IProgress<long>? copied = null,
        CancellationToken cancellationToken = default)
    {
        var source = folder.FileFor(title.Title).Path;
        try
        {
            if (title.Role != PlannedRole.Film)
                return Saved(title, writer.MoveIn(source, path, ExistingFilePlacement.AvoidingClash, copy, copied, cancellationToken)!, path);

            if (replaceFilm)
            {
                var replaced = writer.MoveIn(source, path, ExistingFilePlacement.ReplacingFilm, copy, copied, cancellationToken)!;
                return Saved(title, replaced, path, "Replaced the film that was there.");
            }

            if (writer.MoveIn(source, path, ExistingFilePlacement.Exactly, copy, copied, cancellationToken) is { } placed)
                return Saved(title, placed, path);

            // A film file appeared since the plan was checked. Keep both, as versions.
            var label = title.Title.Resolution ?? "Version 2";
            var versionPath = Path.Combine(Path.GetDirectoryName(path)!, Profile.VersionName(Path.GetFileNameWithoutExtension(path), label) + ".mkv");
            var version = writer.MoveIn(source, versionPath, ExistingFilePlacement.AvoidingClash, copy, copied, cancellationToken)!;
            return Saved(title, version, versionPath, $"A film was already saved as {Path.GetFileName(path)}, so this one was saved beside it as a version.");
        }
        catch (LibraryWriteException e)
        {
            return Failed(title, e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Failed(title, $"Couldn't move it: {e.Message}");
        }
    }

    private static RipOutcome Saved(PlannedTitle title, MovedInFile moved, string planned, string? note = null)
    {
        var notes = new List<string>();
        if (note is not null)
            notes.Add(note);
        else if (!string.Equals(moved.Path, planned, StringComparison.Ordinal))
            notes.Add($"{Path.GetFileName(planned)} was taken, so it's saved as {Path.GetFileName(moved.Path)}.");
        if (moved.OriginalLeft)
            notes.Add("It was copied, but the original couldn't be deleted, so it's still in the old folder too.");
        return new RipOutcome(title, RipOutcomeKind.Saved, moved.Path, notes.Count == 0 ? null : string.Join(" ", notes));
    }

    private static RipOutcome Failed(PlannedTitle title, string message) => new(title, RipOutcomeKind.Failed, null, message);
}
