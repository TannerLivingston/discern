using Spectre.Console;
using Spectre.Console.Testing;

// The helpers write to AnsiConsole's shared console, which each test swaps for its own.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Extras.Cli.Tests;

/// <summary>
/// The shared screen helpers render cleanly at 80 columns and in a wide window, and still read
/// without colour or Unicode. See docs/console-ui.md.
/// </summary>
public sealed class RenderingTests : IDisposable
{
    private readonly IAnsiConsole _original = AnsiConsole.Console;

    public void Dispose() => AnsiConsole.Console = _original;

    private static TestConsole Screen(int width = 80, bool color = true, bool unicode = true)
    {
        var console = new TestConsole().Width(width).Height(40).Interactive();
        console.Profile.Capabilities.ColorSystem = color ? ColorSystem.TrueColor : ColorSystem.NoColors;
        console.Profile.Capabilities.Unicode = unicode;
        if (!unicode)
            console.Pipeline.Attach(new Theme.SimpleSymbols());
        AnsiConsole.Console = console;
        return console;
    }

    private static IReadOnlyList<string> Lines(TestConsole console) =>
        console.Output.NormalizeLineEndings().TrimLines().Split('\n').Where(l => l.Length > 0).ToList();

    private const string LongWarning =
        "TheDiscDB lists this as a TV series. For now the app lays discs out as films, so episodes are saved as extras.";

    [Theory]
    [InlineData(80)]
    [InlineData(120)]
    public void A_step_heading_is_one_line_with_its_number(int width)
    {
        var console = Screen(width);

        Ui.Step("Disc", Ui.Stage.Disc);

        var line = Assert.Single(Lines(console));
        Assert.StartsWith("── Disc ─", line);
        Assert.EndsWith("step 2 of 5 · Ctrl+C to quit ──", line);
        Assert.Equal(Math.Min(width, Widgets.MaxWidth), line.Length);
    }

    [Fact]
    public void A_step_says_what_Ctrl_C_does_there_and_drops_it_before_the_number()
    {
        var console = Screen(80);
        Ui.Step("Where it's saved");
        Ui.Step("Ripping", Ui.Stage.Rip, ctrlC: "stop");
        Ui.Step("Done", ctrlC: null);
        var lines = Lines(console);
        Assert.EndsWith("─ Ctrl+C to quit ──", lines[0]);
        Assert.EndsWith("step 5 of 5 · Ctrl+C to stop ──", lines[1]);
        Assert.DoesNotContain("Ctrl+C", lines[2]);

        console = Screen(55);
        Ui.Step("Look the disc up on TheDiscDB", Ui.Stage.Names);
        var line = Assert.Single(Lines(console));
        Assert.EndsWith("step 3 of 5 ──", line);
        Assert.DoesNotContain("Ctrl+C", line);
    }

    [Fact]
    public void A_side_step_has_no_number_and_a_narrow_window_drops_it()
    {
        var console = Screen(80);
        Ui.Step("Where it's saved");
        Assert.DoesNotContain("step", Assert.Single(Lines(console)));

        console = Screen(24);
        Ui.Step("Look the disc up", Ui.Stage.Names);
        var line = Assert.Single(Lines(console));
        Assert.DoesNotContain("step", line);
        Assert.True(line.Length <= 24);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_long_warning_wraps_between_words_under_its_text(bool unicode)
    {
        var console = Screen(60, unicode: unicode);

        Ui.Warning(LongWarning);

        var lines = Lines(console);
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(l.Length <= 60));
        Assert.StartsWith(unicode ? "⚠ TheDiscDB" : "! TheDiscDB", lines[0]);
        Assert.All(lines.Skip(1), l => Assert.StartsWith("  ", l));
        // Every word comes out whole: nothing is split mid-word.
        var words = string.Join(" ", lines.Select(l => l.Trim())).Split(' ').Skip(1);
        Assert.Equal(LongWarning.Split(' '), words);
    }

    [Fact]
    public void Without_Unicode_the_symbols_are_ones_every_console_font_has()
    {
        var console = Screen(80, unicode: false);

        Ui.Success("Saved");
        Ui.Warning("Check this");
        Ui.Error("Failed");
        AnsiConsole.MarkupLine("↺ Search again");

        var output = console.Output;
        Assert.DoesNotContain("✓", output);
        Assert.DoesNotContain("⚠", output);
        Assert.DoesNotContain("✗", output);
        Assert.Equal(["√ Saved", "! Check this", "× Failed", "« Search again"], Lines(console));
    }

    [Fact]
    public void Without_Unicode_the_symbols_are_swapped_in_progress_displays_too()
    {
        var console = Screen(80, unicode: false);

        AnsiConsole.Progress().AutoClear(false).Columns(new TaskDescriptionColumn(), Ui.Bar())
            .Start(context => context.AddTask("[green]✓[/] The film").Value = 100);

        Assert.Contains("√ The film", console.Output);
        Assert.DoesNotContain("✓", console.Output);
    }

    [Fact]
    public void Key_caps_have_colour_or_are_reversed_without_it()
    {
        Screen(color: true);
        Assert.Contains("on #6366f1", Ui.Key("Enter"));

        var console = Screen(color: false);
        Assert.Contains("invert", Ui.Key("Enter"));
        console.EmitAnsiSequences = true;
        AnsiConsole.MarkupLine($"Press {Ui.Key("Enter")} to continue");
        Assert.Contains("\u001b[1;7m Enter ", console.Output);
        Assert.DoesNotContain("38;", console.Output);
    }

    [Fact]
    public void Paths_keep_brackets_and_bold_the_last_part()
    {
        Assert.Equal("[grey50]/Volumes/NAS/[[4K]]/[/][bold]Alien (1979)[/]", Theme.PathMarkup("/Volumes/NAS/[4K]/Alien (1979)"));
        Assert.Equal("[grey50]featurettes/[/]An Ageless Epic.mkv", Theme.PathMarkup("featurettes/An Ageless Epic.mkv", boldLeaf: false));
        Assert.Equal("[bold]Movies[/]", Theme.PathMarkup("Movies"));
    }

    [Fact]
    public void A_problem_panel_fits_80_columns_and_says_what_to_do()
    {
        var console = Screen(80);

        Ui.Problem("Can't find MakeMKV. Install it from makemkv.com, then run this again.",
            "If it's installed somewhere unusual, set \"MakeMkvPath\" in /Users/someone/.config/discern/settings.json.");

        var lines = Lines(console);
        Assert.Contains("✗ Problem", lines[0]);
        Assert.Contains(lines, l => l.Contains("What to do:"));
        Assert.All(lines, l => Assert.True(l.Length <= 80));
    }

    [Fact]
    public void Panels_stop_growing_in_a_very_wide_window()
    {
        var console = Screen(200);

        Ui.Problem(string.Join(" ", Enumerable.Repeat("Something went wrong.", 20)));

        Assert.All(Lines(console), l => Assert.True(l.Length <= Widgets.MaxWidth));
    }

    [Fact]
    public void A_long_menu_can_be_searched_by_typing()
    {
        var console = Screen(80);
        var choices = Enumerable.Range(1, 12).Select(i => new Ui.Choice<int>($"Edition {i}", i)).Append(new("Blu-ray 4K Steelbook", 99));

        console.Input.PushText("steel");
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal(99, Ui.Menu("Which edition?", choices));
        Assert.Contains("(type to search)", console.Output);
    }

    [Fact]
    public void A_short_menu_is_not_searchable()
    {
        var console = Screen(80);

        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.Equal("b", Ui.Menu("What now?", [new Ui.Choice<string>("Try again", "a"), new Ui.Choice<string>("Quit", "b")]));
        Assert.DoesNotContain("type to search", console.Output);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(120, false)]
    public void The_banner_is_one_line_in_a_narrow_window_or_without_Unicode(int width, bool unicode)
    {
        var console = Screen(width, unicode: unicode);

        Banner.Show("1.2.3");

        var line = Assert.Single(Lines(console));
        Assert.Contains("Discern v1.2.3", line);
    }

    [Fact]
    public void The_full_banner_fits_80_columns()
    {
        var console = Screen(80);

        Banner.Show("1.2.3");

        var lines = Lines(console);
        Assert.Equal(8, lines.Count);
        Assert.All(lines, l => Assert.True(l.Length <= 80));
    }

    private static readonly Widgets.LabelledLine[] ManyLanguages =
    [
        new(true, "Audio", "English, French"),
        new(true, "Subtitles", "English, French"),
        new(false, "Left out", "Polish, Spanish, Italian, German, Japanese, Dutch, Chinese, Korean, Czech, Danish, Finnish, Hungarian, Norwegian, Romanian, Swedish, Thai"),
    ];

    [Fact]
    public void Kept_and_left_out_lists_line_up_and_wrap_under_themselves()
    {
        var console = Screen(80);

        AnsiConsole.Write(Widgets.Labelled("Languages", ManyLanguages, "About 1.2 GB smaller."));

        var lines = Lines(console);
        Assert.StartsWith("Languages  ✓ Audio      English, French", lines[0]);
        Assert.StartsWith("           ✓ Subtitles  English, French", lines[1]);
        Assert.StartsWith("           · Left out   Polish, Spanish", lines[2]);
        var listColumn = lines[0].IndexOf("English", StringComparison.Ordinal);
        Assert.All(lines.Skip(3), l => Assert.Equal(listColumn, l.Length - l.TrimStart().Length));
        Assert.Equal("About 1.2 GB smaller.", lines[^1].Trim());
        Assert.All(lines, l => Assert.True(l.Length <= 80));
    }

    [Fact]
    public void Left_out_languages_are_muted_and_kept_ones_are_not()
    {
        var console = Screen(80);
        console.EmitAnsiSequences = true;

        AnsiConsole.Write(Widgets.Labelled("Languages", ManyLanguages));

        var output = console.Output;
        Assert.Matches(@"\x1b\[[0-9;]*mPolish", output);
        Assert.DoesNotMatch(@"\x1b\[[0-9;]*mEnglish", output);
    }

    [Theory]
    [InlineData("TERM_PROGRAM", "claude-desktop", true)]
    [InlineData("TERM_PROGRAM", "vscode", true)]
    [InlineData("TERM_PROGRAM", "iTerm.app", true)]
    [InlineData("WT_SESSION", "0b1c2d3e", true)]
    [InlineData("VTE_VERSION", "7600", true)]
    [InlineData("TERM_PROGRAM", "Apple_Terminal", false)]
    [InlineData("TERM_PROGRAM", "tmux", false)]
    [InlineData("TERM", "xterm-256color", false)]
    public void Only_terminals_known_to_draw_blocks_themselves_get_the_detailed_disc(string name, string value, bool detailed) =>
        Assert.Equal(detailed, Theme.DrawsBlocksItself(n => n == name ? value : null));
}
