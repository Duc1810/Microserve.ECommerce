using System.Text.Json.Serialization;

namespace Production.Domain.Entities.Catalog;

/// <summary>How the search treats the words of a <see cref="SearchSynonym"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))] // "Category" in the API, like in the table
public enum SynonymKind
{
    /// <summary>A short form replaced by the full words before anything else: "jdg" -> "junmai daiginjo".</summary>
    Abbreviation = 1,

    /// <summary>The words express a wish that a category or tag answers: "sinh nhật" -> "Dịp đặc biệt / Quà tặng".</summary>
    Category = 2,

    /// <summary>Catalog words added to the query without forcing a category: "ốc" -> "hải sản".</summary>
    Expansion = 3,

    /// <summary>Words dropped from the query because nearly every product contains them: "chai", "nào".</summary>
    Filler = 4,

    /// <summary>
    /// The words choose a product line, and every result must contain the target word: "sake" -> "sake".
    /// Too common to tell products apart, yet "sake ăn với hải sản" must never answer with wine.
    /// </summary>
    ProductLine = 5
}

/// <summary>
/// A shopper wording the catalog never uses, managed by staff instead of code.
/// A rule belongs to the words, not to a product: it applies to every product, including future ones.
/// </summary>
public class SearchSynonym
{
    public int Id { get; set; }
    public SynonymKind Kind { get; set; }

    /// <summary>Every way shoppers type the same thing, lower case: ["sinh nhật", "mừng", "kỷ niệm"].</summary>
    public List<string> Triggers { get; set; } = new();

    /// <summary>Full words (Abbreviation, Expansion) or the Vietnamese name of a category or tag (Category). Null for Filler.</summary>
    public string? Target { get; set; }

    /// <summary>Deleting a rule only switches it off, so the history of what was tried stays readable.</summary>
    public bool IsActive { get; set; } = true;

    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; }
}
