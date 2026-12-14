namespace Extras.Core.Tests.DvdCompare;

/// <summary>
/// Made-up pages shaped like dvdcompare.net's HTML (structure only, no real listings), so the
/// tests don't depend on the live site or redistribute its content.
/// </summary>
internal static class SamplePages
{
    public const string SearchResults = """
        <html><body>
        <div class="col1-1">
          <a href="/comparisons/">comparisons</a>
          Found 2 result(s)
          <ul style="list-style-type:none;padding:0;margin-left:0">
            <li> <strong> <a href="film.php?fid=111" title="Tagline.">Example (The) (Blu-ray 4K) (2022)</a> </strong>
              <i>Winner: Draw </i>| Blu-ray ALL(America) vs Blu-ray ALL(Canada) </li>
            <li> <strong> <a href="film.php?fid=222">Example (The) (DVD) (2022)</a> </strong>
              <i>Winner: DVD R2 United Kingdom </i>| DVD R1(America) vs DVD R2(United Kingdom) </li>
          </ul>
        </div>
        </body></html>
        """;

    public const string NoSearchResults = """
        <html><body><div class="col1-1">Found 0 result(s)</div></body></html>
        """;

    /// <summary>
    /// Two editions with extras, one without, plus the non-edition headings and cells a real page has.
    /// The U+FFFD characters mirror how dvdcompare serves some accented letters.
    /// </summary>
    public const string FilmPage = """
        <html><body><table><tr>
        <td width="80%">
          <ul class="dvd">
            <li><div class="label">&nbsp;</div><div class="description">
              <h3><a name=1>DVD R1 America - Studio X <span class="disc-release-year">[2001 Release]</span><br><i>Special Edition</i></h3>
            </div></li>
            <li>
              <div class="label">Extras:</div>
              <div class="description"><b>DISC ONE (DVD)</b>
        <br />* The Film
        <br />Audio commentary by the director
        <br />Extras (with Play All)
        <br />- Deleted Scenes (6:00)
        <br />-- Scene at the Harbour (2:00)
        <br />-- Bj&#65533;rn&#39;s Farewell (4:00)
        <br />- &quot;Making the Example&quot; featurette (12:34)
        <br />- Design Gallery (40 images)
        <br />- &quot;Making the Example&quot; featurette (12:34)
        <br />Start-up Trailers
        <br />- &quot;Another Film&quot; (0:33)
        <br />
        <br /><b>DISC TWO (DVD)</b>
        <br />- Interview with the Director (1:02:03)
        <br />- Teaser: Part 1 (1:05)</div>
            </li>
            <li><div class="label">Subtitles:</div><div class="description">English (5:00 is not an extra)</div></li>
          </ul>
        </td>
        <td width="80%">
          <ul class="dvd">
            <li><div class="label">&nbsp;</div><div class="description"><h3>DVD R2 United Kingdom - Studio Y</h3></div></li>
            <li><div class="label">Extras:</div><div class="description">Theatrical Trailer (2:10)</div></li>
          </ul>
        </td>
        <td width="80%">
          <ul class="dvd">
            <li><div class="label">&nbsp;</div><div class="description"><h3>DVD R4 Australia - Studio Z</h3></div></li>
            <li><div class="label">Extras:</div><div class="description">None</div></li>
          </ul>
        </td>
        <td width="80%"><h3>CUTS:</h3><div class="description">Uncut (1:02)</div></td>
        <td width="80%">Sidebar without a heading</td>
        </tr></table></body></html>
        """;

    /// <summary>
    /// An edition with two cuts of the film on two discs (listed again on the second disc), and an
    /// edition that lists only the film's running time.
    /// </summary>
    public const string MultiCutPage = """
        <html><body><table><tr>
        <td width="80%">
          <ul class="dvd">
            <li><div class="label">&nbsp;</div><div class="description"><h3>Blu-ray A America - Studio X</h3></div></li>
            <li><div class="label">Extras:</div><div class="description"><b>DISC ONE (Blu-ray)</b>
        <br />* Theatrical Cut (1:52:35)
        <br />* Extended Cut (2:08:10)
        <br />- Theatrical Trailer (2:10)
        <br /><b>DISC TWO (DVD)</b>
        <br />* Theatrical Cut (1:48:05)</div></li>
          </ul>
        </td>
        <td width="80%">
          <ul class="dvd">
            <li><div class="label">&nbsp;</div><div class="description"><h3>DVD R2 United Kingdom - Studio Y</h3></div></li>
            <li><div class="label">Extras:</div><div class="description">* The Film (1:48:05)</div></li>
          </ul>
        </td>
        <td width="80%">
          <ul class="dvd">
            <li><div class="label">&nbsp;</div><div class="description"><h3>Blu-ray ALL America - Studio X (4K combo)</h3></div></li>
            <li><div class="label">Extras:</div><div class="description"><b>DISC ONE (Blu-ray 4K)</b>
        <br />* The Film (2160p)
        <br /><b>DISC TWO (Blu-ray)</b>
        <br />* The Film (1080p)
        <br />- Theatrical Trailer (2:34)</div></li>
          </ul>
        </td>
        </tr></table></body></html>
        """;

    /// <summary>A layout without the per-edition cells: extras blocks only.</summary>
    public const string UnfamiliarLayout = """
        <html><body><ul>
          <li><div class="label">Extras:</div><div class="description">- Bonus One (3:00)<br />- Bonus Two (4:00)</div></li>
        </ul></body></html>
        """;
}
