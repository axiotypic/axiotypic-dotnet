// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Statistics;

public sealed class StatisticalResamplingTests
{
    private const BootstrapIntervalMethod Bca = BootstrapIntervalMethod.BiasCorrectedAndAccelerated;

    [Fact]
    public void ReplicatesUseTheSameIndicesAsMeanIncludingMissingValuesAndStreamContinuation()
    {
        NaInt<int>[] sample = [1, 9, NaInt<int>.Na, 3, -2];
        var rng = new Philox(18);
        var reference = new Philox(18);
        var means = Bootstrap.Mean(sample, 73, reference);

        Assert.Contains(double.NaN, means);
        Assert.Contains(means, double.IsFinite);
        Assert.Equal(means, Bootstrap.Replicates(sample, SpanPrimitives.Mean<NaInt<int>, double>, 73, rng));

        var interval = Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean<NaInt<int>, double>, 11, rng);
        Assert.True(double.IsNaN(interval.Estimate));
        Assert.True(double.IsNaN(interval.StandardError));
        Assert.True(double.IsNaN(interval.Lower));
        Assert.True(double.IsNaN(interval.Upper));
        _ = Bootstrap.Mean(sample, 11, reference);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());
    }

    [Fact]
    public void SamplesWithNoSpreadHavePointIntervalsExceptForUndefinedAcceleration()
    {
        double[] sample = [double.MaxValue, double.MaxValue];
        var rng = new Pcg64Dxsm(81);
        foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
        {
            var interval = Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 30, rng, method: method);
            Assert.Equal(double.MaxValue, interval.Estimate);
            Assert.Equal(0, interval.StandardError);
            var expected = method == Bca ? double.NaN : double.MaxValue;
            Assert.Equal(expected, interval.Lower);
            Assert.Equal(expected, interval.Upper);
        }

        var jackknife = Jackknife.Estimate(sample, SpanPrimitives.Mean);
        Assert.Equal(0, jackknife.StandardError);
        Assert.Equal(0, jackknife.Bias);
        Assert.Equal(double.MaxValue, jackknife.BiasCorrectedEstimate);
    }

    [Fact]
    public void SingletonBootstrapAndZeroIterationsDoNotAdvanceTheStream()
    {
        var rng = new Philox(7);
        double[] sample = [3];
        Assert.Empty(Bootstrap.Replicates<double>([4, 5, 6], _ => throw new InvalidOperationException(), 0, rng));
        Assert.Equal<double>([3, 3], Bootstrap.Replicates(sample, SpanPrimitives.Mean, 2, rng));

        var interval = Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 2, rng);
        Assert.Equal(3, interval.Lower);
        Assert.Equal(3, interval.Upper);
        Assert.Equal(new Philox(7).NextUInt32(), rng.NextUInt32());
    }

    [Fact]
    public void NonfiniteResamplesInvalidateIntervalsButUndefinedBcaKeepsTheStandardError()
    {
        double[] sample = [1, 3];
        var rng = new ZeroWords();
        var result = Bootstrap.ConfidenceInterval(sample,
            values => values[0] == values[1] ? double.NaN : 1.0, 5, rng);
        Assert.Equal(1, result.Estimate);
        Assert.True(double.IsNaN(result.StandardError));
        Assert.True(double.IsNaN(result.Lower));
        Assert.True(double.IsNaN(result.Upper));
        Assert.Equal(10, rng.Draws);

        // Every bootstrap mean lies below the observed mean, giving an infinite bias correction.
        var bca = Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 5, rng, method: Bca);
        Assert.Equal(0, bca.StandardError);
        Assert.True(double.IsNaN(bca.Lower));
        Assert.True(double.IsNaN(bca.Upper));
        Assert.Equal(20, rng.Draws);
    }

    [Fact]
    public void JackknifeMaintainsOrderAndDoesNotMutateTheSample()
    {
        int[] sample = [1, 2, 3, 4];
        var values = Jackknife.Replicates(sample, x => (100 * x[0]) + (10 * x[1]) + x[2]);
        Assert.Equal<double>([234, 134, 124, 123], values);
        Assert.Equal<int>([1, 2, 3, 4], sample);
    }

    [Theory]
    [InlineData(1e-280)]
    [InlineData(1e280)]
    [InlineData(double.MaxValue)]
    public void JackknifeScalesBeforeSquaring(double magnitude)
    {
        double[] sample = [-magnitude, magnitude];
        var result = Jackknife.Estimate(sample, SpanPrimitives.Mean);
        Assert.Equal(0, result.Estimate);
        Assert.Equal(0, result.Bias);
        Assert.Equal(magnitude, result.StandardError);
    }

    [Fact]
    public void ResamplingPairsAsOneObservationPreservesThePairing()
    {
        (int Before, int After)[] pairs = [(1, 4), (7, 5), (12, 13), (8, 15), (4, 8)];
        double[] differences = [3, -2, 1, 7, 4];
        static double Change(ReadOnlySpan<(int Before, int After)> sample)
        {
            var total = 0.0;
            foreach (var (before, after) in sample)
            {
                total += after - before;
            }

            return total / sample.Length;
        }

        var expected = Bootstrap.ConfidenceInterval(differences, SpanPrimitives.Mean, 199, new Philox(7), method: Bca);
        Assert.Equal(expected, Bootstrap.ConfidenceInterval(pairs, Change, 199, new Philox(7), method: Bca));
    }

    [Fact]
    public void NonfiniteJackknifeInvalidatesOnlyTheBcaLimits()
    {
        double[] sample = [2, 5, 7];
        static double Statistic(ReadOnlySpan<double> x) => x.Length == 2 ? double.NaN : SpanPrimitives.Mean(x);
        var expected = Bootstrap.ConfidenceInterval(sample, Statistic, 127, new Pcg64Dxsm(8));
        foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
        {
            var result = Bootstrap.ConfidenceInterval(sample, Statistic, 127, new Pcg64Dxsm(8),
                method: Bca, alternative: alternative);
            Assert.Equal(expected.StandardError, result.StandardError);
            Assert.Equal(expected.Estimate, result.Estimate);
            Assert.True(double.IsNaN(result.Lower));
            Assert.True(double.IsNaN(result.Upper));
        }
    }

    [Fact]
    public void BootstrapQuantilesKeepSmallResidualsAtAZeroCrossing()
    {
        double[] sample = [-3, Math.BitIncrement(1)];
        var interval = Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 2, new TwoSamples(), level: 0.5);
        // At the 75th percentile the -3/4 cancels the leading 3/4 exactly.
        Assert.Equal(3 * Math.ScaleB(1, -54), interval.Upper);
    }

    [Fact]
    public void BasicLimitsReflectBeforeRoundingTheQuantile()
    {
        double[] sample = [1, Math.BitIncrement(1)];
        var result = Bootstrap.ConfidenceInterval(sample, s => s[0] == s[1] ? s[0] : 0.5,
            2, new TwoSamples(), level: 0.5, method: BootstrapIntervalMethod.Basic);
        Assert.Equal(-3 * Math.ScaleB(1, -54), result.Lower);
        Assert.Equal(-Math.ScaleB(1, -54), result.Upper);
    }

    [Fact]
    public void OpposingExtremeReplicatesCanGiveFiniteLimits()
    {
        double[] sample = [double.MinValue, double.MaxValue];
        var result = Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 2, new TwoSamples(), level: 0.5);
        Assert.Equal(double.MinValue / 2, result.Lower);
        Assert.Equal(double.MaxValue / 2, result.Upper);
        Assert.Equal(double.PositiveInfinity, result.StandardError);
    }

    [Fact]
    public void TwoSidedLimitsPreserveBothTailsAtTheLargestConfidenceLevel()
    {
        var level = Math.BitDecrement(1);
        var tail = (1 - level) / 2;
        var positive = Bootstrap.ConfidenceInterval<double>([0, 1], SpanPrimitives.Mean, 2, new TwoSamples(), level);
        var negative = Bootstrap.ConfidenceInterval<double>([-1, 0], SpanPrimitives.Mean, 2, new TwoSamples(), level);
        Assert.Equal(tail, positive.Lower);
        Assert.Equal(-tail, negative.Upper);
    }

    [Fact]
    public void JackknifeBiasSurvivesCancellationAtMoreThanOneScale()
    {
        double[] omissions = [1e200, 1e100, 1, -1e100, -1e200];
        int[] positions = [0, 1, 2, 3, 4];
        var result = Jackknife.Estimate(positions, indices =>
        {
            for (var i = 0; i < positions.Length; i++)
            {
                if (!indices.Contains(i))
                {
                    return omissions[i];
                }
            }

            return 0;
        });
        Assert.Equal(0.8, result.Bias);
        Assert.Equal(-0.8, result.BiasCorrectedEstimate);
    }

    [Fact]
    public void JackknifeAppliesTheSampleSizeFactorBeforeRoundingSubnormalBias()
    {
        double[] sample = [0, double.Epsilon, 0];
        // Omission values are epsilon, zero and zero. Both estimates round to epsilon.
        var result = Jackknife.Estimate(sample, s => s[0]);
        Assert.Equal(double.Epsilon, result.Bias);
        Assert.Equal(-double.Epsilon, result.BiasCorrectedEstimate);
        Assert.Equal(double.Epsilon, result.StandardError);
    }

    [Fact]
    public void JackknifeRoundsSubnormalHalfwayBiasToEven()
    {
        double[] sample = [0, 3 * double.Epsilon, 0, 0, 0, 0];
        // The bias is 3 * epsilon * 5 / 6. Rounding 5/6 first changes the tie.
        var result = Jackknife.Estimate(sample, s => s[0]);
        Assert.Equal(2 * double.Epsilon, result.Bias);
    }

    [Fact]
    public void JackknifeBiasCanBeFiniteWhenTheSumOverflows()
    {
        double[] sample = [double.MaxValue, double.MaxValue];
        var result = Jackknife.Estimate(sample, s => s.Length == 1 ? s[0] : 0);
        Assert.Equal(double.MaxValue, result.Bias);
        Assert.Equal(-double.MaxValue, result.BiasCorrectedEstimate);
        Assert.Equal(0, result.StandardError);
    }

    [Fact]
    public void JackknifeRetainsBiasUnderALargeCommonOffset()
    {
        var origin = Math.ScaleB(1, 52);
        double[] sample = [origin, origin + 1, origin];
        var result = Jackknife.Estimate(sample, s => s[0]);
        Assert.Equal(2.0 / 3, result.Bias, 1e-15);
        Assert.Equal(2.0 / 3, result.StandardError, 1e-15);
    }

    [Fact]
    public void JackknifeDoesNotDiscardInvalidReplicates()
    {
        double[] sample = [1, 2];
        var result = Jackknife.Estimate(sample, values => values.Length == 1 ? double.PositiveInfinity : 7);
        Assert.Equal(7, result.Estimate);
        Assert.True(double.IsNaN(result.StandardError));
        Assert.True(double.IsNaN(result.Bias));
        Assert.True(double.IsNaN(result.BiasCorrectedEstimate));
    }

    [Fact]
    public void ExactTestsCountPositionsWithEqualValuesAndConsumeNoRandomWords()
    {
        double[] x = [0, 0];
        double[] y = [1, 1];
        var rng = new ZeroWords();
        var independent = PermutationTest.TwoSample(x, y, Difference, int.MaxValue, rng);
        Assert.True(independent.IsExact);
        Assert.Equal(6, independent.Permutations);
        Assert.Equal(1.0 / 3, independent.PValue);

        var paired = PermutationTest.Paired(x, y, Difference, 4, rng, AlternativeHypothesis.Less);
        Assert.True(paired.IsExact);
        Assert.Equal(4, paired.Permutations);
        Assert.Equal(0.25, paired.PValue);
        Assert.Equal(0, rng.Draws);
    }

    [Fact]
    public void PairingsPermuteOnlyTheSecondSampleAndCountTiedPositions()
    {
        int[] x = [1, 2, 3, 4];
        string[] labels = ["a", "a", "b", "b"];
        var rng = new ZeroWords();
        var observed = new HashSet<int>();
        var result = PermutationTest.Pairings(x, x, (a, b) =>
        {
            Assert.True(a.SequenceEqual(x));
            var code = (1000 * b[0]) + (100 * b[1]) + (10 * b[2]) + b[3];
            observed.Add(code);
            return code;
        }, 24, rng, AlternativeHypothesis.Less);
        Assert.True(result.IsExact);
        Assert.Equal(24, observed.Count);
        Assert.Equal(1.0 / 24, result.PValue);
        var tied = PermutationTest.Pairings(labels, labels, (a, b) => a.SequenceEqual(b) ? 1 : 0,
            int.MaxValue, rng, AlternativeHypothesis.Greater);
        Assert.Equal(24, tied.Permutations);
        Assert.Equal(1.0 / 6, tied.PValue);
        Assert.Equal(0, rng.Draws);
        Assert.Equal<int>([1, 2, 3, 4], x);
        Assert.Equal<string>(["a", "a", "b", "b"], labels);
    }

    [Fact]
    public void SingletonAssignmentsAndExactThresholdsConsumeNoDraws()
    {
        var rng = new ZeroWords();
        double[] x = [1];
        double[] y = [2];
        var pairings = PermutationTest.Pairings(x, y, Difference, 1, rng);
        Assert.True(pairings.IsExact);
        Assert.Equal(1, pairings.Permutations);
        Assert.Equal(1, pairings.PValue);
        Assert.Equal(0.5, PermutationTest.Paired(x, y, Difference, 2, rng, AlternativeHypothesis.Less).PValue);
        Assert.Equal(0.5, PermutationTest.TwoSample(x, y, Difference, 2, rng, AlternativeHypothesis.Less).PValue);
        Assert.Equal(0, rng.Draws);
    }

    [Fact]
    public void NearTiesInReorderedSumsCountInBothTails()
    {
        double[] sample = [0, 1, 2];
        static double Statistic(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
            y[0] == x[0] ? -1.0 : y[0] == 1 ? Math.BitIncrement(-1) : -1 + 1e-12;
        var result = PermutationTest.Pairings(sample, sample, Statistic, 6, new ZeroWords(), AlternativeHypothesis.Less);
        Assert.Equal(2.0 / 3, result.PValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(10_000)]
    public void DecimalsKeepTheTiesOfASmallDifferenceOfLargeMeans(int origin)
    {
        // Of the 924 assignments, 659 have a difference of at least the observed one, which is -1/30.
        int[] x = [2, 5, 7, 4, 3, 5];
        int[] y = [3, 4, 5, 5, 4, 7];
        var decimals = PermutationTest.TwoSample(Tenths(x, origin), Tenths(y, origin), Difference, 924, new ZeroWords(),
            AlternativeHypothesis.Greater);
        Assert.True(decimals.IsExact);
        Assert.Equal(659.0 / 924, decimals.PValue);

        // Each worker sees only some of the statistics.
        foreach (var workers in new[] { 1, 3 })
        {
            var shared = PermutationTest.TwoSample(Tenths(x, origin), Tenths(y, origin), Difference, 924, seed: 1, workers,
                AlternativeHypothesis.Greater, TestContext.Current.CancellationToken);
            Assert.Equal(659.0 / 924, shared.PValue);
        }

        // Random assignments depend only on the stream, so both samples see the same ones.
        Assert.Equal(
            PermutationTest.TwoSample(x, y, IntegerDifference, 500, new Philox(4)).PValue,
            PermutationTest.TwoSample(Tenths(x, origin), Tenths(y, origin), Difference, 500, new Philox(4)).PValue);
        Assert.Equal(
            PermutationTest.Paired(x, y, IntegerDifference, 64, new ZeroWords()).PValue,
            PermutationTest.Paired(Tenths(x, origin), Tenths(y, origin), Difference, 64, new ZeroWords()).PValue);

        static double IntegerDifference(ReadOnlySpan<int> a, ReadOnlySpan<int> b) => a.ToArray().Sum() - b.ToArray().Sum();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(100_000)]
    public void ALargeStatisticKeepsDifferentValuesApart(int origin)
    {
        // Near 1000, the sums differ by as little as 2e-9 of their size.
        int[] x = [2, 5, 7, 4, 3, 5];
        int[] y = [3, 4, 5, 5, 4, 7];
        var expected = PermutationTest.Pairings(x, y, SumOfProducts, 720, new ZeroWords(), AlternativeHypothesis.Greater);
        var actual = PermutationTest.Pairings(Tenths(x, origin), Tenths(y, origin), SumOfProducts, 720, new ZeroWords(),
            AlternativeHypothesis.Greater);
        Assert.InRange(expected.PValue, 0.01, 0.99);
        Assert.Equal(expected.PValue, actual.PValue);
    }

    [Fact]
    public void AnOutlierInBothSamplesKeepsDifferentCorrelationsApart()
    {
        // Most orders that keep the outliers together differ by less than 1e-8. Of all 720, 40 have a sum of products of
        // at least the observed one, counted in whole numbers.
        var result = PermutationTest.Pairings(Tenths([50_002, 5, 7, 4, 3, 5], 0), Tenths([50_003, 4, 5, 5, 4, 7], 0),
            SpanPrimitives.PearsonCorrelation, 720, new ZeroWords(), AlternativeHypothesis.Greater);
        Assert.Equal(40.0 / 720, result.PValue);
    }

    [Fact]
    public void DifferentWholeNumbersDoNotTie()
    {
        // The outliers make every sum near 4e10 or near zero, so sums that differ by one are close in relative terms.
        int[] x = [200_000, 0, 1, 2, 0, 1];
        int[] y = [200_000, 1, 0, 2, 1, 0];
        var result = PermutationTest.Pairings(x, y, SumOfProducts, 720, new ZeroWords(), AlternativeHypothesis.Greater);
        Assert.Equal(48.0 / 720, result.PValue);
    }

    [Fact]
    public void AnEnormousPermutedStatisticDoesNotHideTheOthers()
    {
        // A t statistic can be this large if one assignment has almost no variation within the groups.
        double[] sample = [0, 1, 2];
        var next = 0;
        double[] statistics = [1, 1, 2, 3, 4, 5, 1e16];
        var result = PermutationTest.Pairings(sample, sample, (_, _) => statistics[next++], 6, new ZeroWords(),
            AlternativeHypothesis.Less);
        Assert.Equal(1.0 / 6, result.PValue);
    }

    private static double[] Tenths(int[] values, int origin) =>
        Array.ConvertAll(values, value => (double)(origin + (value / 10m)));

    private static double SumOfProducts<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : INumber<T>
    {
        // Every integer sum in these tests is below 2^53, so the double holds it exactly.
        var sum = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            sum += double.CreateChecked(x[i]) * double.CreateChecked(y[i]);
        }

        return sum;
    }

    [Fact]
    public void BadPermutationStatisticsDoNotChangeStreamConsumption()
    {
        double[] x = [1, 2, 3, 4];
        double[] y = [3, 5, 7, 9];
        var rng = new Philox(35);
        var reference = new Philox(35);
        var invalid = PermutationTest.TwoSample(x, y, (_, _) => double.PositiveInfinity, 19, rng);
        Assert.True(double.IsNaN(invalid.PValue));
        _ = PermutationTest.TwoSample(x, y, Difference, 19, reference);
        var missing = PermutationTest.Pairings(x, y, (_, _) => double.NaN, 19, rng);
        Assert.True(double.IsNaN(missing.PValue));
        _ = PermutationTest.Pairings(x, y, Difference, 19, reference);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());
    }

    [Fact]
    public void RandomizedTestIncludesTheObservationAndPropagatesNonfiniteStatistics()
    {
        double[] x = [1, 2];
        double[] y = [3, 4];
        // Every low bit is zero, so each pair swaps on every draw.
        var rng = new ZeroWords();
        var result = PermutationTest.Paired(x, y, Difference, 3, rng, AlternativeHypothesis.Less);
        Assert.False(result.IsExact);
        Assert.Equal(0.25, result.PValue);
        Assert.Equal(6, rng.Draws);

        var invalid = PermutationTest.Paired(x, y, (a, b) => a[0] > b[0] ? double.NaN : 0.0, 3, rng);
        Assert.Equal(0, invalid.Statistic);
        Assert.True(double.IsNaN(invalid.PValue));
        Assert.Equal(12, rng.Draws);
        Assert.Equal<double>([1, 2], x);
        Assert.Equal<double>([3, 4], y);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(512)]
    public void LargePermutationSpacesUseOnlyTheRequestedBudget(int length)
    {
        var sample = new double[length];
        var rng = new Philox(37);
        var paired = PermutationTest.Paired(sample, sample, Difference, 13, rng);
        var independent = PermutationTest.TwoSample(sample, sample, Difference, 13, rng);
        var pairings = PermutationTest.Pairings(sample, sample, Difference, 13, rng);
        Assert.False(pairings.IsExact);
        Assert.Equal(13, pairings.Permutations);
        Assert.Equal(1, pairings.PValue);
        Assert.False(paired.IsExact);
        Assert.False(independent.IsExact);
        Assert.Equal(13, paired.Permutations);
        Assert.Equal(13, independent.Permutations);
        Assert.Equal(1, paired.PValue);
        Assert.Equal(1, independent.PValue);
    }

    [Fact]
    public void SpanSeriesAndStridedTensorUseTheSameLogicalSamplesAndStream()
    {
        double[] x = [2, 7, 4, 8, 1];
        double[] y = [3, 9, 5, 8, 2];
        double[] storage = [2, 3, 7, 9, 4, 5, 8, 8, 1, 2];
        var a = new ReadOnlyTensorSpan<double>(storage, [5], [2]);
        var b = new ReadOnlyTensorSpan<double>(storage.AsSpan(1), [5], [2]);
        var first = Series.Create(x);
        var second = Series.Create(y);
        var span = new Philox(419);
        var series = new Philox(419);
        var tensor = new Philox(419);

        var means = Bootstrap.Replicates(x, SpanPrimitives.Mean, 13, span);
        Assert.Equal(means, Bootstrap.Replicates(first, SpanPrimitives.Mean, 13, series));
        Assert.Equal(means, Bootstrap.Replicates(a, SpanPrimitives.Mean, 13, tensor));
        var interval = Bootstrap.ConfidenceInterval(x, SpanPrimitives.Mean, 99, span, 0.9, Bca);
        Assert.Equal(interval, Bootstrap.ConfidenceInterval(first, SpanPrimitives.Mean, 99, series, 0.9, Bca));
        Assert.Equal(interval, Bootstrap.ConfidenceInterval(a, SpanPrimitives.Mean, 99, tensor, 0.9, Bca));
        const AlternativeHypothesis less = AlternativeHypothesis.Less;
        var bound = Bootstrap.ConfidenceInterval(x, SpanPrimitives.Mean, 99, span, 0.9, Bca, less);
        Assert.Equal(bound, Bootstrap.ConfidenceInterval(first, SpanPrimitives.Mean, 99, series, 0.9, Bca, less));
        Assert.Equal(bound, Bootstrap.ConfidenceInterval(a, SpanPrimitives.Mean, 99, tensor, 0.9, Bca, less));

        var jackknife = Jackknife.Estimate(x, SpanPrimitives.Mean);
        Assert.Equal(jackknife, Jackknife.Estimate(first, SpanPrimitives.Mean));
        Assert.Equal(jackknife, Jackknife.Estimate(a, SpanPrimitives.Mean));
        var omitted = Jackknife.Replicates(x, SpanPrimitives.Mean);
        Assert.Equal(omitted, Jackknife.Replicates(first, SpanPrimitives.Mean));
        Assert.Equal(omitted, Jackknife.Replicates(a, SpanPrimitives.Mean));

        var independent = PermutationTest.TwoSample(x, y, Difference, 13, span);
        Assert.Equal(independent, PermutationTest.TwoSample(first, second, Difference, 13, series));
        Assert.Equal(independent, PermutationTest.TwoSample(a, b, Difference, 13, tensor));
        var paired = PermutationTest.Paired(x, y, Difference, 13, span);
        Assert.Equal(paired, PermutationTest.Paired(first, second, Difference, 13, series));
        Assert.Equal(paired, PermutationTest.Paired(a, b, Difference, 13, tensor));
        var pairings = PermutationTest.Pairings(x, y, SpanPrimitives.PearsonCorrelation, 13, span, less);
        Assert.Equal(pairings, PermutationTest.Pairings(first, second, SpanPrimitives.PearsonCorrelation, 13, series, less));
        Assert.Equal(pairings, PermutationTest.Pairings(a, b, SpanPrimitives.PearsonCorrelation, 13, tensor, less));
        var next = span.NextUInt32();
        Assert.Equal(next, series.NextUInt32());
        Assert.Equal(next, tensor.NextUInt32());
        Assert.Equal<double>([2, 3, 7, 9, 4, 5, 8, 8, 1, 2], storage);
    }

    [Fact]
    public void InvalidArgumentsAreRejectedBeforeSampling()
    {
        double[] sample = [1, 2];
        var rng = new ZeroWords();
        _ = Assert.Throws<EmptySequenceException>(() => Bootstrap.Replicates<double>([], SpanPrimitives.Mean, 3, rng));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bootstrap.Replicates(sample, SpanPrimitives.Mean, -1, rng));
        _ = Assert.Throws<ArgumentNullException>(() => Bootstrap.Replicates(sample, null!, 2, rng));
        _ = Assert.Throws<ArgumentNullException>(() =>
            Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 3, null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 1, rng));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 3, rng, method: (BootstrapIntervalMethod)42));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 3, rng, alternative: (AlternativeHypothesis)42));
        foreach (var level in new[] { 0.0, 1.0, double.NaN, double.PositiveInfinity, -1.0 })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
                Bootstrap.ConfidenceInterval(sample, SpanPrimitives.Mean, 3, rng, level));
        }

        _ = Assert.Throws<NumericsArgumentException>(() =>
            Bootstrap.ConfidenceInterval<double>([1], SpanPrimitives.Mean, 3, rng, method: Bca));
        _ = Assert.Throws<NumericsArgumentException>(() => Jackknife.Replicates<double>([], SpanPrimitives.Mean));
        _ = Assert.Throws<NumericsArgumentException>(() => Jackknife.Estimate<double>([1], SpanPrimitives.Mean));
        _ = Assert.Throws<ArgumentNullException>(() => Jackknife.Estimate(sample, null!));
        _ = Assert.Throws<EmptySequenceException>(() => PermutationTest.TwoSample(sample, [], Difference, 3, rng));
        _ = Assert.Throws<NumericsArgumentException>(() => PermutationTest.Paired(sample, [1], Difference, 3, rng));
        _ = Assert.Throws<NumericsArgumentException>(() => PermutationTest.Pairings(sample, [1], Difference, 3, rng));
        _ = Assert.Throws<EmptySequenceException>(() => PermutationTest.Pairings(sample, [], Difference, 3, rng));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => PermutationTest.Pairings(sample, sample, Difference, 0, rng));
        _ = Assert.Throws<ArgumentNullException>(() => PermutationTest.Pairings(sample, sample, null!, 3, rng));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            PermutationTest.TwoSample(sample, sample, Difference, 0, rng));
        _ = Assert.Throws<ArgumentNullException>(() => PermutationTest.Paired(sample, sample, null!, 3, rng));
        _ = Assert.Throws<ArgumentNullException>(() => PermutationTest.TwoSample(sample, sample, Difference, 3, null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            PermutationTest.Paired(sample, sample, Difference, 3, rng, (AlternativeHypothesis)42));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Jackknife.Estimate(new ReadOnlyTensorSpan<double>(sample, [1, 2]), SpanPrimitives.Mean));
        Assert.Equal(0, rng.Draws);
    }

    private static double Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        SpanPrimitives.Mean(x) - SpanPrimitives.Mean(y);

    // For a sample of size two, draw each endpoint twice in succession.
    private sealed class TwoSamples : IRandomSource
    {
        private int _calls;

        public uint NextUInt32() => _calls++ < 2 ? 0u : uint.MaxValue;

        public ulong NextUInt64() => throw new InvalidOperationException();
    }

    private sealed class ZeroWords : IRandomSource
    {
        public int Draws { get; private set; }

        public uint NextUInt32()
        {
            Draws++;
            return 0;
        }

        public ulong NextUInt64() => throw new InvalidOperationException();
    }
}
