using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Extras.Core.Updates;

/// <summary>How much of the new version has been downloaded. <c>Total</c> is null if the server didn't say.</summary>
public readonly record struct DownloadProgress(long Bytes, long? Total);

/// <summary>Whether the update was installed, and what to tell the user if it wasn't.</summary>
public sealed record UpdateOutcome(bool Installed, string? Problem)
{
    public static readonly UpdateOutcome Done = new(true, null);
    public static UpdateOutcome Failed(string problem) => new(false, problem);
}

/// <summary>
/// Replaces the running copy of Discern with a release's build for this computer, as the install
/// script does: downloads it into Discern's own folder, checks it against the release's SHA-256
/// checksums, makes sure it starts and reports the release's version, then swaps it in. Until the
/// swap, the copy in use is never touched; if anything goes wrong, it stays as it was.
/// <para>
/// A Mac or Linux program can be replaced while it runs: the running copy carries on. Windows won't
/// replace a running program, but lets it be renamed, so the running copy becomes discern.old.exe,
/// which the next start deletes (<see cref="RemoveLeftovers"/>).
/// </para>
/// </summary>
public sealed class Updater(HttpClient http, string executablePath)
{
    public const string ChecksumsFile = "SHA256SUMS.txt";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    private static bool Windows => OperatingSystem.IsWindows();
    private string Folder => FolderOf(executablePath);
    private string DownloadPath => DownloadPathIn(Folder);
    private string NewPath => NewPathIn(Folder);
    private string OldPath => OldPathIn(Folder);

    private static string FolderOf(string program) => Path.GetDirectoryName(Path.GetFullPath(program))!;
    private static string DownloadPathIn(string folder) => Path.Combine(folder, "discern.update.download");
    private static string NewPathIn(string folder) => Path.Combine(folder, Windows ? "discern.new.exe" : "discern.new");
    private static string OldPathIn(string folder) => Path.Combine(folder, "discern.old.exe");

    /// <summary>The release build for this computer, as the install scripts choose it.</summary>
    public static string? BuildName() => BuildName(
        OperatingSystem.IsMacOS() ? OSPlatform.OSX : OperatingSystem.IsWindows() ? OSPlatform.Windows
        : OperatingSystem.IsLinux() ? OSPlatform.Linux : OSPlatform.FreeBSD,
        RuntimeInformation.OSArchitecture);

    public static string? BuildName(OSPlatform os, Architecture architecture) =>
        os == OSPlatform.OSX ? architecture == Architecture.Arm64 ? "macos-apple-silicon" : "macos-intel"
        // The x64 build also runs on Windows on ARM, through Windows' own emulation.
        : os == OSPlatform.Windows ? architecture is Architecture.X64 or Architecture.Arm64 ? "windows-x64" : null
        : os == OSPlatform.Linux && architecture == Architecture.X64 ? "linux-x64"
        : null;

    public static string ArchiveName(string build) =>
        build.StartsWith("windows", StringComparison.Ordinal) ? $"discern-{build}.zip" : $"discern-{build}.tar.gz";

    /// <summary>
    /// Deletes what an earlier update left in Discern's folder: the copy Windows had to keep, and
    /// unfinished downloads. Only for the installed copy itself, never the new one being tried out.
    /// </summary>
    public static void RemoveLeftovers(string executablePath)
    {
        var name = Path.GetFileName(executablePath);
        if (!name.Equals("discern", StringComparison.Ordinal) && !name.Equals("discern.exe", StringComparison.OrdinalIgnoreCase))
            return;

        var folder = FolderOf(executablePath);
        var leftovers = new List<string> { DownloadPathIn(folder), NewPathIn(folder), OldPathIn(folder) };
        try
        {
            leftovers.AddRange(Directory.EnumerateFiles(folder, "discern.old-*.exe"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        foreach (var path in leftovers)
            TryDelete(path);
    }

    public async Task<UpdateOutcome> InstallAsync(ReleaseInfo release, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        if (BuildName() is not { } build)
            return UpdateOutcome.Failed($"There's no Discern build for this computer ({RuntimeInformation.OSDescription}, {RuntimeInformation.OSArchitecture}).");
        var archive = ArchiveName(build);
        if (!release.Assets.TryGetValue(archive, out var archiveUrl) || !release.Assets.TryGetValue(ChecksumsFile, out var checksumsUrl))
            return UpdateOutcome.Failed($"Discern {release.Version} has no {archive} to download.");

        try
        {
            // Opening the download file first finds out straight away if Discern's folder can't be changed.
            FileStream download;
            try
            {
                download = new FileStream(DownloadPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            }
            catch (UnauthorizedAccessException)
            {
                return UpdateOutcome.Failed($"Discern can't change files in {Folder}, so it can't update itself there.");
            }

            string expected;
            await using (download)
            {
                var checksums = await http.GetStringAsync(checksumsUrl, cancellationToken);
                if (ChecksumFor(checksums, archive) is not { } listed)
                    return UpdateOutcome.Failed($"The release's checksums don't list {archive}.");
                expected = listed;

                var actual = await DownloadAsync(archiveUrl, download, progress, cancellationToken);
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    return UpdateOutcome.Failed("The download is damaged or has been changed (its checksum doesn't match). Try again.");

                download.Position = 0;
                if (!await UnpackAsync(download, archive, cancellationToken))
                    return UpdateOutcome.Failed($"The download doesn't contain {Path.GetFileName(executablePath)}.");
            }

            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(NewPath, (UnixFileMode)0b111_101_101); // rwxr-xr-x

            if (await StartsAsync(NewPath, cancellationToken) is not { } reported)
                return UpdateOutcome.Failed("The new version wouldn't start, so Discern was left as it was.");
            if (!reported.Equals(release.Version, StringComparison.Ordinal))
                return UpdateOutcome.Failed($"The download says it's version {reported}, not {release.Version}, so Discern was left as it was.");

            return await SwapInAsync(cancellationToken);
        }
        catch (HttpRequestException e)
        {
            return UpdateOutcome.Failed($"Couldn't download Discern {release.Version}: {e.Message}");
        }
        catch (IOException e)
        {
            return UpdateOutcome.Failed($"Couldn't save the new version in {Folder}: {e.Message}");
        }
        catch (UnauthorizedAccessException)
        {
            return UpdateOutcome.Failed($"Discern can't change files in {Folder}, so it can't update itself there.");
        }
        finally
        {
            TryDelete(DownloadPath);
            TryDelete(NewPath);
        }
    }

    /// <summary>The checksum listed for a file in SHA256SUMS.txt ("&lt;hash&gt;  &lt;name&gt;", or "*&lt;name&gt;" for binary mode).</summary>
    public static string? ChecksumFor(string checksums, string fileName) =>
        checksums.Split('\n')
            .Select(line => line.Trim().Split((char[])[' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 2 && parts[1].Trim().TrimStart('*') == fileName)
            .Select(parts => parts[0])
            .LastOrDefault();

    private async Task<string> DownloadAsync(string url, Stream file, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long received = 0;
        progress?.Report(new DownloadProgress(0, total));
        int read;
        while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            progress?.Report(new DownloadProgress(received, total));
        }

        await file.FlushAsync(cancellationToken);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Takes just the program out of the archive, whatever else it holds, into <see cref="NewPath"/>.</summary>
    private async Task<bool> UnpackAsync(Stream archive, string archiveName, CancellationToken cancellationToken)
    {
        var programName = Path.GetFileName(executablePath);
        if (archiveName.EndsWith(".zip", StringComparison.Ordinal))
        {
            using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').TrimStart('.', '/').Equals(programName, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
                return false;
            await using var from = entry.Open();
            await SaveNewAsync(from, cancellationToken);
            return true;
        }

        await using var gzip = new GZipStream(archive, CompressionMode.Decompress, leaveOpen: true);
        await using var tar = new TarReader(gzip);
        while (await tar.GetNextEntryAsync(cancellationToken: cancellationToken) is { } item)
        {
            if (item.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile
                && item.Name.TrimStart('.', '/') == programName && item.DataStream is { } data)
            {
                await SaveNewAsync(data, cancellationToken);
                return true;
            }
        }

        return false;
    }

    private async Task SaveNewAsync(Stream from, CancellationToken cancellationToken)
    {
        await using var to = new FileStream(NewPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await from.CopyToAsync(to, cancellationToken);
    }

    /// <summary>Runs <c>&lt;program&gt; --version</c> and returns what it prints, or null if it won't start.</summary>
    private static async Task<string?> StartsAsync(string program, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
                return null;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(StartTimeout);
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                _ = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                return process.ExitCode == 0 ? (await output).Trim() : null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                process.Kill();
                return null;
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private async Task<UpdateOutcome> SwapInAsync(CancellationToken cancellationToken)
    {
        if (!Windows)
        {
            // One rename: the new copy is in place in a single step, and the running copy carries on.
            File.Move(NewPath, executablePath, overwrite: true);
            return UpdateOutcome.Done;
        }

        // A running .exe can't be replaced or deleted, but it can be renamed out of the way.
        var old = OldPath;
        if (!TryDelete(old))
            old = Path.Combine(Folder, $"discern.old-{Guid.NewGuid():N}.exe");
        await RetryAsync(() => File.Move(executablePath, old), cancellationToken);
        try
        {
            await RetryAsync(() => File.Move(NewPath, executablePath), cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Move(old, executablePath);
            throw;
        }

        return UpdateOutcome.Done;
    }

    /// <summary>Windows antivirus can hold a program it has just seen for a moment, so a rename is tried a few times.</summary>
    private static async Task RetryAsync(Action rename, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                rename();
                return;
            }
            catch (IOException) when (attempt < 5)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);
            }
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
