using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

/// <summary>
/// Discern's colours and symbols, defined once. See docs/console-ui.md for what each means and
/// when to use it. Colour is never the only signal: every coloured mark comes with a symbol or a
/// word, so the app reads the same with <c>NO_COLOR</c>, in a terminal without colour, and on a
/// light or dark background.
/// </summary>
internal static class Theme
{
    // Markup colour names, for use inside markup: $"[{Theme.Ok}]✓[/]".

    /// <summary>Discern's own colour (indigo, from the banner): step lines, key caps, the menu highlight, progress bars.</summary>
    public const string Accent = "#6366f1";

    /// <summary>Done, saved, ticked. Only on symbols and short tags, never on whole sentences.</summary>
    public const string Ok = "green";

    /// <summary>Check this. Only on symbols and short tags.</summary>
    public const string Warn = "yellow";

    /// <summary>Failed, can't carry on. Only on symbols and short tags.</summary>
    public const string Bad = "red";

    /// <summary>
    /// Secondary text: hints, unticked rows, folder names before a file name. A mid grey that reads
    /// on black and on white (the terminal's own "grey" is invisible in some themes, e.g. Solarized
    /// Dark). Never for anything the user must read to carry on.
    /// </summary>
    public const string Muted = "grey50";

    public static Style AccentStyle { get; } = Style.Parse(Accent);

    public static Style MutedStyle { get; } = Style.Parse(Muted);

    /// <summary>The highlighted choice in menus: white on the accent, bold. The "&gt;" pointer marks it too.</summary>
    public static Style Highlight { get; } = Style.Parse($"bold white on {Accent}");

    /// <summary>The banner's gradient, left to right; also the colour of the step lines.</summary>
    public static readonly Color[] Gradient =
    [
        new(125, 211, 252), // sky
        new(129, 140, 248), // indigo
        new(192, 132, 252), // violet
        new(244, 114, 182), // pink
    ];

    /// <summary>
    /// Set up once at startup, before anything is shown. In the classic Windows console (conhost,
    /// e.g. PowerShell 5.1 or cmd outside Windows Terminal), whose fonts lack symbols like ✓ and ⚠
    /// and which can't fall back to another font, Spectre is told not to use Unicode (so its
    /// spinners and progress bars use plain characters) and Discern's symbols are swapped for ones
    /// every console font has.
    /// </summary>
    public static void Configure(IAnsiConsole console)
    {
        ClassicWindowsConsole = OperatingSystem.IsWindows() && IsClassicWindowsConsole();
        if (ClassicWindowsConsole)
            console.Profile.Capabilities.Unicode = false;
        if (!console.Profile.Capabilities.Unicode)
            console.Pipeline.Attach(new SimpleSymbols());
    }

    /// <summary>Set by <see cref="Configure"/>: the app runs in the classic Windows console window (see there).</summary>
    public static bool ClassicWindowsConsole { get; private set; }

    /// <summary>
    /// Whether the terminal draws block characters (▀ ▄ █) itself, filling the cell exactly, so
    /// the banner can show its detailed disc. Most terminals take them from the font instead, and
    /// many fonts leave gaps (macOS Terminal with its default SF Mono does). These are known to
    /// draw them, by the variables each sets; anything else, including tmux and screen, which hide
    /// the terminal they run in, gets the simple disc.
    /// </summary>
    public static bool DrawsBlocks { get; } = DrawsBlocksItself(Environment.GetEnvironmentVariable);

    internal static bool DrawsBlocksItself(Func<string, string?> variable) =>
        variable("TERM_PROGRAM") is "claude-desktop" or "vscode" or "iTerm.app" or "WezTerm" or "ghostty" or "Hyper" or "Tabby"
        || variable("WT_SESSION") is { Length: > 0 }         // Windows Terminal
        || variable("KITTY_WINDOW_ID") is { Length: > 0 }
        || variable("ALACRITTY_WINDOW_ID") is { Length: > 0 }
        || variable("VTE_VERSION") is { Length: > 0 }        // GNOME Terminal and others built on VTE
        || variable("KONSOLE_VERSION") is { Length: > 0 };

    /// <summary>True when there's no colour to show, e.g. with NO_COLOR set.</summary>
    public static bool NoColor => AnsiConsole.Profile.Capabilities.ColorSystem == ColorSystem.NoColors;

    /// <summary>A key cap, e.g. " Enter ": white on the accent, or reversed when there's no colour.</summary>
    public static string Key(string key) =>
        NoColor ? $"[bold invert] {Markup.Escape(key)} [/]" : $"[bold white on {Accent}] {Markup.Escape(key)} [/]";

    /// <summary>
    /// A path as markup: the folders muted and the last part bold, so the film's folder or file
    /// stands out. It wraps like any text (unlike <see cref="TextPath"/>, which shortens the middle).
    /// </summary>
    public static string PathMarkup(string path, bool boldLeaf = true)
    {
        var trimmed = path.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        if (cut < 0 || cut == trimmed.Length - 1)
            return boldLeaf ? $"[bold]{Markup.Escape(path)}[/]" : Markup.Escape(path);
        var stem = Markup.Escape(trimmed[..(cut + 1)]);
        var leaf = Markup.Escape(trimmed[(cut + 1)..]) + Markup.Escape(path[trimmed.Length..]);
        return boldLeaf ? $"[{Muted}]{stem}[/][bold]{leaf}[/]" : $"[{Muted}]{stem}[/]{leaf}";
    }

    /// <summary>The colour at <paramref name="position"/> (0 to 1) along <paramref name="stops"/>.</summary>
    public static Color Along(Color[] stops, double position)
    {
        var scaled = Math.Clamp(position, 0, 1) * (stops.Length - 1);
        var index = Math.Min((int)scaled, stops.Length - 2);
        var t = scaled - index;
        var (from, to) = (stops[index], stops[index + 1]);
        return new Color(Mix(from.R, to.R, t), Mix(from.G, to.G, t), Mix(from.B, to.B, t));

        static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
    }

    /// <summary>The symbols swapped in by <see cref="SimpleSymbols"/>, each one column wide like the one it replaces.</summary>
    internal static readonly IReadOnlyDictionary<char, char> SymbolFallbacks = new Dictionary<char, char>
    {
        ['✓'] = '√',
        ['✗'] = '×',
        ['⚠'] = '!',
        ['↺'] = '«',
        ['◉'] = 'o',
    };

    /// <summary>
    /// Swaps symbols the console can't show for ones it can (see <see cref="SymbolFallbacks"/>), in
    /// everything written, prompts and progress displays included.
    /// </summary>
    internal sealed class SimpleSymbols : IRenderHook
    {
        public IEnumerable<IRenderable> Process(RenderOptions options, IEnumerable<IRenderable> renderables) =>
            renderables.Select(r => (IRenderable)new Swapped(r));

        private sealed class Swapped(IRenderable inner) : IRenderable
        {
            public Measurement Measure(RenderOptions options, int maxWidth) => inner.Measure(options, maxWidth);

            public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
            {
                foreach (var segment in inner.Render(options, maxWidth))
                {
                    if (segment.IsControlCode || segment.IsLineBreak || !segment.Text.Any(SymbolFallbacks.ContainsKey))
                    {
                        yield return segment;
                        continue;
                    }

                    var text = new StringBuilder(segment.Text);
                    for (var i = 0; i < text.Length; i++)
                    {
                        if (SymbolFallbacks.TryGetValue(text[i], out var simple))
                            text[i] = simple;
                    }

                    yield return new Segment(text.ToString(), segment.Style, segment.Link);
                }
            }
        }
    }

    /// <summary>
    /// The classic Windows console window rather than Windows Terminal, VS Code or another terminal
    /// (which run the app through a hidden "pseudo console" window and can fall back to another font).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static bool IsClassicWindowsConsole()
    {
        if (Environment.GetEnvironmentVariable("WT_SESSION") is not null || Environment.GetEnvironmentVariable("TERM_PROGRAM") is not null)
            return false;
        try
        {
            var window = GetConsoleWindow();
            if (window == IntPtr.Zero)
                return false;
            var name = new StringBuilder(64);
            return GetClassName(window, name, name.Capacity) > 0 && name.ToString() == "ConsoleWindowClass";
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder className, int maxCount);
}
