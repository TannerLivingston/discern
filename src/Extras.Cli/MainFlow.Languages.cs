using Extras.Core.MakeMkv;
using Extras.Core.Planning;
using Extras.Core.Settings;
using Spectre.Console;
using Language = Extras.Core.MakeMkv.LanguageCodes.Language;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>"Keeping English and French audio and subtitles" or "Keeping every language".</summary>
    private static string PreferredLanguagesText(AppSettings settings) => settings.PreferredLanguages is { Count: > 0 } codes
        ? $"Keeping {Names(codes.Select(c => new Language(c, LanguageCodes.Name(c))))} audio and subtitles; other languages are left out"
        : "Keeping every audio and subtitle language";

    /// <summary>The startup choice: languages whose audio and subtitles every rip keeps.</summary>
    private void ChoosePreferredLanguages(AppSettings settings)
    {
        Ui.Info("Discern keeps the audio and subtitles in the languages you tick and leaves the rest out, which saves space. "
                + "You can still change them for each disc. Tick none to keep every language.");

        var current = settings.PreferredLanguages ?? [];
        var choices = LanguageCodes.Common
            .Concat(current.Where(c => !LanguageCodes.Common.Any(l => LanguageCodes.Same(l.Code, c))).Select(c => new Language(c, c)))
            .ToList();
        var prompt = Ui.TickList<Language>()
            .Title("Which languages do you want?")
            .NotRequired()
            .PageSize(15)
            .MoreChoicesText("[grey50](more below: use the arrow keys)[/]")
            .InstructionsText("[grey50](Space ticks or unticks a language. Enter when done.)[/]")
            .UseConverter(l => Markup.Escape(l.Name))
            .AddChoices(choices);
        foreach (var language in choices.Where(l => current.Any(c => LanguageCodes.Same(c, l.Code))))
            prompt.Select(language);

        var picked = AnsiConsole.Prompt(prompt).Select(l => l.Code).ToList();
        settings.PreferredLanguages = picked.Count == 0 ? null : picked;
        settingsStore.Save(settings);
        Ui.Success($"{PreferredLanguagesText(settings)} (remembered for next time)");
    }

    /// <summary>The audio and subtitle languages on the disc: the film's first, in its order, then the rest.</summary>
    private static (List<Language> Audio, List<Language> Subtitles) LanguagesOnDisc(RipPlan plan)
    {
        var tracks = plan.Titles
            .OrderBy(t => t.Role == PlannedRole.Film ? 0 : 1).ThenBy(t => t.Title.Index)
            .SelectMany(t => t.Title.Tracks)
            .Where(t => !t.IsDerived && t.LanguageCode.Length > 0)
            .ToList();
        return (Distinct(TrackKind.Audio), Distinct(TrackKind.Subtitles));

        List<Language> Distinct(TrackKind kind) => tracks.Where(t => t.Kind == kind)
            .GroupBy(t => LanguageCodes.Canonical(t.LanguageCode))
            .Select(g => new Language(g.First().LanguageCode, g.First().LanguageName.Length > 0 ? g.First().LanguageName : LanguageCodes.Name(g.Key)))
            .ToList();
    }

    private static bool Chosen(IReadOnlyList<string>? chosen, Language language) =>
        chosen is null || chosen.Any(c => LanguageCodes.Same(c, language.Code));

    /// <summary>"English and French audio, English subtitles", "all audio and subtitles" and the like.</summary>
    private static string LanguagesSummary(RipPlan plan)
    {
        var (audio, subtitles) = LanguagesOnDisc(plan);
        var kept = plan.Languages;
        if (kept.KeepsAll)
            return "all audio and subtitles";

        var keptAudio = audio.Where(l => Chosen(kept.Audio, l)).ToList();
        var keptSubtitles = subtitles.Where(l => Chosen(kept.Subtitles, l)).ToList();
        var audioText = keptAudio.Count == audio.Count ? "all audio"
            : keptAudio.Count == 0 ? "all audio (none of it is in your languages)"
            : $"{Names(keptAudio)} audio";
        var subtitleText = keptSubtitles.Count == subtitles.Count ? "all subtitles"
            : keptSubtitles.Count == 0 ? "no subtitles"
            : $"{Names(keptSubtitles)} subtitles";
        return $"{audioText}, {subtitleText}";
    }

    /// <summary>
    /// The languages block for the checklist and the confirm step: the audio and subtitle
    /// languages kept, with a green ✓, the ones left out, muted, and roughly what leaving them out
    /// saves. Nothing when the disc has only one language and all of it is kept.
    /// </summary>
    private static void ShowLanguages(RipPlan plan)
    {
        var (audio, subtitles) = LanguagesOnDisc(plan);
        var all = audio.Concat(subtitles).DistinctBy(l => LanguageCodes.Canonical(l.Code)).ToList();
        var kept = plan.Languages;
        if (all.Count == 0 || all.Count == 1 && kept.KeepsAll)
            return;

        var keptAudio = audio.Where(l => Chosen(kept.Audio, l)).ToList();
        var keptSubtitles = subtitles.Where(l => Chosen(kept.Subtitles, l)).ToList();
        var lines = new List<Widgets.LabelledLine>();
        if (audio.Count > 0)
            lines.Add(keptAudio.Count > 0
                ? new(true, "Audio", List(keptAudio))
                : new(true, "Audio", "all of it, since none is in your languages"));
        if (subtitles.Count > 0)
            lines.Add(keptSubtitles.Count > 0 ? new(true, "Subtitles", List(keptSubtitles)) : new(false, "Subtitles", "none"));

        // Left out altogether: none of its audio or subtitles are kept. When none of the audio is
        // in the chosen languages it's all kept, so no audio language is left out.
        bool On(List<Language> languages, Language language) => languages.Any(l => LanguageCodes.Same(l.Code, language.Code));
        var leftOut = all.Where(l => (!On(audio, l) || keptAudio.Count > 0 && !On(keptAudio, l)) && !On(keptSubtitles, l)).ToList();
        if (leftOut.Count > 0)
            lines.Add(new(false, "Left out", List(leftOut)));

        var saved = plan.Ticked.Sum(t => kept.BytesSaved(t.Title));
        var note = saved >= 50_000_000
            ? $"{(plan.Ticked.Any(t => kept.LeavesOutUnmeasuredAudio(t.Title)) ? "At least" : "About")} {Ui.Size(saved)} smaller."
            : null;
        AnsiConsole.WriteLine();
        AnsiConsole.Write(Widgets.Labelled("Languages", lines, note));

        if (plan.Film is { Ticked: true } film
            && film.Title.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Audio && !t.IsDerived) is { } first
            && !kept.Keeps(film.Title, first))
            Ui.Warning($"The film's first audio track is {first.LanguageName}, usually its original language, and it will be left out.");
    }

    /// <summary>Changes the languages for this disc only.</summary>
    private static void ChooseLanguages(RipPlan plan)
    {
        var (audio, subtitles) = LanguagesOnDisc(plan);
        Ui.Step("Audio and subtitle languages");
        Ui.Info("These are for this disc only; your usual languages are set on the start screen. Untick a language to leave its tracks out. "
                + "Tracks without a language are always kept, and a title whose audio is all in unticked languages keeps its audio.");

        var filmFirst = plan.Film?.Title.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Audio && !t.IsDerived)?.LanguageCode;
        var keptAudio = audio.Count == 0 ? [] : Pick("Which audio languages should be kept?", audio, plan.Languages.Audio, required: true,
            l => filmFirst is not null && LanguageCodes.Same(l.Code, filmFirst) ? "  (the film's first audio track)" : "");
        var keptSubtitles = subtitles.Count == 0 ? [] : Pick("Which subtitle languages should be kept?", subtitles, plan.Languages.Subtitles,
            required: false, _ => "");

        var chosen = new TrackLanguages(Merge(plan.Languages.Audio, audio, keptAudio), Merge(plan.Languages.Subtitles, subtitles, keptSubtitles));
        plan.Languages = chosen.KeepsAll ? TrackLanguages.All : chosen;
    }

    private static List<string> Pick(string question, List<Language> languages, IReadOnlyList<string>? current, bool required, Func<Language, string> note)
    {
        var prompt = Ui.TickList<Language>()
            .Title(question)
            .PageSize(15)
            .InstructionsText($"[grey50](Space ticks or unticks a language. Enter when done.{(required ? "" : " Untick them all for none.")})[/]")
            .UseConverter(l => Markup.Escape(l.Name + note(l)))
            .AddChoices(languages);
        if (required)
            prompt.Required();
        else
            prompt.NotRequired();
        foreach (var language in languages.Where(l => Chosen(current, l)))
            prompt.Select(language);
        return AnsiConsole.Prompt(prompt).Select(l => l.Code).ToList();
    }

    /// <summary>
    /// The disc's choice: <paramref name="kept"/> of its languages, plus the earlier choice for
    /// languages that aren't on it. Null (keep all) if nothing on the disc is left out and nothing
    /// was before.
    /// </summary>
    private static List<string>? Merge(IReadOnlyList<string>? earlier, List<Language> onDisc, List<string> kept)
    {
        if (earlier is null)
            return onDisc.All(l => kept.Contains(l.Code)) ? null : kept;
        return earlier.Where(c => !onDisc.Any(l => LanguageCodes.Same(l.Code, c)))
            .Concat(kept)
            .ToList();
    }

    /// <summary>"English, French, Polish": easier to scan than a sentence when there are many.</summary>
    private static string List(IEnumerable<Language> languages) => string.Join(", ", languages.Select(l => l.Name));

    private static string Names(IEnumerable<Language> languages)
    {
        var names = languages.Select(l => l.Name).ToList();
        return names.Count <= 1 ? string.Join("", names) : $"{string.Join(", ", names[..^1])} and {names[^1]}";
    }
}
