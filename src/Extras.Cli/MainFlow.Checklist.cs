using Extras.Core;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Settings;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    private static readonly TimeSpan ShortTitle = TimeSpan.FromMinutes(2);

    /// <summary>The checklist. Returns true to rip the ticked titles, false to quit.</summary>
    private bool Review(AppSettings settings, RipPlan plan)
    {
        var showShort = false;
        var words = ChecklistWords.For(plan);

        while (true)
        {
            ShowChecklist(plan, showShort);

            var ticked = plan.Ticked.Count();
            var hidden = plan.Titles.Count(t => IsHiddenShortTitle(t, showShort: false));
            var choices = new List<Ui.Choice<string>>();
            if (ticked > 0)
                choices.Add(new(words.GoAhead(ticked, Ui.Size(plan.TickedBytes)), "rip"));
            choices.Add(new(words.ChooseTitles, "choose"));
            choices.Add(plan.IsTv
                ? new("Rename a title, change its episode number or folder…", "edit")
                : new(words.EditTitle, "edit"));
            if (plan.IsTv)
                choices.Add(new("Number the episodes from another episode…", "renumber"));
            if (hidden > 0)
                choices.Add(new(showShort ? "Hide the short unidentified titles" : $"Show {hidden} short unidentified title{(hidden == 1 ? "" : "s")}", "short"));
            if (LanguagesOnDisc(plan) is var (audio, subtitles) && audio.Count + subtitles.Count > 0)
                choices.Add(new($"Audio and subtitle languages… ({LanguagesSummary(plan)})", "languages"));
            choices.Add(new("Change where it's saved…", "destination"));
            choices.Add(new(words.Quit, "quit"));

            switch (Ui.Menu("What next?", choices))
            {
                case "rip":
                    return true;
                case "quit":
                    return false;
                case "choose":
                    ChooseTitles(plan, showShort);
                    break;
                case "edit":
                    EditTitle(plan, showShort);
                    break;
                case "renumber":
                    NumberEpisodesFrom(plan);
                    break;
                case "short":
                    showShort = !showShort;
                    break;
                case "destination":
                    ChangeDestination(settings, plan);
                    break;
                case "languages":
                    ChooseLanguages(plan);
                    break;
            }
        }
    }

    /// <summary>Menu and logo clips: short, unidentified and unticked. Hidden unless asked for.</summary>
    private static bool IsHiddenShortTitle(PlannedTitle title, bool showShort) =>
        !showShort && title.Match.Role == TitleRole.Unknown && !title.Ticked && !title.Renamed && title.Title.Duration < ShortTitle;

    private static List<PlannedTitle> VisibleTitles(RipPlan plan, bool showShort) =>
        plan.Titles.Where(t => !IsHiddenShortTitle(t, showShort)).ToList();

    private static void ShowChecklist(RipPlan plan, bool showShort)
    {
        var words = ChecklistWords.For(plan);
        Ui.Step(words.ChecklistStep, Ui.Stage.Titles);
        AnsiConsole.MarkupLine($"Saving to [bold]{Markup.Escape(plan.MovieFolder)}[/]");

        var match = plan.MatchResult;
        if (match.PalAdjusted)
            Ui.Info(words.Pal);
        if (plan.IsTv)
            ShowTvSummary(plan);
        else if (match.Source == NameSource.TheDiscDb)
        {
            var found = match.ExtrasFound == match.Listed.Count ? $"all {match.Listed.Count}" : $"{match.ExtrasFound} of the {match.Listed.Count}";
            Ui.Info($"Names from TheDiscDB: {match.Disc}. Found {found} extras it names.");
        }
        else if (match.Listed.Count > 0)
        {
            Ui.Info($"Found {match.ExtrasFound} of the {match.Listed.Count} extras dvdcompare lists{(match.Disc is null ? "" : $" for {match.Disc}")}.");
        }

        var paths = plan.Paths();
        var visible = VisibleTitles(plan, showShort);
        AnsiConsole.Write(ChecklistTable(plan, paths, visible));

        foreach (var title in visible.Where(t => t.Match.Note is not null && (t.Ticked || t.Match.Role != TitleRole.Unknown)))
            Ui.Note(words.Reference(title), title.Match.Note!);
        if (visible.Any(t => t.Ticked && t.NameNeedsChecking))
            AnsiConsole.Write(Widgets.Marked("[yellow]⚠[/]", "dvdcompare lost some letters in these names (accents, curly apostrophes). Use Rename to fix them."));
        if (visible.Any(t => t.Ticked && t.Match.Uncertain))
            AnsiConsole.Write(Widgets.Marked("[yellow]?[/]", $"Another title or extra has nearly the same length, so these could be swapped. {words.CheckAfterwards}"));
        if (match.NotFound.Count > 0)
        {
            var names = string.Join(", ", match.NotFound.Take(6).Select(e => e.Title));
            var listed = match.Source == NameSource.TheDiscDb ? $"Named by TheDiscDB but not found {words.WhereFound}" : $"Listed by dvdcompare but not found by length {words.WhereFound}";
            Ui.Info($"{listed} ({match.NotFound.Count}): {names}{(match.NotFound.Count > 6 ? ", …" : "")}");
        }

        var hidden = plan.Titles.Count - visible.Count;
        if (hidden > 0)
            Ui.Info($"{hidden} short unidentified title{(hidden == 1 ? "" : "s")} hidden (menus, logos and the like).");
        ShowLanguages(plan);
    }

    /// <summary>
    /// The checklist's table. Ticked titles have a green ✓ and unticked ones a muted ·, with the
    /// whole row muted. When "What it is" and "Saved as" fit side by side they're two columns;
    /// in a narrower window "Saved as" goes on a second line under the name, so nothing wraps
    /// mid-path.
    /// </summary>
    private static Table ChecklistTable(RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, IReadOnlyList<PlannedTitle> visible)
    {
        var words = ChecklistWords.For(plan);
        var rows = visible.Select(t => (
            Title: t,
            What: DescribeMarkup(t),
            Saved: Path.GetRelativePath(plan.MovieFolder, paths[t]))).ToList();

        // Two text columns plus "#", "Rip", "Length", and each column's border and padding.
        var widest = rows.Count == 0 ? 0 : rows.Max(r => Markup.Remove(r.What).Length) + rows.Max(r => r.Saved.Length);
        var numberWidth = rows.Count == 0 ? 1 : rows.Max(r => words.Number(r.Title).Length);
        var sideBySide = AnsiConsole.Profile.Width >= 110 || widest + numberWidth + 3 + 3 + 7 + 16 <= AnsiConsole.Profile.Width;

        var table = new Table().Border(TableBorder.Rounded).BorderStyle(Theme.MutedStyle)
            .AddColumn(plan.FromFiles ? new TableColumn($"[bold]{words.NumberColumn}[/]") : new TableColumn($"[bold]{words.NumberColumn}[/]").RightAligned())
            .AddColumn(new TableColumn($"[bold]{words.TickColumn}[/]").Centered())
            .AddColumn(new TableColumn("[bold]Length[/]").RightAligned());
        if (sideBySide)
            table.AddColumn("[bold]What it is[/]").AddColumn("[bold]Saved as[/]");
        else
            table.AddColumn($"[bold]What it is[/] [{Theme.Muted}]→ saved as[/]");

        foreach (var (title, what, saved) in rows)
        {
            var muted = !title.Ticked;
            var savedMarkup = muted ? $"[{Theme.Muted}]{Markup.Escape(saved)}[/]" : Theme.PathMarkup(saved, boldLeaf: false);
            var cells = new List<IRenderable>
            {
                new Markup(muted ? $"[{Theme.Muted}]{Markup.Escape(words.Number(title))}[/]" : Markup.Escape(words.Number(title))),
                new Markup(title.Ticked ? $"[{Theme.Ok} bold]✓[/]" : $"[{Theme.Muted}]·[/]"),
                new Markup(muted ? $"[{Theme.Muted}]{Durations.Format(title.Title.Duration)}[/]" : Durations.Format(title.Title.Duration)),
            };
            if (sideBySide)
            {
                cells.Add(new Markup(what));
                cells.Add(new Markup(savedMarkup));
            }
            else
            {
                cells.Add(new Rows(new Markup(what), new Markup($"[{Theme.Muted}]→[/] {savedMarkup}")));
            }

            table.AddRow(cells);
        }

        return table;
    }

    private static string DescribeMarkup(PlannedTitle title)
    {
        var name = Markup.Escape(title.Name);
        var text = title.Role switch
        {
            PlannedRole.Film => "[bold]The film[/]" + (title.Name.Length > 0 ? $" ({name})" : ""),
            PlannedRole.Version => $"[bold]Another cut:[/] {name}",
            PlannedRole.Episode => $"[bold]{title.Episode?.Code}[/]" + (title.Name.Length > 0 ? $" {name}" : ""),
            _ when title.Renamed => name,
            _ => title.Match.Role switch
            {
                TitleRole.Unknown => "[grey50]Unidentified[/]",
                TitleRole.Duplicate => "[grey50]Same length as the film[/]",
                TitleRole.PlayAll => title.Match.Extra is null ? "Play all" : $"Play all: {name}",
                _ => name,
            },
        };

        if (title.NameNeedsChecking)
            text += " [yellow]⚠[/]";
        if (title.Match.Uncertain)
            text += " [yellow]?[/]";
        if (title.Match.Extra is { IsStartupTrailer: true })
            text += " [grey50](start-up trailer)[/]";
        if (title.AlreadySaved)
            text += " [green](already saved)[/]";
        return text;
    }

    /// <summary>
    /// Says which titles are already in the film's folder and were unticked for that reason, so
    /// nothing is ripped twice by accident.
    /// </summary>
    private static void ReportAlreadySaved(RipPlan plan, IReadOnlyList<PlannedTitle> unticked)
    {
        if (unticked.Count == 0)
            return;

        var paths = plan.Paths();
        var folder = Path.GetFileName(plan.MovieFolder);
        if (unticked.FirstOrDefault(t => t.Role == PlannedRole.Film) is { } film)
            AnsiConsole.MarkupLine($"[green]✓[/] The film is already saved in {Markup.Escape(folder)} as {Markup.Escape(Path.GetFileName(paths[film]))}, so it's unticked. "
                                   + "[grey50]Tick it to keep both copies or replace that one.[/]");

        var extras = unticked.Where(t => t.Role != PlannedRole.Film).ToList();
        if (extras.Count > 0)
        {
            var names = string.Join(", ", extras.Take(5).Select(t => t.Name)) + (extras.Count > 5 ? ", …" : "");
            var where = unticked.Count > extras.Count ? "there too" : $"in {folder}";
            AnsiConsole.MarkupLine($"[green]✓[/] {(extras.Count == 1 ? "1 extra is" : $"{extras.Count} extras are")} already saved {Markup.Escape(where)}, so "
                                   + $"{(extras.Count == 1 ? "it's" : "they're")} unticked: {Markup.Escape(names)}.");
        }
    }

    /// <summary>Plain text for menus: number, length, what it is and where it goes.</summary>
    private static string ChoiceLabel(RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, PlannedTitle title)
    {
        var what = title.Role switch
        {
            PlannedRole.Film => "The film",
            PlannedRole.Version => $"Another cut: {title.Name}",
            PlannedRole.Episode => $"{title.Episode?.Code} {title.Name}".TrimEnd(),
            _ when title.Renamed => title.Name,
            _ => title.Match.Role switch
            {
                TitleRole.Unknown => "Unidentified",
                TitleRole.Duplicate => "Same length as the film",
                TitleRole.PlayAll => title.Match.Extra is null ? "Play all" : $"Play all: {title.Name}",
                _ => title.Name,
            },
        };
        var saved = title.AlreadySaved ? "  (already saved)" : "";
        var number = plan.FromFiles ? title.Title.OutputFileName : $"#{title.Title.Index,-3}";
        return $"{number} {Durations.Format(title.Title.Duration),8}  {what}  →  {Path.GetRelativePath(plan.MovieFolder, paths[title])}{saved}";
    }

    private static void ChooseTitles(RipPlan plan, bool showShort)
    {
        var paths = plan.Paths();
        var visible = VisibleTitles(plan, showShort);
        var prompt = Ui.TickList<PlannedTitle>()
            .Title(ChecklistWords.For(plan).ChooseTitlesPrompt)
            .NotRequired()
            .PageSize(20)
            .MoreChoicesText("[grey50](more below: use the arrow keys)[/]")
            .InstructionsText("[grey50](Space ticks or unticks a title. Enter when done.)[/]")
            .UseConverter(title => Markup.Escape(ChoiceLabel(plan, paths, title)))
            .AddChoices(visible);
        foreach (var title in visible.Where(t => t.Ticked))
            prompt.Select(title);

        var selected = AnsiConsole.Prompt(prompt).ToHashSet();
        foreach (var title in visible)
            title.Ticked = selected.Contains(title);
    }

    private static void EditTitle(RipPlan plan, bool showShort)
    {
        var paths = plan.Paths();
        var words = ChecklistWords.For(plan);
        var title = Ui.Menu(
            words.WhichTitle,
            VisibleTitles(plan, showShort)
                .Select(t => new Ui.Choice<PlannedTitle>(ChoiceLabel(plan, paths, t), t))
                .Append(new Ui.Choice<PlannedTitle>("← Back", null)));
        if (title is null)
            return;
        if (plan.IsTv)
        {
            EditTvTitle(plan, title);
            return;
        }

        // Kodi keeps every extra in one folder, so there's no folder to pick.
        var kinds = plan.Profile.Kinds;
        var actions = new List<Ui.Choice<string>> { new(title.Ticked ? words.Untick : words.Tick, "toggle") };
        if (title.Role != PlannedRole.Film)
            actions.Add(new("Rename it…", "rename"));
        if (title.Role == PlannedRole.Extra && kinds.Count > 1)
            actions.Add(new("Move it to another folder…", "folder"));
        if (title.Role != PlannedRole.Film)
            actions.Add(new("This is the film", "film"));
        if (title.Role != PlannedRole.Version)
            actions.Add(new("This is another cut of the film…", "version"));
        if (title.Role != PlannedRole.Extra)
            actions.Add(kinds.Count > 1 ? new("This is an extra…", "folder") : new("This is an extra", "folder"));
        actions.Add(new("← Back", null));

        var which = plan.FromFiles ? title.Title.OutputFileName : $"Title {title.Title.Index}";
        switch (Ui.Menu($"{which} ({Durations.Format(title.Title.Duration)}):", actions))
        {
            case "toggle":
                title.Ticked = !title.Ticked;
                break;

            case "rename":
                var typed = AnsiConsole.Prompt(new TextPrompt<string>(title.Role == PlannedRole.Version ? "Label for this cut:" : "New name:")
                    .DefaultValue(title.Name));
                var name = FileNamer.ToSafeName(typed);
                if (name.Length > 0)
                {
                    title.Name = name;
                    title.Renamed = true;
                }
                break;

            case "folder":
                var kind = kinds.Count > 1
                    ? Ui.Menu("Which folder?", kinds.Select(k => new Ui.Choice<ExtraKind>(plan.Profile.ExtrasFolder(k), k)))
                    : title.Kind;
                plan.MakeExtra(title, kind);
                break;

            case "film":
                plan.MakeFilm(title);
                Ui.Info($"The film's file is named after its folder, as {plan.Profile.Name} expects.");
                break;

            case "version":
                Ui.Info(plan.Profile.CutsNote);
                var label = AnsiConsole.Prompt(new TextPrompt<string>("Label for this cut:").DefaultValue(title.Title.Resolution ?? "Extended Cut"));
                var safeLabel = FileNamer.ToSafeName(label);
                if (safeLabel.Length > 0)
                {
                    plan.MakeVersion(title, safeLabel);
                    title.Renamed = true;
                }
                break;
        }
    }

    /// <summary>Changes the film's folder: its name, the library it's in, or any folder at all.</summary>
    private void ChangeDestination(AppSettings settings, RipPlan plan)
    {
        while (true)
        {
            Ui.Step("Where it's saved");
            AnsiConsole.MarkupLine($"Save to  [bold]{Markup.Escape(plan.MovieFolder)}[/]");
            var next = Ui.Menu("Change it?", [
                new Ui.Choice<string>("Keep this folder", null),
                new Ui.Choice<string>(plan.IsTv ? "Change the show folder's name" : "Change the film folder's name", "rename"),
                new Ui.Choice<string>("Use a different library folder…", "library"),
                new Ui.Choice<string>("Browse for any folder…", "browse"),
            ]);

            switch (next)
            {
                case null:
                    if (plan.IsTv)
                        ReportEpisodesAlreadySaved(plan, plan.UntickAlreadySaved());
                    else
                        ReportAlreadySaved(plan, plan.UntickAlreadySaved());
                    return;

                case "rename":
                    Ui.Info(plan.IsTv
                        ? $"Each episode's file starts with the show folder's name, so {plan.Profile.Name} finds it: \"Show (Year)\"."
                        : $"The film's file is named after its folder, so {plan.Profile.Name} finds it: \"Title (Year)\".");
                    var parent = Path.GetDirectoryName(plan.MovieFolder) ?? plan.MovieFolder;
                    var typed = AnsiConsole.Prompt(new TextPrompt<string>("Folder name:").DefaultValue(Path.GetFileName(plan.MovieFolder)));
                    var safeName = FileNamer.ToSafeName(typed);
                    if (safeName.Length > 0)
                        plan.MovieFolder = Path.Combine(parent, safeName);
                    break;

                case "library":
                    if (SwitchLibrary(settings) is { } library)
                        plan.MovieFolder = Path.Combine(library, Path.GetFileName(plan.MovieFolder));
                    break;

                case "browse":
                    var start = Directory.Exists(plan.MovieFolder) ? plan.MovieFolder : Path.GetDirectoryName(plan.MovieFolder);
                    if (Ui.ChooseFolder("Choose the film's folder", start) is { } folder)
                        plan.MovieFolder = folder;
                    break;
            }
        }
    }

    /// <summary>
    /// When the film is already in the folder, asks what to do with this disc's copy. Returns
    /// false to go back to the checklist.
    /// </summary>
    private static bool ResolveFilmAlreadySaved(RipPlan plan)
    {
        if (!plan.FilmAlreadySaved)
            return true;

        var film = plan.Film!;
        var file = Path.GetFileName(plan.Paths()[film]);
        var label = film.Title.Resolution ?? "Version 2";

        Ui.Step("The film is already saved");
        Ui.Warning($"{file} is already in {plan.MovieFolder}.");
        var words = ChecklistWords.For(plan);
        switch (Ui.Menu(words.FilmAlreadySavedQuestion, [
                    new Ui.Choice<string>(words.SkipFilm, "skip"),
                    new Ui.Choice<string>($"Keep both: save this one as \"{plan.Profile.VersionName(Path.GetFileNameWithoutExtension(file), label)}.mkv\" ({plan.Profile.KeepBothNote})", "both"),
                    new Ui.Choice<string>("Replace the one that's there", "replace"),
                    new Ui.Choice<string>("← Back to the list", null),
                ]))
        {
            case "skip":
                film.Ticked = false;
                return true;
            case "both":
                plan.KeepBothFilms();
                return true;
            case "replace":
                if (!AnsiConsole.Confirm($"Replace {Markup.Escape(file)}? The old file is deleted once the new one is safely saved.", defaultValue: false))
                    return false;
                plan.ReplaceExistingFilm = true;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Shows what will be saved, as a tree, and asks to start.</summary>
    private static bool ConfirmRip(RipPlan plan)
    {
        var ticked = plan.Ticked.OrderBy(t => t.Role).ThenBy(t => t.Title.Index).ToList();
        if (ticked.Count == 0)
        {
            Ui.Info("Nothing is ticked.");
            return false;
        }

        var words = ChecklistWords.For(plan);
        Ui.Step(words.ConfirmStep, Ui.Stage.Titles);
        var paths = plan.Paths();
        var tree = new Tree(Theme.PathMarkup(plan.MovieFolder + Path.DirectorySeparatorChar)).Guide(TreeGuide.Line).Style(Theme.MutedStyle);
        // Grouped by the folder each file goes in: the film beside its folder's extras folders, or
        // a show's season folders (two kinds of extra can share a folder: Kodi keeps all in Extras).
        foreach (var folder in ticked
                     .GroupBy(t => Path.GetDirectoryName(Path.GetRelativePath(plan.MovieFolder, paths[t])) ?? "")
                     .OrderBy(g => g.Key.Length > 0)
                     .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var files = folder.OrderBy(t => t.Role).ThenBy(t => t.Episode?.Season).ThenBy(t => t.Episode?.Episode).ThenBy(t => t.Title.Index);
            if (folder.Key.Length == 0)
            {
                foreach (var title in files)
                    tree.AddNode($"{Markup.Escape(Path.GetFileName(paths[title]))}  [grey50]{Durations.Format(title.Title.Duration)}[/]");
                continue;
            }

            var node = tree.AddNode($"[bold]{Markup.Escape(folder.Key.Replace('\\', '/'))}/[/]");
            foreach (var title in files)
                node.AddNode($"{Markup.Escape(Path.GetFileName(paths[title]))}  [grey50]{Durations.Format(title.Title.Duration)}[/]");
        }

        if (plan.FromFiles)
        {
            AnsiConsole.Write(ConfirmCard(tree, $"{words.Count(ticked.Count)}, {Ui.Size(plan.TickedBytes)}, moved to this folder and renamed. Unticked files stay where they are."));
        }
        else
        {
            AnsiConsole.Write(ConfirmCard(tree, $"{ticked.Count} title{(ticked.Count == 1 ? "" : "s")}, about {Ui.Size(plan.TickedBytes)}, written straight to this folder."));
            ShowLanguages(plan);
            Ui.Info("MakeMKV reads the disc's layout again before each title, so each one starts with a short pause.");
        }
        if (plan.ReplaceExistingFilm && plan.Film is { Ticked: true })
            Ui.Warning("The film already in the folder will be replaced.");

        return Ui.Menu("Start?", [
            new Ui.Choice<string>(words.Start, "start"),
            new Ui.Choice<string>("← Back to the list", null),
        ]) == "start";
    }

    /// <summary>The tree of what will be saved and its size, in a panel headed "What will be saved".</summary>
    private static IRenderable ConfirmCard(Tree tree, string total) =>
        Widgets.Card(new Rows(tree, new Text(""), new Markup($"[bold]{Markup.Escape(total)}[/]")), "[bold]What will be saved[/]", Theme.Accent);
}
