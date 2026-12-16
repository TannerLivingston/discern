using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

/// <summary>
/// Runs in a temporary folder. To check a NAS share, set EXTRAS_TEST_FOLDER to an empty folder on
/// it; each test makes its own subfolder there and removes it afterwards.
/// </summary>
public class LibraryWriterTests : IDisposable
{
    private readonly string _library = NewLibraryFolder();
    private readonly string _movie;

    public LibraryWriterTests()
    {
        _movie = Path.Combine(_library, "The Northman (2022)");
    }

    public void Dispose() => Directory.Delete(_library, recursive: true);

    private static string NewLibraryFolder()
    {
        var root = Environment.GetEnvironmentVariable("EXTRAS_TEST_FOLDER");
        if (string.IsNullOrWhiteSpace(root))
            return Directory.CreateTempSubdirectory("library-").FullName;

        return Directory.CreateDirectory(Path.Combine(root, "library-" + Guid.NewGuid().ToString("N")[..8])).FullName;
    }

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Stands in for MakeMKV: writes a file into a new title folder.</summary>
    private static string Rip(LibraryWriter writer, int title, string content)
    {
        var path = Path.Combine(writer.NewTitleFolder(title), $"B1_t{title:00}.mkv");
        File.WriteAllText(path, content);
        return path;
    }

    private static bool CaseInsensitiveFileSystem(string folder) =>
        Directory.Exists(folder.ToUpperInvariant()) && Directory.Exists(folder.ToLowerInvariant());

    // Staging

    [Fact]
    public void Each_run_gets_its_own_new_staging_folder()
    {
        using var first = LibraryWriter.Start(_movie);
        using var second = LibraryWriter.Start(_movie);

        Assert.NotEqual(first.RunFolder, second.RunFolder);
        Assert.Equal(InMovie(LibraryWriter.StagingFolderName), Path.GetDirectoryName(first.RunFolder));
        Assert.Empty(Directory.EnumerateFileSystemEntries(first.RunFolder));
    }

    [Fact]
    public void A_title_ripped_again_gets_a_new_empty_folder()
    {
        using var writer = LibraryWriter.Start(_movie);
        var firstTry = writer.NewTitleFolder(3);
        File.WriteAllText(Path.Combine(firstTry, "partial.mkv"), "half a rip");

        var secondTry = writer.NewTitleFolder(3);

        Assert.NotEqual(firstTry, secondTry);
        Assert.Empty(Directory.EnumerateFileSystemEntries(secondTry));
    }

    [Fact]
    public void A_leftover_from_a_crashed_run_is_never_picked_up()
    {
        var crashed = InMovie(LibraryWriter.StagingFolderName, "20261201-120000-dead", "title-3");
        Write(Path.Combine(crashed, "B1_t03.mkv"), "a different disc's title 3");

        using var writer = LibraryWriter.Start(_movie);
        var folder = writer.NewTitleFolder(3);

        Assert.Throws<LibraryWriteException>(() => writer.SingleRipIn(folder));
        Assert.Throws<LibraryWriteException>(() => writer.SingleRipIn(crashed));
    }

    [Fact]
    public void Finds_the_one_rip_in_a_title_folder_and_refuses_if_there_are_two()
    {
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 3, "film");
        Assert.Equal(ripped, writer.SingleRipIn(Path.GetDirectoryName(ripped)!));

        File.WriteAllText(Path.Combine(Path.GetDirectoryName(ripped)!, "B1_t04.mkv"), "another");
        Assert.Throws<LibraryWriteException>(() => writer.SingleRipIn(Path.GetDirectoryName(ripped)!));
    }

    // Placing files

    [Fact]
    public void Places_an_extra_under_its_planned_name()
    {
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 5, "new extra");

        var placed = writer.PlaceAvoidingClash(ripped, InMovie("featurettes", "An Ageless Epic.mkv"));

        Assert.Equal(InMovie("featurettes", "An Ageless Epic.mkv"), placed);
        Assert.Equal("new extra", File.ReadAllText(placed));
        Assert.False(File.Exists(ripped));
    }

    [Fact]
    public void An_existing_extra_is_never_replaced()
    {
        Write(InMovie("featurettes", "An Ageless Epic.mkv"), "ORIGINAL");
        Write(InMovie("featurettes", "An Ageless Epic (2).mkv"), "ORIGINAL 2");
        using var writer = LibraryWriter.Start(_movie);

        var placed = writer.PlaceAvoidingClash(Rip(writer, 5, "new extra"), InMovie("featurettes", "An Ageless Epic.mkv"));

        Assert.Equal(InMovie("featurettes", "An Ageless Epic (3).mkv"), placed);
        Assert.Equal("ORIGINAL", File.ReadAllText(InMovie("featurettes", "An Ageless Epic.mkv")));
        Assert.Equal("ORIGINAL 2", File.ReadAllText(InMovie("featurettes", "An Ageless Epic (2).mkv")));
        Assert.Equal("new extra", File.ReadAllText(placed));
    }

    [Fact]
    public void A_name_differing_only_in_capitals_is_never_replaced()
    {
        Write(InMovie("featurettes", "AN AGELESS EPIC.mkv"), "ORIGINAL");
        using var writer = LibraryWriter.Start(_movie);

        var placed = writer.PlaceAvoidingClash(Rip(writer, 5, "new extra"), InMovie("featurettes", "An Ageless Epic.mkv"));

        Assert.Equal("ORIGINAL", File.ReadAllText(InMovie("featurettes", "AN AGELESS EPIC.mkv")));
        Assert.Equal("new extra", File.ReadAllText(placed));
        if (CaseInsensitiveFileSystem(_library))
            Assert.Equal(InMovie("featurettes", "An Ageless Epic (2).mkv"), placed);
    }

    [Fact]
    public void A_folder_with_the_files_name_is_left_alone()
    {
        Directory.CreateDirectory(InMovie("featurettes", "Trailer.mkv"));
        using var writer = LibraryWriter.Start(_movie);

        var placed = writer.PlaceAvoidingClash(Rip(writer, 5, "trailer"), InMovie("featurettes", "Trailer.mkv"));

        Assert.Equal(InMovie("featurettes", "Trailer (2).mkv"), placed);
        Assert.True(Directory.Exists(InMovie("featurettes", "Trailer.mkv")));
    }

    [Fact]
    public void A_name_taken_between_the_check_and_the_move_is_not_replaced()
    {
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 5, "new extra");
        var planned = InMovie("featurettes", "Trailer.mkv");
        var move = writer.MoveFile;
        writer.MoveFile = (from, to) =>
        {
            if (to == planned)
                Write(planned, "SOMEONE ELSE'S");   // another program got there first
            move(from, to);
        };

        var placed = writer.PlaceAvoidingClash(ripped, planned);

        Assert.Equal(InMovie("featurettes", "Trailer (2).mkv"), placed);
        Assert.Equal("SOMEONE ELSE'S", File.ReadAllText(planned));
    }

    [Fact]
    public void The_film_is_placed_only_under_its_exact_name()
    {
        using var writer = LibraryWriter.Start(_movie);

        var placed = writer.TryPlaceExactly(Rip(writer, 0, "film"), InMovie("The Northman (2022).mkv"));

        Assert.Equal(InMovie("The Northman (2022).mkv"), placed);
    }

    [Fact]
    public void An_existing_film_is_kept_and_the_new_rip_waits_in_staging()
    {
        Write(InMovie("The Northman (2022).mkv"), "ORIGINAL 4K");
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 0, "new 1080p");

        Assert.Null(writer.TryPlaceExactly(ripped, InMovie("The Northman (2022).mkv")));

        Assert.Equal("ORIGINAL 4K", File.ReadAllText(InMovie("The Northman (2022).mkv")));
        Assert.Equal("new 1080p", File.ReadAllText(ripped));
        Assert.Equal(["The Northman (2022).mkv"], Directory.GetFiles(_movie).Select(Path.GetFileName));
    }

    [Fact]
    public void Keeping_both_films_saves_the_new_one_as_a_version()
    {
        Write(InMovie("The Northman (2022).mkv"), "ORIGINAL 4K");
        using var writer = LibraryWriter.Start(_movie);

        var placed = writer.PlaceAvoidingClash(Rip(writer, 0, "new 1080p"), InMovie("The Northman (2022) - 1080p.mkv"));

        Assert.Equal(InMovie("The Northman (2022) - 1080p.mkv"), placed);
        Assert.Equal("ORIGINAL 4K", File.ReadAllText(InMovie("The Northman (2022).mkv")));
    }

    // Replacing the film (only after the user chose to)

    [Fact]
    public void Replacing_the_film_leaves_only_the_new_one()
    {
        Write(InMovie("The Northman (2022).mkv"), "OLD");
        using var writer = LibraryWriter.Start(_movie);

        writer.ReplaceFilm(Rip(writer, 0, "NEW"), InMovie("The Northman (2022).mkv"));

        Assert.Equal("NEW", File.ReadAllText(InMovie("The Northman (2022).mkv")));
        Assert.Empty(Directory.EnumerateFiles(writer.RunFolder, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void If_replacing_fails_the_old_film_is_put_back()
    {
        Write(InMovie("The Northman (2022).mkv"), "OLD");
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 0, "NEW");
        var move = writer.MoveFile;
        writer.MoveFile = (from, to) =>
        {
            if (from == ripped)
                throw new IOException("The network share went away.");
            move(from, to);
        };

        Assert.Throws<IOException>(() => writer.ReplaceFilm(ripped, InMovie("The Northman (2022).mkv")));

        Assert.Equal("OLD", File.ReadAllText(InMovie("The Northman (2022).mkv")));
    }

    [Fact]
    public void If_the_old_film_cant_be_put_back_it_is_kept_safe_in_staging()
    {
        Write(InMovie("The Northman (2022).mkv"), "OLD");
        var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 0, "NEW");
        var move = writer.MoveFile;
        var calls = 0;
        writer.MoveFile = (from, to) =>
        {
            if (++calls > 1)
                throw new IOException("The network share went away.");
            move(from, to);
        };

        var error = Assert.Throws<LibraryWriteException>(() => writer.ReplaceFilm(ripped, InMovie("The Northman (2022).mkv")));
        writer.Dispose();

        var kept = Directory.GetFiles(writer.RunFolder, "*.mkv", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file) == "OLD");
        Assert.Single(kept);
        Assert.Contains("safe", error.Message);
    }

    // Refusals

    [Fact]
    public void Refuses_to_move_or_delete_a_file_this_run_did_not_rip()
    {
        Write(InMovie("featurettes", "An Ageless Epic.mkv"), "ORIGINAL");
        Write(InMovie("The Northman (2022).mkv"), "FILM");
        using var writer = LibraryWriter.Start(_movie);

        Assert.Throws<LibraryWriteException>(() =>
            writer.PlaceAvoidingClash(InMovie("featurettes", "An Ageless Epic.mkv"), InMovie("other", "x.mkv")));
        Assert.Throws<LibraryWriteException>(() =>
            writer.ReplaceFilm(InMovie("featurettes", "An Ageless Epic.mkv"), InMovie("The Northman (2022).mkv")));
        Assert.Throws<LibraryWriteException>(() => writer.Discard(InMovie("The Northman (2022).mkv")));

        Assert.Equal("ORIGINAL", File.ReadAllText(InMovie("featurettes", "An Ageless Epic.mkv")));
        Assert.Equal("FILM", File.ReadAllText(InMovie("The Northman (2022).mkv")));
    }

    [Theory]
    [InlineData("../Another Film (2020)/Another Film (2020).mkv")]
    [InlineData("../The Northman (2022).mkv")]
    [InlineData(".ripping/somewhere.mkv")]
    [InlineData(".mkv")]
    public void Refuses_to_save_outside_the_films_folder(string relative)
    {
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 5, "extra");

        Assert.Throws<LibraryWriteException>(() => writer.PlaceAvoidingClash(ripped, Path.Combine(_movie, relative)));
        Assert.True(File.Exists(ripped));
    }

    [Fact]
    public void A_film_folder_whose_name_starts_like_this_one_is_outside_it()
    {
        using var writer = LibraryWriter.Start(_movie);
        var ripped = Rip(writer, 5, "extra");

        Assert.Throws<LibraryWriteException>(() =>
            writer.PlaceAvoidingClash(ripped, Path.Combine(_library, "The Northman (2022) Extended", "x.mkv")));
    }

    // Cleaning up

    [Fact]
    public void Cleanup_removes_partial_and_skipped_rips_but_not_placed_files()
    {
        var writer = LibraryWriter.Start(_movie);
        var placed = writer.PlaceAvoidingClash(Rip(writer, 5, "extra"), InMovie("featurettes", "Trailer.mkv"));
        var skipped = Rip(writer, 0, "unwanted film");
        var partial = Rip(writer, 6, "half a rip");

        writer.Discard(skipped);
        writer.Dispose();

        Assert.True(File.Exists(placed));
        Assert.False(File.Exists(partial));
        Assert.False(Directory.Exists(writer.RunFolder));
        Assert.False(Directory.Exists(InMovie(LibraryWriter.StagingFolderName)));
    }

    [Fact]
    public void Clearing_a_failed_titles_folder_deletes_only_its_files_and_a_retry_gets_a_new_folder()
    {
        using var writer = LibraryWriter.Start(_movie);
        var placed = writer.PlaceAvoidingClash(Rip(writer, 5, "extra"), InMovie("featurettes", "Trailer.mkv"));
        var partial = Rip(writer, 6, "half a rip");
        var failedFolder = Path.GetDirectoryName(partial)!;

        writer.ClearTitleFolder(failedFolder);
        var retry = writer.NewTitleFolder(6);

        Assert.False(File.Exists(partial));
        Assert.True(File.Exists(placed));
        Assert.NotEqual(failedFolder, retry);
        Assert.Throws<LibraryWriteException>(() => writer.ClearTitleFolder(InMovie("featurettes")));
        Assert.True(File.Exists(placed));
    }

    [Fact]
    public void Cleanup_leaves_other_runs_alone()
    {
        var other = InMovie(LibraryWriter.StagingFolderName, "20261201-120000-dead", "title-3", "B1_t03.mkv");
        Write(other, "another run's rip");
        var writer = LibraryWriter.Start(_movie);
        Rip(writer, 3, "this run's rip");

        writer.Dispose();

        Assert.Equal("another run's rip", File.ReadAllText(other));
        Assert.False(Directory.Exists(writer.RunFolder));
    }

    // Closing the app mid-rip

    [Fact]
    public void Once_closed_nothing_more_is_saved_and_closing_again_is_harmless()
    {
        var writer = LibraryWriter.Start(_movie);
        var staged = Rip(writer, 4, "extra");

        writer.Dispose();
        writer.Dispose();

        Assert.Throws<LibraryWriteException>(() => writer.PlaceAvoidingClash(staged, InMovie("featurettes", "Late.mkv")));
        Assert.Throws<LibraryWriteException>(() => writer.NewTitleFolder(5));
        Assert.False(File.Exists(InMovie("featurettes", "Late.mkv")));
    }

    [Fact]
    public async Task Closing_from_another_thread_waits_for_a_move_in_progress()
    {
        var writer = LibraryWriter.Start(_movie);
        var staged = Rip(writer, 4, "extra");
        using var moving = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        writer.MoveFile = (from, to) =>
        {
            moving.Set();
            release.Wait();
            File.Move(from, to);
        };

        var place = Task.Run(() => writer.PlaceAvoidingClash(staged, InMovie("featurettes", "Extra.mkv")));
        moving.Wait();
        var close = Task.Run(writer.Dispose);

        Assert.NotSame(close, await Task.WhenAny(close, Task.Delay(300)));
        release.Set();
        Assert.Same(close, await Task.WhenAny(close, Task.Delay(TimeSpan.FromSeconds(5))));
        Assert.Equal("extra", File.ReadAllText(await place));
    }

    // What earlier runs left behind

    private string EarlierRun(string name, string file, string content, TimeSpan age)
    {
        var path = InMovie(LibraryWriter.StagingFolderName, name, file);
        Write(path, content);
        File.SetLastWriteTime(path, DateTime.Now - age);
        return path;
    }

    [Fact]
    public void Finds_what_earlier_runs_left_but_not_this_runs_files_or_strangers()
    {
        var partial = EarlierRun("20261201-120000-dead", Path.Combine("title-0", "B1_t00.mkv"), "half a film", TimeSpan.FromHours(3));
        var stranger = EarlierRun("someone else's folder", "notes.txt", "not ours", TimeSpan.FromHours(3));
        using var writer = LibraryWriter.Start(_movie);
        Rip(writer, 2, "this run's rip");

        var leftover = Assert.Single(writer.FindLeftovers());

        Assert.Equal([partial], leftover.Files);
        Assert.Equal("half a film".Length, leftover.Bytes);
        Assert.False(leftover.MayBeInUse);
        Assert.True(File.Exists(stranger));
    }

    [Fact]
    public void Deleting_a_leftover_removes_its_partial_rips_but_keeps_a_film_set_aside()
    {
        var partial = EarlierRun("20261201-120000-dead", Path.Combine("title-0", "B1_t00.mkv"), "half a film", TimeSpan.FromHours(3));
        var setAside = EarlierRun("20261201-120000-dead", Path.Combine("replaced", "The Northman (2022).mkv"), "the old film", TimeSpan.FromHours(3));
        using var writer = LibraryWriter.Start(_movie);

        var leftover = Assert.Single(writer.FindLeftovers());
        Assert.Equal([setAside], leftover.SetAside);
        writer.DeleteLeftover(leftover);

        Assert.False(File.Exists(partial));
        Assert.False(Directory.Exists(Path.GetDirectoryName(partial)));
        Assert.Equal("the old film", File.ReadAllText(setAside));
    }

    [Fact]
    public void A_leftover_still_being_written_is_not_deleted()
    {
        var partial = EarlierRun("20261201-120000-dead", Path.Combine("title-0", "B1_t00.mkv"), "still growing", TimeSpan.FromSeconds(10));
        using var writer = LibraryWriter.Start(_movie);

        var leftover = Assert.Single(writer.FindLeftovers());

        Assert.True(leftover.MayBeInUse);
        Assert.Throws<LibraryWriteException>(() => writer.DeleteLeftover(leftover));
        Assert.True(File.Exists(partial));
    }

    [Fact]
    public void Refuses_to_delete_this_runs_own_folder_or_anything_outside_staging_as_a_leftover()
    {
        using var writer = LibraryWriter.Start(_movie);
        var extra = InMovie("featurettes", "Kept.mkv");
        Write(extra, "a saved extra");

        Assert.Throws<LibraryWriteException>(() => writer.DeleteLeftover(new LeftoverRun(writer.RunFolder, [], 0, DateTime.MinValue, [])));
        Assert.Throws<LibraryWriteException>(() => writer.DeleteLeftover(new LeftoverRun(InMovie("featurettes"), [extra], 1, DateTime.MinValue, [])));
        Assert.True(File.Exists(extra));
    }
}
