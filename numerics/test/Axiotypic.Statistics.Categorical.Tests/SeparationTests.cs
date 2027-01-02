// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.ResponseFitTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class SeparationTests
{
    private const long NoLimit = long.MaxValue / 2;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static bool? Search(CategoryDesign model, long budget = NoLimit) =>
        SeparationSearch.Find(model, ref budget, Token);

    private static object Nominal(CategoricalResponseSpec spec, int reference = 0) =>
        MultinomialLogit.Fit(spec, reference, cancellationToken: Token).Value!;

    [Fact]
    public void AClassMissingFromOneProfileIsSeparatedForEveryReference()
    {
        // All classes occur at x = 1, so their logits must stay equal there. At x = 0 the last class can still vanish.
        var spec = Example([[5, 2, 0], [3, 4, 6]], [0, 1]);
        for (var reference = 0; reference < 3; reference++)
            Assert.IsType<Separated>(Nominal(spec, reference));
        Assert.IsType<Separated>(RetrospectiveLogit.Fit(spec, cancellationToken: Token).Value);

        var two = Example([[5, 0], [3, 4]], [0, 1]);
        Assert.IsType<Separated>(Nominal(two, 0));
        Assert.IsType<Separated>(Nominal(two, 1));
    }

    [Fact]
    public void AZeroCountAloneDoesNotSeparate()
    {
        // All classes occur at x = 1 and x = 2, so no logit difference can change there or anywhere else on the line.
        var spec = Example([[5, 2, 0], [3, 4, 6], [2, 5, 3]], [0, 1, 2]);
        for (var reference = 0; reference < 3; reference++)
            Assert.IsType<CategoryFit>(Nominal(spec, reference));

        // A common slope has to keep both cuts and both pairs fixed at x = 1, and the first of each at x = 0.
        var common = Example([[5, 2, 0], [3, 4, 6]], [0, 1]);
        Assert.IsType<CategoryFit>(CumulativeLogit.Fit(common, cancellationToken: Token).Value);
        Assert.IsType<CategoryFit>(AdjacentLogit.Fit(common, Token).Value);
    }

    [Fact]
    public void CompleteSeparationHasNoFit()
    {
        // The logits 0, 2x − 1 and 4x − 4 are each the largest at their own x. For the ordered models use cuts at
        // 1/2 − x and 3/2 − x, whose signs put each x in its own interval and make each pair favor the observed class.
        var spec = Example([[3, 0, 0], [0, 2, 0], [0, 0, 4]], [0, 1, 2]);
        for (var reference = 0; reference < 3; reference++)
            Assert.IsType<Separated>(Nominal(spec, reference));
        Assert.IsType<Separated>(CumulativeLogit.Fit(spec, cancellationToken: Token).Value);
        Assert.IsType<Separated>(AdjacentLogit.Fit(spec, Token).Value);
        Assert.IsType<Separated>(RetrospectiveLogit.Fit(spec, cancellationToken: Token).Value);
    }

    [Fact]
    public void PartialSeparationOfOrderedClassesHasNoFit()
    {
        // The first logit is fixed at x = 0 and the second at x = 1. A falling slope moves the other class away in each
        // profile: the first logit is −x and the second is 1 − x. At x = 2 only the last class occurs.
        var spec = Example([[3, 2, 0], [0, 2, 3], [0, 0, 2]], [0, 1, 2]);
        Assert.IsType<Separated>(CumulativeLogit.Fit(spec, cancellationToken: Token).Value);
        Assert.IsType<Separated>(AdjacentLogit.Fit(spec, Token).Value);
        for (var reference = 0; reference < 3; reference++)
            Assert.IsType<Separated>(Nominal(spec, reference));
    }

    [Fact]
    public void TheDomainDecidesWhetherSeparateSlopesAreSeparated()
    {
        // At x = 1 both cuts are fixed, and so is the first at x = 0. Only the second can move there, as 1 − x. The gap
        // between the cuts then grows at x = −1, but becomes negative at x = 2 and rules the direction out.
        var spec = Example([[5, 2, 0], [3, 4, 6]], [0, 1]);
        Assert.IsType<Separated>(Fit(1));
        Assert.IsType<Separated>(Fit(-1));
        Assert.IsType<NotConverged>(Fit(2));

        object Fit(double x) =>
            CumulativeLogit.Fit(spec, OrdinalConstraints.Nonparallel(At(spec, x), [1]), Token).Value!;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-9)]
    [InlineData(1e9)]
    public void NearlySeparatedDataKeepTheirFit(double scale)
    {
        // Two profiles and two coefficients per logit reproduce the observed odds.
        const int n = 1_000_000_000;
        int[][] counts = [[n, 1, 1], [3, 4, 6]];
        var spec = Example(counts, [0, scale]);
        for (var reference = 0; reference < 3; reference++)
        {
            var fit = Assert.IsType<CategoryFit>(Nominal(spec, reference));
            var odds = fit.LogOdds(spec.Design, 0, 2).Values;
            Near(Math.Log(n), odds[0]);
            Near(Math.Log(0.5), odds[1]);
        }

        counts[0][1] = 0;
        for (var reference = 0; reference < 3; reference++)
            Assert.IsType<Separated>(Nominal(Example(counts, [0, scale]), reference));
    }

    [Theory]
    [InlineData(new[] { 0, 1, 2 }, 3)]
    [InlineData(new[] { -3, 1, 2 }, -4)]
    public void EveryPatternOfZerosAgreesWithAllPossibleEdges(int[] x, int outside)
    {
        ArgumentNullException.ThrowIfNull(x);
        var finite = new int[4];
        var separations = new int[4];
        var boundaries = 0;
        for (var pattern = 0; pattern < 512; pattern++)
        {
            int[][] counts = [Row(pattern & 7), Row(pattern >> 3 & 7), Row(pattern >> 6)];
            // A missing class has its own rule, and an empty profile leaves too few.
            if (counts.Any(row => row.Sum() == 0) || Enumerable.Range(0, 3).Any(c => counts.All(row => row[c] == 0)))
                continue;
            var spec = Example(counts, [.. x.Select(value => (double)value)]);
            var free = OrdinalConstraints.Nonparallel(At(spec, outside), [1]);

            var nominal = SeparationReference.Nominal(counts, x);
            for (var reference = 0; reference < 3; reference++)
            {
                Check(0, nominal, Nominal(spec, reference));
                Assert.Equal(nominal, Search(CategoryDesign.Nominal(spec, reference, null)));
            }

            var adjacent = SeparationReference.Adjacent(counts, x);
            Check(1, adjacent, AdjacentLogit.Fit(spec, Token).Value!);
            Assert.Equal(adjacent, Search(CategoryDesign.Ordered(spec, null)));

            var cumulative = SeparationReference.Cumulative(counts, x);
            Check(2, cumulative, CumulativeLogit.Fit(spec, cancellationToken: Token).Value!);
            Assert.Equal(cumulative,
                Search(CategoryDesign.Ordered(spec, OrdinalConstraints.Proportional)));

            var separate = SeparationReference.Cumulative(counts, x, [outside]);
            var result = CumulativeLogit.Fit(spec, free, Token).Value!;
            Assert.Equal(separate, Search(CategoryDesign.Ordered(spec, free)));
            // Only the classes beside a cut say anything about it. Its own line needs them in two profiles.
            if (Enumerable.Range(0, 2).Any(cut => counts.Count(row => row[cut] + row[cut + 1] > 0) < 2))
                Assert.IsType<RankDeficient>(result);
            // Without separation, the cuts can still meet at the maximum.
            else if (!separate && result is NotConverged)
                boundaries++;
            else
                Check(3, separate, result);

            void Check(int model, bool separated, object actual)
            {
                Assert.True(actual is Separated == separated && actual is CategoryFit != separated,
                    $"Model {model}, pattern {pattern}: {actual.GetType().Name}, expected {(separated ? "separated" : "finite")}.");
                (separated ? separations : finite)[model]++;
            }
        }

        Assert.True(boundaries > 0);
        Assert.All(finite, count => Assert.True(count > 0));
        Assert.All(separations, count => Assert.True(count > 0));

        static int[] Row(int bits) => [(bits & 1) * 2, (bits >> 1 & 1) * 3, (bits >> 2) * 4];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(double.Epsilon)]
    [InlineData(1e300)]
    public void TheSearchSeesTheLastBitOfAPredictor(double unit)
    {
        // The second class starts where the first ends. One step further back, the two overlap and a maximum exists.
        var above = double.BitIncrement(unit);
        Assert.True(Find([0, unit, above, 2 * above]));
        Assert.True(Find([0, unit, unit, 2 * above]));
        Assert.False(Find([0, above, unit, 2 * above]));

        static bool? Find(double[] x) => Search(
            CategoryDesign.Nominal(Example([[1, 0], [1, 0], [0, 1], [0, 1]], x), 0, null));
    }

    [Fact]
    public void TheSearchStopsAtItsLimitWithoutAnAnswer()
    {
        var separated = CategoryDesign.Nominal(Example([[5, 2, 0], [3, 4, 6]], [0, 1]), 0, null);
        var finite = CategoryDesign.Nominal(Example([[5, 2, 0], [3, 4, 6], [2, 5, 3]], [0, 1, 2]), 0, null);
        foreach (var (model, expected) in new[] { (separated, true), (finite, false) })
        {
            Assert.Null(Search(model, 0));
            var unknown = 0;
            for (var budget = 0L; budget < 20_000; budget += 20)
            {
                var answer = Search(model, budget);
                Assert.True(answer is null || answer == expected);
                unknown += answer is null ? 1 : 0;
            }

            Assert.InRange(unknown, 2, 999);
            Assert.Equal(expected, SeparationSearch.Find(model, Token));
        }

        Assert.Throws<OperationCanceledException>(() => SeparationSearch.Find(separated, new CancellationToken(true)));
    }

    [Fact]
    public void TheSearchRefusesAWorkspaceLargerThanTheFitAllows()
    {
        // A whole number takes 16 bytes here, and the fit allows 256 MiB for 8 bytes of each logit and coefficient.
        const int k = 200_000;
        Assert.Equal(16L * k * 100, SeparationSearch.BasisBytes(k, 100, 31));
        var ones = new int[k];
        Array.Fill(ones, 1);
        var design = new DesignMatrixBuilder().Continuous<double>("x", [1e-155]).Build();
        var spec = CategoricalResponseSpec.Create(IpfTests.Axis("choice", k), Response.Multinomial([ones]), design);
        int[] slope = [0];
        var model = CategoryDesign.Nominal(spec, 0, [.. Enumerable.Range(0, k).Select(c => c is > 0 and <= 100 ? slope : [])]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Null(SeparationSearch.Find(model, Token));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1_000_000);
    }

    [Theory]
    [InlineData(5_000_000)]
    [InlineData(10_000_000)]
    [InlineData(20_000_000)]
    public void ManyOpposedDifferencesStayWithinTheWorkLimit(long budget)
    {
        // Every other class occurs in each profile, so a first direction can oppose 998 differences from a few rows.
        const int k = 500;
        int[][] counts = [new int[k], new int[k]];
        for (var c = 0; c < k; c++)
            counts[1 - c % 2][c] = 1;
        var spec = Example(counts, [1, 2]);
        var model = CategoryDesign.Ordered(spec, OrdinalConstraints.Nonparallel(At(spec, -1), [1]));
        var left = budget;
        Assert.Null(SeparationSearch.Find(model, ref left, Token));
        // Only the last pivot can exceed the limit.
        Assert.InRange(left, -budget / 2, budget);
    }

    [Fact]
    public void RowsInManyBlocksAreSortedAndCanBeCanceled()
    {
        // Each pair of values occurs several times, far apart.
        const int n = 20_001;
        var design = new DesignMatrixBuilder()
            .Continuous<double>("a", [.. Enumerable.Range(0, n).Select(i => (double)(i * 37 % 20))])
            .Continuous<double>("b", [.. Enumerable.Range(0, n).Select(i => (double)(i * 7919 % 211))]).Build();
        var rows = Enumerable.Range(0, n).ToArray();
        var expected = rows.Select(i => (design[i, 0], design[i, 1])).Order();
        var sorted = SeparationSearch.SortRows(design, [.. rows], Token);
        Assert.Equal(expected, sorted.Select(i => (design[i, 0], design[i, 1])));
        Assert.Equal(rows, sorted.Order());
        Assert.Throws<OperationCanceledException>(() => SeparationSearch.SortRows(design, rows, new CancellationToken(true)));
    }

    [Fact]
    public void ACanceledSearchDoesNotCollectTheRows()
    {
        const int n = 100_000;
        var x = Enumerable.Range(0, n).Select(i => (double)(i * 7919 % n)).ToArray();
        var model = CategoryDesign.Nominal(Example([.. Enumerable.Range(0, n).Select(i => new[] { i % 2, 1 - i % 2 })], x), 0, null);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<OperationCanceledException>(() => SeparationSearch.Find(model, new CancellationToken(true)));
        // The positions of the rows alone take 400,000 bytes.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100_000);
    }

    [Fact]
    public void ManyRowsWithAClassMissingFromOneGroupAreSeparated()
    {
        // The last class never occurs in the first group. Within each group x repeats in every class that occurs there,
        // so it cannot separate anything. The only direction lowers the last class in the first group.
        const int n = 600;
        var group = Enumerable.Range(0, n).Select(i => i % 2).ToArray();
        var x = Enumerable.Range(0, n).Select(i => Math.Sqrt(i / 12)).ToArray();
        var counts = Enumerable.Range(0, n).Select(i =>
        {
            var row = new int[3];
            row[i / 2 % (2 + group[i])] = 1;
            return row;
        }).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("group", group).Continuous<double>("x", x).Build();
        var spec = CategoricalResponseSpec.Create(IpfTests.Axis("choice", 3), Response.Multinomial(counts), design);
        for (var reference = 0; reference < 3; reference++)
            Assert.IsType<Separated>(Nominal(spec, reference));
    }
}
