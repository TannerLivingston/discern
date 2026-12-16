using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

/// <summary>
/// Bringing files ripped earlier into the library. Runs in a temporary folder, with the "other
/// drive" case exercised by asking for a copy; set EXTRAS_TEST_FOLDER to an empty folder on a NAS
/// share to run the same tests there (the old files then live on this computer's drive).
/// </summary>
public class LibraryWriterMoveInTests : IDisposable
{
    private readonly string _library = NewLibraryFolder();
    private readonly string _ripped = Directory.CreateTempSubdirectory("ripped-").FullName;
    private readonly string _movie;

    public LibraryWriterMoveInTests()
    {
        _movie = Path.Combine(_library, "The Northman (2022)");
    }

    public void Dispose()
    {
        Directory.Delete(_library, recursive: true);
        Directory.Delete(_ripped, recursive: true);
    }

    private static string NewLibraryFolder()
    {
        var root = Environment.GetEnvironmentVariable("EXTRAS_TEST_FOLDER");
        if (string.IsNullOrWhiteSpace(root))
            return Directory.CreateTempSubdirectory("library-").FullName;
        return Directory.CreateDirectory(Path.Combine(root, "library-" + Guid.NewGuid().ToString("N")[..8])).FullName;
    }

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private string Old(string name, string content)
    {
        var path = Path.Combine(_ripped, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private bool StagingIsGone() => !Directory.Exists(InMovie(LibraryWriter.StagingFolderName));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Moves_a_file_to_its_name_and_takes_it_out_of_the_old_folder(bool copy)
    {
        var old = Old("title_t03.mkv", "an extra");

        MovedInFile? moved;
        using (var writer = LibraryWriter.Start(_movie))
            moved = writer.MoveIn(old, InMovie("featurettes", "An Ageless Epic.mkv"), ExistingFilePlacement.AvoidingClash, copy);

        Assert.Equal(InMovie("featurettes", "An Ageless Epic.mkv"), moved!.Path);
        Assert.Equal(copy, moved.Copied);
        Assert.False(moved.OriginalLeft);
        Assert.Equal("an extra", File.ReadAllText(moved.Path));
        Assert.False(File.Exists(old));
        Assert.True(StagingIsGone());
    }

    [Fact]
    public void A_move_on_the_same_drive_is_a_rename_of_the_same_file()
    {
        var old = Old("title_t03.mkv", "an extra");
        var monthAgo = DateTime.UtcNow.AddDays(-30);
        File.SetLastWriteTimeUtc(old, monthAgo);

        using var writer = LibraryWriter.Start(_movie);
        var moved = writer.MoveIn(old, InMovie("featurettes", "An Ageless Epic.mkv"), ExistingFilePlacement.AvoidingClash, copy: false)!;

        // A copy would be a new file, written just now.
        Assert.Equal(monthAgo, File.GetLastWriteTimeUtc(moved.Path), TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Never_replaces_an_extra_but_numbers_the_new_one(bool copy)
    {
        Write(InMovie("featurettes", "An Ageless Epic.mkv"), "already there");
        var old = Old("title_t03.mkv", "the new one");

        using var writer = LibraryWriter.Start(_movie);
        var moved = writer.MoveIn(old, InMovie("featurettes", "An Ageless Epic.mkv"), ExistingFilePlacement.AvoidingClash, copy)!;

        Assert.Equal(InMovie("featurettes", "An Ageless Epic (2).mkv"), moved.Path);
        Assert.Equal("already there", File.ReadAllText(InMovie("featurettes", "An Ageless Epic.mkv")));
        Assert.Equal("the new one", File.ReadAllText(moved.Path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_film_whose_name_is_taken_stays_where_it_was(bool copy)
    {
        Write(InMovie("The Northman (2022).mkv"), "the 4K copy");
        var old = Old("title_t00.mkv", "the Blu-ray copy");

        using (var writer = LibraryWriter.Start(_movie))
            Assert.Null(writer.MoveIn(old, InMovie("The Northman (2022).mkv"), ExistingFilePlacement.Exactly, copy));

        Assert.Equal("the Blu-ray copy", File.ReadAllText(old));
        Assert.Equal("the 4K copy", File.ReadAllText(InMovie("The Northman (2022).mkv")));
        Assert.True(StagingIsGone());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Replaces_the_film_only_when_asked_to(bool copy)
    {
        Write(InMovie("The Northman (2022).mkv"), "the old film");
        var old = Old("title_t00.mkv", "the new film");

        MovedInFile moved;
        using (var writer = LibraryWriter.Start(_movie))
            moved = writer.MoveIn(old, InMovie("The Northman (2022).mkv"), ExistingFilePlacement.ReplacingFilm, copy)!;

        Assert.Equal(InMovie("The Northman (2022).mkv"), moved.Path);
        Assert.Equal("the new film", File.ReadAllText(moved.Path));
        Assert.False(File.Exists(old));
        Assert.True(StagingIsGone());
    }

    [Fact]
    public void A_copy_stopped_part_way_leaves_nothing_in_the_library_and_the_original_untouched()
    {
        var content = new string('x', 10_000);
        var old = Old("title_t00.mkv", content);
        using var stop = new CancellationTokenSource();
        var reports = 0;

        using (var writer = LibraryWriter.Start(_movie))
        {
            writer.CopyBufferSize = 1024;
            var copied = new Progress(bytes =>
            {
                reports++;
                if (bytes >= 3000)
                    stop.Cancel();
            });

            Assert.Throws<OperationCanceledException>(() =>
                writer.MoveIn(old, InMovie("The Northman (2022).mkv"), ExistingFilePlacement.Exactly, copy: true, copied, stop.Token));
            Assert.Empty(Directory.EnumerateFiles(writer.RunFolder, "*", SearchOption.AllDirectories));
        }

        Assert.True(reports >= 3);
        Assert.False(File.Exists(InMovie("The Northman (2022).mkv")));
        Assert.Equal(content, File.ReadAllText(old));
        Assert.True(StagingIsGone());
    }

    [Fact]
    public void A_copy_that_fails_part_way_leaves_nothing_in_the_library_and_the_original_untouched()
    {
        var content = new string('x', 10_000);
        var old = Old("title_t00.mkv", content);

        using (var writer = LibraryWriter.Start(_movie))
        {
            writer.CopyBufferSize = 1024;
            var failing = new Progress(bytes =>
            {
                if (bytes >= 4096)
                    throw new IOException("The network share went away.");
            });

            Assert.Throws<IOException>(() =>
                writer.MoveIn(old, InMovie("featurettes", "An Ageless Epic.mkv"), ExistingFilePlacement.AvoidingClash, copy: true, failing));
        }

        Assert.False(Directory.Exists(InMovie("featurettes")));
        Assert.Equal(content, File.ReadAllText(old));
        Assert.True(StagingIsGone());
    }

    [Fact]
    public void A_file_renamed_in_that_cant_be_placed_is_put_back()
    {
        var old = Old("title_t03.mkv", "an extra");
        var moves = 0;

        using (var writer = LibraryWriter.Start(_movie))
        {
            // The rename into staging works; the one into place fails, e.g. the share refused it.
            writer.MoveFile = (from, to) =>
            {
                if (++moves == 2)
                    throw new IOException("Permission denied.");
                File.Move(from, to);
            };

            Assert.Throws<IOException>(() =>
                writer.MoveIn(old, InMovie("featurettes", "An Ageless Epic.mkv"), ExistingFilePlacement.AvoidingClash, copy: false));
        }

        Assert.Equal("an extra", File.ReadAllText(old));
        Assert.False(File.Exists(InMovie("featurettes", "An Ageless Epic.mkv")));
        Assert.True(StagingIsGone());
    }

    [Fact]
    public void Refuses_to_save_outside_the_films_folder_or_to_take_files_from_staging()
    {
        var old = Old("title_t03.mkv", "an extra");
        using var writer = LibraryWriter.Start(_movie);
        var staged = Path.Combine(writer.NewTitleFolder(1), "B1_t01.mkv");
        File.WriteAllText(staged, "a rip");

        Assert.Throws<LibraryWriteException>(() => writer.MoveIn(old, Path.Combine(_library, "elsewhere.mkv"), ExistingFilePlacement.AvoidingClash, copy: false));
        Assert.Throws<LibraryWriteException>(() => writer.MoveIn(staged, InMovie("x.mkv"), ExistingFilePlacement.AvoidingClash, copy: false));
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void A_partial_copy_left_by_a_force_quit_is_offered_for_deleting_like_an_unfinished_rip()
    {
        var earlier = InMovie(LibraryWriter.StagingFolderName, "20261201-101500-abcd");
        Write(Path.Combine(earlier, "copy-1", "title_t00.mkv"), "half a copy");
        File.SetLastWriteTime(Path.Combine(earlier, "copy-1", "title_t00.mkv"), DateTime.Now.AddHours(-1));

        using var writer = LibraryWriter.Start(_movie);
        var leftover = Assert.Single(writer.FindLeftovers());
        Assert.Single(leftover.Files);
        Assert.Empty(leftover.SetAside);

        writer.DeleteLeftover(leftover);
        Assert.False(Directory.Exists(earlier));
    }

    [Fact]
    public void A_file_left_mid_move_by_a_force_quit_is_reported_and_never_deleted()
    {
        // The only copy of a file renamed in from the same drive, when the app was force-quit
        // between the two renames.
        var earlier = InMovie(LibraryWriter.StagingFolderName, "20261201-101500-abcd");
        var stranded = Path.Combine(earlier, "moving-1", "title_t00.mkv");
        Write(stranded, "the only copy");
        File.SetLastWriteTime(stranded, DateTime.Now.AddHours(-1));

        using var writer = LibraryWriter.Start(_movie);
        var leftover = Assert.Single(writer.FindLeftovers());
        Assert.Empty(leftover.Files);
        Assert.Equal([stranded], leftover.SetAside);

        writer.DeleteLeftover(leftover);
        Assert.Equal("the only copy", File.ReadAllText(stranded));
    }

    private sealed class Progress(Action<long> report) : IProgress<long>
    {
        public void Report(long value) => report(value);
    }
}
