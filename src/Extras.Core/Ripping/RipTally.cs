using Extras.Core.Planning;

namespace Extras.Core.Ripping;

/// <summary>
/// How each ticked title fared over one rip, retries included. Only a title's latest try counts,
/// so one that failed and then saved on a retry is saved, and a retry never rips a saved title
/// again. Titles the user chose to skip are kept apart from failures.
/// </summary>
public sealed class RipTally(IReadOnlyList<PlannedTitle> titles)
{
    private readonly Dictionary<PlannedTitle, RipOutcome> _latest = [];
    private readonly HashSet<PlannedTitle> _skipped = [];

    /// <summary>The ticked titles, in the order they're ripped.</summary>
    public IReadOnlyList<PlannedTitle> Titles => titles;

    /// <summary>Records a try. It replaces any earlier try of the same title.</summary>
    public void Record(RipOutcome outcome)
    {
        _latest[outcome.Title] = outcome;
        _skipped.Remove(outcome.Title);
    }

    /// <summary>
    /// Records that the user skipped a title (e.g. the NAS couldn't be reached). A title that was
    /// already tried keeps that try's outcome.
    /// </summary>
    public void Skip(PlannedTitle title)
    {
        if (!_latest.ContainsKey(title))
            _skipped.Add(title);
    }

    /// <summary>The latest try of <paramref name="title"/>, or null if it hasn't been tried.</summary>
    public RipOutcome? OutcomeOf(PlannedTitle title) => _latest.GetValueOrDefault(title);

    public bool WasSkipped(PlannedTitle title) => _skipped.Contains(title);

    /// <summary>The latest try of each title tried, in order.</summary>
    public IReadOnlyList<RipOutcome> Outcomes => titles.Where(_latest.ContainsKey).Select(t => _latest[t]).ToList();

    /// <summary>Titles whose latest try failed, in order: what a retry rips.</summary>
    public IReadOnlyList<PlannedTitle> Failed =>
        titles.Where(t => _latest.TryGetValue(t, out var outcome) && outcome.Kind == RipOutcomeKind.Failed).ToList();

    /// <summary>Titles saved, including those saved aside for checking.</summary>
    public int SavedCount => _latest.Values.Count(o => o.Kind != RipOutcomeKind.Failed);
}
