namespace Extras.Core.Output;

/// <summary>
/// Plans where each file goes inside one movie folder, the way Jellyfin expects:
/// <code>
/// The Northman (2022)/
///   The Northman (2022).mkv                     the film
///   deleted scenes/Deleted Scenes.mkv           extras, one subfolder per kind
///   featurettes/An Ageless Epic.mkv
/// </code>
/// Names are kept unique within the plan. Clashes with files already on disk are handled when
/// each file is saved, by <see cref="LibraryWriter"/>.
/// </summary>
public sealed class MovieLayout
{
    private const string Extension = ".mkv";
    private readonly HashSet<string> _planned = new(StringComparer.OrdinalIgnoreCase);

    public MovieLayout(string movieFolder)
    {
        MovieFolder = movieFolder.TrimEnd('/', '\\');
        FolderName = Path.GetFileName(MovieFolder);
    }

    /// <summary>The film's folder, e.g. ".../Movies/The Northman (2022)".</summary>
    public string MovieFolder { get; }

    /// <summary>Its name, which the film's own file name must start with.</summary>
    public string FolderName { get; }

    /// <summary>
    /// The film's path: "&lt;folder&gt;.mkv", or "&lt;folder&gt; - &lt;version&gt;.mkv" for one of
    /// several cuts. Jellyfin shows files named "&lt;folder&gt; - anything" as versions of one film,
    /// while any other name next to the film (even "&lt;folder&gt; (2)") would appear as a separate
    /// movie. So a second unlabelled copy becomes "&lt;folder&gt; - Version 2".
    /// </summary>
    public string MainFeature(string? version = null)
    {
        var label = version is null ? "" : FileNamer.ToSafeFileStem(version);
        var path = PathFor(MovieFolder, label.Length == 0 ? FolderName : $"{FolderName} - {label}");
        if (_planned.Add(path))
            return path;

        for (var n = 2; ; n++)
        {
            var suffix = label.Length == 0 ? $"Version {n}" : $"{label} {n}";
            path = PathFor(MovieFolder, $"{FolderName} - {suffix}");
            if (_planned.Add(path))
                return path;
        }
    }

    /// <summary>An extra's path: "&lt;kind folder&gt;/&lt;title&gt;.mkv", e.g. "featurettes/An Ageless Epic.mkv".</summary>
    public string Extra(string title, ExtraKind kind)
    {
        var folder = Path.Combine(MovieFolder, JellyfinLayout.FolderName(kind));
        var name = FileNamer.ToSafeFileStem(title);
        if (name.Length == 0)
            name = "Extra";

        var path = PathFor(folder, name);
        for (var n = 2; !_planned.Add(path); n++)
            path = PathFor(folder, $"{name} ({n})");
        return path;
    }

    private static string PathFor(string folder, string name) => Path.Combine(folder, name + Extension);
}
