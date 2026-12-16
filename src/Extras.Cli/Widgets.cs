using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

/// <summary>Discern's own renderables, used through the helpers in <see cref="Ui"/>.</summary>
internal static class Widgets
{
    /// <summary>The widest a step line or panel grows, so it stays easy to take in on a very wide window.</summary>
    public const int MaxWidth = 100;

    /// <summary>
    /// The line that starts each step: "── Disc ──────────── step 2 of 5 ──", the line drawn in
    /// the banner's gradient and the title in bold. The step count is left out when there's no room.
    /// </summary>
    public sealed class StepHeader(string title, string? counter) : Renderable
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
            var tail = counter is null ? "" : $" {counter} ──";
            if (Lead.Length + titleWidth + 2 + tail.Length > width)
                tail = "";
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
                yield return new Segment(" ");
                yield return new Segment(counter!, Theme.MutedStyle);
                yield return new Segment(" ");
                column += counter!.Length + 2;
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

    /// <summary>A rounded panel with <paramref name="headerMarkup"/> on its top edge, in <paramref name="borderColor"/>, at most <see cref="MaxWidth"/> wide.</summary>
    public static IRenderable Card(IRenderable content, string headerMarkup, string borderColor) =>
        new AtMost(new Panel(content)
            .Header($" {headerMarkup} ")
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
