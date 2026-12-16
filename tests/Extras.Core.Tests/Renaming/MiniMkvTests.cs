using Extras.Core.Output;

namespace Extras.Core.Tests.Renaming;

public class MiniMkvTests
{
    [Fact]
    public void TagLib_reads_the_length_and_picture_size_of_a_made_up_mkv()
    {
        var folder = Directory.CreateTempSubdirectory("minimkv-").FullName;
        try
        {
            var path = MiniMkv.Write(Path.Combine(folder, "film.mkv"), new TimeSpan(2, 16, 53), 720, 576, sizeBytes: 50_000);

            var details = MkvDuration.TryReadDetails(path);

            Assert.NotNull(details);
            Assert.InRange(details.Duration.TotalSeconds, 8212.9, 8213.1);
            Assert.Equal(720, details.Width);
            Assert.Equal(576, details.Height);
            Assert.Equal(50_000, new FileInfo(path).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
