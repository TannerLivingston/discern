using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

/// <summary>Discern's own renderables, used through the helpers in <see cref="Ui"/>.</summary>
internal static class Widgets
{
    /// <summary>The widest a step line or panel grows, so it stays easy to take in on a very wide window.</summary>
    public const int MaxWidth = 100;

    /// <summary>
    /// The line that starts each step: "── Disc ──────── step 2 of 5 · Ctrl+C to quit ──", the line
    /// drawn in the banner's gradient and the title in bold. When there's no room, the hint is left
    /// out first, then the step count.
    /// </summary>
    public sealed class StepHeader(string title, string? counter, string? hint = null) : Renderable
    {
        private const string Lead = "── ";

        protected override Measurement Measure(RenderOptions options, int maxWidth)
        {
            var width = Math.Min(maxWidth, MaxWidth);
            return new Measurement(width, width);
        }

        protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            var width = Math.Min(maxWidth, MaxWidth);
            var titleWidth = title.GetCellWidth();
            var parts = new[] { counter, hint }.OfType<string>().ToList();
            string Tail() => parts.Count == 0 ? "" : $" {string.Join(" · ", parts)} ──";
            while (parts.Count > 0 && Lead.Length + titleWidth + 2 + Tail().Length > width)
                parts.RemoveAt(parts.Count - 1);
            var tail = Tail();
            var fill = width - Lead.Length - titleWidth - 1 - tail.Length;
            if (fill < 2)
            {
                // Too narrow for the line: the title on its own, bold.
                yield return new Segment(title, new Style(decoration: Decoration.Bold));
                yield return Segment.LineBreak;
                yield break;
            }

            var column = 0;
            foreach (var segment in Line("──", ref column, width))
                yield return segment;
            yield return new Segment(" ");
            yield return new Segment(title, new Style(decoration: Decoration.Bold));
            yield return new Segment(" ");
            column += 1 + titleWidth + 1;
            foreach (var segment in Line(new string('─', fill), ref column, width))
                yield return segment;
            if (tail.Length > 0)
            {
                var text = string.Join(" · ", parts);
                yield return new Segment(" ");
                yield return new Segment(text, Theme.MutedStyle);
                yield return new Segment(" ");
                column += text.GetCellWidth() + 2;
                foreach (var segment in Line("──", ref column, width))
                    yield return segment;
            }

            yield return Segment.LineBreak;
        }

        /// <summary>Line characters, each coloured by where it falls across the width.</summary>
        private static IEnumerable<Segment> Line(string text, ref int column, int width)
        {
            var segments = new List<Segment>(text.Length);
            foreach (var character in text)
            {
                var color = Theme.Along(Theme.Gradient, column / (double)Math.Max(width - 1, 1));
                segments.Add(new Segment(character.ToString(), new Style(color)));
                column++;
            }

            return segments;
        }
    }

    /// <summary>
    /// A symbol and its text side by side, so a long line wraps under the text rather than under
    /// the symbol:
    /// <code>
    /// ⚠ TheDiscDB lists this as a TV series. For now the app lays discs
    ///   out as films, so episodes are saved as extras.
    /// </code>
    /// </summary>
    public static IRenderable Marked(string markMarkup, string textMarkup, int indent = 0)
    {
        var grid = new Grid();
        if (indent > 0)
            grid.AddColumn(new GridColumn().NoWrap().Width(indent).Padding(0, 0, 0, 0));
        grid.AddColumn(new GridColumn().NoWrap().Padding(0, 0, 1, 0));
        grid.AddColumn(new GridColumn().Padding(0, 0, 0, 0));
        var cells = new List<IRenderable>();
        if (indent > 0)
            cells.Add(new Text(""));
        cells.Add(new Markup(markMarkup));
        cells.Add(new Markup(textMarkup));
        grid.AddRow(cells.ToArray());
        return grid;
    }

    /// <summary>One line of <see cref="Labelled"/>: kept (a green ✓) or left out (a muted ·, the line muted too).</summary>
    public sealed record LabelledLine(bool Kept, string Label, string Text);

    /// <summary>
    /// Short lists under a bold name, e.g. the languages kept and left out: a mark, a label and its
    /// list, each list wrapping under itself, and a muted note under them.
    /// <code>
    /// Languages  ✓ Audio      English, French
    ///            ✓ Subtitles  English, French
    ///            · Left out   Polish, Spanish, Italian, German, Japanese, Dutch,
    ///                         Chinese, Korean
    ///                         About 1.2 GB smaller.
    /// </code>
    /// </summary>
    public static IRenderable Labelled(string name, IReadOnlyList<LabelledLine> lines, string? note = null)
    {
        var grid = new Grid();
        grid.AddColumn(new GridColumn().NoWrap().Padding(0, 0, 2, 0));
        grid.AddColumn(new GridColumn().NoWrap().Padding(0, 0, 1, 0));
        grid.AddColumn(new GridColumn().NoWrap().Padding(0, 0, 2, 0));
        grid.AddColumn(new GridColumn().Padding(0, 0, 0, 0));
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var style = line.Kept ? "" : Theme.Muted;
            grid.AddRow(
                new Markup(i == 0 ? $"[bold]{Markup.Escape(name)}[/]" : ""),
                new Markup(line.Kept ? $"[{Theme.Ok}]✓[/]" : $"[{Theme.Muted}]·[/]"),
                new Markup(Styled(line.Label, style)),
                new Markup(Styled(line.Text, style)));
        }
        if (note is not null)
            grid.AddRow(new Text(""), new Text(""), new Text(""), new Markup(Styled(note, Theme.Muted)));
        return grid;

        static string Styled(string text, string style) =>
            style.Length == 0 ? Markup.Escape(text) : $"[{style}]{Markup.Escape(text)}[/]";
    }

    /// <summary>A rounded panel with <paramref name="headerMarkup"/> on its top edge, in <paramref name="borderColor"/>, at most <see cref="MaxWidth"/> wide.</summary>
    public static IRenderable Card(IRenderable content, string headerMarkup, string borderColor) =>
        new AtMost(new Panel(content)
            .Header(headerMarkup)
            .Border(BoxBorder.Rounded)
            .BorderStyle(Style.Parse(borderColor))
            .Padding(1, 0, 1, 0), MaxWidth);

    /// <summary>Gives <paramref name="inner"/> at most <paramref name="width"/> columns, however wide the window.</summary>
    public sealed class AtMost(IRenderable inner, int width) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => inner.Measure(options, Math.Min(maxWidth, width));

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => inner.Render(options, Math.Min(maxWidth, width));
    }
}
