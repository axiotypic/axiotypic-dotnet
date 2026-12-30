// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

// Every expected p-value is a ratio of two counts, so the tests compare without a tolerance.
public sealed class ScoredPairingsTests
{
    private const AlternativeHypothesis Greater = AlternativeHypothesis.Greater;
    private const AlternativeHypothesis Less = AlternativeHypothesis.Less;
    private const long Large = 1L << 53;
    private static readonly long[] s_outlier = [0, 1, 2, 3, 4, 1_000_000];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AnIntegerProductCountsOneOrderOfThePearsonExample()
    {
        // Six different values: only the original order attains the largest sum of products.
        var rng = new Philox(42);
        var upper = PermutationTest.PairingsBy(s_outlier, s_outlier, Correlation, Products, 720, rng, Greater);
        Assert.Equal(1.0 / 720, upper.PValue);
        Assert.Equal(Correlation(s_outlier, s_outlier), upper.Statistic);
        Assert.True(upper.IsExact);
        Assert.Equal(720, upper.Permutations);
        Assert.Equal(Greater, upper.Alternative);
        Assert.Equal(1, PermutationTest.PairingsBy(s_outlier, s_outlier, Correlation, Products, 720, rng, Less).PValue);
        Assert.Equal(2.0 / 720, PermutationTest.PairingsBy(s_outlier, s_outlier, Correlation, Products, 720, rng).PValue);
        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());
        Assert.Equal(upper, PermutationTest.PairingsBy(s_outlier, s_outlier, Correlation, Products, 720, 42, 3, Greater,
            cancellationToken: Token));

        // The callback alone merges the 120 orders that keep the two largest values together.
        Assert.Equal(120.0 / 720, PermutationTest.Pairings(s_outlier, s_outlier, Correlation, 720, rng, Greater).PValue);
    }

    [Fact]
    public void ScoresThatRoundToTheSameDoubleStayDistinctAndEqualScoresTie()
    {
        long[] x = [0, 1];
        long[] different = [Large + 1, Large];
        long[] equal = [Large + 1, Large + 1];
        var rng = new Philox(42);
        Assert.Equal(1.0 / 2, PermutationTest.PairingsBy(x, different, FirstAsDouble, First, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.PairingsBy(x, different, FirstAsDouble, First, 2, rng, Less).PValue);
        Assert.Equal(1, PermutationTest.Pairings(x, different, FirstAsDouble, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.PairingsBy(x, equal, FirstAsDouble, First, 2, rng, Greater).PValue);
        Assert.Equal(1, PermutationTest.PairingsBy(x, equal, FirstAsDouble, First, 2, rng, Less).PValue);
    }

    [Fact]
    public void BothTailsIncludeTheTwelveOrdersThatTie()
    {
        // The guide to permutation ties gives these counts: 354 sums are smaller, 12 equal and 354 larger.
        long[] x = [0, 1, 2, 3, 4, 10];
        long[] y = [4, 1, 0, 3, 5, 2];
        var rng = new Philox(42);
        Assert.Equal(366.0 / 720, PermutationTest.PairingsBy(x, y, Correlation, Products, 720, rng, Greater).PValue);
        Assert.Equal(366.0 / 720, PermutationTest.PairingsBy(x, y, Correlation, Products, 720, rng, Less).PValue);
        Assert.Equal(1, PermutationTest.PairingsBy(x, y, Correlation, Products, 720, rng).PValue);
    }

    [Fact]
    public void AComparerDecidesTheOrderAndTheTies()
    {
        long[] x = [0, 1, 2];
        long[] y = [10, 21, 30];
        var rng = new Philox(42);

        // The first value is 10, 21 or 30, each in two of the six orders.
        Assert.Equal(1, Test(null, Greater));
        Assert.Equal(2.0 / 6, Test(null, Less));
        Assert.Equal(4.0 / 6, Test(null, AlternativeHypothesis.TwoSided));
        var reversed = Comparer<long>.Create((a, b) => b.CompareTo(a));
        Assert.Equal(2.0 / 6, Test(reversed, Greater));
        Assert.Equal(1, Test(reversed, Less));
        Assert.Equal(4.0 / 6, Test(reversed, AlternativeHypothesis.TwoSided));

        // Only the last digit counts, so 10 and 30 tie. The size of what a comparer returns does not matter.
        var digit = Comparer<long>.Create((a, b) => (a % 10).CompareTo(b % 10) * 1_000);
        Assert.Equal(4.0 / 6, Test(digit, Less));
        var extreme = Comparer<long>.Create((a, b) => a < b ? int.MinValue : a > b ? int.MaxValue : 0);
        Assert.Equal(2.0 / 6, Test(extreme, Less));

        double Test(IComparer<long>? comparer, AlternativeHypothesis alternative) =>
            PermutationTest.PairingsBy(x, y, FirstAsDouble, First, 6, rng, alternative, comparer).PValue;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void SampledScoresFollowTheStreamsAndCountTheObservation(int workers)
    {
        const int budget = 719;
        const ulong seed = 42;
        long[] x = [0, 1, 2, 3, 4, 10];
        long[] y = [4, 1, 0, 3, 5, 2];
        var progress = new ResamplingProgress();
        var seeded = PermutationTest.PairingsBy(x, y, Correlation, Products, budget, seed, workers, Greater,
            progress: progress, cancellationToken: Token);
        Assert.Equal(Expected(i => PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i)),
            seeded.PValue);
        Assert.False(seeded.IsExact);
        Assert.Equal(budget, seeded.Permutations);
        Assert.Equal(new ResamplingSnapshot(budget, budget, false), progress.Read());

        var rng = new Philox(seed);
        var reference = new Philox(seed);
        var serial = PermutationTest.PairingsBy(x, y, Correlation, Products, budget, rng, Greater);
        Assert.Equal(Expected(_ => reference), serial.PValue);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());

        double Expected(Func<int, IRandomSource> stream)
        {
            // The original sum of products is 50.
            var count = 1;
            for (var i = 0; i < budget; i++)
            {
                long[] shuffled = [.. y];
                stream(i).Shuffle(shuffled.AsSpan());
                count += x.Zip(shuffled, (a, b) => a * b).Sum() >= 50 ? 1 : 0;
            }

            return count / (budget + 1.0);
        }
    }

    [Fact]
    public void AnUndefinedScoreGivesNaNWithoutSkippingWork()
    {
        Check(double.NaN, 1);
        Check(double.PositiveInfinity, 1);
        Check(double.NegativeInfinity, 1);
        Check(float.NaN, 1);
        Check(Half.PositiveInfinity, Half.One);
        Check(BFloat16.NaN, BFloat16.One);
        Check(NFloat.NegativeInfinity, 1);
        Check<double?>(double.NaN, 1);
        Check(Decimal32.NaN, Decimal32.One);
        Check(Decimal32.PositiveInfinity, Decimal32.One);
        Check(Decimal32.NegativeInfinity, Decimal32.One);
        Check<Decimal32?>(Decimal32.NaN, Decimal32.One);
        Check<Decimal32?>(Decimal32.PositiveInfinity, Decimal32.One);
        Check(Decimal64.NaN, Decimal64.One);
        Check(Decimal64.PositiveInfinity, Decimal64.One);
        Check(Decimal64.NegativeInfinity, Decimal64.One);
        Check<Decimal64?>(Decimal64.NaN, Decimal64.One);
        Check<Decimal64?>(Decimal64.PositiveInfinity, Decimal64.One);
        Check(Decimal128.NaN, Decimal128.One);
        Check(Decimal128.PositiveInfinity, Decimal128.One);
        Check(Decimal128.NegativeInfinity, Decimal128.One);
        Check<Decimal128?>(Decimal128.NaN, Decimal128.One);
        Check<Decimal128?>(Decimal128.PositiveInfinity, Decimal128.One);
        Check<long?>(null, 1);
        Check(null, "1");
        Check<NaFloat<double>>(NaFloat<double>.Na, 1.0);
        Check<NaFloat<double>>(double.PositiveInfinity, 1.0);
        Check<NaFloat<float>>(float.NegativeInfinity, 1f);
        Check<NaFloat<Half>>(Half.PositiveInfinity, Half.One);
        Check<NaFloat<double>?>(NaFloat<double>.Na, new NaFloat<double>(1));
        Check<NaFloat<float>>(NaFloat<float>.Na, 1f);
        Check<NaFloat<Half>>(NaFloat<Half>.Na, Half.One);
        Check(NaInt<int>.Na, new NaInt<int>(1));
        Check<NaInt<int>?>(NaInt<int>.Na, new NaInt<int>(1));
        Check<NaValue<DateTime>>(NaValue<DateTime>.Na, DateTime.UnixEpoch);

        // Complex numbers have no order of their own. These orders put every undefined value level with one.
        Check(Complex.NaN, Complex.One, Level<Complex>());
        Check(Complex.Infinity, Complex.One, Level<Complex>());
        Check<Complex?>(Complex.NaN, Complex.One, Level<Complex?>());
        Check(new Complex<double>(1, double.NaN), new Complex<double>(1, 0), Level<Complex<double>>());
        Check(new Complex<float>(float.PositiveInfinity, 1), new Complex<float>(1, 0), Level<Complex<float>>());
        Check(new Complex<Half>(Half.NaN, Half.One), new Complex<Half>(Half.One, Half.Zero), Level<Complex<Half>>());

        static Comparer<TScore> Level<TScore>() => Comparer<TScore>.Create((_, _) => 0);

        static void Check<TScore>(TScore undefined, TScore defined, IComparer<TScore>? comparer = null)
        {
            long[] x = [0, 1, 2];
            long[] y = [5, 6, 7];
            foreach (var bad in new long[] { 5, 7 })
            {
                // The original order starts with 5, and only shuffled orders start with 7.
                TScore Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => b[0] == bad ? undefined : defined;
                foreach (var workers in new[] { 1, 3 })
                {
                    var progress = new ResamplingProgress();
                    var exact = PermutationTest.PairingsBy(x, y, FirstAsDouble, Score, 6, 42, workers,
                        comparer: comparer, progress: progress, cancellationToken: Token);
                    Assert.True(double.IsNaN(exact.PValue));
                    Assert.Equal(5, exact.Statistic);
                    Assert.Equal(new ResamplingSnapshot(6, 6, false), progress.Read());
                }

                // Five draws can miss an order, so replay them to see whether one starts with the undefined value.
                var rng = new Philox(42);
                var reference = new Philox(42);
                var drawn = bad == 5;
                for (var i = 0; i < 5; i++)
                {
                    long[] shuffled = [.. y];
                    reference.Shuffle(shuffled.AsSpan());
                    drawn |= shuffled[0] == bad;
                }

                var sampled = PermutationTest.PairingsBy(x, y, FirstAsDouble, Score, 5, rng, comparer: comparer);
                Assert.Equal(drawn, double.IsNaN(sampled.PValue));
                Assert.Equal(5, sampled.Permutations);
                Assert.Equal(reference.NextUInt32(), rng.NextUInt32());
            }
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    public void AComparerNeverSeesAnUndefinedScore(long undefined)
    {
        // The original order starts with 5, and only shuffled orders start with 7.
        long[] x = [0, 1, 2];
        long[] y = [5, 6, 7];
        var comparer = Comparer<long?>.Create((a, b) => a is { } first && b is { } second
            ? first.CompareTo(second) : throw new FormatException());
        long? Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => b[0] == undefined ? null : b[0];
        var result = PermutationTest.PairingsBy(x, y, FirstAsDouble, Score, 6, new Philox(42), comparer: comparer);
        Assert.True(double.IsNaN(result.PValue));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ANonfiniteEstimateDoesNotAffectThePValue(double estimate)
    {
        var result = PermutationTest.PairingsBy(s_outlier, s_outlier, (_, _) => estimate, Products, 720, new Philox(42),
            Greater);
        Assert.Equal(estimate, result.Statistic);
        Assert.Equal(1.0 / 720, result.PValue);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnOrderThatContradictsItselfStopsTheTest(int workers)
    {
        // The first never says "less" and the second never says "equal".
        Check((a, b) => a > b ? 1 : 0);
        Check((a, b) => a < b ? -1 : 1);

        void Check(Comparison<long> comparison)
        {
            var comparer = Comparer<long>.Create(comparison);
            long[] y = [2, 1, 3];
            Assert.Throws<InvalidOperationException>(() => PermutationTest.PairingsBy(y, y, FirstAsDouble, First, 6, 42,
                workers, Greater, comparer, cancellationToken: Token));
            Assert.Throws<InvalidOperationException>(() =>
                PermutationTest.PairingsBy(y, y, FirstAsDouble, First, 6, new Philox(42), Greater, comparer));
        }
    }

    [Fact]
    public void AScoreTypeNeedsAnOrder()
    {
        long[] x = [1, 2, 3];
        Assert.Throws<ArgumentException>(() =>
            PermutationTest.PairingsBy(x, x, FirstAsDouble, (_, b) => new Unordered(b[0]), 6, new Philox(42)));
        var byValue = Comparer<Unordered>.Create((a, b) => a.Value.CompareTo(b.Value));
        Assert.Equal(2.0 / 6, PermutationTest.PairingsBy(x, x, FirstAsDouble, (_, b) => new Unordered(b[0]), 6,
            new Philox(42), Less, byValue).PValue);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheEstimateRunsOnceAndTheScoreOnceMoreThanThePermutations(int workers)
    {
        var estimates = 0;
        var scores = 0;
        PermutationTest.PairingsBy(s_outlier, s_outlier, (_, _) => Interlocked.Increment(ref estimates), (_, b) =>
        {
            Interlocked.Increment(ref scores);
            return b[0];
        }, 50, 42, workers, cancellationToken: Token);
        Assert.Equal(1, estimates);
        Assert.Equal(51, scores);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheEarliestScoreThatFailsIsTheOneReported(int workers)
    {
        // The 24 orders of four values are visited in increasing order. The seventh starts with 2, the 13th with 3.
        long[] x = [1, 2, 3, 4];
        var progress = new ResamplingProgress();
        long Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b) =>
            b[0] > 1 ? throw new FormatException(string.Join(',', b.ToArray())) : b[0];
        var error = Assert.Throws<FormatException>(() => PermutationTest.PairingsBy(x, x, FirstAsDouble, Score, 24, 42,
            workers, progress: progress, cancellationToken: Token));
        Assert.Equal("2,1,3,4", error.Message);

        // Only the first six orders return a score.
        Assert.Equal(new ResamplingSnapshot(6, 24, false), progress.Read());
        Assert.Throws<FormatException>(() => PermutationTest.PairingsBy(x, x, FirstAsDouble, Score, 24, new Philox(42)));
        Assert.Throws<FormatException>(() =>
            PermutationTest.PairingsBy(x, x, (_, _) => throw new FormatException(), First, 24, new Philox(42)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void CancellationDuringAScoreKeepsTheTokenAndTheCounts(int workers)
    {
        const int budget = 100_000;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ResamplingProgress();
        var calls = 0;
        long Score(ReadOnlySpan<long> a, ReadOnlySpan<long> b)
        {
            // The first call scores the original pairs, which progress does not count.
            if (Interlocked.Increment(ref calls) == 5)
            {
                source.Cancel();
            }

            return b[0];
        }

        long[] x = [.. Enumerable.Range(0, 20)];
        var error = Assert.ThrowsAny<OperationCanceledException>(() => PermutationTest.PairingsBy(x, x, FirstAsDouble,
            Score, budget, 42, workers, progress: progress, cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(new ResamplingSnapshot(calls - 1, budget, false), progress.Read());
        Assert.InRange(calls, 5, workers == 1 ? 5 : budget);
    }

    [Fact]
    public void EveryInputFormUsesTheSamePositions()
    {
        long[] x = [2, 7, 4, 8, 1];
        long[] y = [3, 9, 5, 8, 2];
        long[] storage = [2, 3, 7, 9, 4, 5, 8, 8, 1, 2];
        var a = new ReadOnlyTensorSpan<long>(storage, [5], [2]);
        var b = new ReadOnlyTensorSpan<long>(storage.AsSpan(1), [5], [2]);
        var first = Series.Create(x);
        var second = Series.Create(y);
        var reversed = Comparer<BigInteger>.Create((p, q) => q.CompareTo(p));
        var serial = PermutationTest.PairingsBy(x, y, Correlation, Products, 19, new Philox(123), Greater, reversed);
        Assert.InRange(serial.PValue, 0.5, 1);
        Assert.Equal(serial,
            PermutationTest.PairingsBy(a, b, Correlation, Products, 19, new Philox(123), Greater, reversed));
        Assert.Equal(serial,
            PermutationTest.PairingsBy(first, second, Correlation, Products, 19, new Philox(123), Greater, reversed));

        var seeded = PermutationTest.PairingsBy(x, y, Correlation, Products, 19, 123, 1, Greater, reversed,
            cancellationToken: Token);
        var tensor = new ResamplingProgress();
        var series = new ResamplingProgress();
        Assert.Equal(seeded, PermutationTest.PairingsBy(a, b, Correlation, Products, 19, 123, 1, Greater, reversed,
            tensor, Token));
        Assert.Equal(seeded, PermutationTest.PairingsBy(first, second, Correlation, Products, 19, 123, 1, Greater,
            reversed, series, Token));
        Assert.Equal(new ResamplingSnapshot(19, 19, false), tensor.Read());
        Assert.Equal(tensor.Read(), series.Read());
    }

    [Fact]
    public void InvalidArgumentsAndCancellationLeaveTheGeneratorAndMonitorUntouched()
    {
        long[] x = [1, 2, 3];
        var rng = new Philox(42);
        var progress = new ResamplingProgress();
        static long Unused(ReadOnlySpan<long> a, ReadOnlySpan<long> b) => throw new FormatException();
        Assert.Throws<ArgumentNullException>("statistic", () => PermutationTest.PairingsBy(x, x, null!, Unused, 5, rng));
        Assert.Throws<ArgumentNullException>("score", () =>
            PermutationTest.PairingsBy<long, long>(x, x, FirstAsDouble, null!, 5, rng));
        Assert.Throws<ArgumentNullException>("rng", () =>
            PermutationTest.PairingsBy(x, x, FirstAsDouble, Unused, 5, null!));
        Assert.Throws<ArgumentNullException>("y", () =>
            PermutationTest.PairingsBy(Series.Create(x), null!, FirstAsDouble, Unused, 5, rng));
        Assert.Throws<EmptySequenceException>(() => PermutationTest.PairingsBy(x, [], FirstAsDouble, Unused, 5, rng));
        Assert.Throws<NumericsArgumentException>(() => PermutationTest.PairingsBy(x, [1], FirstAsDouble, Unused, 5, rng));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PermutationTest.PairingsBy(x, x, FirstAsDouble, Unused, 0, rng));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PermutationTest.PairingsBy(x, x, FirstAsDouble, Unused, 5, rng, (AlternativeHypothesis)99));
        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());

        Assert.Throws<ArgumentOutOfRangeException>(() => PermutationTest.PairingsBy(x, x, FirstAsDouble, Unused, 5, 42, 0,
            progress: progress, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => PermutationTest.PairingsBy(x, x, FirstAsDouble, Unused, 5, 42, 1,
            progress: progress, cancellationToken: new CancellationToken(true)));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() =>
        {
            var tensor = new ReadOnlyTensorSpan<long>(x);
            PermutationTest.PairingsBy(tensor, tensor, FirstAsDouble, Unused, 5, 42, 1, progress: progress,
                cancellationToken: canceled);
        });
        var series = Series.Create(x);
        Assert.Throws<OperationCanceledException>(() => PermutationTest.PairingsBy(series, series, FirstAsDouble, Unused,
            5, 42, 1, progress: progress, cancellationToken: canceled));
        Assert.Equal(default, progress.Read());
    }

    private static long First(ReadOnlySpan<long> x, ReadOnlySpan<long> y) => y[0];

    private static double FirstAsDouble(ReadOnlySpan<long> x, ReadOnlySpan<long> y) => y[0];

    private static double Correlation(ReadOnlySpan<long> x, ReadOnlySpan<long> y) =>
        Stats.PearsonCorrelation<long, long, double>(x, y);

    private static BigInteger Products(ReadOnlySpan<long> x, ReadOnlySpan<long> y)
    {
        var sum = BigInteger.Zero;
        for (var i = 0; i < x.Length; i++)
        {
            sum += (BigInteger)x[i] * y[i];
        }

        return sum;
    }

    private sealed record Unordered(long Value);
}
