// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

// Every expected p-value is a ratio of two counts, so the tests compare without a tolerance. ScoredPairingsTests covers
// the kinds of undefined score, which all three designs share.
public sealed class ScoredSamplesTests
{
    private const AlternativeHypothesis Greater = AlternativeHypothesis.Greater;
    private const AlternativeHypothesis Less = AlternativeHypothesis.Less;
    private const long Large = 1L << 53;

    // Of the 35 ways to choose three of these seven values, 11 have a sum below the original 11, 4 equal it and
    // 20 exceed it. The four are 1 + 4 + 6, 1 + 3 + 7, 2 + 3 + 6 and 2 + 4 + 5.
    private static readonly long[] s_first = [1, 4, 6];
    private static readonly long[] s_second = [2, 3, 5, 7];

    // The differences are 3, -2, 0 and 1, with a sum of 2. A swap changes the sign of one. The signs of 3, 2 and 1 give
    // 6, 4, 2, 0, 0, -2, -4 and -6, each twice because of the zero: 10 sums are below 2, 2 equal it and 4 exceed it.
    private static readonly long[] s_before = [5, 1, 4, 9];
    private static readonly long[] s_after = [2, 3, 4, 8];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ScoresThatRoundToTheSameDoubleStayDistinctAndEqualScoresTie()
    {
        // Each design has two assignments here: the original one and the exchange of the two values.
        long[] larger = [Large + 1];
        long[] smaller = [Large];
        var rng = new Philox(42);
        Assert.Equal(1.0 / 2, PermutationTest.TwoSampleBy(larger, smaller, FirstAsDouble, First, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.TwoSampleBy(larger, smaller, FirstAsDouble, First, 2, rng, Less).PValue);
        Assert.Equal(1, PermutationTest.TwoSample(larger, smaller, FirstAsDouble, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.TwoSampleBy(larger, larger, FirstAsDouble, First, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.TwoSampleBy(larger, larger, FirstAsDouble, First, 2, rng, Less).PValue);

        Assert.Equal(1.0 / 2, PermutationTest.PairedBy(larger, smaller, FirstAsDouble, First, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.PairedBy(larger, smaller, FirstAsDouble, First, 2, rng, Less).PValue);
        Assert.Equal(1, PermutationTest.Paired(larger, smaller, FirstAsDouble, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.PairedBy(larger, larger, FirstAsDouble, First, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.PairedBy(larger, larger, FirstAsDouble, First, 2, rng, Less).PValue);
        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void BothTailsIncludeTheGroupingsThatTie(int workers)
    {
        var upper = Test(Greater);
        Assert.Equal(24.0 / 35, upper.PValue);
        Assert.Equal(MeanDifference(s_first, s_second), upper.Statistic);
        Assert.True(upper.IsExact);
        Assert.Equal(35, upper.Permutations);
        Assert.Equal(Greater, upper.Alternative);
        Assert.Equal(15.0 / 35, Test(Less).PValue);
        Assert.Equal(30.0 / 35, Test(AlternativeHypothesis.TwoSided).PValue);

        // The opposite order exchanges the tails.
        var reversed = Comparer<BigInteger>.Create((a, b) => b.CompareTo(a));
        Assert.Equal(15.0 / 35, Test(Greater, reversed).PValue);

        PermutationTestResult Test(AlternativeHypothesis alternative, IComparer<BigInteger>? comparer = null) =>
            workers == 0
                ? PermutationTest.TwoSampleBy(s_first, s_second, MeanDifference, Totals, 35, new Philox(42), alternative,
                    comparer)
                : PermutationTest.TwoSampleBy(s_first, s_second, MeanDifference, Totals, 35, 42, workers, alternative,
                    comparer, cancellationToken: Token);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void BothTailsIncludeTheSwapsThatTie(int workers)
    {
        var upper = Test(Greater);
        Assert.Equal(6.0 / 16, upper.PValue);
        Assert.Equal(MeanDifference(s_before, s_after), upper.Statistic);
        Assert.True(upper.IsExact);
        Assert.Equal(16, upper.Permutations);
        Assert.Equal(Greater, upper.Alternative);
        Assert.Equal(12.0 / 16, Test(Less).PValue);
        Assert.Equal(12.0 / 16, Test(AlternativeHypothesis.TwoSided).PValue);

        // The opposite order exchanges the tails.
        var reversed = Comparer<BigInteger>.Create((a, b) => b.CompareTo(a));
        Assert.Equal(12.0 / 16, Test(Greater, reversed).PValue);

        PermutationTestResult Test(AlternativeHypothesis alternative, IComparer<BigInteger>? comparer = null) =>
            workers == 0
                ? PermutationTest.PairedBy(s_before, s_after, MeanDifference, Totals, 16, new Philox(42), alternative,
                    comparer)
                : PermutationTest.PairedBy(s_before, s_after, MeanDifference, Totals, 16, 42, workers, alternative,
                    comparer, cancellationToken: Token);
    }

    [Fact]
    public void DecimalScoresKeepTheTiesOfEqualMeans()
    {
        // The example in the guide. In tenths above 10, the pooled values are 1, 4, 2, 3, 1 and 3, and each sample has a
        // sum of 7. Four of the 20 groups have that sum: 1 + 2 + 4 and 1 + 3 + 3, each with either 1. The other 16 split
        // evenly, because the two groups of an assignment can change places.
        decimal[] x = [10.1m, 10.4m, 10.2m];
        decimal[] y = [10.3m, 10.1m, 10.3m];
        var rng = new Philox(42);
        var grouped = PermutationTest.TwoSampleBy(x, y, Estimate, Score, 20, rng, Greater);
        Assert.Equal(12.0 / 20, grouped.PValue);
        Assert.Equal(0, grouped.Statistic);
        Assert.Equal(12.0 / 20, PermutationTest.TwoSampleBy(x, y, Estimate, Score, 20, rng, Less).PValue);

        // The differences are -2, 3 and -1 tenths. Only the original signs and their opposites give a sum of zero.
        Assert.Equal(5.0 / 8, PermutationTest.PairedBy(x, y, Estimate, Score, 8, rng, Greater).PValue);
        Assert.Equal(5.0 / 8, PermutationTest.PairedBy(x, y, Estimate, Score, 8, rng, Less).PValue);

        static double Estimate(ReadOnlySpan<decimal> a, ReadOnlySpan<decimal> b) =>
            Stats.Mean<decimal, double>(a) - Stats.Mean<decimal, double>(b);

        static decimal Score(ReadOnlySpan<decimal> a, ReadOnlySpan<decimal> b) =>
            a[0] + a[1] + a[2] - b[0] - b[1] - b[2];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void SampledGroupingsFollowTheStreamsAndCountTheObservation(int workers)
    {
        const int budget = 34;
        const ulong seed = 42;
        var progress = new ResamplingProgress();
        var seeded = PermutationTest.TwoSampleBy(s_first, s_second, MeanDifference, Totals, budget, seed, workers,
            Greater, progress: progress, cancellationToken: Token);
        Assert.Equal(Expected(i => PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i)),
            seeded.PValue);
        Assert.False(seeded.IsExact);
        Assert.Equal(budget, seeded.Permutations);
        Assert.Equal(new ResamplingSnapshot(budget, budget, false), progress.Read());

        var rng = new Philox(seed);
        var reference = new Philox(seed);
        var serial = PermutationTest.TwoSampleBy(s_first, s_second, MeanDifference, Totals, budget, rng, Greater);
        Assert.Equal(Expected(_ => reference), serial.PValue);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());

        static double Expected(Func<int, IRandomSource> stream)
        {
            var count = 1;
            for (var i = 0; i < budget; i++)
            {
                long[] pooled = [.. s_first, .. s_second];
                stream(i).Shuffle(pooled.AsSpan());
                count += pooled[0] + pooled[1] + pooled[2] >= 11 ? 1 : 0;
            }

            return count / (budget + 1.0);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void SampledSwapsFollowTheStreamsAndCountTheObservation(int workers)
    {
        const int budget = 15;
        const ulong seed = 42;
        var progress = new ResamplingProgress();
        var seeded = PermutationTest.PairedBy(s_before, s_after, MeanDifference, Totals, budget, seed, workers, Greater,
            progress: progress, cancellationToken: Token);
        Assert.Equal(Expected(i => PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i)),
            seeded.PValue);
        Assert.False(seeded.IsExact);
        Assert.Equal(budget, seeded.Permutations);
        Assert.Equal(new ResamplingSnapshot(budget, budget, false), progress.Read());

        var rng = new Philox(seed);
        var reference = new Philox(seed);
        var serial = PermutationTest.PairedBy(s_before, s_after, MeanDifference, Totals, budget, rng, Greater);
        Assert.Equal(Expected(_ => reference), serial.PValue);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());

        static double Expected(Func<int, IRandomSource> stream)
        {
            var count = 1;
            for (var i = 0; i < budget; i++)
            {
                // One word per pair. A low bit of zero swaps the pair, which changes the sign of its difference.
                var words = stream(i);
                var sum = 0L;
                foreach (var difference in new long[] { 3, -2, 0, 1 })
                {
                    sum += (words.NextUInt32() & 1) == 0 ? -difference : difference;
                }

                count += sum >= 2 ? 1 : 0;
            }

            return count / (budget + 1.0);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnUndefinedScoreGivesNaNWithoutSkippingWork(int workers)
    {
        // In both designs only the original first sample has a sum of 11, and only its opposite, 7 and 8, has 15.
        long[] x = [5, 6];
        long[] y = [7, 8];
        foreach (var bad in new long[] { 11, 15 })
        {
            long? Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => a[0] + a[1] == bad ? null : a[0] + a[1];
            var groupings = new ResamplingProgress();
            var grouped = PermutationTest.TwoSampleBy(x, y, FirstAsDouble, Score, 6, 42, workers, progress: groupings,
                cancellationToken: Token);
            Assert.True(double.IsNaN(grouped.PValue));
            Assert.Equal(5, grouped.Statistic);
            Assert.Equal(new ResamplingSnapshot(6, 6, false), groupings.Read());
            Assert.True(double.IsNaN(
                PermutationTest.TwoSampleBy(x, y, FirstAsDouble, Score, 6, new Philox(42)).PValue));

            var swaps = new ResamplingProgress();
            var paired = PermutationTest.PairedBy(x, y, FirstAsDouble, Score, 4, 42, workers, progress: swaps,
                cancellationToken: Token);
            Assert.True(double.IsNaN(paired.PValue));
            Assert.Equal(5, paired.Statistic);
            Assert.Equal(new ResamplingSnapshot(4, 4, false), swaps.Read());
            Assert.True(double.IsNaN(PermutationTest.PairedBy(x, y, FirstAsDouble, Score, 4, new Philox(42)).PValue));
        }
    }

    [Fact]
    public void ANonfiniteEstimateDoesNotAffectThePValue()
    {
        static double Estimate(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => double.NaN;
        var rng = new Philox(42);
        var grouped = PermutationTest.TwoSampleBy(s_first, s_second, Estimate, Totals, 35, rng, Greater);
        Assert.Equal(double.NaN, grouped.Statistic);
        Assert.Equal(24.0 / 35, grouped.PValue);
        var paired = PermutationTest.PairedBy(s_before, s_after, Estimate, Totals, 16, rng, Greater);
        Assert.Equal(double.NaN, paired.Statistic);
        Assert.Equal(6.0 / 16, paired.PValue);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnOrderThatContradictsItselfStopsTheTest(int workers)
    {
        // This order never says "less".
        var comparer = Comparer<BigInteger>.Create((a, b) => a > b ? 1 : 0);
        Assert.Throws<InvalidOperationException>(() => PermutationTest.TwoSampleBy(s_first, s_second, MeanDifference,
            Totals, 35, 42, workers, Greater, comparer, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => PermutationTest.TwoSampleBy(s_first, s_second, MeanDifference,
            Totals, 35, new Philox(42), Greater, comparer));
        Assert.Throws<InvalidOperationException>(() => PermutationTest.PairedBy(s_before, s_after, MeanDifference,
            Totals, 16, 42, workers, Greater, comparer, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => PermutationTest.PairedBy(s_before, s_after, MeanDifference,
            Totals, 16, new Philox(42), Greater, comparer));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheEstimateRunsOnceAndTheScoreOnceMoreThanThePermutations(int workers)
    {
        var estimates = 0;
        var scores = 0;
        double Estimate(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => Interlocked.Increment(ref estimates);
        long Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b)
        {
            Interlocked.Increment(ref scores);
            return 0;
        }

        PermutationTest.TwoSampleBy(s_first, s_second, Estimate, Score, 20, 42, workers, cancellationToken: Token);
        Assert.Equal((1, 21), (estimates, scores));
        PermutationTest.PairedBy(s_before, s_after, Estimate, Score, 10, 42, workers, cancellationToken: Token);
        Assert.Equal((2, 32), (estimates, scores));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheEarliestScoreThatFailsIsTheOneReported(int workers)
    {
        // A first sample without the value 1 fails and reports its sum.
        static long Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => a.Contains(1)
            ? a[0] + a[1] : throw new FormatException((a[0] + a[1]).ToString(CultureInfo.InvariantCulture));

        // The groups in order are 12, 13, 14, 23, 24 and 34, so the fourth is the first to fail.
        long[] x = [1, 2];
        long[] y = [3, 4];
        var groupings = new ResamplingProgress();
        var grouped = Assert.Throws<FormatException>(() => PermutationTest.TwoSampleBy(x, y, FirstAsDouble, Score, 6, 42,
            workers, progress: groupings, cancellationToken: Token));
        Assert.Equal("5", grouped.Message);
        Assert.Equal(new ResamplingSnapshot(3, 6, false), groupings.Read());
        Assert.Throws<FormatException>(() =>
            PermutationTest.TwoSampleBy(x, y, FirstAsDouble, Score, 6, new Philox(42)));

        // The swaps in order are none, the first pair, the second pair and both, so the second and fourth fail.
        // Their first samples are 3 and 2, and 3 and 4.
        var swaps = new ResamplingProgress();
        var paired = Assert.Throws<FormatException>(() => PermutationTest.PairedBy(x, y, FirstAsDouble, Score, 4, 42,
            workers, progress: swaps, cancellationToken: Token));
        Assert.Equal("5", paired.Message);
        Assert.InRange(swaps.Read().CompletedReplicates, 1, workers == 1 ? 1 : 2);
        Assert.Throws<FormatException>(() => PermutationTest.PairedBy(x, y, FirstAsDouble, Score, 4, new Philox(42)));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    public void CancellationDuringAScoreKeepsTheTokenAndTheCounts(int workers, bool paired)
    {
        const int budget = 100_000;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ResamplingProgress();
        var calls = 0;
        long Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b)
        {
            // The first call scores the original samples, which progress does not count.
            if (Interlocked.Increment(ref calls) == 5)
            {
                source.Cancel();
            }

            return 0;
        }

        long[] x = [.. Enumerable.Range(0, 20)];
        var error = Assert.ThrowsAny<OperationCanceledException>(() => paired
            ? PermutationTest.PairedBy(x, x, FirstAsDouble, Score, budget, 42, workers, progress: progress,
                cancellationToken: source.Token)
            : PermutationTest.TwoSampleBy(x, x, FirstAsDouble, Score, budget, 42, workers, progress: progress,
                cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(new ResamplingSnapshot(calls - 1, budget, false), progress.Read());
        Assert.InRange(calls, 5, workers == 1 ? 5 : budget);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryInputFormUsesTheSamePositions(bool paired)
    {
        long[] x = [2, 7, 4, 8, 1];
        long[] y = [3, 9, 5, 8, 2];
        long[] storage = [2, 3, 7, 9, 4, 5, 8, 8, 1, 2];
        var a = new ReadOnlyTensorSpan<long>(storage, [5], [2]);
        var b = new ReadOnlyTensorSpan<long>(storage.AsSpan(1), [5], [2]);
        var first = Series.Create(x);
        var second = Series.Create(y);

        // The sum of the original first sample is 22 and that of the second is 27. A budget of 19 samples both designs.
        var reversed = Comparer<BigInteger>.Create((p, q) => q.CompareTo(p));
        var tensor = new ResamplingProgress();
        var series = new ResamplingProgress();
        PermutationTestResult serial, serialTensor, serialSeries, seeded, seededTensor, seededSeries;
        if (paired)
        {
            serial = PermutationTest.PairedBy(x, y, MeanDifference, Totals, 19, new Philox(123), Greater, reversed);
            serialTensor = PermutationTest.PairedBy(a, b, MeanDifference, Totals, 19, new Philox(123), Greater, reversed);
            serialSeries = PermutationTest.PairedBy(first, second, MeanDifference, Totals, 19, new Philox(123), Greater,
                reversed);
            seeded = PermutationTest.PairedBy(x, y, MeanDifference, Totals, 19, 123, 1, Greater, reversed,
                cancellationToken: Token);
            seededTensor = PermutationTest.PairedBy(a, b, MeanDifference, Totals, 19, 123, 1, Greater, reversed, tensor,
                Token);
            seededSeries = PermutationTest.PairedBy(first, second, MeanDifference, Totals, 19, 123, 1, Greater, reversed,
                series, Token);
        }
        else
        {
            serial = PermutationTest.TwoSampleBy(x, y, MeanDifference, Totals, 19, new Philox(123), Greater, reversed);
            serialTensor = PermutationTest.TwoSampleBy(a, b, MeanDifference, Totals, 19, new Philox(123), Greater,
                reversed);
            serialSeries = PermutationTest.TwoSampleBy(first, second, MeanDifference, Totals, 19, new Philox(123),
                Greater, reversed);
            seeded = PermutationTest.TwoSampleBy(x, y, MeanDifference, Totals, 19, 123, 1, Greater, reversed,
                cancellationToken: Token);
            seededTensor = PermutationTest.TwoSampleBy(a, b, MeanDifference, Totals, 19, 123, 1, Greater, reversed,
                tensor, Token);
            seededSeries = PermutationTest.TwoSampleBy(first, second, MeanDifference, Totals, 19, 123, 1, Greater,
                reversed, series, Token);
        }

        // The first sample has the smaller total, so most assignments are less extreme in the reversed order.
        Assert.InRange(serial.PValue, 1.0 / 20, 0.5);
        Assert.Equal(-1, serial.Statistic);
        Assert.Equal(serial, serialTensor);
        Assert.Equal(serial, serialSeries);
        Assert.Equal(seeded, seededTensor);
        Assert.Equal(seeded, seededSeries);
        Assert.Equal(new ResamplingSnapshot(19, 19, false), tensor.Read());
        Assert.Equal(tensor.Read(), series.Read());
    }

    [Fact]
    public void InvalidArgumentsLeaveTheGeneratorAndMonitorUntouched()
    {
        long[] x = [1, 2, 3];
        var rng = new Philox(42);
        var progress = new ResamplingProgress();
        var canceled = new CancellationToken(true);
        static long Unused(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => throw new FormatException();

        Assert.Throws<ArgumentNullException>("statistic", () => PermutationTest.TwoSampleBy(x, x, null!, Unused, 5, rng));
        Assert.Throws<ArgumentNullException>("score", () =>
            PermutationTest.TwoSampleBy<long, long>(x, x, FirstAsDouble, null!, 5, rng));
        Assert.Throws<ArgumentNullException>("rng", () =>
            PermutationTest.TwoSampleBy(x, x, FirstAsDouble, Unused, 5, null!));
        Assert.Throws<ArgumentNullException>("y", () =>
            PermutationTest.TwoSampleBy(Series.Create(x), null!, FirstAsDouble, Unused, 5, rng));
        Assert.Throws<EmptySequenceException>(() => PermutationTest.TwoSampleBy(x, [], FirstAsDouble, Unused, 5, rng));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () =>
            PermutationTest.TwoSampleBy(x, x, FirstAsDouble, Unused, 0, rng));
        Assert.Throws<ArgumentOutOfRangeException>(() => PermutationTest.TwoSampleBy(x, x, FirstAsDouble, Unused, 5, 42,
            0, progress: progress, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => PermutationTest.TwoSampleBy(x, x, FirstAsDouble, Unused, 5, 42,
            1, progress: progress, cancellationToken: canceled));

        Assert.Throws<ArgumentNullException>("statistic", () => PermutationTest.PairedBy(x, x, null!, Unused, 5, rng));
        Assert.Throws<ArgumentNullException>("score", () =>
            PermutationTest.PairedBy<long, long>(x, x, FirstAsDouble, null!, 5, rng));
        Assert.Throws<ArgumentNullException>("rng", () => PermutationTest.PairedBy(x, x, FirstAsDouble, Unused, 5, null!));
        Assert.Throws<ArgumentNullException>("y", () =>
            PermutationTest.PairedBy(Series.Create(x), null!, FirstAsDouble, Unused, 5, rng));
        Assert.Throws<NumericsArgumentException>(() => PermutationTest.PairedBy(x, [1], FirstAsDouble, Unused, 5, rng));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () =>
            PermutationTest.PairedBy(x, x, FirstAsDouble, Unused, 0, rng));
        Assert.Throws<ArgumentOutOfRangeException>(() => PermutationTest.PairedBy(x, x, FirstAsDouble, Unused, 5, 42, 0,
            progress: progress, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => PermutationTest.PairedBy(x, x, FirstAsDouble, Unused, 5, 42, 1,
            progress: progress, cancellationToken: canceled));

        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());
        Assert.Equal(default, progress.Read());
    }

    private static long First(ReadOnlySpan<long> x, ReadOnlySpan<long> y) => x[0];

    private static double FirstAsDouble(ReadOnlySpan<long> x, ReadOnlySpan<long> y) => x[0];

    private static double MeanDifference(ReadOnlySpan<long> x, ReadOnlySpan<long> y) =>
        Stats.Mean<long, double>(x) - Stats.Mean<long, double>(y);

    // The difference of the means times both sample sizes, which is a whole number.
    private static BigInteger Totals(ReadOnlySpan<long> x, ReadOnlySpan<long> y) =>
        (Sum(x) * y.Length) - (Sum(y) * x.Length);

    private static BigInteger Sum(ReadOnlySpan<long> values)
    {
        var sum = BigInteger.Zero;
        foreach (var value in values)
        {
            sum += value;
        }

        return sum;
    }
}
