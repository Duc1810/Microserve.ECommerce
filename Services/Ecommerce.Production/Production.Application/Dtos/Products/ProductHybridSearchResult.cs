using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Production.Application.Dtos.Products;
public class ProductSearchResult
{
    public ProductDocument Product { get; set; }
    public double Score { get; set; }
    /// <summary>Why the product is in the results: "name", "category: …", "keyword" or "similar meaning".</summary>
    public string MatchReason { get; set; } = string.Empty;
    /// <summary>Verbatim context around the matched phrase in indexed catalog text.</summary>
    public string? EvidenceExcerpt { get; set; }
    /// <summary>True when nothing really matched and this is only a nearby suggestion.</summary>
    public bool Related { get; set; }
    /// <summary>True when the product contains only some of the query's key terms (fallback step).</summary>
    public bool Partial { get; set; }
    /// <summary>Which retrievers returned the product: "bm25", "vector", "category", "pin".</summary>
    public List<string> MatchedBy { get; set; } = new();
}

