using Extras.Core.Output;
using Extras.Core.Planning;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>
    /// Just before ripping: checks the film's folder can still be reached (a NAS share may have
    /// disconnected since the start) and has room for the ticked titles. Returns true to rip,
    /// false to go back to the list, or null to quit. If the free space can't be read, it says so
    /// and carries on.
    /// </summary>
    private static bool? CheckDestination(RipPlan plan)
    {
        var needed = Destination.BytesNeeded(plan.Ticked.Select(t => t.Title), plan.Languages);
        while (true)
        {
            var report = Destination.Check(plan.MovieFolder, needed);
            if (!report.Reachable)
            {
                Ui.Warning($"Can't reach {LibraryFolderOf(plan)}");
                Ui.Info("If it's on your NAS, connect the share (in Finder or File Explorer), then choose Try again.");
                switch (Ui.Menu("What now?", [
                            new Ui.Choice<string>("Try again", "retry"),
                            new Ui.Choice<string>("← Back to the list", "back"),
                            new Ui.Choice<string>("Quit", "quit"),
                        ]))
                {
                    case "back":
                        return false;
                    case "quit":
                        return null;
                    default:
                        continue;
                }
            }

            var free = Ui.Size(report.BytesFree ?? 0);
            switch (report.Space)
            {
                case SpaceVerdict.Fits:
                    Ui.Success($"There's room: {free} free.");
                    return true;

                case SpaceVerdict.Unknown:
                    Ui.Info($"Couldn't check how much space is free there, so make sure there's room for about {Ui.Size(needed)}.");
                    return true;

                case SpaceVerdict.Tight:
                    Ui.Warning($"It may not fit: the ticked titles need about {Ui.Size(needed)}, and there's {free} free in {report.Folder}.");
                    Ui.Info("The sizes are MakeMKV's estimates, and the files usually come out a little smaller.");
                    return Ui.Menu("What now?", [
                        new Ui.Choice<string>("Start ripping", "rip"),
                        new Ui.Choice<string>("← Back to the list, to untick some titles", "back"),
                    ]) == "rip";

                default:
                    Ui.Warning($"Not enough space: the ticked titles need about {Ui.Size(needed)}, and there's only {free} free in {report.Folder}.");
                    if (Ui.Menu("What now?", [
                            new Ui.Choice<string>("← Back to the list, to untick some titles", "back"),
                            new Ui.Choice<string>("Rip anyway", "rip"),
                        ]) != "rip")
                        return false;
                    Ui.Info("If a title won't fit, Discern pauses before it, so you can free up space or skip it.");
                    return true;
            }
        }
    }

    /// <summary>The library folder the film's folder is in, as the user knows it.</summary>
    private static string LibraryFolderOf(RipPlan plan) => Path.GetDirectoryName(plan.MovieFolder) ?? plan.MovieFolder;
}
