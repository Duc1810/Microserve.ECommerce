using Production.Application.Search;
using Xunit;

namespace Production.Tests.Search;

public class RankFusionTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    [Fact]
    public void Score_is_weight_over_60_plus_rank()
    {
        var fused = RankFusion.Fuse(new[]
        {
            new RankedList("bm25", new[] { A, B }, 3),
            new RankedList("vector", new[] { B, C }, 1)
        });

        Assert.Equal(3.0 / 61, fused[A].Score, 10);
        Assert.Equal(3.0 / 62 + 1.0 / 61, fused[B].Score, 10);
        Assert.Equal(1.0 / 62, fused[C].Score, 10);
    }

    [Fact]
    public void Found_by_both_beats_top_of_one()
    {
        // B is 2nd in BM25 and 1st in vector; A is 1st in BM25 only
        var fused = RankFusion.Fuse(new[]
        {
            new RankedList("bm25", new[] { A, B }, 1),
            new RankedList("vector", new[] { B }, 1)
        });

        Assert.True(fused[B].Score > fused[A].Score);
    }

    [Fact]
    public void Records_which_retrievers_found_each_product()
    {
        var fused = RankFusion.Fuse(new[]
        {
            new RankedList("bm25", new[] { A, B }, 3),
            new RankedList("vector", new[] { B }, 1),
            new RankedList("pin", new[] { C }, 0)
        });

        Assert.Equal(new[] { "bm25" }, fused[A].MatchedBy);
        Assert.Equal(new[] { "bm25", "vector" }, fused[B].MatchedBy);
        Assert.Equal(new[] { "pin" }, fused[C].MatchedBy);
        Assert.Equal(0, fused[C].Score); // zero weight: listed, but adds no score
    }

    [Fact]
    public void Empty_lists_give_nothing()
    {
        Assert.Empty(RankFusion.Fuse(new[] { new RankedList("bm25", Array.Empty<Guid>(), 3) }));
    }
}
