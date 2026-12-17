using System.Reflection;
using System.Text;
using Extras.Cli;
using Extras.Core.Diagnostics;
using Extras.Core.DvdCompare;
using Extras.Core.Paths;
using Extras.Core.Settings;
using Extras.Core.TheDiscDb;
using Extras.Core.Updates;
using Spectre.Console;

Console.OutputEncoding = Encoding.UTF8;
Theme.Configure(AnsiConsole.Console);
// Keeps what's shown, so a step the user goes back to is drawn again in its place.
AnsiConsole.Console = new Screen(AnsiConsole.Console);

// The release version, e.g. "0.2.0" or "0.2.0-beta.1", without the "+<commit>" the build adds.
var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()
    ?.InformationalVersion.Split('+')[0] ?? "dev";
var command = args.FirstOrDefault()?.ToLowerInvariant();

switch (command)
{
    case "-h" or "--help" or "help":
        PrintHelp();
        return 0;
    case "--version":
        Console.WriteLine(version);
        return 0;
}

var settingsStore = new SettingsStore(AppPaths.ConfigDirectory);
using var updateHttp = UpdateChecker.CreateHttpClient(version);
var updates = new Updates(Installation.Current(), new UpdateChecker(updateHttp, AppPaths.CacheDirectory, version), updateHttp, version);

if (command == "--update")
    return await updates.UpdateCommandAsync();

if (!AnsiConsole.Profile.Capabilities.Interactive)
{
    Console.Error.WriteLine("discern asks questions as it goes, so run it in a terminal window.");
    return 1;
}

Shutdown.Install();
if (command is null or "--rename")
    updates.StartCheck(settingsStore.Load().CheckForUpdates);

using var theDiscDb = new TheDiscDbClient(AppPaths.CacheDirectory);
using var dvdCompare = new DvdCompareClient(AppPaths.CacheDirectory);
var runLog = new RunLog(Path.Combine(AppPaths.CacheDirectory, "makemkv-logs"));
var flow = new MainFlow(settingsStore, theDiscDb, dvdCompare, runLog, updates);

Banner.Show(version);

switch (command)
{
    case null:
        return await flow.RunAsync(CancellationToken.None);

    case "--rename":
        return await flow.RunAsync(CancellationToken.None, rename: true);

    case "--library":
        return flow.SwitchLibrary(settingsStore.Load()) is null ? 1 : 0;

    case "--server":
        flow.ChooseMediaServer(settingsStore.Load());
        return 0;

    case "--pick-folder":
        // Tries the folder window on its own, without changing any settings.
        var picked = Ui.ChooseFolder("Pick any folder (nothing will be changed)", AppPaths.HomeDirectory);
        if (picked is null)
            Ui.Info("Cancelled.");
        else
            Ui.Success($"You picked: {picked}");
        return 0;

    default:
        Ui.Error($"Unknown option: {args[0]}");
        PrintHelp();
        return 1;
}

void PrintHelp()
{
    Console.WriteLine($"""
        {Banner.AppName} {version}
        Rips a disc with MakeMKV, naming the film and its extras (from TheDiscDB when it
        knows the disc, otherwise from dvdcompare.net), or a TV show's episodes (from
        TheDiscDB, otherwise TVmaze), and lays them out the way your media server
        expects: Jellyfin, Emby, Plex or Kodi.

        Usage:
          discern                    Start (asks everything step by step; at the start,
                                     F switches library folder, e.g. Movies or TV Shows,
                                     S changes media server, and L chooses the languages
                                     to keep)
          discern --rename           Name and file MKVs you've already ripped with the
                                     MakeMKV app (R at the start does the same)
          discern --library          Switch library folder, or say whether it holds films
                                     or TV shows, without starting
          discern --server           Change media server without starting
          discern --update           Update Discern to the latest release
          discern --pick-folder      Try the folder window without changing anything
          discern --help             Show this help

        Settings: {Path.Combine(AppPaths.ConfigDirectory, "settings.json")}
        MakeMKV logs: {Path.Combine(AppPaths.CacheDirectory, "makemkv-logs")}
        """);
}
