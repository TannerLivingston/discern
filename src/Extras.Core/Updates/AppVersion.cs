namespace Extras.Core.Updates;

/// <summary>Compares release versions such as "0.2.0", "v0.2.0" and "0.2.0-beta.1" (semantic versioning).</summary>
public static class AppVersion
{
    /// <summary>True when <paramref name="candidate"/> is a later version than <paramref name="current"/>.
    /// False if either can't be read (e.g. "dev").</summary>
    public static bool IsNewer(string candidate, string current) =>
        TryParse(candidate, out var a) && TryParse(current, out var b) && Compare(a, b) > 0;

    private sealed record Parsed(int[] Numbers, string[] PreRelease);

    private static bool TryParse(string text, out Parsed version)
    {
        version = new Parsed([], []);
        var core = text.Trim().TrimStart('v', 'V').Split('+')[0];
        var dash = core.IndexOf('-');
        var pre = dash < 0 ? [] : core[(dash + 1)..].Split('.');
        var parts = (dash < 0 ? core : core[..dash]).Split('.');
        if (parts.Length is < 1 or > 3)
            return false;

        var numbers = new int[3];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0)
                return false;

        version = new Parsed(numbers, pre);
        return true;
    }

    private static int Compare(Parsed a, Parsed b)
    {
        for (var i = 0; i < 3; i++)
            if (a.Numbers[i] != b.Numbers[i])
                return a.Numbers[i].CompareTo(b.Numbers[i]);

        // A release comes after its pre-releases: 1.0.0-beta.1 < 1.0.0.
        if (a.PreRelease.Length == 0 || b.PreRelease.Length == 0)
            return b.PreRelease.Length.CompareTo(a.PreRelease.Length) switch { > 0 => 1, < 0 => -1, _ => 0 };

        for (var i = 0; i < Math.Min(a.PreRelease.Length, b.PreRelease.Length); i++)
        {
            var x = a.PreRelease[i];
            var y = b.PreRelease[i];
            var xNumber = int.TryParse(x, out var xn);
            var yNumber = int.TryParse(y, out var yn);
            var order = (xNumber, yNumber) switch
            {
                (true, true) => xn.CompareTo(yn),
                (true, false) => -1, // numbers come before words
                (false, true) => 1,
                _ => string.CompareOrdinal(x, y),
            };
            if (order != 0)
                return order;
        }

        return a.PreRelease.Length.CompareTo(b.PreRelease.Length);
    }
}
