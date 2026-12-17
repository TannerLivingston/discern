using Extras.Core.Matching;
using Extras.Core.Planning;
using Extras.Core.Renaming;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Renaming;

public class RippedFolderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("ripped-").FullName, "APOLLO_13");

    public RippedFolderTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private string Mkv(string name, string length, int width = 720, int height = 480, long size = 0) =>
        MiniMkv.Write(Path.Combine(_folder, name), Build.Length(length), width, height, size);

    [Fact]
    public void Each_file_becomes_a_title_with_its_length_size_and_name_in_MakeMKVs_order()
    {
        Mkv("title_t10.mkv", "0:11:40", size: 40_000);
        Mkv("title_t02.mkv", "2:20:14", size: 90_000);
        Mkv("title_t3.mkv", "0:04:05", size: 20_000);

        var folder = RippedFolder.Read(_folder);

        Assert.Equal(["title_t02.mkv", "title_t3.mkv", "title_t10.mkv"], folder.Files.Select(f => f.Name));
        Assert.Equal([2, 3, 10], folder.Disc.Titles.Select(t => t.Index));
        var film = folder.Files[0].Title;
        Assert.Equal(new TimeSpan(2, 20, 14), film.Duration);
        Assert.Equal(90_000, film.SizeBytes);
        Assert.Equal("title_t02.mkv", film.OutputFileName);
        Assert.Equal("480p", film.Resolution);
        Assert.Equal(150_000, folder.TotalBytes);
        Assert.Equal("APOLLO_13", folder.Disc.VolumeLabel);
        Assert.Empty(folder.Unreadable);
    }

    [Fact]
    public void Files_without_MakeMKVs_numbers_are_numbered_in_order()
    {
        Mkv("Apollo 13 extra.mkv", "0:11:40");
        Mkv("Apollo 13.mkv", "2:20:14");

        var folder = RippedFolder.Read(_folder);

        Assert.Equal([0, 1], folder.Disc.Titles.Select(t => t.Index));
        Assert.Equal("Apollo 13 extra.mkv", folder.FileFor(folder.Disc.Titles[0]).Name);
    }

    [Fact]
    public void Files_whose_length_cant_be_read_are_listed_and_left_out_of_the_titles()
    {
        Mkv("title_t00.mkv", "2:20:14");
        File.WriteAllText(Path.Combine(_folder, "title_t01.mkv"), "cut short");
        File.WriteAllText(Path.Combine(_folder, "._title_t00.mkv"), "a Mac's resource fork on a NAS share");
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not a video");
        MiniMkv.Write(Path.Combine(_folder, "inside", "title_t05.mkv"), TimeSpan.FromMinutes(5));

        var folder = RippedFolder.Read(_folder);

        Assert.Equal(["title_t00.mkv"], folder.Files.Select(f => f.Name));
        Assert.Equal(["title_t01.mkv"], folder.Unreadable.Select(f => f.Name));
        Assert.Equal(2, folder.Count);
    }

    [Fact]
    public void Lengths_are_rounded_to_whole_seconds_as_MakeMKV_reports_them()
    {
        MiniMkv.Write(Path.Combine(_folder, "title_t00.mkv"), TimeSpan.FromSeconds(700.6));

        Assert.Equal(TimeSpan.FromSeconds(701), RippedFolder.Read(_folder).Files[0].Title.Duration);
    }

    [Fact]
    public void A_PAL_DVDs_files_are_read_as_PAL_by_their_picture_size()
    {
        Mkv("title_t00.mkv", "2:14:36", 720, 576);
        Mkv("title_t01.mkv", "0:11:12", 720, 576);

        Assert.True(RippedFolder.Read(_folder).Disc.IsPal);
    }

    [Fact]
    public void Files_are_matched_to_dvdcompares_extras_and_planned_as_for_a_disc()
    {
        Mkv("title_t00.mkv", "2:20:14");
        Mkv("title_t01.mkv", "0:11:41");
        Mkv("title_t02.mkv", "0:00:12");
        var folder = RippedFolder.Read(_folder);
        var release = Build.Release([Build.Extra("Apollo 13 - 20 Years Later", "11:40"), Build.Extra("Theatrical Trailer", "2:30")]);

        var match = TitleMatcher.Match(folder.Disc, release);
        var plan = RipPlan.Create(match, Path.Combine(_folder, "Apollo 13 (1995)"));
        var paths = plan.Paths();

        Assert.Equal(TitleRole.Film, match.Titles[0].Role);
        Assert.Equal("Apollo 13 - 20 Years Later", match.Titles[1].Extra!.Title);
        Assert.Equal(TitleRole.Unknown, match.Titles[2].Role);
        Assert.Equal(["Theatrical Trailer"], match.NotFound.Select(e => e.Title));
        Assert.EndsWith(Path.Combine("Apollo 13 (1995)", "Apollo 13 (1995).mkv"), paths[plan.Titles[0]]);
        Assert.EndsWith(Path.Combine("featurettes", "Apollo 13 - 20 Years Later.mkv"), paths[plan.Titles[1]]);
        Assert.False(plan.Titles[2].Ticked);
    }
}
