namespace Extras.Core.Paths;

/// <summary>Where the app keeps its settings and cache on each operating system.</summary>
public static class AppPaths
{
    private const string AppFolderName = "DvdExtrasRipper";

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>
    /// macOS: ~/Library/Application Support/DvdExtrasRipper.
    /// Windows: %APPDATA%\DvdExtrasRipper.
    /// Linux: $XDG_CONFIG_HOME/DvdExtrasRipper, defaulting to ~/.config.
    /// </summary>
    public static string ConfigDirectory { get; } = Path.Combine(
        OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
        : OperatingSystem.IsMacOS() ? Path.Combine(Home, "Library", "Application Support")
        : XdgDirectory("XDG_CONFIG_HOME", ".config"),
        AppFolderName);

    /// <summary>
    /// macOS: ~/Library/Caches/DvdExtrasRipper.
    /// Windows: %LOCALAPPDATA%\DvdExtrasRipper\Cache.
    /// Linux: $XDG_CACHE_HOME/DvdExtrasRipper, defaulting to ~/.cache.
    /// </summary>
    public static string CacheDirectory { get; } =
        OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName, "Cache")
        : OperatingSystem.IsMacOS()
            ? Path.Combine(Home, "Library", "Caches", AppFolderName)
            : Path.Combine(XdgDirectory("XDG_CACHE_HOME", ".cache"), AppFolderName);

    public static string HomeDirectory => Home;

    private static string XdgDirectory(string variable, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(value) ? Path.Combine(Home, fallback) : value;
    }
}
