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
    private static readonly Color[] Gradient =
    [
        new(125, 211, 252), // sky
        new(129, 140, 248), // indigo
        new(192, 132, 252), // violet
        new(244, 114, 182), // pink
    ];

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
        var under = new string(' ', Indent.Length + DiscRows * 2 + Gap.Length);
        var profile = AnsiConsole.Profile;
        if (!profile.Capabilities.Unicode || profile.Width < under.Length + wordmark[0].Length + 2)
        {
            ShowCompact(version, name, profile.Capabilities.Unicode);
            return;
        }

        var disc = Disc();
        AnsiConsole.WriteLine();
        for (var row = 0; row < wordmark.Length; row++)
            AnsiConsole.MarkupLine(Indent + disc[row] + Gap + Painted(wordmark[row]));

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"{under}[bold]{Markup.Escape(name)}[/] [grey]v{Markup.Escape(version)}[/]");
        AnsiConsole.MarkupLine($"{under}[grey]{Markup.Escape(tagline)}[/]");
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
        AnsiConsole.MarkupLine($"{(unicode ? "[#cbd5e1]◉[/]" : "(o)")} {painted} [grey]v{Markup.Escape(version)}[/]");
    }

    /// <summary>
    /// A wordmark line in the gradient. The solid blocks are bright; the box-drawing edges are a
    /// darker shade of the same colour, so the letters seem to stand out from a shadow.
    /// </summary>
    private static string Painted(string line)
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
            markup.Append(character is '█' or '▀' or '▄'
                ? $"[{Hex(color)}]{character}[/]"
                : $"[{Hex(Shade(color, 0.5))}]{character}[/]");
        }

        return markup.ToString();
    }

    /// <summary>
    /// The disc, drawn from a circle with half-block characters (each character is two square
    /// "pixels", top and bottom): a silver hub round the centre hole, and a data area whose colour
    /// changes with the angle round the disc.
    /// </summary>
    private static string[] Disc()
    {
        const double outer = 6.0, hole = 1.6, hub = 2.7;
        var columns = DiscRows * 2;
        double centreX = columns / 2.0, centreY = DiscRows;

        Color? Pixel(double x, double y)
        {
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

        var rows = new string[DiscRows];
        for (var row = 0; row < DiscRows; row++)
        {
            var line = new StringBuilder();
            for (var column = 0; column < columns; column++)
            {
                var top = Pixel(column + 0.5, row * 2 + 0.5);
                var bottom = Pixel(column + 0.5, row * 2 + 1.5);
                line.Append((top, bottom) switch
                {
                    ({ } t, { } b) => $"[{Hex(t)} on {Hex(b)}]▀[/]",
                    ({ } t, null) => $"[{Hex(t)}]▀[/]",
                    (null, { } b) => $"[{Hex(b)}]▄[/]",
                    _ => " ",
                });
            }

            rows[row] = line.ToString();
        }

        return rows;
    }

    /// <summary>The colour at <paramref name="position"/> (0 to 1) along evenly spaced stops.</summary>
    private static Color Along(Color[] stops, double position)
    {
        var scaled = Math.Clamp(position, 0, 1) * (stops.Length - 1);
        var index = Math.Min((int)scaled, stops.Length - 2);
        var t = scaled - index;
        var (from, to) = (stops[index], stops[index + 1]);
        return new Color(Mix(from.R, to.R, t), Mix(from.G, to.G, t), Mix(from.B, to.B, t));

        static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
    }

    private static Color Shade(Color color, double brightness) =>
        new((byte)(color.R * brightness), (byte)(color.G * brightness), (byte)(color.B * brightness));

    private static string Hex(Color color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";
}
