// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Regression;

public sealed class RegressionPermutationTests
{
    [Fact]
    public void ExactGaussianTestEnumeratesAllRowOrdersWithTies()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("group", [0d, 0, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2, 4, 6]), Link.Identity);
        var small = GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term("group"))).GetFitOrThrow();
        var large = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, large.Specification, 100, 17, cancellationToken: token);
        Assert.True(test.IsExact);
        Assert.Equal(24, test.Permutations);
        Assert.Equal(large.CompareNested(small).Statistic, test.Statistic);
        // The two most extreme partitions each have 2! x 2! arrangements.
        Assert.Equal(8, test.Extreme);
        Assert.Equal(1.0 / 3, test.PValue);
        Assert.Equal(0, test.Failed);
        var residuals = RegressionPermutationTest.Compare(small, spec, 24, 42,
            scheme: PermutationScheme.FreedmanLane, cancellationToken: token);
        Assert.Equal(test.PValue, residuals.PValue);
    }

    [Fact]
    public void PoissonScoreRetainsTiesForLargeTimeOrigins()
    {
        var token = TestContext.Current.CancellationToken;
        // Enumerating the absolute integer cross-products |n sum(xy) - sum(x) sum(y)|
        // gives these tail counts, independent of the origin of x.
        Check(1_700_000_000, [0, 1, 2, 3, 4, 5], [1, 0, 2, 2, 4, 3], 44);
        Check(20_000, [4, 4, 5, 0, 0, 0], [4, 3, 4, 0, 1, 1], 36);

        void Check(double origin, double[] x, int[] y, int expected)
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous("x", x.Select(v => origin + v).ToArray()).Build();
            var spec = new RegressionSpec(design, Response.Poisson(y), Link.Log);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            var test = RegressionPermutationTest.Compare(small, spec, 720, 17, cancellationToken: token);
            Assert.Equal(expected, test.Extreme);
            Assert.Equal(expected / 720.0, test.PValue);
        }
    }

    // The counts are those of |n sum(xy) - sum(x) sum(y)| in whole tenths, over all 720 orders. A double holds 2020.1
    // or 10,000.1 with a rounding error, so orders that tie in tenths do not tie exactly in the test.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(2020, 0)]
    [InlineData(10_000, 0)]
    [InlineData(0, 10_000)]
    [InlineData(2020, 10_000)]
    public void DecimalsFarFromZeroKeepTheirTies(int predictorOrigin, int responseOrigin)
    {
        var token = TestContext.Current.CancellationToken;
        var x = Decimals(predictorOrigin, [1, 2, 3, 4, 5, 6]);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

        Check(Response.Gaussian(Decimals(responseOrigin, [50, 20, 30, 0, 0, 10])), Link.Identity, 56);
        Check(Response.Gaussian(Decimals(responseOrigin, [31, 32, 18, 11, 1, 10])), Link.Identity, 20);
        Check(Response.Bernoulli([1, 0, 0, 0, 0, 0]), Link.Logit, 240);
        Check(Response.Poisson([0, 1, 1, 6, 6, 1]), Link.Log, 240);

        void Check(Response response, Link link, int expected)
        {
            var spec = new RegressionSpec(design, response, link);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            var test = RegressionPermutationTest.Compare(small, spec, 720, 17, cancellationToken: token);
            Assert.True(test.IsExact);
            Assert.Equal(expected, test.Extreme);
        }

        static double[] Decimals(int origin, int[] tenths) =>
            Array.ConvertAll(tenths, value => (double)(origin + (value / 10m)));
    }

    [Fact]
    public void OutliersInThePredictorAndTheCountsDoNotTieDifferentOrders()
    {
        // The score statistic increases with the size of the sum of (x - mean of x) y. The outliers dominate it, so many
        // orders give nearly the same value. In whole numbers, 40 orders reach the observed sum.
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("x", [5000.2, 0.5, 0.7, 0.4, 0.3, 0.5]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([50_003, 4, 5, 5, 4, 7]), Link.Log);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 720, 17, cancellationToken: token);
        Assert.True(test.IsExact);
        Assert.Equal(40, test.Extreme);
    }

    [Fact]
    public void PerfectDecimalLineAndItsReversalTieAtInfinity()
    {
        var token = TestContext.Current.CancellationToken;
        double[] x = [0, 1, 2, 3, 4, 5];
        var y = x.Select(v => 0.3 + 0.7 * v).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var test = Compare();
        Assert.Equal(double.PositiveInfinity, test.Statistic);
        Assert.Equal(2, test.Extreme);
        Assert.Equal(2.0 / 720, test.PValue);

        y[1] += 1e-10;
        Assert.True(double.IsFinite(Compare().Statistic));

        RegressionPermutationTest Compare()
        {
            var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            return RegressionPermutationTest.Compare(small, spec, 720, 17, cancellationToken: token);
        }
    }

    [Fact]
    public void UndefinedResidualPermutationKeepsItsPositionAndBoundsTheTail()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Continuous("x", [1d, 0, 0, 0])
            .Continuous("z", [0d, 1, 1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0, 1, 0, 0]), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("z")), token).GetFitOrThrow();
        // The swap makes y identical to x. Both models then have zero residual variance.
        var test = RegressionPermutationTest.Compare(small, spec, 2, 17, [0, 0, 1, 2],
            PermutationScheme.FreedmanLane, cancellationToken: token);
        Assert.Equal(test.Statistic, test.Statistics[0]);
        Assert.True(double.IsNaN(test.Statistics[1]));
        Assert.Equal(1, test.Failed);
        Assert.Equal(1, test.Extreme);
        Assert.Equal(0.5, test.LowerBound);
        Assert.Equal(1, test.UpperBound);
        Assert.True(double.IsNaN(test.PValue));
        Assert.Contains("FreedmanLane. Tried every order.", test.ToString(), StringComparison.Ordinal);
        Assert.Contains("generally approximate even when it tries every order", test.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Seed", test.ToString(), StringComparison.Ordinal);
        Assert.Contains("Failed repeats: 1. Possible p-values range from 0.5 to 1.", test.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void RestrictedFreedmanLaneMatchesRWithNuisanceAndOffsets()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 4, 5])
            .Continuous("z", [1d, 0, 0, 0, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([3, 1, 4, 2, 7, 8]), Link.Identity,
            Offset.Fixed([1d, 0, 1, 0, 2, -1]));
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("z")), token).GetFitOrThrow();
        int[] blocks = [10, 11, 12, 10, 11, 12];
        Assert.Throws<ArgumentException>("blocks", () =>
            RegressionPermutationTest.Compare(small, spec, 8, 7, blocks, cancellationToken: token));
        var test = RegressionPermutationTest.Compare(small, spec, 8, 7, blocks,
            PermutationScheme.FreedmanLane, cancellationToken: token);
        Assert.True(test.IsExact);
        Assert.Equal(8, test.Permutations);
        Assert.Equal(5.0 / 8, test.PValue);
        ModelReference.Linear("freedmanLane").CheckVector("statistics", [.. test.Statistics], 5e-11);
    }

    [Fact]
    public void SeparatedLogisticAlternativeStillGivesTheExactScoreTail()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("g", [0d, 0, 0, 1, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([0, 0, 0, 1, 1, 1]), Link.Logit);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("g")), token).GetFitOrThrow();
        Assert.IsType<Separated>(GeneralizedLinearModel.Fit(spec, token).Value);
        var test = RegressionPermutationTest.Compare(small, spec, 720, 89, cancellationToken: token);
        Assert.Equal(6, test.Statistic, 11);
        Assert.Equal(72, test.Extreme);
        Assert.Equal(0.1, test.PValue);
        Assert.Throws<ArgumentException>("scheme", () => RegressionPermutationTest.Compare(small, spec, 5, 1,
            scheme: PermutationScheme.FreedmanLane, cancellationToken: token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CountBlocksRequireMatchingTrialsAndExposures(bool binomial)
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("g", [0d, 0, 1, 1]).Build();
        int[] counts = [1, 2, 3, 6];
        var spec = binomial
            ? new RegressionSpec(design, Response.Binomial(counts, [4, 8, 4, 8]), Link.Logit)
            : new RegressionSpec(design, Response.Poisson(counts), Link.Log, Offset.LogExposure([1d, 2, 1, 2]));
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("g")), token).GetFitOrThrow();
        Assert.Throws<ArgumentException>("blocks", () =>
            RegressionPermutationTest.Compare(small, spec, 4, 1, cancellationToken: token));
        var test = RegressionPermutationTest.Compare(small, spec, 4, 1, [1, 2, 1, 2], cancellationToken: token);
        Assert.Equal(ScoreTest.Compare(small, spec).Statistic, test.Statistic);
        Assert.Equal(0.5, test.PValue);
        Assert.Equal(4, test.Permutations);
        Assert.Equal(test.Statistic / 9, test.Statistics[1], 10);
    }

    [Fact]
    public void MonteCarloUsesPlusOneAndReplaysEachStreamInParallel()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 4, 5, 6, 7]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([3, 1, 4, 2, 7, 8, 6, 5]), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), token).GetFitOrThrow();
        var a = RegressionPermutationTest.Compare(small, spec, 199, 8, maxDegreeOfParallelism: 1, cancellationToken: token);
        var b = RegressionPermutationTest.Compare(small, spec, 199, 8, maxDegreeOfParallelism: 3, cancellationToken: token);
        Assert.False(a.IsExact);
        Assert.Contains(FormattableString.Invariant($"{a.Scheme}. Drew orders at random. Seed: {a.Seed}."), a.ToString(), StringComparison.Ordinal);
        Assert.Contains(FormattableString.Invariant($"Estimated p-value: {a.PValue}."), a.ToString(), StringComparison.Ordinal);
        Assert.Contains(FormattableString.Invariant($"Statistic: {a.Statistic}. At least as extreme: {a.Extreme} of {a.Permutations}."),
            a.ToString(), StringComparison.Ordinal);
        Assert.Equal(199, a.Permutations);
        Assert.Equal(0, a.Failed);
        Assert.InRange(a.Extreme, 1, 198);
        Assert.Equal(a.Statistics.Count(s => s >= a.Statistic - 1e-10 * Math.Max(1, a.Statistic)), a.Extreme);
        Assert.Equal((a.Extreme + 1.0) / 200, a.PValue);
        Assert.Equal(a.Statistics.ToArray(), b.Statistics.ToArray());
        Assert.Throws<ArgumentException>(() => RegressionPermutationTest.Compare(small, spec, 10, 1, [0], cancellationToken: token));
        Assert.Throws<ArgumentException>("blocks", () => RegressionPermutationTest.Compare(small, spec, 10, 1,
            [0, 1, 2, 3, 4, 5, 6, 7], cancellationToken: token));
        Assert.Throws<ArgumentException>(() => RegressionPermutationTest.Compare(small, small.Specification, 10, 1,
            cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RegressionPermutationTest.Compare(small, spec, 0, 1, cancellationToken: token));
        Assert.Throws<OperationCanceledException>(() =>
            RegressionPermutationTest.Compare(small, spec, 10, 1, cancellationToken: new CancellationToken(true)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void APermutationThatOverflowsDoesNotChangeTheOthers(int maxDegreeOfParallelism)
    {
        var token = TestContext.Current.CancellationToken;
        // The first response alone gives the coefficient of z, which overflows when a swap puts 1e300 there.
        var design = new DesignMatrixBuilder().Continuous("x", [0d, 0, 1, 1]).Continuous("z", [1e-10, 0, 0, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0, 1e300, 1, 2]), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("z")), token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 4, 17, [0, 0, 1, 1],
            maxDegreeOfParallelism: maxDegreeOfParallelism, cancellationToken: token);
        Assert.True(test.IsExact);
        Assert.Equal([0, double.NaN, 0, double.NaN], test.Statistics.Select(value => Math.Round(value, 12)));
    }

    [Fact]
    public void RelabelingBlocksPreservesSampledAndExactOrdersAcrossWorkers()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 4, 5]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([3, 1, 4, 2, 7, 8]), Link.Identity);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), token).GetFitOrThrow();

        // Reordering groups by label would change which pair uses the first draw or varies first.
        Check([0, 1, 2, 0, 1, 2], [19, -7, 3, 19, -7, 3], 8, exact: true);
        Check([0, 1, 2, 0, 1, 2], [19, -7, 3, 19, -7, 3], 7, exact: false);
        Check([0, 1, 2, 0, 1, 3], [19, -7, 3, 19, -7, 4], 4, exact: true);
        Check([], [8, 8, 8, 8, 8, 8], 8, exact: false);

        void Check(int[] original, int[] relabeled, int budget, bool exact)
        {
            var one = RegressionPermutationTest.Compare(reduced, spec, budget, 17, original,
                maxDegreeOfParallelism: 1, cancellationToken: token);
            var two = RegressionPermutationTest.Compare(reduced, spec, budget, 17, relabeled,
                maxDegreeOfParallelism: 2, cancellationToken: token);
            Assert.Equal(exact, one.IsExact);
            Assert.Equal(exact, two.IsExact);
            Assert.Equal(one.Statistics.ToArray(), two.Statistics.ToArray());
            Assert.Equal(one.Failed, two.Failed);
            Assert.Equal(one.LowerBound, two.LowerBound);
            Assert.Equal(one.UpperBound, two.UpperBound);
        }
    }

    [Fact]
    public void EachPermutationCountsSwapsAcrossBlocksFromTheBeginning()
    {
        var token = TestContext.Current.CancellationToken;
        // 128 pairs followed by one block of 256 rows take 128 + 255 swaps.
        const int rows = 512;
        var blocks = Enumerable.Range(0, rows).Select(i => Math.Min(i / 2, 128)).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("x", Enumerable.Range(0, rows).Select(i => (double)i).ToArray()).Build();
        var spec = new RegressionSpec(design, Response.Poisson(Enumerable.Range(0, rows).Select(i => i % 7).ToArray()), Link.Log);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), token).GetFitOrThrow();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        var swaps = new int[2];
        var evaluations = 0;
        void Observe(int index, PermutationStep step)
        {
            if (step == PermutationStep.Evaluating)
            {
                evaluations++;
            }
            else if (++swaps[index] == 1 && index == 1)
            {
                source.Cancel();
            }
        }

        var error = Assert.Throws<OperationCanceledException>(() =>
            RegressionPermutationTest.CompareCore(small, spec, 2, 1, blocks, PermutationScheme.ExchangeableResponses,
                1, source.Token, observe: Observe));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal([383, 255], swaps);
        Assert.Equal(1, evaluations);
    }

    [Fact]
    public void AllocationForEachScorePermutationDoesNotGrowWithTheDesign()
    {
        // A new index array for each permutation would add 1,120 bytes to the difference.
        Assert.InRange(PerPermutation(300) - PerPermutation(20), -16, 16);
        // Two new score vectors for every permutation would add 64 bytes for four more columns.
        Assert.InRange(PerPermutation(300, extra: 4) - PerPermutation(300), -16, 16);

        static double PerPermutation(int n, int extra = 0)
        {
            var blocks = Enumerable.Range(0, n).Select(i => i % 10).ToArray();
            var builder = new DesignMatrixBuilder().Intercept();
            for (var k = 1; k <= extra; k++)
            {
                builder.Continuous($"z{k}", Array.ConvertAll(blocks, i => Math.Sin(k * i)));
            }

            var design = builder.Continuous("x", Enumerable.Range(0, n).Select(i => (double)i / n).ToArray()).Build();
            var spec = new RegressionSpec(design, Response.Poisson(Enumerable.Range(0, n).Select(i => i % 7).ToArray()), Link.Log);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            var few = AllocationCounter.Allocated(() => Compare(100));
            var many = AllocationCounter.Allocated(() => Compare(300));
            return (many - few) / 200.0;

            RegressionPermutationTest Compare(int permutations) => RegressionPermutationTest.Compare(small, spec,
                permutations, 1, blocks,
                maxDegreeOfParallelism: 1, cancellationToken: TestContext.Current.CancellationToken);
        }
    }
}
