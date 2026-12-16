using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Extras.Core.Updates;

namespace Extras.Core.Tests.Updates;

/// <summary>
/// Updating a copy of Discern in a temporary folder. The "programs" are shell scripts that print a
/// version, so these run on Mac and Linux; Windows' rename-then-replace is tried for real by the
/// tests workflow, with a real build.
/// </summary>
public class UpdaterTests : IDisposable
{
    private const string Archive = "https://example.test/download/archive";
    private const string Sums = "https://example.test/download/sums";

    private readonly string _folder = Directory.CreateTempSubdirectory("discern-updater-").FullName;
    private readonly string _program;

    public UpdaterTests()
    {
        _program = Path.Combine(_folder, "discern");
        if (!OperatingSystem.IsWindows())
            WriteScript(_program, "0.1.0");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static bool CanRunScripts => !OperatingSystem.IsWindows() && Updater.BuildName() is not null;

    private static string ArchiveName => Updater.ArchiveName(Updater.BuildName()!);

    private static string Script(string version) => $"#!/bin/sh\necho {version}\n";

    [UnsupportedOSPlatform("windows")]
    private static void WriteScript(string path, string version)
    {
        File.WriteAllText(path, Script(version));
        File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
    }

    private static byte[] TarGz(string entryName, string content)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, entryName)
            {
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)),
            });
        }

        return output.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static ReleaseInfo Release(string version = "0.2.0") => new(version, $"v{version}", "https://example.test/release",
        new Dictionary<string, string> { [ArchiveName] = Archive, [Updater.ChecksumsFile] = Sums });

    private Task<UpdateOutcome> Update(byte[] archive, string? checksums = null, ReleaseInfo? release = null)
    {
        checksums ??= $"{Sha256(archive)}  {ArchiveName}\n0000  discern-other.zip\n";
        var handler = new Server(new() { [Archive] = archive, [Sums] = Encoding.UTF8.GetBytes(checksums) });
        return new Updater(new HttpClient(handler), _program).InstallAsync(release ?? Release(), null, CancellationToken.None);
    }

    private string[] FilesLeft() => Directory.GetFiles(_folder).Select(Path.GetFileName).Order().ToArray()!;

    [Fact]
    public async Task Replaces_the_program_with_the_new_version()
    {
        if (!CanRunScripts)
            return;

        var progress = new List<DownloadProgress>();
        var archive = TarGz("discern", Script("0.2.0"));
        var handler = new Server(new() { [Archive] = archive, [Sums] = Encoding.UTF8.GetBytes($"{Sha256(archive)} *{ArchiveName}\n") });

        var outcome = await new Updater(new HttpClient(handler), _program)
            .InstallAsync(Release(), new SyncProgress(progress.Add), CancellationToken.None);

        Assert.True(outcome.Installed, outcome.Problem);
        Assert.Equal(Script("0.2.0"), File.ReadAllText(_program));
        Assert.Equal(["discern"], FilesLeft());
        Assert.Equal(archive.Length, progress[^1].Bytes);
        Assert.Equal(archive.Length, progress[^1].Total);
        if (!OperatingSystem.IsWindows())
            Assert.True((File.GetUnixFileMode(_program) & UnixFileMode.UserExecute) != 0);
    }

    [Fact]
    public async Task Finds_the_program_in_a_dot_slash_entry()
    {
        if (!CanRunScripts)
            return;

        var outcome = await Update(TarGz("./discern", Script("0.2.0")));

        Assert.True(outcome.Installed, outcome.Problem);
        Assert.Equal(Script("0.2.0"), File.ReadAllText(_program));
    }

    [Fact]
    public async Task A_download_that_doesnt_match_its_checksum_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var outcome = await Update(TarGz("discern", Script("0.2.0")), $"{new string('0', 64)}  {ArchiveName}\n");

        Assert.False(outcome.Installed);
        Assert.Contains("checksum doesn't match", outcome.Problem);
        Assert.Equal(Script("0.1.0"), File.ReadAllText(_program));
        Assert.Equal(["discern"], FilesLeft());
    }

    [Fact]
    public async Task A_release_whose_checksums_dont_list_the_build_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var outcome = await Update(TarGz("discern", Script("0.2.0")), "abc  discern-other.tar.gz\n");

        Assert.False(outcome.Installed);
        Assert.Contains("don't list", outcome.Problem);
        Assert.Equal(Script("0.1.0"), File.ReadAllText(_program));
    }

    [Fact]
    public async Task A_new_version_reporting_the_wrong_version_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var outcome = await Update(TarGz("discern", Script("0.1.5")));

        Assert.False(outcome.Installed);
        Assert.Contains("version 0.1.5, not 0.2.0", outcome.Problem);
        Assert.Equal(Script("0.1.0"), File.ReadAllText(_program));
        Assert.Equal(["discern"], FilesLeft());
    }

    [Fact]
    public async Task A_new_version_that_wont_start_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var outcome = await Update(TarGz("discern", "#!/bin/sh\nexit 3\n"));

        Assert.False(outcome.Installed);
        Assert.Contains("wouldn't start", outcome.Problem);
        Assert.Equal(Script("0.1.0"), File.ReadAllText(_program));
    }

    [Fact]
    public async Task An_archive_without_the_program_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var outcome = await Update(TarGz("readme.txt", "hello"));

        Assert.False(outcome.Installed);
        Assert.Contains("doesn't contain discern", outcome.Problem);
        Assert.Equal(["discern"], FilesLeft());
    }

    [Fact]
    public async Task A_release_without_this_computers_build_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var release = new ReleaseInfo("0.2.0", "v0.2.0", "", new Dictionary<string, string> { [Updater.ChecksumsFile] = Sums });
        var outcome = await Update(TarGz("discern", Script("0.2.0")), release: release);

        Assert.False(outcome.Installed);
        Assert.Contains($"has no {ArchiveName}", outcome.Problem);
    }

    [Fact]
    public async Task A_failed_download_changes_nothing()
    {
        if (!CanRunScripts)
            return;

        var handler = new Server(new() { [Sums] = Encoding.UTF8.GetBytes($"{new string('0', 64)}  {ArchiveName}\n") });
        var outcome = await new Updater(new HttpClient(handler), _program).InstallAsync(Release(), null, CancellationToken.None);

        Assert.False(outcome.Installed);
        Assert.StartsWith("Couldn't download Discern 0.2.0", outcome.Problem);
        Assert.Equal(["discern"], FilesLeft());
    }

    [Fact]
    public void Leftovers_of_an_earlier_update_are_removed_and_nothing_else()
    {
        foreach (var name in new[] { "discern.update.download", OperatingSystem.IsWindows() ? "discern.new.exe" : "discern.new",
                     "discern.old.exe", "discern.old-1234.exe", "discern.exe", "notes.txt" })
            File.WriteAllText(Path.Combine(_folder, name), "");

        Updater.RemoveLeftovers(_program);

        var expected = OperatingSystem.IsWindows() ? new[] { "discern.exe", "notes.txt" } : ["discern", "discern.exe", "notes.txt"];
        Assert.Equal(expected.Order(), FilesLeft());
    }

    [Fact]
    public void The_new_copy_being_tried_out_doesnt_remove_itself()
    {
        var trying = Path.Combine(_folder, OperatingSystem.IsWindows() ? "discern.new.exe" : "discern.new");
        File.WriteAllText(trying, "");

        Updater.RemoveLeftovers(trying);

        Assert.True(File.Exists(trying));
    }

    [Theory]
    [InlineData("OSX", Architecture.Arm64, "macos-apple-silicon")]
    [InlineData("OSX", Architecture.X64, "macos-intel")]
    [InlineData("WINDOWS", Architecture.X64, "windows-x64")]
    [InlineData("WINDOWS", Architecture.Arm64, "windows-x64")]
    [InlineData("LINUX", Architecture.X64, "linux-x64")]
    [InlineData("LINUX", Architecture.Arm64, null)]
    [InlineData("FREEBSD", Architecture.X64, null)]
    public void Picks_the_build_the_install_scripts_would(string os, Architecture architecture, string? build) =>
        Assert.Equal(build, Updater.BuildName(OSPlatform.Create(os), architecture));

    [Fact]
    public void Release_archives_are_named_as_the_release_workflow_names_them()
    {
        Assert.Equal("discern-windows-x64.zip", Updater.ArchiveName("windows-x64"));
        Assert.Equal("discern-macos-apple-silicon.tar.gz", Updater.ArchiveName("macos-apple-silicon"));
    }

    [Fact]
    public void Reads_the_release_checksums()
    {
        const string sums = "aaa  discern-linux-x64.tar.gz\nbbb *discern-windows-x64.zip\r\nccc  install.sh\n";

        Assert.Equal("aaa", Updater.ChecksumFor(sums, "discern-linux-x64.tar.gz"));
        Assert.Equal("bbb", Updater.ChecksumFor(sums, "discern-windows-x64.zip"));
        Assert.Null(Updater.ChecksumFor(sums, "discern-macos-intel.tar.gz"));
    }

    private sealed class SyncProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => report(value);
    }

    private sealed class Server(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(files.TryGetValue(request.RequestUri!.ToString(), out var bytes)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
