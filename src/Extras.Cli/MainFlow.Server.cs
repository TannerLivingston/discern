using Extras.Core.Output.MediaServers;
using Extras.Core.Settings;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>"Files are named and arranged for Jellyfin", for the start screen.</summary>
    private static string MediaServerText(AppSettings settings) =>
        $"Files are named and arranged for {settings.MediaServerProfile.Name}";

    /// <summary>
    /// Asks which media server the library is for, and remembers it. Asked once at the start when
    /// it was never chosen; S at the start, or <c>discern --server</c>, changes it. Only new rips
    /// follow a change: films already saved stay as they are.
    /// </summary>
    public void ChooseMediaServer(AppSettings settings)
    {
        var current = settings.MediaServer;
        if (current is null)
            Ui.Info("Which media server is your library for? Discern names and arranges files the way it expects. You can change this later.");

        var choices = MediaServerProfile.All
            .Select(p => new Ui.Choice<MediaServer>(p.Server == MediaServer.Kodi ? "Kodi (shows extras from Kodi 21 on)" : p.Name, p.Server))
            .ToList();
        var picked = Ui.Menu("Which media server do you use?", choices,
            selected: choices.FirstOrDefault(c => c.Value == current) ?? choices[0]);

        if (picked == current)
        {
            Ui.Info($"Still {MediaServerProfile.For(picked).Name}.");
            return;
        }

        settings.MediaServer = picked;
        settingsStore.Save(settings);
        Ui.Success($"{MediaServerText(settings)} (remembered for next time)");
        if (current is not null)
            Ui.Info("Films you've already saved stay as they are; this applies to new rips.");
    }
}
