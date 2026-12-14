using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

public class MkvDurationTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void Reads_the_length_of_a_real_mkv()
    {
        var length = MkvDuration.TryRead(Fixture("two-and-a-half-seconds.mkv"));

        Assert.NotNull(length);
        Assert.InRange(length.Value.TotalSeconds, 2.4, 2.6);
    }

    [Fact]
    public void A_file_that_isnt_an_mkv_gives_no_length_instead_of_an_error()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("mkv-").FullName, "truncated.mkv");
        File.WriteAllText(path, "not a video");
        try
        {
            Assert.Null(MkvDuration.TryRead(path));
            Assert.Null(MkvDuration.TryRead(path + ".missing"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}
