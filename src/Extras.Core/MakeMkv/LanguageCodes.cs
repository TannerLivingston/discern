namespace Extras.Core.MakeMkv;

/// <summary>
/// ISO 639-2 language codes, as discs and MakeMKV use them. Some languages have two codes (French
/// is "fra" and "fre"), so codes are compared through <see cref="Same"/>.
/// </summary>
public static class LanguageCodes
{
    public sealed record Language(string Code, string Name);

    /// <summary>The languages offered when choosing which to keep.</summary>
    public static readonly IReadOnlyList<Language> Common =
    [
        new("eng", "English"), new("fra", "French"), new("spa", "Spanish"), new("deu", "German"), new("ita", "Italian"),
        new("por", "Portuguese"), new("nld", "Dutch"), new("swe", "Swedish"), new("dan", "Danish"), new("nor", "Norwegian"),
        new("fin", "Finnish"), new("pol", "Polish"), new("ces", "Czech"), new("hun", "Hungarian"), new("rus", "Russian"),
        new("ukr", "Ukrainian"), new("ell", "Greek"), new("tur", "Turkish"), new("heb", "Hebrew"), new("ara", "Arabic"),
        new("hin", "Hindi"), new("tha", "Thai"), new("jpn", "Japanese"), new("kor", "Korean"), new("zho", "Chinese"),
    ];

    // Bibliographic codes (and Norwegian's two written forms) and the code used here instead.
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["fre"] = "fra", ["ger"] = "deu", ["dut"] = "nld", ["cze"] = "ces", ["gre"] = "ell", ["chi"] = "zho",
        ["per"] = "fas", ["rum"] = "ron", ["slo"] = "slk", ["ice"] = "isl", ["alb"] = "sqi", ["arm"] = "hye",
        ["baq"] = "eus", ["bur"] = "mya", ["geo"] = "kat", ["mac"] = "mkd", ["mao"] = "mri", ["may"] = "msa",
        ["tib"] = "bod", ["wel"] = "cym", ["nob"] = "nor", ["nno"] = "nor",
    };

    public static string Canonical(string code)
    {
        var lower = code.Trim().ToLowerInvariant();
        return Aliases.GetValueOrDefault(lower, lower);
    }

    public static bool Same(string a, string b) => Canonical(a) == Canonical(b);

    /// <summary>"French" for "fre" or "fra"; the code itself if it isn't a common language.</summary>
    public static string Name(string code) => Common.FirstOrDefault(l => Same(l.Code, code))?.Name ?? code;
}
