namespace Extras.Core.Updates;

/// <summary>How this copy of Discern was installed, which decides how it's updated.</summary>
public enum InstallKind
{
    /// <summary>Put in place by the install script or unpacked by hand: Discern replaces itself.</summary>
    UpdatesItself,
    /// <summary>Installed by Homebrew, which keeps track of its own files.</summary>
    Homebrew,
    /// <summary>Installed by winget, which keeps track of its own files.</summary>
    Winget,
    /// <summary>Installed by Scoop, which keeps track of its own files.</summary>
    Scoop,
    /// <summary>Built from the source code (<c>dotnet run</c>): updated with git, never checks.</summary>
    FromSource,
}

/// <summary>Where the running copy of Discern is, and how it's installed.</summary>
public sealed record Installation(InstallKind Kind, string ExecutablePath)
{
    /// <summary>The command that updates a copy a package manager installed.</summary>
    public string? UpdateCommand => Kind switch
    {
        InstallKind.Homebrew => "brew upgrade discern",
        InstallKind.Winget => "winget upgrade discern",
        InstallKind.Scoop => "scoop update discern",
        _ => null,
    };

    public bool UpdatesItself => Kind == InstallKind.UpdatesItself;

    /// <summary>The running copy: <see cref="Environment.ProcessPath"/> and the folder its code was loaded from.</summary>
    public static Installation Current() => Describe(Environment.ProcessPath, AppContext.BaseDirectory);

    public static Installation Describe(string? processPath, string baseDirectory)
    {
        // A release is one file. A build from source has discern.dll beside it, and `dotnet discern.dll` runs dotnet itself.
        if (processPath is null)
            return new Installation(InstallKind.FromSource, "");
        var path = processPath.Replace('\\', '/');
        if (Path.GetFileNameWithoutExtension(path[(path.LastIndexOf('/') + 1)..]).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            || File.Exists(Path.Combine(baseDirectory, "discern.dll")))
            return new Installation(InstallKind.FromSource, processPath);

        // Homebrew: the formula puts discern in <prefix>/Cellar/discern/<version>/bin, linked from
        // <prefix>/bin; ProcessPath follows the link on macOS and Linux. winget: a portable app is
        // unpacked into WinGet\Packages\<id>_<source> under %LOCALAPPDATA%\Microsoft for one user, or
        // under %ProgramFiles% for everyone, and may run through a link in WinGet\Links beside it.
        var kind =
            path.Contains("/Cellar/", StringComparison.Ordinal) || path.StartsWith("/opt/homebrew/", StringComparison.Ordinal)
                || path.StartsWith("/home/linuxbrew/", StringComparison.Ordinal) ? InstallKind.Homebrew
            : path.Contains("/Microsoft/WinGet/", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/WinGet/Packages/", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/WinGet/Links/", StringComparison.OrdinalIgnoreCase) ? InstallKind.Winget
            : path.Contains("/scoop/apps/", StringComparison.OrdinalIgnoreCase) ? InstallKind.Scoop
            : InstallKind.UpdatesItself;
        return new Installation(kind, processPath);
    }
}
