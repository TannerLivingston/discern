using Extras.Cli.FolderPicking;
using Extras.Core.Paths;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

/// <summary>Small, consistent building blocks for talking to the user.</summary>
internal static class Ui
{
    /// <summary>A labelled menu choice whose value may be "nothing" (e.g. "Search again").</summary>
    public sealed record Choice<T>(string Label, T? Value);

    /// <summary>Reports progress straight to an action, on whichever thread reports it.</summary>
    public sealed class Callback<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }

    /// <summary>"31.4 GB", "820 MB", or "3.2 TB" for the free space on a NAS.</summary>
    public static string Size(long bytes) =>
        bytes >= 1_000_000_000_000 ? $"{bytes / 1e12:0.0} TB"
        : bytes >= 1_000_000_000 ? $"{bytes / 1e9:0.0} GB"
        : $"{Math.Max(bytes, 0) / 1e6:0} MB";

    /// <summary>The main steps of the flow, numbered in each step's heading ("step 2 of 5").</summary>
    public enum Stage
    {
        Library = 1,
        Disc,
        Names,
        Titles,
        Rip,
    }

    private static readonly int StageCount = Enum.GetValues<Stage>().Length;

    /// <summary>
    /// The heading that starts a step: a line in the banner's colours with the step's name, and
    /// "step 2 of 5" for the main steps. Side steps (changing the folder, languages) have no number.
    /// A heading already shown in this main step draws that step again in its place
    /// (<see cref="Screen.Step"/>), so call this at the top of a step's loop.
    /// </summary>
    /// <param name="ctrlC">
    /// What Ctrl+C does here, shown at the right of the line ("Ctrl+C to quit"), so there's always
    /// a way out in sight. Null leaves it out, for the last step.
    /// </param>
    public static void Step(string text, Stage? stage = null, string? ctrlC = "quit")
    {
        void Draw()
        {
            AnsiConsole.WriteLine();
            AnsiConsole.Write(new Widgets.StepHeader(text, stage is { } s ? $"step {(int)s} of {StageCount}" : null,
                ctrlC is null ? null : $"Ctrl+C to {ctrlC}"));
        }

        if (Screen.Current is { } screen)
            screen.Step(text, (int?)stage, Draw);
        else
            Draw();
    }

    /// <summary>A plain line: what's happening, or what the user should know. Default colour, so it reads on any background.</summary>
    public static void Info(string text) => AnsiConsole.MarkupLine(Markup.Escape(text));

    /// <summary>A side remark the user can skip: how something works, where a window may appear.</summary>
    public static void Hint(string text) => AnsiConsole.MarkupLine($"[{Theme.Muted}]{Markup.Escape(text)}[/]");

    public static void Success(string text) => SuccessMarkup(Markup.Escape(text));

    /// <summary>A ✓ line from markup, e.g. with a bold path.</summary>
    public static void SuccessMarkup(string markup) => AnsiConsole.Write(Widgets.Marked($"[{Theme.Ok}]✓[/]", markup));

    public static void Warning(string text) => AnsiConsole.Write(Widgets.Marked($"[{Theme.Warn} bold]⚠[/]", Markup.Escape(text)));

    public static void Error(string text) => AnsiConsole.Write(Widgets.Marked($"[{Theme.Bad} bold]✗[/]", Markup.Escape(text)));

    /// <summary>
    /// A note about something listed above it, e.g. "#3" and what to check about title 3: the
    /// marker muted, the text wrapping under itself.
    /// </summary>
    public static void Note(string marker, string text) =>
        AnsiConsole.Write(Widgets.Marked($"[{Theme.Muted}]{Markup.Escape(marker)}[/]", Markup.Escape(text), indent: 2));

    /// <summary>
    /// Something that stops the app or needs the user to act, in a red panel: what's wrong, then
    /// what to do about it.
    /// </summary>
    public static void Problem(string text, string? whatToDo = null)
    {
        var lines = new List<IRenderable> { new Markup(Markup.Escape(text)) };
        if (whatToDo is not null)
            lines.Add(new Markup($"[bold]What to do:[/] {Markup.Escape(whatToDo)}"));
        AnsiConsole.Write(Widgets.Card(new Rows(lines), $"[{Theme.Bad} bold]✗[/] [bold]Problem[/]", Theme.Bad));
    }

    /// <summary>
    /// A find worth showing off, in a green panel: e.g. the film TheDiscDB knows this disc as, with
    /// the release under it and what it names.
    /// </summary>
    public static void Found(string header, string title, string detail, string summary) =>
        AnsiConsole.Write(Widgets.Card(
            new Rows(
                new Markup($"[bold]{Markup.Escape(title)}[/]"),
                new Markup(Markup.Escape(detail)),
                new Text(""),
                new Markup(Markup.Escape(summary))),
            $"[{Theme.Ok} bold]✓[/] [bold]{Markup.Escape(header)}[/]", Theme.Ok));

    /// <summary>
    /// An indented line of markup that wraps under itself, for instructions like "Press Enter to
    /// continue, F to …" (use <see cref="Key"/> for the keys).
    /// </summary>
    public static void Keys(string markup) =>
        AnsiConsole.Write(new Padder(new Markup(markup), new Padding(2, 0, 0, 0)));

    /// <summary>A key cap in a markup line: $"Press {Ui.Key("Enter")} to continue".</summary>
    public static string Key(string key) => Theme.Key(key);

    /// <summary>A spinner while waiting on something that can't report progress (a website, the disc's files).</summary>
    public static Status Status() =>
        AnsiConsole.Status().Spinner(Spinner.Known.Dots).SpinnerStyle(Theme.AccentStyle);

    /// <summary>A progress bar in Discern's colours: the accent while going, green when done.</summary>
    public static ProgressBarColumn Bar(int? width = null) => new()
    {
        Width = width,
        CompletedStyle = Theme.AccentStyle,
        FinishedStyle = Style.Parse(Theme.Ok),
        RemainingStyle = Theme.MutedStyle,
    };

    /// <summary>
    /// A pick-one menu (arrow keys and Enter). Labels are plain text. <paramref name="onEscape"/>
    /// is what Esc picks (Esc does nothing without it); <paramref name="selected"/> is where the
    /// highlight starts (the first choice without it). Long menus can be searched by typing.
    /// </summary>
    public static T? Menu<T>(string question, IEnumerable<Choice<T>> choices, Choice<T>? onEscape = null, Choice<T>? selected = null)
    {
        var list = choices.ToList();
        var prompt = new SelectionPrompt<Choice<T>>()
            .Title($"[bold]{Markup.Escape(question)}[/]")
            .PageSize(15)
            .HighlightStyle(Theme.Highlight)
            .WrapAround()
            .MoreChoicesText($"[{Theme.Muted}](more below: use the arrow keys)[/]")
            .UseConverter(choice => Markup.Escape(choice.Label))
            .AddChoices(list);
        if (list.Count > SearchFrom)
        {
            prompt.EnableSearch()
                .SearchPlaceholderText($"[{Theme.Muted}](type to search)[/]");
            prompt.SearchHighlightStyle = new Style(decoration: Decoration.Underline | Decoration.Bold);
        }
        if (onEscape is not null)
            prompt.AddCancelResult(onEscape);
        if (selected is not null)
            prompt.DefaultValue(selected);
        return AnsiConsole.Prompt(prompt).Value;
    }

    /// <summary>Menus with more choices than this can be searched by typing.</summary>
    private const int SearchFrom = 10;

    /// <summary>A tick-several list in Discern's style. Add the title, choices and instructions.</summary>
    public static MultiSelectionPrompt<T> TickList<T>() where T : notnull =>
        new MultiSelectionPrompt<T>()
            .HighlightStyle(Theme.Highlight)
            .WrapAround()
            .MoreChoicesText($"[{Theme.Muted}](more below: use the arrow keys)[/]");

    /// <summary>The key pressed since the last call, if any, without waiting.</summary>
    public static ConsoleKey? KeyPressed()
    {
        var input = AnsiConsole.Console.Input;
        return input.IsKeyAvailable() ? input.ReadKey(intercept: true)?.Key : null;
    }

    /// <summary>
    /// Waits for Enter (null) or one of <paramref name="keys"/>. Q quits the app (say so in the
    /// line that lists the keys).
    /// </summary>
    public static ConsoleKey? WaitForEnterOrAny(params ConsoleKey[] keys)
    {
        while (true)
        {
            var key = AnsiConsole.Console.Input.ReadKey(intercept: true);
            if (key is null || key.Value.Key == ConsoleKey.Enter)
                return null;
            if (key.Value.Key == ConsoleKey.Q)
                Shutdown.Quit();
            if (keys.Contains(key.Value.Key))
                return key.Value.Key;
        }
    }

    /// <summary>
    /// Waits for Enter (returns false) or <paramref name="otherKey"/> (returns true). Q quits the
    /// app (say so in the line that lists the keys); other keys are ignored.
    /// </summary>
    public static bool WaitForEnterOr(ConsoleKey otherKey)
    {
        while (true)
        {
            var key = AnsiConsole.Console.Input.ReadKey(intercept: true);
            if (key is null || key.Value.Key == ConsoleKey.Enter)
                return false;
            if (key.Value.Key == ConsoleKey.Q)
                Shutdown.Quit();
            if (key.Value.Key == otherKey)
                return true;
        }
    }

    /// <summary>
    /// Asks for a folder with the system's folder window, or a typed path when no window can be
    /// shown (e.g. over SSH). Returns null if the user cancels.
    /// </summary>
    public static string? ChooseFolder(string prompt, string? startFolder)
    {
        Hint("Opening a folder window. It may appear behind this one.");
        var result = FolderPicker.Pick(prompt, startFolder);

        switch (result.Outcome)
        {
            case PickOutcome.Picked:
                return result.Path;
            case PickOutcome.Cancelled:
                return null;
            default:
                Info($"Couldn't open a folder window: {result.Reason}.");
                return AskForFolderPath(prompt);
        }
    }

    /// <summary>A typed, pasted or dragged-in folder path, checked to exist. Blank cancels.</summary>
    public static string? AskForFolderPath(string prompt)
    {
        Info("Type or paste the folder's path, or drag the folder onto this window, then press Enter. Leave it blank to cancel.");

        var answer = AnsiConsole.Prompt(
            new TextPrompt<string>($"{Markup.Escape(prompt)}:")
                .AllowEmpty()
                .Validate(text =>
                {
                    var path = NormalizePath(text);
                    return path is null || Directory.Exists(path)
                        ? ValidationResult.Success()
                        : ValidationResult.Error($"[{Theme.Bad} bold]✗[/] Can't find that folder. If it's on a NAS or an external drive, check it's connected.");
                }));

        return NormalizePath(answer);
    }

    /// <summary>Opens a web page in the user's browser. False if no browser could be started (e.g. over SSH).</summary>
    public static bool OpenInBrowser(string url)
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    public static string? NormalizePath(string? text) =>
        PathInput.Normalize(text, OperatingSystem.IsWindows(), AppPaths.HomeDirectory);
}
