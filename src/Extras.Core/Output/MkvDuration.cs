namespace Extras.Core.Output;

/// <summary>What an .mkv's header says: its running time, and its picture's size when it has video.</summary>
public sealed record MkvDetails(TimeSpan Duration, int? Width, int? Height);

/// <summary>Reads an .mkv's running time from its header. Reads only; never changes the file.</summary>
public static class MkvDuration
{
    /// <summary>The file's running time, or null if it can't be read.</summary>
    public static TimeSpan? TryRead(string path) => TryReadDetails(path)?.Duration;

    /// <summary>The file's running time and picture size, or null if its length can't be read.</summary>
    public static MkvDetails? TryReadDetails(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path, "video/x-matroska", TagLib.ReadStyle.Average);
            var properties = file.Properties;
            var duration = properties?.Duration;
            if (duration is not { } length || length <= TimeSpan.Zero)
                return null;

            return new MkvDetails(
                length,
                properties!.VideoWidth > 0 ? properties.VideoWidth : null,
                properties.VideoHeight > 0 ? properties.VideoHeight : null);
        }
        catch (Exception)
        {
            // TagLib throws a plain Exception for a file that isn't valid Matroska (e.g. a
            // truncated rip). Unreadable means unknown, never a crash.
            return null;
        }
    }
}
