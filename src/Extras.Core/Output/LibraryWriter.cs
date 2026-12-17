using System.Text.RegularExpressions;

namespace Extras.Core.Output;

/// <summary>
/// The only code that changes anything in your library. One per film folder per run:
/// <code>
/// The Northman (2022)/
///   .ripping/20261214-153012-a3f9/      this run's own staging folder, created fresh
///     title-3/                          one fresh, empty folder per title; MakeMKV writes here
///     replaced/                         an old film being replaced, until the new one is in place
///   The Northman (2022).mkv             finished files are renamed into place from staging
///   featurettes/An Ageless Epic.mkv
/// </code>
/// Its rules:
/// <list type="bullet">
/// <item>Nothing in the library is ever replaced, except the film through <see cref="ReplaceFilm"/>,
/// which the user must have confirmed. Every move refuses to land on an existing file or folder,
/// in any capitalisation the file system treats as the same name.</item>
/// <item>MakeMKV only writes into a folder this run just created, so a file left behind by an
/// earlier or crashed run can never be picked up and filed under the wrong name.</item>
/// <item>It only moves or deletes files inside this run's title folders, and only moves them to
/// somewhere inside the film's folder. It never deletes a folder that still has anything in it.</item>
/// </list>
/// One gap remains: on a network share, the check for an existing file and the rename may be two
/// separate steps, so another program would have to create that exact name in between.
/// </summary>
public sealed partial class LibraryWriter : IDisposable
{
    public const string StagingFolderName = ".ripping";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>How recently an earlier run's files must have changed for it to count as possibly still ripping.</summary>
    public static readonly TimeSpan InUseWindow = TimeSpan.FromMinutes(2);

    private readonly List<string> _titleFolders = [];
    private readonly Lock _gate = new();
    private bool _closed;

    private LibraryWriter(string movieFolder, string runFolder)
    {
        MovieFolder = movieFolder;
        RunFolder = runFolder;
    }

    /// <summary>The film's folder, e.g. ".../Movies/The Northman (2022)".</summary>
    public string MovieFolder { get; }

    /// <summary>This run's own staging folder, inside <c>.ripping</c> in the film's folder.</summary>
    public string RunFolder { get; }

    private string StagingRoot => Path.Combine(MovieFolder, StagingFolderName);

    private string ReplacedFolder => Path.Combine(RunFolder, "replaced");

    /// <summary>Moves one file to another path, refusing to replace anything. Swappable in tests.</summary>
    internal Action<string, string> MoveFile { get; set; } = (from, to) => File.Move(from, to, overwrite: false);

    /// <summary>
    /// Creates the film's folder if needed, and a staging folder no other run has used. Staging
    /// sits on the same share as the library, so moving a finished file into place is a rename.
    /// </summary>
    public static LibraryWriter Start(string movieFolder)
    {
        var folder = Path.GetFullPath(movieFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        Directory.CreateDirectory(folder);

        var stagingRoot = Path.Combine(folder, StagingFolderName);
        Directory.CreateDirectory(stagingRoot);
        if (OperatingSystem.IsWindows())
            File.SetAttributes(stagingRoot, File.GetAttributes(stagingRoot) | FileAttributes.Hidden);

        while (true)
        {
            var name = $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..4]}";
            var runFolder = Path.Combine(stagingRoot, name);
            if (Directory.Exists(runFolder) || File.Exists(runFolder))
                continue;

            Directory.CreateDirectory(runFolder);
            return new LibraryWriter(folder, runFolder);
        }
    }

    /// <summary>
    /// A new, empty folder for MakeMKV to rip one title into. Ripping the same title again
    /// (a retry) gets another new folder, never the old one.
    /// </summary>
    public string NewTitleFolder(int titleIndex)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var path = Path.Combine(RunFolder, $"title-{titleIndex}");
            for (var n = 2; Directory.Exists(path) || File.Exists(path); n++)
                path = Path.Combine(RunFolder, $"title-{titleIndex}-{n}");

            Directory.CreateDirectory(path);
            _titleFolders.Add(path);
            return path;
        }
    }

    /// <summary>
    /// The one .mkv MakeMKV wrote into <paramref name="titleFolder"/>. Throws if there are none or
    /// several, since then it can't be sure which file is the title it asked for.
    /// </summary>
    public string SingleRipIn(string titleFolder)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var folder = OwnTitleFolder(titleFolder);
            var files = Directory.GetFiles(folder, "*.mkv");
            return files.Length switch
            {
                1 => files[0],
                0 => throw new LibraryWriteException("MakeMKV didn't produce a file for this title."),
                _ => throw new LibraryWriteException($"MakeMKV produced {files.Length} files for one title, so it isn't clear which is which. Nothing was renamed."),
            };
        }
    }

    /// <summary>
    /// Moves a finished rip to <paramref name="path"/>. If that name is taken, uses " (2)", " (3)"
    /// and so on; nothing is replaced. Use it for extras and for labelled versions of the film
    /// ("&lt;folder&gt; - 1080p.mkv"), which Jellyfin still groups as versions with a number added.
    /// Returns the path used.
    /// </summary>
    public string PlaceAvoidingClash(string stagedFile, string path)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var (from, to) = CheckMove(stagedFile, path);
            var directory = Path.GetDirectoryName(to)!;
            var name = Path.GetFileNameWithoutExtension(to);
            var extension = Path.GetExtension(to);

            for (var n = 2; ; n++)
            {
                if (TryMove(from, to))
                    return to;
                to = Path.Combine(directory, $"{name} ({n}){extension}");
            }
        }
    }

    /// <summary>
    /// Moves a finished rip to exactly <paramref name="path"/>, or returns null and leaves it in
    /// staging if that name is taken. Use it for the film itself: Jellyfin would show
    /// "&lt;folder&gt; (2).mkv" as a second movie, so a clash means asking the user instead.
    /// </summary>
    public string? TryPlaceExactly(string stagedFile, string path)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var (from, to) = CheckMove(stagedFile, path);
            return TryMove(from, to) ? to : null;
        }
    }

    /// <summary>
    /// Replaces the film at <paramref name="path"/> with a new rip. Only for when the user has
    /// chosen to replace it. The old file is moved aside first and deleted only once the new one is
    /// in place; if that fails, the old file is put back. If even that fails, it stays in this
    /// run's <c>replaced</c> folder, which is never cleaned up automatically.
    /// </summary>
    public string ReplaceFilm(string stagedFile, string path)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var (from, to) = CheckMove(stagedFile, path);
            if (!File.Exists(to))
                return TryMove(from, to) ? to : throw new LibraryWriteException($"Couldn't save to {to}: something with that name is in the way.");

            Directory.CreateDirectory(ReplacedFolder);
            var aside = Path.Combine(ReplacedFolder, Path.GetFileName(to));
            for (var n = 2; File.Exists(aside); n++)
                aside = Path.Combine(ReplacedFolder, $"{n} {Path.GetFileName(to)}");

            MoveFile(to, aside);
            try
            {
                MoveFile(from, to);
            }
            catch
            {
                try
                {
                    MoveFile(aside, to);
                }
                catch (Exception restoreFailure)
                {
                    throw new LibraryWriteException(
                        $"Couldn't replace {to}, or put the old file back. The old file is safe in {aside}.", restoreFailure);
                }

                throw;
            }

            File.Delete(aside);
            return to;
        }
    }

    /// <summary>Deletes a rip that isn't wanted (e.g. a film the user chose to skip). Only files in this run's title folders.</summary>
    public void Discard(string stagedFile)
    {
        lock (_gate)
        {
            ThrowIfClosed();
            var path = OwnStagedFile(stagedFile);
            // A file renamed in from outside the library is its only copy: it's put back, never deleted.
            if (_movingFolders.Any(folder => IsInside(path, folder)))
                throw new LibraryWriteException($"Refusing to delete a file that was moved in, not ripped: {path}");
            File.Delete(path);
        }
    }

    /// <summary>
    /// Deletes what a failed rip left in one of this run's title folders, so a partial file doesn't
    /// take up room a retry needs. The folder itself stays, so a retry still gets a new one. Never
    /// throws for files it can't delete (e.g. the NAS has dropped): <see cref="Dispose"/> tries
    /// them again.
    /// </summary>
    public void ClearTitleFolder(string titleFolder)
    {
        lock (_gate)
        {
            if (_closed)
                return;

            try
            {
                foreach (var file in Directory.EnumerateFiles(OwnTitleFolder(titleFolder)))
                    File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// Removes this run's staging: the files left in its title folders (partial or skipped rips),
    /// then each folder if it's empty. Placed files are untouched, and so is any file set aside in
    /// <c>replaced</c>. Other runs' staging folders are left alone. Never throws. Safe to call from
    /// another thread while a title is being placed (e.g. when the app is closed mid-rip): it waits
    /// for that move to finish, and nothing more is saved afterwards.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed)
                return;
            _closed = true;

            // A file renamed in from outside the library goes back where it came from.
            PutBackMovedIn();

            foreach (var folder in _titleFolders)
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(folder))
                        File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }

                DeleteIfEmpty(folder);
            }

            DeleteIfEmpty(ReplacedFolder);
            DeleteIfEmpty(RunFolder);
            DeleteIfEmpty(StagingRoot);
        }
    }

    /// <summary>
    /// Other runs' staging folders in this film's <c>.ripping</c> folder: what a run left behind
    /// when the app couldn't clean up (force-quit, a power cut, a crash).
    /// </summary>
    public IReadOnlyList<LeftoverRun> FindLeftovers()
    {
        if (!Directory.Exists(StagingRoot))
            return [];

        var leftovers = new List<LeftoverRun>();
        foreach (var run in Directory.EnumerateDirectories(StagingRoot))
        {
            if (!IsEarlierRun(run))
                continue;

            var files = TitleFoldersOf(run).SelectMany(Directory.EnumerateFiles).Select(f => new FileInfo(f)).ToList();
            var replaced = Path.Combine(run, "replaced");
            var setAside = (Directory.Exists(replaced) ? Directory.GetFiles(replaced) : [])
                .Concat(MovingFoldersOf(run).SelectMany(Directory.EnumerateFiles))
                .ToList();
            var lastWritten = files.Select(f => f.LastWriteTime).DefaultIfEmpty(Directory.GetLastWriteTime(run)).Max();
            leftovers.Add(new LeftoverRun(run, files.Select(f => f.FullName).ToList(), files.Sum(f => f.Length), lastWritten, setAside));
        }

        return leftovers;
    }

    /// <summary>
    /// Deletes an earlier run's unfinished rips: only files in its title folders, then those
    /// folders and the run's folder if they're empty. A film set aside in its <c>replaced</c>
    /// folder is kept. Refuses if the run's files changed recently, since another copy of the app
    /// may still be ripping into them.
    /// </summary>
    public void DeleteLeftover(LeftoverRun leftover)
    {
        lock (_gate)
        {
            var run = Path.GetFullPath(leftover.Folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!IsEarlierRun(run))
                throw new LibraryWriteException($"Not an earlier run's staging folder: {run}");

            var titleFolders = TitleFoldersOf(run).ToList();
            var files = titleFolders.SelectMany(Directory.EnumerateFiles).ToList();
            if (files.Any(f => DateTime.Now - File.GetLastWriteTime(f) < InUseWindow))
                throw new LibraryWriteException("Those files changed in the last few minutes, so another rip may still be using them. They were left alone.");

            foreach (var file in files)
                File.Delete(file);
            foreach (var folder in titleFolders)
                DeleteIfEmpty(folder);
            DeleteIfEmpty(Path.Combine(run, "replaced"));
            DeleteIfEmpty(run);
        }
    }

    /// <summary>A folder in <c>.ripping</c> named the way runs are named, other than this run's.</summary>
    private bool IsEarlierRun(string folder)
    {
        var path = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(Path.GetDirectoryName(path), StagingRoot, PathComparison)
            && RunFolderName().IsMatch(Path.GetFileName(path))
            && !string.Equals(path, RunFolder, PathComparison);
    }

    /// <summary>Folders holding rips or copies: unfinished files there are safe to delete.</summary>
    private static IEnumerable<string> TitleFoldersOf(string run) =>
        Directory.EnumerateDirectories(run).Where(folder => TitleFolderName().IsMatch(Path.GetFileName(folder)));

    /// <summary>Folders holding a file renamed in from outside the library: the only copy of it, so never deleted.</summary>
    private static IEnumerable<string> MovingFoldersOf(string run) =>
        Directory.EnumerateDirectories(run).Where(folder => MovingFolderName().IsMatch(Path.GetFileName(folder)));

    [GeneratedRegex(@"^\d{8}-\d{6}-[0-9a-f]{4}$")]
    private static partial Regex RunFolderName();

    [GeneratedRegex(@"^(?:title-\d+(-\d+)?|copy-\d+)$")]
    private static partial Regex TitleFolderName();

    [GeneratedRegex(@"^moving-\d+$")]
    private static partial Regex MovingFolderName();

    private void ThrowIfClosed()
    {
        if (_closed)
            throw new LibraryWriteException("The app is closing, so nothing more is saved.");
    }

    /// <summary>Deletes a folder only if it's empty; anything still inside keeps it.</summary>
    private static void DeleteIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Moves without replacing. False if the name is taken, including when the move itself is
    /// refused because something took the name after the check.
    /// </summary>
    private bool TryMove(string from, string to)
    {
        if (Taken(to))
            return false;

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        try
        {
            MoveFile(from, to);
            return true;
        }
        catch (IOException) when (Taken(to))
        {
            return false;
        }
    }

    private static bool Taken(string path) => File.Exists(path) || Directory.Exists(path);

    /// <summary>Checks a move goes from this run's staging to somewhere in the film's folder.</summary>
    private (string From, string To) CheckMove(string stagedFile, string path)
    {
        var from = OwnStagedFile(stagedFile);
        return (from, CheckTarget(path));
    }

    /// <summary>Checks a file is to be saved somewhere in the film's folder, outside staging.</summary>
    private string CheckTarget(string path)
    {
        var to = Path.GetFullPath(path);
        if (!IsInside(to, MovieFolder) || IsInside(to, StagingRoot) || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(to)))
            throw new LibraryWriteException($"Refusing to save outside the film's folder: {to}");
        return to;
    }

    private string OwnStagedFile(string stagedFile)
    {
        var path = Path.GetFullPath(stagedFile);
        if (!_titleFolders.Concat(_movingFolders).Any(folder => IsInside(path, folder)))
            throw new LibraryWriteException($"Refusing to touch a file this run didn't rip: {path}");
        if (!File.Exists(path))
            throw new LibraryWriteException($"The ripped file is missing: {path}");
        return path;
    }

    private string OwnTitleFolder(string titleFolder)
    {
        var path = Path.GetFullPath(titleFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return _titleFolders.FirstOrDefault(folder => string.Equals(folder, path, PathComparison))
            ?? throw new LibraryWriteException($"Not one of this run's title folders: {path}");
    }

    private static bool IsInside(string path, string folder)
    {
        var root = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(root, PathComparison);
    }
}

public sealed class LibraryWriteException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What an earlier run left in the film's <c>.ripping</c> folder.</summary>
/// <param name="Folder">That run's staging folder.</param>
/// <param name="Files">Files in its title folders: rips that were cut short or never placed.</param>
/// <param name="Bytes">Their total size.</param>
/// <param name="LastWritten">When any of them last changed.</param>
/// <param name="SetAside">A film moved aside during a replace that didn't finish, or a file being moved in from outside the library when the app stopped. Never deleted.</param>
public sealed record LeftoverRun(string Folder, IReadOnlyList<string> Files, long Bytes, DateTime LastWritten, IReadOnlyList<string> SetAside)
{
    /// <summary>Changed so recently that another copy of the app may still be ripping into it.</summary>
    public bool MayBeInUse => DateTime.Now - LastWritten < LibraryWriter.InUseWindow;
}
