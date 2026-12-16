using Extras.Core.Output;

namespace Extras.Core.Matching;

/// <summary>
/// A named, timed extra listed by a source such as dvdcompare.net or TheDiscDB.
/// </summary>
/// <param name="Title">Cleaned up for display and for use as a file name.</param>
/// <param name="RawTitle">As dvdcompare lists it (entities decoded, leading dashes removed).</param>
/// <param name="Duration">Running time as listed.</param>
/// <param name="Depth">Nesting level: 0 for no leading dash, 1 for "- ", 2 for "-- ", and so on.</param>
/// <param name="Disc">The disc heading it appears under, e.g. "DISC ONE (Blu-ray)".</param>
/// <param name="Section">The nearest untimed heading above it, e.g. "Extras (with Play All)" or "Start-up Trailers".</param>
/// <param name="ParentTitle">For nested items (such as individual deleted scenes), the extra they belong to.</param>
/// <param name="Kind">The kind of extra, when the source says (TheDiscDB marks deleted scenes, trailers, interviews and so on); otherwise worked out from the names.</param>
public sealed record ListedExtra(
    string Title,
    string RawTitle,
    TimeSpan Duration,
    int Depth,
    string? Disc,
    string? Section,
    string? ParentTitle,
    ExtraKind? Kind = null)
{
    /// <summary>
    /// dvdcompare serves some accented letters and curly apostrophes as U+FFFD (the "�" replacement
    /// character), so the original letter is lost. Such names need a human to check them.
    /// </summary>
    public bool HasUnreadableCharacters => RawTitle.Contains('�');

    /// <summary>Trailers for other films that play when the disc starts. Rarely worth ripping.</summary>
    public bool IsStartupTrailer =>
        Section is not null && Section.Contains("start-up", StringComparison.OrdinalIgnoreCase);
}
