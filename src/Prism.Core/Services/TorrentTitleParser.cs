using System.Globalization;
using System.Text.RegularExpressions;
using Prism.Core.Models;

namespace Prism.Core.Services;

public static partial class TorrentTitleParser
{
    private static readonly string[] KnownVoices =
    {
        "Дубляж", "MVO", "DVO", "AVO", "Original", "Оригинал",
        "LostFilm", "HDRezka", "Red Head Sound", "RHS", "RHS Studio",
        "Кубик в кубе", "Kubik", "AlexFilm", "NewStudio", "Jaskier",
        "Kerob", "BaibaKo", "ColdFilm", "TVShows", "Pazl Voice",
        "Flarrow Films", "Novamedia", "Пифагор", "Мосфильм", "Невафильм",
        "AniLibria", "AniDUB", "SHIZA", "StudioBand", "Dream Cast",
        "Укр", "Цікава Ідея", "НеЗупиняйПродакшн", "DniproFilm"
    };

    public static ParsedTorrentInfo Parse(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return new ParsedTorrentInfo();
        var lower = title.ToLowerInvariant();

        var quality = "";
        if (Q4KRegex().IsMatch(lower)) quality = "4k";
        else if (Q1080Regex().IsMatch(lower)) quality = "1080p";
        else if (Q720Regex().IsMatch(lower)) quality = "720p";

        var hdr = HdrRegex().IsMatch(lower);
        var dv = "";
        if (DvTvRegex().IsMatch(lower)) dv = "Dolby Vision TV";
        else if (DvRegex().IsMatch(lower)) dv = "Dolby Vision";

        var is3d = Is3dRegex().IsMatch(lower);
        var hasSubs = SubsRegex().IsMatch(lower);

        var voices = KnownVoices
            .Where(v => lower.Contains(v.ToLowerInvariant(), StringComparison.Ordinal))
            .Distinct()
            .ToList();

        var langs = new List<string>();
        if (RuLangRegex().IsMatch(lower)) langs.Add("Русский");
        if (UkLangRegex().IsMatch(lower)) langs.Add("Украинский");
        if (EnLangRegex().IsMatch(lower)) langs.Add("Английский");
        if (JaLangRegex().IsMatch(lower)) langs.Add("Японский");

        var seasons = new SortedSet<int>();
        foreach (Match m in SeasonSRegex().Matches(lower))
        {
            if (int.TryParse(m.Groups[1].Value, out var s1) && s1 is >= 1 and <= 40)
            {
                if (m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out var s2) && s2 is >= 1 and <= 40 && s2 >= s1)
                {
                    for (var s = s1; s <= s2; s++) seasons.Add(s);
                }
                else
                {
                    seasons.Add(s1);
                }
            }
        }
        foreach (Match m in SeasonWordRegex().Matches(lower))
        {
            if (int.TryParse(m.Groups[1].Value, out var s1) && s1 is >= 1 and <= 40)
            {
                if (m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out var s2) && s2 is >= 1 and <= 40 && s2 >= s1)
                {
                    for (var s = s1; s <= s2; s++) seasons.Add(s);
                }
                else
                {
                    seasons.Add(s1);
                }
            }
        }

        var yearMatch = YearRegex().Match(lower);
        var year = yearMatch.Success ? yearMatch.Groups[1].Value : "";
        var isCamRip = CamRipRegex().IsMatch(lower);

        return new ParsedTorrentInfo
        {
            Quality = quality,
            Hdr = hdr,
            DolbyVision = dv,
            Is3d = is3d,
            HasSubtitles = hasSubs,
            Voices = voices,
            Languages = langs,
            Seasons = seasons.ToList(),
            Year = year,
            IsCamRip = isCamRip
        };
    }

    public static long ParseSizeToBytes(string? rawSize)
    {
        if (string.IsNullOrWhiteSpace(rawSize)) return 0L;
        var norm = rawSize
            .Replace("GCiB", "GB", StringComparison.OrdinalIgnoreCase)
            .Replace("GiB", "GB", StringComparison.OrdinalIgnoreCase)
            .Replace("MCiB", "MB", StringComparison.OrdinalIgnoreCase)
            .Replace("MiB", "MB", StringComparison.OrdinalIgnoreCase)
            .Replace("KCiB", "KB", StringComparison.OrdinalIgnoreCase)
            .Replace("KiB", "KB", StringComparison.OrdinalIgnoreCase)
            .Replace("TCiB", "TB", StringComparison.OrdinalIgnoreCase)
            .Replace("TiB", "TB", StringComparison.OrdinalIgnoreCase);

        var m = SizeRegex().Match(norm);
        if (!m.Success) return 0L;

        var numStr = m.Groups[1].Value.Replace(',', '.');
        if (!double.TryParse(numStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var num) || num <= 0)
            return 0L;

        var unit = m.Groups[2].Value.ToUpperInvariant();
        var mult = unit switch
        {
            "TB" or "ТБ" => 1024d * 1024d * 1024d * 1024d,
            "GB" or "ГБ" => 1024d * 1024d * 1024d,
            "MB" or "МБ" => 1024d * 1024d,
            "KB" or "КБ" => 1024d,
            _ => 1d
        };
        return (long)(num * mult);
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "—";
        const double kb = 1024.0;
        const double mb = kb * 1024.0;
        const double gb = mb * 1024.0;
        const double tb = gb * 1024.0;
        var en = Prism.Core.I18n.L10n.CurrentLanguage == "en";
        return bytes switch
        {
            >= (long)tb => string.Format(CultureInfo.InvariantCulture, en ? "{0:0.00} TB" : "{0:0.00} ТБ", bytes / tb),
            >= (long)gb => string.Format(CultureInfo.InvariantCulture, en ? "{0:0.00} GB" : "{0:0.00} ГБ", bytes / gb),
            >= (long)mb => string.Format(CultureInfo.InvariantCulture, en ? "{0:0.0} MB" : "{0:0.0} МБ", bytes / mb),
            >= (long)kb => string.Format(CultureInfo.InvariantCulture, en ? "{0:0} KB" : "{0:0} КБ", bytes / kb),
            _ => en ? $"{bytes} B" : $"{bytes} Б"
        };
    }

    [GeneratedRegex(@"\b(2160p|4k|uhd)\b")]
    private static partial Regex Q4KRegex();

    [GeneratedRegex(@"\b(1080p|1080i|fhd|bdremux|bluray)\b")]
    private static partial Regex Q1080Regex();

    [GeneratedRegex(@"\b(720p|hdrip|hdtv)\b")]
    private static partial Regex Q720Regex();

    [GeneratedRegex(@"\bhdr(10\+?)?\b")]
    private static partial Regex HdrRegex();

    [GeneratedRegex(@"\b(dovi|dolby[\s.]*vision|dv)\b.*?\b(tv|mp4|profile[\s.]*[58])\b")]
    private static partial Regex DvTvRegex();

    [GeneratedRegex(@"\b(dovi|dolby[\s.]*vision|dv)\b")]
    private static partial Regex DvRegex();

    [GeneratedRegex(@"\b(3d|bd3d|hsbs|hou)\b")]
    private static partial Regex Is3dRegex();

    [GeneratedRegex(@"\b(sub|subs|субтитры)\b")]
    private static partial Regex SubsRegex();

    [GeneratedRegex(@"\b(rus|ru|рус|дубляж|лицензия)\b")]
    private static partial Regex RuLangRegex();

    [GeneratedRegex(@"\b(ukr|ua|укр)\b")]
    private static partial Regex UkLangRegex();

    [GeneratedRegex(@"\b(eng|en|original|оригинал)\b")]
    private static partial Regex EnLangRegex();

    [GeneratedRegex(@"\b(jpn|jap|ja)\b")]
    private static partial Regex JaLangRegex();

    [GeneratedRegex(@"\bs(\d{1,2})(?:-s?(\d{1,2}))?\b")]
    private static partial Regex SeasonSRegex();

    [GeneratedRegex(@"(?:сезон|season)\s*[:\-]?\s*(\d{1,2})(?:\s*[-–]\s*(\d{1,2}))?")]
    private static partial Regex SeasonWordRegex();

    [GeneratedRegex(@"\b(19\d{2}|20[0-3]\d)\b")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"\b(hdcamrip|camrip|hdcam|cam|telesync|hdts|tsrip|ts|telecine|tc|dvdscr|scr|экранка)\b")]
    private static partial Regex CamRipRegex();

    [GeneratedRegex(@"([\d.,]+)\s*(TB|GB|MB|KB|B|ТБ|ГБ|МБ|КБ)", RegexOptions.IgnoreCase)]
    private static partial Regex SizeRegex();
}
