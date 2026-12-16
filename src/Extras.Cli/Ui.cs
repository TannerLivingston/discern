using Extras.Cli.FolderPicking;
using Extras.Core.Paths;
using Spectre.Console;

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

    public static void Step(string text)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[bold deepskyblue1]{Markup.Escape(text)}[/]");
    }

    public static void Info(string text) => AnsiConsole.MarkupLine($"[grey]{Markup.Escape(text)}[/]");

    public static void Success(string text) => AnsiConsole.MarkupLine($"[green]✓[/] {Markup.Escape(text)}");

    public static void Warning(string text) => AnsiConsole.MarkupLine($"[yellow]⚠ {Markup.Escape(text)}[/]");

    public static void Error(string text) => AnsiConsole.MarkupLine($"[red]✗ {Markup.Escape(text)}[/]");

    /// <summary>
    /// A pick-one menu (arrow keys and Enter). Labels are plain text. <paramref name="onEscape"/>
    /// is what Esc picks (Esc does nothing without it); <paramref name="selected"/> is where the
    /// highlight starts (the first choice without it).
    /// </summary>
    public static T? Menu<T>(string question, IEnumerable<Choice<T>> choices, Choice<T>? onEscape = null, Choice<T>? selected = null)
    {
        var prompt = new SelectionPrompt<Choice<T>>()
            .Title(Markup.Escape(question))
            .PageSize(15)
            .MoreChoicesText("[grey](more below: use the arrow keys)[/]")
            .UseConverter(choice => Markup.Escape(choice.Label))
            .AddChoices(choices);
        if (onEscape is not null)
            prompt.AddCancelResult(onEscape);
        if (selected is not null)
            prompt.DefaultValue(selected);
        return AnsiConsole.Prompt(prompt).Value;
    }

    /// <summary>The key pressed since the last call, if any, without waiting.</summary>
    public static ConsoleKey? KeyPressed()
    {
        var input = AnsiConsole.Console.Input;
        return input.IsKeyAvailable() ? input.ReadKey(intercept: true)?.Key : null;
    }

    /// <summary>
    /// Waits for Enter (returns false) or <paramref name="otherKey"/> (returns true); other keys are ignored.
    /// </summary>
    /// <summary>Waits for Enter (null) or one of <paramref name="keys"/>.</summary>
    public static ConsoleKey? WaitForEnterOrAny(params ConsoleKey[] keys)
    {
        while (true)
        {
            var key = AnsiConsole.Console.Input.ReadKey(intercept: true);
            if (key is null || key.Value.Key == ConsoleKey.Enter)
                return null;
            if (keys.Contains(key.Value.Key))
                return key.Value.Key;
        }
    }

    public static bool WaitForEnterOr(ConsoleKey otherKey)
    {
        while (true)
        {
            var key = AnsiConsole.Console.Input.ReadKey(intercept: true);
            if (key is null || key.Value.Key == ConsoleKey.Enter)
                return false;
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
        Info("Opening a folder window. It may appear behind this one.");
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
                        : ValidationResult.Error("[red]Can't find that folder. If it's on your NAS, check the share is connected.[/]");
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
