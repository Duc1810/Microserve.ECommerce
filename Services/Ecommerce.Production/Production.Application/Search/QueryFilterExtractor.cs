using System.Globalization;
using System.Text.RegularExpressions;

namespace Production.Application.Search;

/// <summary>Limits the shopper wrote as words, e.g. "dưới 13 độ" or "dưới 500k". Null means no limit.</summary>
public sealed record QueryFilter(decimal? MinAlcohol = null, decimal? MaxAlcohol = null, decimal? MinPrice = null, decimal? MaxPrice = null,
    bool MinPriceExclusive = false, bool MaxPriceExclusive = false, bool MinAlcoholExclusive = false, bool MaxAlcoholExclusive = false)
{
    public static readonly QueryFilter None = new();

    public bool IsEmpty => this == None;
}

/// <summary>
/// Turns written limits into filters and removes them from the text, so that "13" or "độ" never reach the
/// keyword search as words to match. Accented and unaccented forms are both accepted ("duoi 13 do").
/// Only numbers followed by a unit are read: "sake 2024" or "rượu 45" stay plain words.
/// </summary>
public static partial class QueryFilterExtractor
{
    private const decimal Thousand = 1_000m;
    private const decimal Million = 1_000_000m;

    public static (QueryFilter Filter, string Remaining) Extract(string normalizedText, List<string> reasons)
    {
        var filter = QueryFilter.None;
        var text = normalizedText;

        text = AlcoholRange().Replace(text, m =>
        {
            filter = filter with { MinAlcohol = Number(m.Groups["from"].Value), MaxAlcohol = Number(m.Groups["to"].Value) };
            return Understood(m, reasons);
        });
        text = AlcoholLimit().Replace(text, m =>
        {
            var value = Number(m.Groups["n"].Value);
            var op = m.Groups["tail"].Success ? m.Groups["tail"].Value.Trim() : m.Groups["op"].Value;
            filter = IsUpperBound(op)
                ? filter with { MaxAlcohol = value, MaxAlcoholExclusive = IsExclusive(op) }
                : filter with { MinAlcohol = value, MinAlcoholExclusive = IsExclusive(op) };
            return Understood(m, reasons);
        });
        text = PriceRange().Replace(text, m =>
        {
            // "từ 300k đến 1tr": each number has its own unit; "từ 300 đến 500k": the first borrows the second's
            var unit = m.Groups["unit"].Value;
            var fromUnit = m.Groups["fromUnit"].Success ? m.Groups["fromUnit"].Value : unit;
            filter = filter with { MinPrice = Price(m.Groups["from"].Value, fromUnit), MaxPrice = Price(m.Groups["to"].Value, unit) };
            return Understood(m, reasons);
        });
        text = PriceLimit().Replace(text, m =>
        {
            var value = Price(m.Groups["n"].Value, m.Groups["unit"].Value);
            var op = m.Groups["tail"].Success ? m.Groups["tail"].Value.Trim() : m.Groups["op"].Value;
            filter = IsUpperBound(op)
                ? filter with { MaxPrice = value, MaxPriceExclusive = IsExclusive(op) }
                : filter with { MinPrice = value, MinPriceExclusive = IsExclusive(op) };
            return Understood(m, reasons);
        });

        var remaining = Spaces().Replace(text, " ").Trim();
        return (filter, remaining.Length > 0 ? remaining : normalizedText);
    }

    private static string Understood(Match match, List<string> reasons)
    {
        reasons.Add($"filter from words: \"{match.Value.Trim()}\"");
        return " ";
    }

    private static bool IsUpperBound(string op) =>
        op is "trở xuống" or "tro xuong" or "under" or "below" or "chưa tới" or "chua toi" or "dưới" or "duoi" or "<" or "không quá" or "khong qua" or "tối đa" or "toi da" or "max";

    private static bool IsExclusive(string op) => op is "dưới" or "duoi" or "<" or "trên" or "tren" or ">" or "under" or "below" or "chưa tới" or "chua toi" or "over" or "above";

    private static decimal Number(string value) =>
        decimal.Parse(value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture);

    private static decimal Price(string value, string unit) => Number(value) * unit switch
    {
        "k" or "nghìn" or "nghin" or "ngàn" or "ngan" => Thousand,
        "million" or "tr" or "triệu" or "trieu" or "củ" or "cu" => Million,
        _ => 1m // đ, vnd: already in đồng
    };

    private const string Tail = @"(?<tail>\s+(?:trở xuống|tro xuong|trở lên|tro len))?";
    private const string Op = "(?<op>chưa tới|chua toi|under|below|over|above|dưới|duoi|<|không quá|khong qua|tối đa|toi da|max|trên|tren|>|từ|tu|ít nhất|it nhat|min)";
    private const string Num = @"\d+(?:[.,]\d+)?";
    private const string AlcoholUnit = @"(?:độ|do|%)";
    private const string PriceUnits = "million|k|nghìn|nghin|ngàn|ngan|tr|triệu|trieu|củ|cu|đ|vnd";
    private const string PriceUnit = $"(?<unit>{PriceUnits})";
    private const string FromPriceUnit = $"(?<fromUnit>{PriceUnits})?";
    private const string To = "(?:đến|den|tới|toi|-)";

    [GeneratedRegex($@"(?<!\p{{L}})(?:từ|tu)\s*(?<from>{Num})\s*{To}\s*(?<to>{Num})\s*{AlcoholUnit}(?!\p{{L}})")]
    private static partial Regex AlcoholRange();

    [GeneratedRegex($@"(?<!\p{{L}}){Op}\s*(?<n>{Num})\s*{AlcoholUnit}(?:\s+độ cồn|\s+do con)?{Tail}(?!\p{{L}})")]
    private static partial Regex AlcoholLimit();

    [GeneratedRegex($@"(?<!\p{{L}})(?:từ|tu)\s*(?<from>{Num})\s*{FromPriceUnit}\s*{To}\s*(?<to>{Num})\s*{PriceUnit}(?!\p{{L}})")]
    private static partial Regex PriceRange();

    [GeneratedRegex($@"(?<!\p{{L}}){Op}\s*(?<n>{Num})\s*{PriceUnit}{Tail}(?!\p{{L}})")]
    private static partial Regex PriceLimit();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
