using Extras.Core.Settings;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    private const string TheDiscDbContributeUrl = "https://thediscdb.com/contribute";

    /// <summary>
    /// After ripping a disc TheDiscDB doesn't have, suggests adding it there, so the next person
    /// with the disc gets every title named automatically. TheDiscDB's site does the work (it reads
    /// the disc in the browser and walks the user through the rest), so this only opens the page.
    /// Nothing is sent from here. "Don't ask again" turns it off.
    /// </summary>
    private void OfferContribution(AppSettings settings)
    {
        if (!settings.OfferTheDiscDbContributions)
            return;

        Ui.Step("Add this disc to TheDiscDB?");
        Ui.Info("This disc isn't in TheDiscDB yet. If you add it, the next person who rips it gets every title named automatically.");
        Ui.Info("TheDiscDB's website reads the disc in your browser and walks you through the rest. You'll need a GitHub account " +
                "to sign in, and the disc's case for its barcode number and cover. Leave the disc in the drive to do it now.");
        Ui.Info($"The page is {TheDiscDbContributeUrl}");

        Ui.Choice<string> notNow = new("Not now", null);
        var choice = Ui.Menu("Open TheDiscDB in your browser?", [
            new Ui.Choice<string>("Open it", "open"),
            notNow,
            new Ui.Choice<string>("Don't ask again", "never"),
        ], onEscape: notNow);

        switch (choice)
        {
            case "open":
                if (Ui.OpenInBrowser(TheDiscDbContributeUrl))
                    Ui.Success("Opened TheDiscDB in your browser.");
                else
                    Ui.Warning($"Couldn't open your browser. Go to {TheDiscDbContributeUrl} yourself.");
                break;

            case "never":
                settings.OfferTheDiscDbContributions = false;
                settingsStore.Save(settings);
                Ui.Info($"Discern won't ask again. To be asked again, set \"OfferTheDiscDbContributions\" to true in {settingsStore.FilePath}.");
                break;
        }
    }
}
