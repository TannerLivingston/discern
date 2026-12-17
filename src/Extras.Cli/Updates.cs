using Extras.Core.Updates;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// The update check at the start (at most once a day, quiet when offline), the notice when a newer
/// release is out, and installing it with U or <c>discern --update</c>.
/// </summary>
internal sealed class Updates(Installation installation, UpdateChecker checker, HttpClient http, string version)
{
    private Task<UpdateCheck>? _check;

    /// <summary>The newer release shown in the notice, if there is one.</summary>
    public ReleaseInfo? Available { get; private set; }

    /// <summary>True when the notice offered U: a newer release is out and this copy can replace itself.</summary>
    public bool CanInstall => Available is not null && installation.UpdatesItself;

    /// <summary>Starts the check in the background, unless it's turned off or this is a build from source.</summary>
    public void StartCheck(bool enabled)
    {
        if (installation.UpdatesItself)
            Updater.RemoveLeftovers(installation.ExecutablePath);
        if (enabled && installation.Kind != InstallKind.FromSource)
            _check = checker.CheckAsync(force: false, CancellationToken.None);
    }

    /// <summary>Waits for the check (a few seconds at most) and says if there's a newer release.</summary>
    public void ShowNotice()
    {
        if (_check is null)
            return;
        var result = _check.GetAwaiter().GetResult();
        _check = null;
        if (result.Newer is not { } newer)
            return;

        Available = newer;
        var lines = new List<Spectre.Console.Rendering.IRenderable>
        {
            new Markup($"[bold]Discern {Markup.Escape(newer.Version)}[/] is out (you have {Markup.Escape(version)})."),
        };
        if (newer.PageUrl.Length > 0)
            lines.Add(new Markup($"What's new: [link]{Markup.Escape(newer.PageUrl)}[/]"));
        if (installation.UpdateCommand is { } command)
            lines.Add(new Markup($"Update it with: [bold]{Markup.Escape(command)}[/]"));
        AnsiConsole.WriteLine();
        AnsiConsole.Write(Widgets.Card(new Rows(lines), $"[{Theme.Accent} bold]↑[/] [bold]Update available[/]", Theme.Accent));
    }

    /// <summary><c>discern --update</c>: checks now, and installs a newer release if there is one.</summary>
    public async Task<int> UpdateCommandAsync()
    {
        if (installation.Kind == InstallKind.FromSource)
        {
            Ui.Info("This copy of Discern runs from its source code, so it doesn't update itself: use git pull.");
            return 0;
        }
        if (installation.UpdatesItself)
            Updater.RemoveLeftovers(installation.ExecutablePath);

        var result = await checker.CheckAsync(force: true, CancellationToken.None);
        if (result.Problem is { } problem)
        {
            Ui.Error(problem);
            return 1;
        }
        if (result.Newer is not { } newer)
        {
            Ui.Success($"Discern {version} is the latest version.");
            return 0;
        }
        if (installation.UpdateCommand is { } command)
        {
            Ui.Info($"Discern {newer.Version} is out (you have {version}). Update it with: {command}");
            return 0;
        }

        return await InstallAsync(newer) ? 0 : 1;
    }

    /// <summary>Downloads and installs the release, showing progress. True if it's installed.</summary>
    public async Task<bool> InstallAsync(ReleaseInfo release)
    {
        Ui.Step($"Updating to Discern {release.Version}");

        UpdateOutcome outcome = UpdateOutcome.Failed("The update didn't run.");
        // Its last frame stays on screen but isn't kept, so steps aren't drawn again after this.
        Screen.Current?.Freeze();
        await AnsiConsole.Progress()
            .AutoClear(false)
            .Columns(new TaskDescriptionColumn(), Ui.Bar(), new PercentageColumn(), new DownloadedColumn())
            .StartAsync(async context =>
            {
                var task = context.AddTask("Downloading", maxValue: 1);
                var progress = new Ui.Callback<DownloadProgress>(p =>
                {
                    if (p.Total is > 0 and var total && task.MaxValue != total)
                        task.MaxValue = total;
                    task.Value = p.Bytes;
                });
                outcome = await new Updater(http, installation.ExecutablePath).InstallAsync(release, progress, CancellationToken.None);
                if (outcome.Installed)
                    task.Value = task.MaxValue;
                task.StopTask();
            });

        if (!outcome.Installed)
        {
            Ui.Error(outcome.Problem ?? "The update didn't finish.");
            Ui.Info($"Discern {version} is unchanged. You can also update with the install line on {release.PageUrl}");
            return false;
        }

        Ui.Success($"Discern {release.Version} is installed.");
        Ui.Info("Type discern to start the new version.");
        return true;
    }
}
