using System.Text.RegularExpressions;

namespace Extras.Core.Tests.Output;

/// <summary>
/// Keeps <c>LibraryWriter</c> the only code that can change files in your library, by reading the
/// app's source. Any other code that moves, deletes, copies or writes files fails here until it's
/// added to the list below with a reason.
/// </summary>
public partial class FileWriteRulesTests
{
    /// <summary>Which source files may write or delete, and exactly which calls each may use.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        // The one way into the library.
        ["src/Extras.Core/Output/LibraryWriter.cs"] = ["File.Move", "File.Delete", "Directory.Delete"],
        // The same class: bringing in files ripped earlier. A file from another drive is copied into
        // this run's staging (a new file, never an existing one), and its original deleted only once
        // the copy is in place.
        ["src/Extras.Core/Output/LibraryWriter.Existing.cs"] = ["new FileStream", "FileMode.CreateNew", "File.Delete"],
        // The app's own settings.json, in its own config folder.
        ["src/Extras.Core/Settings/SettingsStore.cs"] = ["File.WriteAllText", "File.Move"],
        // Cached dvdcompare pages, in the app's own cache folder.
        ["src/Extras.Core/DvdCompare/DvdCompareClient.cs"] = ["File.WriteAllTextAsync"],
        // TheDiscDB's answers for discs it knows, in the app's own cache folder.
        ["src/Extras.Core/TheDiscDb/TheDiscDbClient.cs"] = ["File.WriteAllTextAsync"],
        // TVmaze's answers (show searches, seasons, episodes), in the app's own cache folder.
        ["src/Extras.Core/TvMaze/TvMazeClient.cs"] = ["File.WriteAllTextAsync"],
        // makemkvcon's output, saved as .txt logs in the app's own cache folder; old logs are pruned there.
        ["src/Extras.Core/Diagnostics/RunLog.cs"] = ["File.WriteAllLines", "File.Delete"],
        // The MakeMKV profile carrying the chosen languages' selection rule, in the app's own cache folder.
        ["src/Extras.Core/MakeMkv/MakeMkvClient.cs"] = ["File.WriteAllTextAsync"],
        // When Discern last asked GitHub for its latest release, in the app's own cache folder.
        ["src/Extras.Core/Updates/UpdateChecker.cs"] = ["File.WriteAllText"],
        // Updating Discern: the download and the new copy go in Discern's own program folder, then the
        // new copy replaces the program itself. Only files named discern.* in that folder are touched.
        ["src/Extras.Core/Updates/Updater.cs"] = ["new FileStream", "FileMode.Create", "File.Move", "File.Delete"],
        // TagLib.File.Create opens an .mkv to read its length. TagLib only writes on Save(), which is never called.
        ["src/Extras.Core/Output/MkvDuration.cs"] = ["File.Create"],
    };

    [GeneratedRegex(@"\b(?:File|Directory)\.(?:Move|Delete|Replace|Copy|Create|CreateText|OpenWrite|WriteAll\w*|AppendAll\w*|AppendText|SetLastWriteTime\w*)\b|\.(?:MoveTo|CopyTo|Delete)\(|\bnew\s+(?:FileStream|StreamWriter)\b|FileMode\.(?:Create|CreateNew|Truncate|Append|OpenOrCreate)\b")]
    private static partial Regex WriteCall();

    // A comment starts with // at the start of a line or after a space, so "https://" isn't one.
    [GeneratedRegex(@"(?:^|\s)//.*$", RegexOptions.Multiline)]
    private static partial Regex Comment();

    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Discern.slnx")))
                return folder.FullName;
        }

        throw new InvalidOperationException("Couldn't find the repository root from " + AppContext.BaseDirectory);
    }

    private static IEnumerable<(string Path, string Code)> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(path => (
                Path.GetRelativePath(RepositoryRoot, path).Replace(Path.DirectorySeparatorChar, '/'),
                Comment().Replace(File.ReadAllText(path), "")));

    [Fact]
    public void Only_the_listed_files_write_or_delete_and_only_with_their_listed_calls()
    {
        var problems = new List<string>();
        foreach (var (path, code) in SourceFiles())
        {
            var allowed = Allowed.GetValueOrDefault(path, []);
            foreach (Match call in WriteCall().Matches(code))
            {
                if (!allowed.Contains(call.Value))
                    problems.Add($"{path}: {call.Value}");
            }
        }

        Assert.True(problems.Count == 0,
            "Only LibraryWriter may change files in the library. Unexpected file writes:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void The_listed_files_still_exist()
    {
        foreach (var path in Allowed.Keys)
            Assert.True(File.Exists(Path.Combine(RepositoryRoot, path)), $"{path} is listed but doesn't exist.");
    }

    [Fact]
    public void The_library_writer_never_replaces_or_deletes_whole_folders()
    {
        var code = string.Join("\n", SourceFiles().Where(file => file.Path.Contains("/Output/LibraryWriter")).Select(file => file.Code));

        Assert.DoesNotMatch(@"overwrite:\s*true", code);
        Assert.DoesNotMatch(@"recursive:\s*true", code);
        Assert.DoesNotMatch(@"Directory\.Delete\([^)]*,", code);
        Assert.DoesNotMatch(@"File\.Move\([^)]*,[^)]*\)", code.Replace("File.Move(from, to, overwrite: false)", ""));
    }

    [Fact]
    public void Reading_an_mkvs_length_never_saves_it()
    {
        var code = SourceFiles().Single(file => file.Path.EndsWith("/MkvDuration.cs")).Code;

        Assert.DoesNotContain(".Save(", code);
    }

    [Fact]
    public void The_rule_spots_a_write_it_hasnt_been_told_about()
    {
        Assert.Matches(WriteCall(), "File.Move(a, b, overwrite: true);");
        Assert.Matches(WriteCall(), "Directory.Delete(folder, recursive: true);");
        Assert.Matches(WriteCall(), "new FileInfo(p).MoveTo(q);");
        Assert.Matches(WriteCall(), "using var s = new FileStream(p, FileMode.Create);");
        Assert.Matches(WriteCall(), "await File.WriteAllBytesAsync(p, bytes);");
        Assert.Matches(WriteCall(), "File.Replace(a, b, backup);");
        Assert.DoesNotMatch(WriteCall(), "var text = File.ReadAllText(p);");
        Assert.DoesNotMatch(WriteCall(), "name = name.Replace(\"a\", \"b\");");
        Assert.DoesNotMatch(WriteCall(), "Directory.CreateDirectory(p);");
    }
}
