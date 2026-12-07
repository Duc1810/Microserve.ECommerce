using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Production.Application.Search;

public static partial class VietnameseText
{
    /// <summary>NFC, lower case, single spaces. Phones may send "ệ" as three code points; NFC makes it one.</summary>
    public static string Normalize(string text) =>
        Whitespace().Replace(text.Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant(), " ");

    /// <summary>Lower case without diacritics: "Rượu Vang Đỏ" -> "ruou vang do".</summary>
    public static string Fold(string text)
    {
        var decomposed = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>Folded ASCII tokens, the unit for matching names, categories and SKUs.</summary>
    public static IReadOnlyList<string> Tokens(string text) =>
        AsciiToken().Matches(Fold(text)).Select(m => m.Value).ToList();

    /// <summary>Lower-case words that keep their diacritics, the unit for diacritic restoration.</summary>
    public static IReadOnlyList<string> Words(string text) =>
        Word().Matches(Normalize(text)).Select(m => m.Value).ToList();

    public static bool HasDiacritics(string text) => Fold(text) != Normalize(text);

    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex("[a-z0-9]+")] private static partial Regex AsciiToken();
    [GeneratedRegex(@"[\p{L}\p{N}]+")] private static partial Regex Word();
}
