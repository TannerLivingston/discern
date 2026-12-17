using System.Text;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// The header shown when the app starts: a disc with a rainbow sheen beside the app's name in block
/// capitals, in a cyan-to-pink gradient, then the name, version and what the app does. Narrow windows, and
/// terminals that can't show these characters, get a one-line version instead.
/// </summary>
internal static class Banner
{
    /// <summary>The app's name, and the word drawn large in the header.</summary>
    public const string AppName = "Discern";
    private const string WordmarkText = "DISCERN";
    private const string Tagline = "Rips discs with MakeMKV, then names and files every title.";

    /// <summary>Block capitals, six rows each, with a shadow edge drawn in box-drawing lines.</summary>
    private static readonly Dictionary<char, string[]> Letters = new()
    {
        ['A'] = [" █████╗ ", "██╔══██╗", "███████║", "██╔══██║", "██║  ██║", "╚═╝  ╚═╝"],
        ['B'] = ["██████╗ ", "██╔══██╗", "██████╔╝", "██╔══██╗", "██████╔╝", "╚═════╝ "],
        ['C'] = [" ██████╗", "██╔════╝", "██║     ", "██║     ", "╚██████╗", " ╚═════╝"],
        ['D'] = ["██████╗ ", "██╔══██╗", "██║  ██║", "██║  ██║", "██████╔╝", "╚═════╝ "],
        ['E'] = ["███████╗", "██╔════╝", "█████╗  ", "██╔══╝  ", "███████╗", "╚══════╝"],
        ['F'] = ["███████╗", "██╔════╝", "█████╗  ", "██╔══╝  ", "██║     ", "╚═╝     "],
        ['G'] = [" ██████╗ ", "██╔════╝ ", "██║  ███╗", "██║   ██║", "╚██████╔╝", " ╚═════╝ "],
        ['H'] = ["██╗  ██╗", "██║  ██║", "███████║", "██╔══██║", "██║  ██║", "╚═╝  ╚═╝"],
        ['I'] = ["██╗", "██║", "██║", "██║", "██║", "╚═╝"],
        ['J'] = ["     ██╗", "     ██║", "     ██║", "██   ██║", "╚█████╔╝", " ╚════╝ "],
        ['K'] = ["██╗  ██╗", "██║ ██╔╝", "█████╔╝ ", "██╔═██╗ ", "██║  ██╗", "╚═╝  ╚═╝"],
        ['L'] = ["██╗     ", "██║     ", "██║     ", "██║     ", "███████╗", "╚══════╝"],
        ['M'] = ["███╗   ███╗", "████╗ ████║", "██╔████╔██║", "██║╚██╔╝██║", "██║ ╚═╝ ██║", "╚═╝     ╚═╝"],
        ['N'] = ["███╗   ██╗", "████╗  ██║", "██╔██╗ ██║", "██║╚██╗██║", "██║ ╚████║", "╚═╝  ╚═══╝"],
        ['O'] = [" ██████╗ ", "██╔═══██╗", "██║   ██║", "██║   ██║", "╚██████╔╝", " ╚═════╝ "],
        ['P'] = ["██████╗ ", "██╔══██╗", "██████╔╝", "██╔═══╝ ", "██║     ", "╚═╝     "],
        ['Q'] = [" ██████╗ ", "██╔═══██╗", "██║   ██║", "██║▄▄ ██║", "╚██████╔╝", " ╚══▀▀═╝ "],
        ['R'] = ["██████╗ ", "██╔══██╗", "██████╔╝", "██╔══██╗", "██║  ██║", "╚═╝  ╚═╝"],
        ['S'] = ["███████╗", "██╔════╝", "███████╗", "╚════██║", "███████║", "╚══════╝"],
        ['T'] = ["████████╗", "╚══██╔══╝", "   ██║   ", "   ██║   ", "   ██║   ", "   ╚═╝   "],
        ['U'] = ["██╗   ██╗", "██║   ██║", "██║   ██║", "██║   ██║", "╚██████╔╝", " ╚═════╝ "],
        ['V'] = ["██╗   ██╗", "██║   ██║", "██║   ██║", "╚██╗ ██╔╝", " ╚████╔╝ ", "  ╚═══╝  "],
        ['W'] = ["██╗    ██╗", "██║    ██║", "██║ █╗ ██║", "██║███╗██║", "╚███╔███╔╝", " ╚══╝╚══╝ "],
        ['X'] = ["██╗  ██╗", "╚██╗██╔╝", " ╚███╔╝ ", " ██╔██╗ ", "██╔╝ ██╗", "╚═╝  ╚═╝"],
        ['Y'] = ["██╗   ██╗", "╚██╗ ██╔╝", " ╚████╔╝ ", "  ╚██╔╝  ", "   ██║   ", "   ╚═╝   "],
        ['Z'] = ["███████╗", "╚══███╔╝", "  ███╔╝ ", " ███╔╝  ", "███████╗", "╚══════╝"],
        [' '] = ["  ", "  ", "  ", "  ", "  ", "  "],
    };

    /// <summary>The gradient across the wordmark, left to right.</summary>
    private static Color[] Gradient => Theme.Gradient;

    /// <summary>The disc's sheen, going round it: like light on the data side of a real disc.</summary>
    private static readonly Color[] Sheen =
    [
        new(125, 211, 252), // sky
        new(94, 234, 212), // teal
        new(190, 242, 100), // lime
        new(253, 224, 71), // amber
        new(251, 146, 160), // rose
        new(192, 132, 252), // violet
        new(129, 140, 248), // indigo
    ];

    private static readonly Color Hub = new(203, 213, 225);

    private const int DiscRows = 6;
    private const string Indent = "  ";
    private const string Gap = "   ";

    public static void Show(string version) => Show(version, AppName, WordmarkText, Tagline);

    /// <summary>The header for any name: <paramref name="word"/> is drawn large, in capitals.</summary>
    internal static void Show(string version, string name, string word, string tagline)
    {
        var wordmark = Wordmark(word);
        var profile = AnsiConsole.Profile;
        // Solid cells are drawn as coloured spaces when there's colour: a cell's background fills
        // all of it, where a block character's glyph may not (macOS Terminal with most fonts leaves
        // gaps round it). Without colour the blocks themselves are the only way to show the shapes.
        var fill = profile.Capabilities.ColorSystem != ColorSystem.NoColors;
        var under = new string(' ', Indent.Length + DiscRows * 2 + Gap.Length);
        // The classic Windows console can't show symbols like ✓, but every console font has these blocks and lines.
        var blocks = profile.Capabilities.Unicode || Theme.ClassicWindowsConsole;
        if (!blocks || profile.Width < under.Length + wordmark[0].Length + 2)
        {
            ShowCompact(version, name, profile.Capabilities.Unicode);
            return;
        }

        var disc = Theme.DrawsBlocks ? Disc(fill) : SimpleDisc(fill);
        AnsiConsole.WriteLine();
        for (var row = 0; row < wordmark.Length; row++)
            AnsiConsole.MarkupLine(Indent + disc[row] + Gap + Painted(wordmark[row], fill));

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"{under}[bold]{Markup.Escape(name)}[/] [{Theme.Muted}]v{Markup.Escape(version)}[/]");
        AnsiConsole.MarkupLine($"{under}[{Theme.Muted}]{Markup.Escape(tagline)}[/]");
    }

    /// <summary>The six rows of <paramref name="word"/> in block capitals; letters it can't draw are left out.</summary>
    private static string[] Wordmark(string word)
    {
        var glyphs = word.ToUpperInvariant().Select(c => Letters.GetValueOrDefault(c)).OfType<string[]>().ToList();
        return Enumerable.Range(0, DiscRows).Select(row => string.Concat(glyphs.Select(g => g[row]))).ToArray();
    }

    /// <summary>"◉ Discern v0.1.0", the name in the gradient.</summary>
    private static void ShowCompact(string version, string name, bool unicode)
    {
        var painted = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
            painted.Append(name[i] == ' ' ? " " : $"[bold {Hex(Along(Gradient, i / (double)(name.Length - 1)))}]{name[i]}[/]");

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"{(unicode ? "[#cbd5e1]◉[/]" : "(o)")} {painted} [{Theme.Muted}]v{Markup.Escape(version)}[/]");
    }

    /// <summary>
    /// A wordmark line in the gradient. The solid blocks are bright; the box-drawing edges are a
    /// darker shade of the same colour, so the letters seem to stand out from a shadow. With
    /// <paramref name="fill"/>, the blocks are spaces on the colour, so they meet with no gaps.
    /// </summary>
    private static string Painted(string line, bool fill)
    {
        var markup = new StringBuilder();
        for (var column = 0; column < line.Length; column++)
        {
            var character = line[column];
            if (character == ' ')
            {
                markup.Append(' ');
                continue;
            }

            var color = Along(Gradient, column / (double)(line.Length - 1));
            markup.Append(character switch
            {
                '█' when fill => $"[on {Hex(color)}] [/]",
                '█' or '▀' or '▄' => $"[{Hex(color)}]{character}[/]",
                _ => $"[{Hex(Shade(color, 0.5))}]{character}[/]",
            });
        }

        return markup.ToString();
    }

    /// <summary>
    /// The disc, drawn from a circle with half-block characters (each character is two square
    /// "pixels", top and bottom): a silver hub round the centre hole, and a data area whose colour
    /// changes with the angle round the disc.
    /// </summary>
    /// <remarks>
    /// A character with both pixels is the top one as its background and ▄ in the bottom one, not
    /// ▀ on the bottom one: macOS Terminal draws ▀ and ▄ from the font, a little lower and shorter
    /// than the cell, so ▀ left a band of the bottom colour at the top of every row, and the disc
    /// came out striped; ▄ is off by a pixel at most. Terminals that draw the blocks themselves
    /// show both the same. Without colour, a character with both pixels is █. Only for terminals
    /// that draw blocks themselves (<see cref="Theme.DrawsBlocks"/>): in macOS Terminal faint lines
    /// still showed between rows, so it gets <see cref="SimpleDisc"/>.
    /// </remarks>
    private static string[] Disc(bool fill)
    {
        const int columns = DiscRows * 2;
        var rows = new string[DiscRows];
        for (var row = 0; row < DiscRows; row++)
        {
            var line = new StringBuilder();
            for (var column = 0; column < columns; column++)
            {
                var top = DiscPixel(column + 0.5, row * 2 + 0.5);
                var bottom = DiscPixel(column + 0.5, row * 2 + 1.5);
                line.Append((top, bottom) switch
                {
                    ({ } t, { } b) when !fill => $"[{Hex(t)}]█[/]",
                    ({ } t, { } b) when t == b => $"[on {Hex(t)}] [/]",
                    ({ } t, { } b) => $"[{Hex(b)} on {Hex(t)}]▄[/]",
                    ({ } t, null) => $"[{Hex(t)}]▀[/]",
                    (null, { } b) => $"[{Hex(b)}]▄[/]",
                    _ => " ",
                });
            }

            rows[row] = line.ToString();
        }

        return rows;
    }

    /// <summary>
    /// The simple disc, one character cell per "pixel": # is the data side, o the silver hub round
    /// the hole. Five rows, beside the letters' five rows of blocks, so the hole is one row tall
    /// and about square.
    /// </summary>
    private static readonly string[] SimpleDiscShape =
    [
        "   ######   ",
        " ####oo#### ",
        "###oo  oo###",
        " ####oo#### ",
        "   ######   ",
        "            ",
    ];

    /// <summary>
    /// The disc for terminals that draw block characters from the font (<see cref="Theme.DrawsBlocks"/>):
    /// whole cells only, so nothing can leave a gap. With <paramref name="fill"/>, each pixel is a
    /// space on its colour, the hub silver and the data side in the sheen; without colour, █ for
    /// the data side and ▒ for the hub.
    /// </summary>
    private static string[] SimpleDisc(bool fill)
    {
        // A cell is about twice as tall as it's wide, so columns count half as far from the centre.
        double centreX = SimpleDiscShape[0].Length / 2.0, centreY = 2.5, outer = 2.5;
        return SimpleDiscShape.Select((line, row) => string.Concat(line.Select((pixel, column) =>
        {
            if (pixel == ' ')
                return " ";
            var x = (column + 0.5 - centreX) / 2;
            var y = row + 0.5 - centreY;
            // Two passes of the sheen round the disc, starting at the top left, as on the detailed disc.
            var angle = (Math.Atan2(y, x) + Math.PI * 1.25) / (2 * Math.PI);
            var color = pixel == 'o'
                ? Hub
                : Shade(Along(Sheen, (angle * 2) % 1.0), 0.85 + 0.15 * Math.Min(1, Math.Sqrt(x * x + y * y) / outer));
            return fill ? $"[on {Hex(color)}] [/]" : $"[{Hex(color)}]{(pixel == 'o' ? '▒' : '█')}[/]";
        }))).ToArray();
    }

    /// <summary>
    /// The disc's colour at (<paramref name="x"/>, <paramref name="y"/>), in square pixels, 12
    /// across and 12 down: nothing outside it or in the hole, silver on the hub, the sheen elsewhere.
    /// </summary>
    private static Color? DiscPixel(double x, double y)
    {
        const double outer = 6.0, hole = 1.6, hub = 2.7;
        double centreX = DiscRows, centreY = DiscRows;
        var distance = Math.Sqrt((x - centreX) * (x - centreX) + (y - centreY) * (y - centreY));
        if (distance < hole || distance > outer)
            return null;
        if (distance < hub)
            return Hub;

        // Two passes of the sheen round the disc, starting at the top left, where light catches it.
        var angle = (Math.Atan2(y - centreY, x - centreX) + Math.PI * 1.25) / (2 * Math.PI);
        var sheen = Along(Sheen, (angle * 2) % 1.0);
        return Shade(sheen, 0.8 + 0.2 * (distance - hub) / (outer - hub));
    }

    /// <summary>The colour at <paramref name="position"/> (0 to 1) along evenly spaced stops.</summary>
    private static Color Along(Color[] stops, double position) => Theme.Along(stops, position);

    private static Color Shade(Color color, double brightness) =>
        new((byte)(color.R * brightness), (byte)(color.G * brightness), (byte)(color.B * brightness));

    private static string Hex(Color color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";
}
