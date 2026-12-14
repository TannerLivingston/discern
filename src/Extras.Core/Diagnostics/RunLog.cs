namespace Extras.Core.Diagnostics;

/// <summary>
/// Saves makemkvcon's raw output in the app's cache folder, one file per scan or rip, so a disc
/// that confuses the app can be looked at later. Keeps the newest 50.
/// </summary>
public sealed class RunLog(string directory)
{
    private const int Keep = 50;

    public string Directory { get; } = directory;

    /// <summary>Saves the lines and returns the file's path, or null if it couldn't be written.</summary>
    public string? Save(string label, IEnumerable<string> lines)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var safeLabel = string.Concat(label.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
            var path = Path.Combine(Directory, $"{DateTime.Now:yyyyMMdd-HHmmss}-{safeLabel}.txt");
            File.WriteAllLines(path, lines);
            Prune();
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Prune()
    {
        foreach (var old in System.IO.Directory.GetFiles(Directory, "*.txt").OrderDescending().Skip(Keep))
            File.Delete(old);
    }
}
