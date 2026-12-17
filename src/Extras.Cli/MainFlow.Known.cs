using Extras.Core.MakeMkv;
using Extras.Core.TheDiscDb;
using Spectre.Console;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>
    /// What the TheDiscDB lookup found. <paramref name="Known"/>: the disc's entry, when it's found
    /// and the user wants its names. <paramref name="NotInTheDiscDb"/>: TheDiscDB answered that it
    /// doesn't have the disc, so the user could add it there after the rip. <paramref name="IsSeries"/>:
    /// TheDiscDB has the disc as a TV series, but the user chose to find the show on TVmaze instead.
    /// </summary>
    private sealed record DiscLookup(KnownDisc? Known, bool NotInTheDiscDb, bool IsSeries = false);

    private static readonly DiscLookup NothingFound = new(null, false);

    /// <summary>
    /// The first stop: looks this exact disc up on TheDiscDB by its fingerprint, which names
    /// every title with nothing to search for. Without a usable entry, the film is found on
    /// dvdcompare instead.
    /// </summary>
    /// <param name="tvLibrary">The library holds TV shows, so without an entry the show is found on TVmaze.</param>
    private async Task<DiscLookup> LookUpDiscAsync(OpticalDrive drive, CancellationToken cancellationToken, bool tvLibrary = false)
    {
        var otherwise = tvLibrary ? "find the show on TVmaze" : "find the film on dvdcompare.net";
        Ui.Step("Look the disc up on TheDiscDB", Ui.Stage.Names);

        var fingerprint = await Ui.Status().StartAsync(
            "Reading the disc's fingerprint…", _ => ReadFingerprintAsync(drive, cancellationToken));
        if (fingerprint is null)
        {
            Ui.Info($"Couldn't read the disc's files to look it up, so you'll {otherwise} instead.");
            return NothingFound;
        }

        IReadOnlyList<KnownDisc> found;
        try
        {
            found = await Ui.Status().StartAsync(
                "Looking the disc up on TheDiscDB…", _ => theDiscDb.FindAsync(fingerprint, cancellationToken));
        }
        catch (TheDiscDbException e)
        {
            Ui.Warning($"{e.Message} You'll {otherwise} instead.");
            return NothingFound;
        }

        if (found.Count == 0)
        {
            Ui.Info($"This disc isn't in TheDiscDB yet, so you'll {otherwise} instead.");
            return new DiscLookup(null, NotInTheDiscDb: true);
        }

        var known = found.Count == 1
            ? found[0]
            : Ui.Menu("TheDiscDB lists this disc more than once. Which is yours?",
                found.Select(d => new Ui.Choice<KnownDisc>($"{d.Film.DisplayName} · {d.Describe}", d)))!;

        if (known.IsSeries)
        {
            var episodes = known.Titles.Count(t => t.ItemType.Equals(KnownTitle.EpisodeType, StringComparison.OrdinalIgnoreCase));
            var others = known.Titles.Count(t => t.IsNamed) - episodes;
            Ui.Found("Found on TheDiscDB", known.Film.DisplayName, known.Describe,
                $"TheDiscDB lists this as a TV series, and names {episodes} episode{(episodes == 1 ? "" : "s")} and {others} extra{(others == 1 ? "" : "s")} on this disc.");
            Ui.Keys($"Press {Ui.Key("Enter")} to use its names, {Ui.Key("T")} to find the show on TVmaze instead, or {Ui.Key("Q")} to quit.");
            return Ui.WaitForEnterOr(ConsoleKey.T) ? new DiscLookup(null, NotInTheDiscDb: false, IsSeries: true) : new DiscLookup(known, NotInTheDiscDb: false);
        }

        var extras = known.Titles.Count(t => t.IsNamed && !t.IsMainMovie);
        var film = known.Titles.Any(t => t.IsMainMovie) ? "the film and " : "";
        Ui.Found("Found on TheDiscDB", known.Film.DisplayName, known.Describe, $"TheDiscDB names {film}{extras} extra{(extras == 1 ? "" : "s")} on this disc.");

        Ui.Keys($"Press {Ui.Key("Enter")} to use its names, {Ui.Key("D")} to find the film on dvdcompare.net instead, or {Ui.Key("Q")} to quit.");
        return Ui.WaitForEnterOr(ConsoleKey.D) ? NothingFound : new DiscLookup(known, NotInTheDiscDb: false);
    }

    /// <summary>Finds where the disc is mounted and reads its fingerprint; null if it can't.</summary>
    private static async Task<DiscFingerprint?> ReadFingerprintAsync(OpticalDrive drive, CancellationToken cancellationToken)
    {
        // A disc that has only just loaded can take a moment to be mounted.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (DiscMount.FindRoot(drive.DevicePath, drive.DiscName) is { } root)
                return await Task.Run(() => DiscFingerprint.Read(root), cancellationToken);
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        return null;
    }
}
