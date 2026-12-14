using System.Reflection;
using System.Text;
using Extras.Cli;
using Extras.Core.Diagnostics;
using Extras.Core.DvdCompare;
using Extras.Core.Paths;
using Extras.Core.Settings;
using Spectre.Console;

Console.OutputEncoding = Encoding.UTF8;

var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "dev";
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

if (!AnsiConsole.Profile.Capabilities.Interactive)
{
    Console.Error.WriteLine("dvd-extras asks questions as it goes, so run it in a terminal window.");
    return 1;
}

var settingsStore = new SettingsStore(AppPaths.ConfigDirectory);
using var dvdCompare = new DvdCompareClient(AppPaths.CacheDirectory);
var runLog = new RunLog(Path.Combine(AppPaths.CacheDirectory, "makemkv-logs"));
var flow = new MainFlow(settingsStore, dvdCompare, runLog);

Ui.Title($"DVD Extras Ripper {version}");

switch (command)
{
    case null:
        return await flow.RunAsync(CancellationToken.None);

    case "--library":
        return flow.SwitchLibrary(settingsStore.Load()) is null ? 1 : 0;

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
        DVD Extras Ripper {version}
        Rips a disc with MakeMKV, naming the film and its extras from dvdcompare.net
        and laying them out the way Jellyfin expects.

        Usage:
          dvd-extras                 Start (asks everything step by step; press L at the
                                     start to switch library folder, e.g. Movies or TV Shows)
          dvd-extras --library       Switch library folder without starting
          dvd-extras --pick-folder   Try the folder window without changing anything
          dvd-extras --help          Show this help

        Settings: {Path.Combine(AppPaths.ConfigDirectory, "settings.json")}
        MakeMKV logs: {Path.Combine(AppPaths.CacheDirectory, "makemkv-logs")}
        """);
}
