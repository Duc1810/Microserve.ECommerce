using Production.Application.Search;
using Xunit;

namespace Production.Tests.Search;

public class QueryFilterExtractorTests
{
    private static (QueryFilter Filter, string Remaining) Extract(string query) =>
        QueryFilterExtractor.Extract(VietnameseText.Normalize(query), new List<string>());

    [Theory]
    [InlineData("vang dưới 13 độ", null, 13.0)]
    [InlineData("vang duoi 13 do", null, 13.0)]        // unaccented
    [InlineData("sake trên 15,5%", 15.5, null)]       // comma decimal
    [InlineData("rượu không quá 12 độ", null, 12.0)]
    [InlineData("sake từ 14 đến 16 độ", 14.0, 16.0)]
    public void Alcohol_limits_are_read(string query, double? min, double? max)
    {
        var (filter, _) = Extract(query);

        Assert.Equal((decimal?)min, filter.MinAlcohol);
        Assert.Equal((decimal?)max, filter.MaxAlcohol);
    }

    [Theory]
    [InlineData("sake dưới 500k", null, 500_000)]
    [InlineData("vang trên 1 triệu", 1_000_000, null)]
    [InlineData("quà từ 300k đến 1tr", 300_000, 1_000_000)] // each number has its own unit
    [InlineData("quà từ 300 đến 500k", 300_000, 500_000)]   // the first borrows the second's
    [InlineData("rượu dưới 2tr", null, 2_000_000)]
    public void Price_limits_are_read(string query, int? min, int? max)
    {
        var (filter, _) = Extract(query);

        Assert.Equal((decimal?)min, filter.MinPrice);
        Assert.Equal((decimal?)max, filter.MaxPrice);
    }

    [Theory]
    [InlineData("dưới 15% độ cồn", true)]
    [InlineData("tối đa 15% độ cồn", false)]
    [InlineData("từ 15% trở xuống", false)]
    public void Upper_alcohol_bound_preserves_its_operator(string query, bool exclusive)
    {
        var (filter, _) = Extract(query);
        Assert.Null(filter.MinAlcohol);
        Assert.Equal(15m, filter.MaxAlcohol);
        Assert.Equal(exclusive, filter.MaxAlcoholExclusive);
    }

    [Fact]
    public void English_budget_is_a_strict_upper_bound()
    {
        var (filter, remaining) = Extract("gift sake under 2 million");
        Assert.Equal(2000000m, filter.MaxPrice);
        Assert.True(filter.MaxPriceExclusive);
        Assert.Equal("gift sake", remaining);
    }

    [Fact]
    public void Understood_limits_are_removed_from_the_text()
    {
        var (_, remaining) = Extract("vang đỏ dưới 13 độ");

        Assert.Equal("vang đỏ", remaining);
    }

    [Theory]
    [InlineData("sake 2024")]                  // a year, not a limit
    [InlineData("rượu 45")]                    // a number without a unit
    [InlineData("chai nào ủ 4 tới 5 năm")]     // aging, not alcohol
    [InlineData("vang đỏ")]                    // "đỏ" folds to "do", the unaccented "độ"
    public void Plain_words_are_left_alone(string query)
    {
        var (filter, remaining) = Extract(query);

        Assert.True(filter.IsEmpty);
        Assert.Equal(VietnameseText.Normalize(query), remaining);
    }

    [Fact]
    public void A_query_made_only_of_a_limit_keeps_its_text()
    {
        var (filter, remaining) = Extract("dưới 13 độ");

        Assert.Equal(13m, filter.MaxAlcohol);
        Assert.Equal("dưới 13 độ", remaining);
    }
}
