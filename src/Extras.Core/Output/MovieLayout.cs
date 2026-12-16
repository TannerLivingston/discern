using Extras.Core.Output.MediaServers;

namespace Extras.Core.Output;

/// <summary>
/// Plans where each file goes inside one movie folder, the way the chosen media server expects
/// (<see cref="MediaServerProfile"/>). For Jellyfin:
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

    /// <param name="movieFolder">The film's folder.</param>
    /// <param name="profile">The media server to lay it out for; Jellyfin if not given.</param>
    public MovieLayout(string movieFolder, MediaServerProfile? profile = null)
    {
        MovieFolder = movieFolder.TrimEnd('/', '\\');
        FolderName = Path.GetFileName(MovieFolder);
        Profile = profile ?? MediaServerProfile.Jellyfin;
    }

    /// <summary>The film's folder, e.g. ".../Movies/The Northman (2022)".</summary>
    public string MovieFolder { get; }

    /// <summary>Its name, which the film's own file name must start with.</summary>
    public string FolderName { get; }

    public MediaServerProfile Profile { get; }

    /// <summary>
    /// The film's path: "&lt;folder&gt;.mkv", or "&lt;folder&gt; - &lt;version&gt;.mkv" for one of
    /// several cuts. Media servers show files named "&lt;folder&gt; - anything" as versions of one
    /// film, while any other name next to the film (even "&lt;folder&gt; (2)") would appear as a
    /// separate movie. So a second unlabelled copy becomes "&lt;folder&gt; - Version 2".
    /// </summary>
    public string MainFeature(string? version = null)
    {
        var label = version is null ? "" : FileNamer.ToSafeName(version);
        var path = PathFor(label.Length == 0 ? Profile.FilmName(FolderName) : Profile.VersionName(FolderName, label));
        if (_planned.Add(path))
            return path;

        for (var n = 2; ; n++)
        {
            var suffix = label.Length == 0 ? $"Version {n}" : $"{label} {n}";
            path = PathFor(Profile.VersionName(FolderName, suffix));
            if (_planned.Add(path))
                return path;
        }
    }

    /// <summary>An extra's path, e.g. "featurettes/An Ageless Epic.mkv" for Jellyfin.</summary>
    public string Extra(string title, ExtraKind kind)
    {
        var name = FileNamer.ToSafeName(title);
        if (name.Length == 0)
            name = "Extra";

        var path = PathFor(Profile.ExtraPath(name, kind));
        for (var n = 2; !_planned.Add(path); n++)
            path = PathFor(Profile.ExtraPath($"{name} ({n})", kind));
        return path;
    }

    private string PathFor(string relativeName) => Path.Combine(MovieFolder, relativeName + Extension);
}
