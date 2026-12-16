using Extras.Core.Planning;

namespace Extras.Cli;

/// <summary>
/// The words the checklist and the confirm screen use, which differ between ripping a disc and
/// moving files ripped earlier (<see cref="RipPlan.FromFiles"/>). The screens are the same.
/// </summary>
internal sealed class ChecklistWords
{
    private readonly bool _files;

    private ChecklistWords(bool files) => _files = files;

    public static readonly ChecklistWords Disc = new(files: false);

    public static readonly ChecklistWords Files = new(files: true);

    public static ChecklistWords For(RipPlan plan) => plan.FromFiles ? Files : Disc;

    /// <summary>"title" or "file", for counts.</summary>
    public string Unit => _files ? "file" : "title";

    /// <summary>"3 titles", "1 file".</summary>
    public string Count(int count) => $"{count} {Unit}{(count == 1 ? "" : "s")}";

    public string ChecklistStep => _files ? "What's in the folder" : "What's on the disc";

    /// <summary>The ticks column's heading.</summary>
    public string TickColumn => _files ? "Move" : "Rip";

    /// <summary>The first column's heading: the title's number on the disc, or the file's name.</summary>
    public string NumberColumn => _files ? "File" : "#";

    /// <summary>"7", or "title_t07.mkv" for a file.</summary>
    public string Number(PlannedTitle title) => _files ? title.Title.OutputFileName : title.Title.Index.ToString();

    /// <summary>"#7", or "title_t07.mkv", where a title is referred to in a line of text.</summary>
    public string Reference(PlannedTitle title) => _files ? title.Title.OutputFileName : $"#{title.Title.Index}";

    /// <summary>"Rip the 8 ticked titles (41.1 GB)".</summary>
    public string GoAhead(int ticked, string size)
    {
        var what = $"{ticked} ticked {Unit}{(ticked == 1 ? "" : "s")}";
        return _files ? $"Move and rename the {what} ({size})" : $"Rip the {what} ({size})";
    }

    public string ChooseTitles => _files ? "Choose which files to move…" : "Choose which titles to rip…";

    public string ChooseTitlesPrompt => _files ? "Which files should be moved?" : "Which titles should be ripped?";

    public string EditTitle => _files ? "Rename a file, change its folder, or mark the film…" : "Rename a title, change its folder, or mark the film…";

    public string WhichTitle => _files ? "Which file?" : "Which title?";

    public string Quit => _files ? "Quit without moving anything" : "Quit without ripping";

    public string Tick => _files ? "Move it" : "Rip it";

    public string Untick => _files ? "Leave it where it is" : "Don't rip it";

    public string Pal => _files
        ? "These files are from a PAL disc, which plays about 4% faster, so dvdcompare's running times were shortened to match."
        : "This is a PAL disc, which plays about 4% faster, so dvdcompare's running times were shortened to match.";

    public string WhereFound => _files ? "among these files" : "on this disc";

    public string CheckAfterwards => _files ? "Check them after moving." : "Check them after ripping.";

    public string FilmAlreadySavedQuestion => _files ? "What should happen to this file?" : "What should happen to this disc's copy?";

    public string SkipFilm => _files ? "Leave this file where it is; keep the one that's there" : "Don't rip the film; keep the one that's there";

    public string ConfirmStep => _files ? "Ready to move" : "Ready to rip";

    public string Start => _files ? "Move them" : "Start ripping";
}
