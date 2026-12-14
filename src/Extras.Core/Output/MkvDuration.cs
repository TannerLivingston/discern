namespace Extras.Core.Output;

/// <summary>Reads an .mkv's running time from its header. Reads only; never changes the file.</summary>
public static class MkvDuration
{
    /// <summary>The file's running time, or null if it can't be read.</summary>
    public static TimeSpan? TryRead(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path, "video/x-matroska", TagLib.ReadStyle.Average);
            var duration = file.Properties?.Duration;
            return duration > TimeSpan.Zero ? duration : null;
        }
        catch (Exception)
        {
            // TagLib throws a plain Exception for a file that isn't valid Matroska (e.g. a
            // truncated rip). Unreadable means unknown, never a crash.
            return null;
        }
    }
}
