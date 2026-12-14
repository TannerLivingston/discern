using System.Globalization;
using System.Text;

namespace Extras.Core.MakeMkv;

/// <summary>
/// One line of makemkvcon's robot output (<c>-r</c>), e.g.
/// <c>TINFO:3,9,0,"0:12:28"</c> becomes kind "TINFO" with fields ["3", "9", "0", "0:12:28"].
/// </summary>
public sealed record RobotLine(string Kind, IReadOnlyList<string> Fields)
{
    public string Text(int index) => index < Fields.Count ? Fields[index] : "";

    public int Int(int index, int fallback = -1) =>
        int.TryParse(Text(index), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    public long Long(int index, long fallback = -1) =>
        long.TryParse(Text(index), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
}

public static class RobotLineParser
{
    /// <summary>
    /// Parses one line, or returns null for anything that isn't robot output (makemkvcon
    /// prints a few plain lines too). Quoted fields may contain commas and backslash-escaped
    /// quotes: <c>"Optical drive \"BD-RE BU40N\" opened"</c>.
    /// </summary>
    public static RobotLine? Parse(string? line)
    {
        if (string.IsNullOrEmpty(line))
            return null;

        var colon = line.IndexOf(':');
        if (colon <= 0 || !line.AsSpan(0, colon).ContainsOnlyAsciiUppercase())
            return null;

        return new RobotLine(line[..colon], SplitFields(line.AsSpan(colon + 1)));
    }

    internal static List<string> SplitFields(ReadOnlySpan<char> text)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < text.Length)
                    current.Append(text[++i]);
                else if (c == '"')
                    inQuotes = false;
                else
                    current.Append(c);
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return fields;
    }

    private static bool ContainsOnlyAsciiUppercase(this ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (c is < 'A' or > 'Z')
                return false;
        }

        return true;
    }
}
