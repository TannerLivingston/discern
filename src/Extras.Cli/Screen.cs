using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

/// <summary>
/// The console Discern writes to: the terminal's own, keeping what has been shown so a step can
/// be drawn again in its place. Going back to a step (the checklist after choosing languages, the
/// start screen after changing the media server) clears the window and shows the earlier steps
/// again, so by the end each step is on screen once, as it was left, and scrolling up shows them
/// all in order. See docs/console-ui.md.
/// </summary>
/// <remarks>
/// A step is drawn again when <see cref="Step"/> gets a heading already shown in the current main
/// step. What was written after the last key the user pressed (e.g. "Still Jellyfin.") is the
/// result of their last action, so it's shown again under the heading. Prompts and spinners clear
/// themselves, and their cursor codes aren't kept; a progress display that stays on screen
/// isn't kept either, so <see cref="Freeze"/> stops redrawing once one has run.
/// </remarks>
internal sealed class Screen : IAnsiConsole
{
    private readonly IAnsiConsole _terminal;
    private readonly Action _clear;
    private readonly object _lock = new();
    private readonly List<IRenderable> _shown = [];

    /// <summary>The headings shown in the current main step, and where each starts and ends in <see cref="_shown"/>.</summary>
    private readonly List<(string Key, int Start, int End)> _headings = [];

    private int? _stage;
    private int _lastKey;
    private bool _frozen;

    /// <param name="terminal">The console that writes to the terminal.</param>
    /// <param name="clear">Clears the window and its scrollback; by default the terminal's own clear.</param>
    public Screen(IAnsiConsole terminal, Action? clear = null)
    {
        _terminal = terminal;
        _clear = clear ?? (() => terminal.Clear(home: true));
        // Without ANSI codes a clear may do nothing, and drawing again would only repeat everything.
        CanRedraw = clear is not null || terminal.Profile.Capabilities.Ansi || OperatingSystem.IsWindows();
        Input = new WatchedInput(terminal.Input, this);
    }

    /// <summary>The screen Discern is writing to, if it's been set up (not in most tests).</summary>
    public static Screen? Current => AnsiConsole.Console as Screen;

    /// <summary>Whether steps are drawn again in place, rather than below what's there.</summary>
    public bool CanRedraw { get; }

    public Profile Profile => _terminal.Profile;
    public IAnsiConsoleCursor Cursor => _terminal.Cursor;
    public IAnsiConsoleInput Input { get; }
    public IExclusivityMode ExclusivityMode => _terminal.ExclusivityMode;
    public RenderPipeline Pipeline => _terminal.Pipeline;

    public void Clear(bool home)
    {
        lock (_lock)
        {
            _shown.Clear();
            _headings.Clear();
            _lastKey = 0;
        }
        _terminal.Clear(home);
    }

    public void Write(IRenderable renderable)
    {
        // Not locked while writing: a progress display's refresh writes from its own thread, under its own lock.
        if (!Renders(renderable, segment => segment.IsControlCode))
        {
            lock (_lock)
                _shown.Add(renderable);
        }
        _terminal.Write(renderable);
    }

    /// <summary>Raw ANSI codes (cursor moves and the like), written but not kept.</summary>
    public void WriteAnsi(Action<AnsiWriter> action) => _terminal.WriteAnsi(action);

    /// <summary>
    /// Starts a step: <paramref name="draw"/> writes its heading. A heading already shown in this
    /// main step (one with the same <paramref name="key"/>) means the step is being drawn again,
    /// so the screen goes back to how it was before that heading first, and what the user's last
    /// action wrote follows the new heading. A new <paramref name="stage"/> starts a new main step.
    /// </summary>
    public void Step(string key, int? stage, Action draw)
    {
        List<IRenderable> carried = [];
        List<IRenderable>? replay = null;
        lock (_lock)
        {
            var index = _headings.FindIndex(h => h.Key == key);
            if (stage is not null && stage != _stage)
            {
                _stage = stage;
                _headings.Clear();
            }
            else if (index >= 0 && CanRedraw && !_frozen)
            {
                var (_, start, end) = _headings[index];
                carried = _shown.Skip(Math.Max(_lastKey, end)).SkipWhile(IsBlank).ToList();
                if (carried.All(IsBlank))
                    carried.Clear();
                _shown.RemoveRange(start, _shown.Count - start);
                _headings.RemoveRange(index, _headings.Count - index);
                replay = [.. _shown];
            }
        }

        if (replay is not null)
        {
            _clear();
            foreach (var renderable in replay)
                _terminal.Write(renderable);
        }

        int at;
        lock (_lock)
            at = _shown.Count;
        draw();
        lock (_lock)
        {
            _headings.Add((key, at, _shown.Count));
            _lastKey = _shown.Count;
        }
        foreach (var renderable in carried)
            Write(renderable);
    }

    /// <summary>
    /// Stops drawing steps again: something stays on screen that isn't kept, such as a progress
    /// display's last frame, so clearing the window would lose it. Steps after this are written
    /// below, as before.
    /// </summary>
    public void Freeze()
    {
        lock (_lock)
            _frozen = true;
    }

    /// <summary>The user pressed a key: what's written from here on is the result of what they did.</summary>
    internal void KeyPressed()
    {
        lock (_lock)
            _lastKey = _shown.Count;
    }

    private bool IsBlank(IRenderable renderable) =>
        Renders(renderable, segment => segment.IsControlCode || segment.IsLineBreak || segment.IsWhiteSpace);

    /// <summary>True if every segment <paramref name="renderable"/> renders to is <paramref name="kind"/>.</summary>
    /// <remarks>Rendered directly, not through the pipeline, whose hooks (prompts, progress) change as they render.</remarks>
    private bool Renders(IRenderable renderable, Func<Segment, bool> kind) =>
        renderable.Render(RenderOptions.Create(_terminal, _terminal.Profile.Capabilities), _terminal.Profile.Width).All(kind);

    /// <summary>The terminal's keyboard, noting each key the user presses.</summary>
    private sealed class WatchedInput(IAnsiConsoleInput keyboard, Screen screen) : IAnsiConsoleInput
    {
        public bool IsKeyAvailable() => keyboard.IsKeyAvailable();

        public ConsoleKeyInfo? ReadKey(bool intercept)
        {
            var key = keyboard.ReadKey(intercept);
            screen.KeyPressed();
            return key;
        }

        public async Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken)
        {
            var key = await keyboard.ReadKeyAsync(intercept, cancellationToken);
            screen.KeyPressed();
            return key;
        }
    }
}
