using Spectre.Console;
using Spectre.Console.Testing;

namespace Extras.Cli.Tests;

/// <summary>
/// Going back to a step draws it again in its place: by the end each step is on screen once,
/// earlier steps stay above it, and the result of the user's last action is kept.
/// </summary>
public sealed class ScreenTests : IDisposable
{
    private const string Cleared = "<cleared>";

    private readonly IAnsiConsole _original = AnsiConsole.Console;
    private readonly TestConsole _terminal = new TestConsole().Width(80).Height(40).Interactive();
    private readonly Screen _screen;

    public ScreenTests() => _screen = new Screen(_terminal, clear: () => _terminal.WriteLine(Cleared));

    public void Dispose() => AnsiConsole.Console = _original;

    /// <summary>What the window shows now: everything written since it was last cleared.</summary>
    private string Window => _terminal.Output.NormalizeLineEndings().Split(Cleared)[^1];

    private void Step(string name, int? stage = null) => _screen.Step(name, stage, () => _screen.WriteLine($"== {name} =="));

    [Fact]
    public void Drawing_a_step_again_replaces_it_and_keeps_the_steps_before()
    {
        _screen.WriteLine("banner");
        Step("Library", 1);
        _screen.WriteLine("library done");
        Step("Checklist", 4);
        _screen.WriteLine("table, first time");
        _screen.KeyPressed();

        Step("Checklist", 4);
        _screen.WriteLine("table, second time");

        Assert.Contains(Cleared, _terminal.Output);
        var window = Window;
        Assert.Contains("banner", window);
        Assert.Contains("library done", window);
        Assert.DoesNotContain("first time", window);
        Assert.Contains("second time", window);
        Assert.Single(window.Split('\n'), l => l == "== Checklist ==");
    }

    [Fact]
    public void What_the_last_action_wrote_follows_the_heading()
    {
        Step("Your library", 1);
        _screen.WriteLine("Saving under the library");
        _screen.KeyPressed();
        _screen.WriteLine("Still Jellyfin.");

        Step("Your library", 1);

        var lines = Window.Split('\n').Where(l => l.Length > 0).ToList();
        Assert.Equal(["== Your library ==", "Still Jellyfin."], lines);
    }

    [Fact]
    public void Side_steps_and_later_steps_of_the_same_main_step_are_cleared_on_going_back()
    {
        Step("Checklist", 4);
        _screen.WriteLine("table");
        _screen.KeyPressed();
        Step("Languages");
        _screen.WriteLine("ticking languages");
        _screen.KeyPressed();
        Step("Checklist", 4);
        _screen.KeyPressed();
        Step("Confirm", 4);
        _screen.WriteLine("what will be saved");
        _screen.KeyPressed();

        Step("Checklist", 4);

        var window = Window;
        Assert.DoesNotContain("Languages", window);
        Assert.DoesNotContain("what will be saved", window);
        Assert.Single(window.Split('\n'), l => l == "== Checklist ==");
    }

    [Fact]
    public void A_new_main_step_is_added_below()
    {
        Step("Disc", 2);
        Step("Look it up", 3);
        Step("Find the film", 3);

        Assert.DoesNotContain(Cleared, _terminal.Output);
    }

    [Fact]
    public void Typed_answers_are_shown_again_and_menus_are_not()
    {
        Step("Find the film", 3);
        _terminal.Input.PushTextWithEnter("Alien");
        var title = _screen.Prompt(new TextPrompt<string>("Film title:"));
        _terminal.Input.PushKey(ConsoleKey.Enter);
        _screen.Prompt(new SelectionPrompt<string>().Title("Which edition?").AddChoices("Theatrical", "Director's Cut"));
        Step("Checklist", 4);
        _screen.KeyPressed();

        Step("Checklist", 4);

        Assert.Equal("Alien", title);
        var window = Window;
        Assert.Contains("Film title: Alien", window);
        Assert.DoesNotContain("Which edition?", window);
        Assert.DoesNotContain("Director's Cut", window);
    }

    [Fact]
    public void Nothing_is_drawn_again_after_a_progress_display_that_stays_on_screen()
    {
        Step("Ripping", 5);
        _screen.Freeze();
        Step("Done");
        Step("Done");

        Assert.DoesNotContain(Cleared, _terminal.Output);
    }

    [Fact]
    public void Ui_steps_go_through_the_screen()
    {
        AnsiConsole.Console = _screen;

        Ui.Step("Your library", Ui.Stage.Library);
        Ui.Info("first");
        _screen.KeyPressed();
        Ui.Step("Your library", Ui.Stage.Library);

        Assert.DoesNotContain("first", Window);
        Assert.Contains("── Your library", Window);
    }
}
