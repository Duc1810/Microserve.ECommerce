using Production.Domain.Entities.Catalog;

namespace Production.Application.Search;

/// <summary>
/// The first rules of the SearchSynonyms table, and the fallback when that table is empty or unreadable.
/// One list for both, so the seed and the fallback can never disagree.
/// Every target was checked against the catalog on 2026-12-04:
/// abbreviations with no product ("hj" honjozo, "nv" non vintage) are left out, they would lead to an empty page.
/// Later rules are added through the admin API, not here: a rule written for a measured query makes that
/// query pass by construction, so every change here needs a new holdout set.
/// </summary>
public static class DefaultSearchRules
{
    public static readonly IReadOnlyList<SynonymDefinition> Definitions = new SynonymDefinition[]
    {
        Abbreviation("junmai daiginjo", "jdg"),
        Abbreviation("junmai ginjo", "jg"),
        Abbreviation("daiginjo", "dg"),
        Abbreviation("châteauneuf du pape", "cdp"),
        Abbreviation("grand cru", "gc"),
        Abbreviation("cabernet sauvignon", "cab"),

        Category("Sake đạt giải thưởng", "giải thưởng", "đạt giải", "huy chương", "award", "awards", "medal"),
        Category("Sản phẩm bán chạy", "bán chạy", "best seller", "bestseller", "nhiều người mua"),
        Category("Dịp đặc biệt / Quà tặng", "quà", "tặng", "biếu", "gift"),
        Category("Dành cho người mới", "người mới", "chưa uống bao giờ", "dễ uống", "beginner", "beginners",
            "mới tập uống", "lần đầu", "mới uống"),
        Category("Sake uống ấm", "hâm", "uống ấm", "uống nóng", "warm"),
        Category("Koshu (sake ủ lâu năm)", "ủ", "lâu năm", "lão hóa", "lão hoá", "aged"),
        Category("Vị ngọt", "ngọt", "ngọt ngào", "sweet"),
        Category("Nhẹ nhàng & Tinh tế", "nhẹ", "thanh", "thanh nhẹ", "dịu", "nhẹ nhàng", "light"),
        Category("Vị khô", "khô", "dry", "ít ngọt"),
        // "sủi bọt" is not here: "sake sủi bọt" means sparkling sake, "vang sủi bọt" champagne; the words
        // around it decide, and the category matcher already reads them

        // an occasion is a preference, not a filter: "champagne mừng sinh nhật" wants champagne,
        // and the champagnes are not tagged as gifts
        Expansion("quà tặng", "sinh nhật", "mừng", "kỷ niệm", "tân gia", "tết"),

        Expansion("hải sản", "hải sản", "ốc", "sò", "hàu", "nghêu", "tôm", "cua", "ghẹ", "mực", "đồ biển", "seafood", "oyster"),
        Expansion("thịt bò steak", "bò", "bít tết", "steak", "thịt đỏ"),
        Expansion("phô mai", "phô mai", "cheese"),
        Expansion("khai vị", "khai vị", "trước bữa ăn", "aperitif"),

        // question words found in almost every description; compared with diacritics: "để" is filler, "dễ" is not
        Filler("chai", "nào", "loại", "cho", "với", "được", "hợp", "mua", "mình", "tôi", "gì", "những", "các",
            "một", "là", "thì", "và", "để", "có", "không", "nên", "ạ", "nhé", "ăn", "uống", "cần", "muốn",
            "tìm", "nhất", "rượu", "tại", "ở", "của", "từ", "trong", "về", "năm"),
        Filler("which", "what", "for", "with", "the", "a", "to", "in", "from"),

        // appended last: seed ids follow this order, so new rules never renumber existing rows
        // the word is in every product of the line and in none of the other (checked on the catalog 2026-12-05:
        // "sake" 45/45 sake, 0/29 wine; "vang" 29/29 wine, 0/45 sake)
        ProductLine("sake", "sake", "rượu sake", "nihonshu", "rượu nhật"),
        ProductLine("vang", "vang", "rượu vang", "wine"),
    };

    private static SynonymDefinition Abbreviation(string fullWords, params string[] triggers) =>
        new(SynonymKind.Abbreviation, fullWords, triggers);

    private static SynonymDefinition Category(string categoryName, params string[] triggers) =>
        new(SynonymKind.Category, categoryName, triggers);

    private static SynonymDefinition Expansion(string words, params string[] triggers) =>
        new(SynonymKind.Expansion, words, triggers);

    private static SynonymDefinition ProductLine(string word, params string[] triggers) =>
        new(SynonymKind.ProductLine, word, triggers);

    private static SynonymDefinition Filler(params string[] words) =>
        new(SynonymKind.Filler, null, words);
}
