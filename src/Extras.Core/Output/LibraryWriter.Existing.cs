namespace Extras.Core.Output;

/// <summary>How a file brought in from outside the library takes its place (see <see cref="LibraryWriter.MoveIn"/>).</summary>
public enum ExistingFilePlacement
{
    /// <summary>At its name, or " (2)", " (3)" and so on if that's taken: for extras and labelled versions of the film.</summary>
    AvoidingClash,

    /// <summary>At exactly its name, or not at all if that's taken: for the film.</summary>
    Exactly,

    /// <summary>In place of the film that's there, which the user has chosen to replace.</summary>
    ReplacingFilm,
}

/// <summary>A file brought into the library.</summary>
/// <param name="Path">Where it is now.</param>
/// <param name="Copied">It was on another drive or share, so it was copied and then the original deleted.</param>
/// <param name="OriginalLeft">It was copied, but the original couldn't be deleted afterwards, so it's still where it was too.</param>
public sealed record MovedInFile(string Path, bool Copied, bool OriginalLeft);

/// <summary>
/// Bringing in files from outside the library, e.g. ones ripped earlier with the MakeMKV app,
/// with the same rules as rips: nothing in the library is replaced (except the film, when the
/// user chose to), and nothing appears under its final name until it's complete.
/// <list type="bullet">
/// <item>On the same drive or share as the film's folder, the file is renamed into this run's
/// staging, then into place: two instant renames. If it can't be placed, it's renamed back.</item>
/// <item>From another drive or share, it's copied into this run's staging, and only once the copy
/// is complete and on disk is it renamed into place and the original deleted. If the copy is cut
/// short (Ctrl+C, the NAS dropping, the app being closed), the partial copy is deleted and the
/// original is untouched. A force-quit leaves the partial copy in staging, which the next run
/// offers to delete like an unfinished rip.</item>
/// </list>
/// </summary>
public sealed partial class LibraryWriter
{
    /// <summary>Staging for a file renamed in from the same drive: the only copy, so never cleaned up as unfinished.</summary>
    internal const string MovingFolderPrefix = "moving-";

    /// <summary>Staging for a file being copied in from another drive: a copy, so safe to delete if unfinished.</summary>
    internal const string CopyFolderPrefix = "copy-";

    /// <summary>Files renamed into staging from the same drive, and where each came from.</summary>
    private readonly Dictionary<string, string> _movedIn = new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _movingFolders = [];

    /// <summary>How much is copied at a time, between progress reports and checks for stopping. Smaller in tests.</summary>
    internal int CopyBufferSize { get; set; } = 4 * 1024 * 1024;

    /// <summary>
    /// Moves <paramref name="source"/>, a file outside the film's folder or anywhere in it but its
    /// staging, to <paramref name="path"/> in the film's folder. Returns null, with the file left
    /// where it was, when <paramref name="placement"/> is <see cref="ExistingFilePlacement.Exactly"/>
    /// and that name is taken.
    /// </summary>
    /// <param name="copy">
    /// True when the file is on another drive or share (see <see cref="Volumes.Same"/>): it's copied
    /// into staging first, reporting the bytes copied to <paramref name="copied"/>, and the original
    /// deleted once the copy is in place. False renames it; if the system copies instead, the
    /// original still goes only once the file is whole in staging.
    /// </param>
    /// <exception cref="OperationCanceledException">Stopped during the copy: the partial copy is gone and the original untouched.</exception>
    public MovedInFile? MoveIn(
        string source,
        string path,
        ExistingFilePlacement placement,
        bool copy,
        IProgress<long>? copied = null,
        CancellationToken cancellationToken = default)
    {
        string original, target;
        lock (_gate)
        {
            ThrowIfClosed();
            original = CheckOriginal(source);
            target = CheckTarget(path);
            if (placement == ExistingFilePlacement.Exactly && Taken(target))
                return null;
        }

        var bytes = new FileInfo(original).Length;
        var staged = copy ? CopyIntoStaging(original, copied, cancellationToken) : MoveIntoStaging(original);

        string? placed;
        try
        {
            placed = placement switch
            {
                ExistingFilePlacement.AvoidingClash => PlaceAvoidingClash(staged, target),
                ExistingFilePlacement.Exactly => TryPlaceExactly(staged, target),
                _ => ReplaceFilm(staged, target),
            };
        }
        catch
        {
            PutBack(staged, copy);
            throw;
        }

        if (placed is null)
        {
            PutBack(staged, copy);
            return null;
        }

        if (!copy)
        {
            lock (_gate)
                _movedIn.Remove(staged);
            return new MovedInFile(placed, Copied: false, OriginalLeft: false);
        }

        // The copy is in place and whole: only now does the original go.
        if (new FileInfo(placed).Length != bytes)
            return new MovedInFile(placed, Copied: true, OriginalLeft: true);
        try
        {
            File.Delete(original);
            return new MovedInFile(placed, Copied: true, OriginalLeft: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new MovedInFile(placed, Copied: true, OriginalLeft: true);
        }
    }

    /// <summary>Renames the file into a new folder in this run's staging.</summary>
    private string MoveIntoStaging(string original)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var folder = NewStagingFolder(MovingFolderPrefix);
            _movingFolders.Add(folder);
            var staged = Path.Combine(folder, Path.GetFileName(original));
            try
            {
                MoveFile(original, staged);
            }
            catch
            {
                DeleteIfEmpty(folder);
                throw;
            }

            _movedIn[staged] = original;
            return staged;
        }
    }

    /// <summary>
    /// Copies the file into a new folder in this run's staging, and makes sure it's all on disk.
    /// The lock isn't held meanwhile, so closing the app isn't held up by a long copy; the copy
    /// stops at the next chunk instead.
    /// </summary>
    private string CopyIntoStaging(string original, IProgress<long>? copied, CancellationToken cancellationToken)
    {
        string folder;
        lock (_gate)
        {
            ThrowIfClosed();
            folder = NewStagingFolder(CopyFolderPrefix);
            _titleFolders.Add(folder);
        }

        var staged = Path.Combine(folder, Path.GetFileName(original));
        try
        {
            using (var from = new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.SequentialScan))
            using (var to = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1))
            {
                var buffer = new byte[CopyBufferSize];
                long total = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Volatile.Read(ref _closed))
                        throw new LibraryWriteException("The app is closing, so nothing more is saved.");

                    var read = from.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                        break;
                    to.Write(buffer, 0, read);
                    total += read;
                    copied?.Report(total);
                }

                to.Flush(flushToDisk: true);
            }

            if (new FileInfo(staged).Length != new FileInfo(original).Length)
                throw new LibraryWriteException("The copy came out a different size from the original, so it wasn't used. The original is untouched.");
            return staged;
        }
        catch
        {
            DeleteQuietly(staged);
            DeleteIfEmpty(folder);
            throw;
        }
    }

    /// <summary>
    /// Undoes staging when a file couldn't be placed: a copy is deleted (the original is still
    /// where it was), a renamed file is renamed back.
    /// </summary>
    private void PutBack(string staged, bool copy)
    {
        lock (_gate)
        {
            if (copy)
            {
                DeleteQuietly(staged);
                return;
            }

            // Dispose may already have put it back.
            if (!_movedIn.Remove(staged, out var original) || !File.Exists(staged))
                return;
            if (Taken(original))
                throw new LibraryWriteException($"Couldn't put {Path.GetFileName(original)} back where it was, so it's safe in {Path.GetDirectoryName(staged)}.");
            MoveFile(staged, original);
        }
    }

    /// <summary>Renames back what's still in staging from the same drive (on closing). Never throws.</summary>
    private void PutBackMovedIn()
    {
        foreach (var (staged, original) in _movedIn.ToList())
        {
            try
            {
                if (File.Exists(staged) && !Taken(original))
                    MoveFile(staged, original);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Left in staging, which keeps any folder with something in it.
            }

            _movedIn.Remove(staged);
        }

        foreach (var folder in _movingFolders)
            DeleteIfEmpty(folder);
    }

    private string NewStagingFolder(string prefix)
    {
        var path = Path.Combine(RunFolder, $"{prefix}1");
        for (var n = 2; Directory.Exists(path) || File.Exists(path); n++)
            path = Path.Combine(RunFolder, $"{prefix}{n}");
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A file to bring in: it must exist, and mustn't be in any run's staging.</summary>
    private string CheckOriginal(string source)
    {
        var path = Path.GetFullPath(source);
        if (IsInside(path, StagingRoot))
            throw new LibraryWriteException($"Refusing to move a file out of the staging folder: {path}");
        if (!File.Exists(path))
            throw new LibraryWriteException($"The file is missing: {path}");
        return path;
    }

    private void DeleteQuietly(string staged)
    {
        try
        {
            if (_titleFolders.Any(folder => IsInside(Path.GetFullPath(staged), folder)))
                File.Delete(staged);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left in this run's staging, which Dispose tries again.
        }
    }
}
