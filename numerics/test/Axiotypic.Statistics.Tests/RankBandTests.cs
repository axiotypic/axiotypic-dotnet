// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class RankBandTests
{
    // Set before the band was first run. The band and the check each simulate 10,000 sets, and each has a standard error of
    // 0.0022, so this is more than three standard errors of their difference.
    private const double Tolerance = 0.01;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(1_000)]
    public void TheBandHoldsEveryCurveOfFourGoodSamplesAtItsLevel(int sampleSize)
    {
        const int Sets = 10_000;
        var band = RankBand.Create(4, sampleSize, new Philox(683), cancellationToken: Token);
        var held = 0;
        Parallel.For(0, Sets, i =>
        {
            var rng = new Philox(684, (uint)i);
            if (band.Compare(Draw(4 * sampleSize, rng), rng).AreInside)
            {
                Interlocked.Increment(ref held);
            }
        });

        Assert.Equal(0.95, (double)held / Sets, Tolerance);
    }

    [Theory]
    [InlineData(2, 50, 0.95, null)]
    [InlineData(2, 100, 0.8, 40)]
    [InlineData(3, 20, 0.9, null)]
    [InlineData(4, 10, 0.95, 8)]
    [InlineData(4, 12, 0.5, 48)]
    public void TheBandIsTheNarrowestWithItsExactProbability(int sampleCount, int sampleSize, double level, int? pointCount)
    {
        var band = RankBand.Create(sampleCount, sampleSize, new Philox(5), level, pointCount, 20_000, Token);
        var total = sampleCount * sampleSize;
        var ranks = band.Points.ToArray().Select(p => (int)Math.Round(p * total)).ToArray();
        var tails = ranks.Select(rank => GetSmallerTails(sampleSize, total, rank)).ToArray();
        var lowest = band.Lower.ToArray().Select(p => (int)Math.Round(p * sampleSize)).ToArray();
        var highest = band.Upper.ToArray().Select(p => (int)Math.Round(p * sampleSize)).ToArray();

        // The band cuts every point at one tail probability. So each count outside has a smaller tail than each one inside.
        var smallestInside = 1.0;
        var largestOutside = 0.0;
        for (var i = 0; i < ranks.Length; i++)
        {
            for (var count = 0; count <= sampleSize; count++)
            {
                if (count >= lowest[i] && count <= highest[i])
                {
                    smallestInside = Math.Min(smallestInside, tails[i][count]);
                }
                else
                {
                    largestOutside = Math.Max(largestOutside, tails[i][count]);
                }
            }
        }

        Assert.True(largestOutside < smallestInside, $"{largestOutside} is outside and {smallestInside} is inside.");

        // Taking away the counts with the smallest tail inside gives the next narrower band. The level lies between the
        // exact probabilities of the two, within the error of the simulation.
        var error = 4.0 * Math.Sqrt(level * (1.0 - level) / 20_000);
        var held = GetProbability(sampleCount, sampleSize, ranks, tails, smallestInside * (1.0 - 1e-9));
        var narrower = GetProbability(sampleCount, sampleSize, ranks, tails, smallestInside * (1.0 + 1e-9));
        Assert.True(held >= level - error, $"The band holds {held}.");
        Assert.True(narrower <= level + error, $"The next narrower band holds {narrower}.");
        Assert.True(narrower < held);
    }

    [Fact]
    public void TheBandHoldsItsOnlySimulatedSetEvenWhenTheSamplesAreCompletelySeparated()
    {
        // With the owners still in order, the two counts at the halfway point are 0 and 100.
        // Each has probability 1 / choose(200, 100), below the cutoff for tabulating the tails.
        var draws = Enumerable.Range(1, 199).Reverse().Select(i => (uint)i);
        var band = RankBand.Create(2, 100, new ShuffleDraws([.. draws]), pointCount: 2, iterations: 1, cancellationToken: Token);

        Assert.Equal([0.0, 1.0], band.Lower.ToArray());
        Assert.Equal([1.0, 1.0], band.Upper.ToArray());
    }

    [Fact]
    public void TheBandRoundsTheRequiredNumberOfSimulatedSetsUp()
    {
        // The first shuffle leaves the owners 0, 0, 1, 1 in order. The second swaps the middle two.
        // A band holding only the balanced set meets a level of one half, but no higher level.
        var half = Create(0.5);
        var above = Create(Math.BitIncrement(0.5));

        Assert.Equal(0.5, half.Lower[0]);
        Assert.Equal(0.0, above.Lower[0]);

        static RankBand Create(double level) =>
            RankBand.Create(2, 2, new ShuffleDraws(3, 2, 1, 3, 1, 1), level, 2, 2, Token);
    }

    [Fact]
    public void ACurveCountsTheSmallestValues()
    {
        var band = RankBand.Create(2, 3, new Philox(1), pointCount: 6, cancellationToken: Token);
        var curves = band.Compare([1.0, 2.0, 5.0, 3.0, 4.0, double.PositiveInfinity], new Philox(1));

        Assert.Equal([1 / 6.0, 2 / 6.0, 3 / 6.0, 4 / 6.0, 5 / 6.0, 1.0], band.Points.ToArray());
        Assert.Equal([1 / 3.0, 2 / 3.0, 2 / 3.0, 2 / 3.0, 1.0, 1.0], curves.GetCurve(0).ToArray());
        Assert.Equal([0.0, 0.0, 1 / 3.0, 2 / 3.0, 2 / 3.0, 1.0], curves.GetCurve(1).ToArray());
        Assert.Equal(1.0, band.Lower[^1]);
        Assert.Equal(1.0, band.Upper[^1]);
        Assert.Same(band, curves.Band);
    }

    [Fact]
    public void OneShiftedOrNarrowerSampleLeavesTheBand()
    {
        var band = RankBand.Create(4, 200, new Philox(9), cancellationToken: Token);
        var rng = new Philox(10);
        var good = Draw(800, rng);
        Assert.True(band.Compare(good, rng).AreInside);

        var shifted = good.ToArray();
        var narrow = good.ToArray();
        for (var i = 400; i < 600; i++)
        {
            shifted[i] += 0.3;
            narrow[i] = 0.25 + (0.5 * narrow[i]);
        }

        foreach (var values in new[] { shifted, narrow })
        {
            var curves = band.Compare(values, rng);
            Assert.False(curves.AreInside);
            Assert.False(curves.IsInside(2));
        }
    }

    [Fact]
    public void EqualValuesFavorNoSample()
    {
        // Counts from 0 to 2 leave large groups of equal values. A fixed order would favor the first samples.
        const int Sets = 2_000;
        var band = RankBand.Create(4, 50, new Philox(3), cancellationToken: Token);
        var held = 0;
        for (var i = 0; i < Sets; i++)
        {
            var rng = new Philox(4, (uint)i);
            var values = new double[200];
            for (var j = 0; j < values.Length; j++)
            {
                values[j] = rng.NextInt32(3);
            }

            held += band.Compare(values, rng).AreInside ? 1 : 0;
        }

        // Four standard errors of 2,000 sets are 0.02.
        Assert.Equal(0.95, (double)held / Sets, 0.02);
    }

    [Fact]
    public void ComparingDifferentValuesUsesNoRandomNumbersAndKeepsTheInput()
    {
        var band = RankBand.Create(2, 20, new Philox(3), cancellationToken: Token);
        var values = Draw(40, new Philox(8));
        var original = values.ToArray();
        var rng = new Philox(12);
        band.Compare(values, rng);

        Assert.Equal(original, values);
        Assert.Equal(new Philox(12).NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void TheSameSeedGivesTheSameBand()
    {
        var first = RankBand.Create(3, 40, new Philox(21), 0.9, 30, 500, Token);
        var second = RankBand.Create(3, 40, new Philox(21), 0.9, 30, 500, Token);

        Assert.Equal((3, 40, 0.9, 30), (first.SampleCount, first.SampleSize, first.Level, first.Points.Length));
        Assert.Equal(first.Lower.ToArray(), second.Lower.ToArray());
        Assert.Equal(first.Upper.ToArray(), second.Upper.ToArray());
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(30, 30)]
    [InlineData(1_500, 1_000)]
    public void TheDefaultNumberOfPointsFollowsTheSampleSize(int sampleSize, int expected)
    {
        var band = RankBand.Create(2, sampleSize, new Philox(2), iterations: 10, cancellationToken: Token);

        Assert.Equal(expected, band.Points.Length);
        Assert.Equal(1.0, band.Points[^1]);
    }

    [Fact]
    public void InvalidArgumentsAreRefused()
    {
        var rng = new Philox(1);
        Assert.Throws<ArgumentNullException>("rng", () => RankBand.Create(2, 10, null!, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("sampleCount", () => RankBand.Create(1, 10, rng, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("sampleSize", () => RankBand.Create(2, 0, rng, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(
            "sampleSize", () => RankBand.Create(3, int.MaxValue / 2, rng, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(
            "iterations", () => RankBand.Create(2, 10, rng, iterations: 0, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () => RankBand.Create(
            2, 10, rng, iterations: int.MaxValue, cancellationToken: new CancellationToken(canceled: true)));
        foreach (var level in new[] { 0.0, 1.0, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => RankBand.Create(2, 10, rng, level, cancellationToken: Token));
        }

        foreach (var points in new[] { 1, 21 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "pointCount", () => RankBand.Create(2, 10, rng, pointCount: points, cancellationToken: Token));
        }

        // The values fit in an array, but not the heights of 50,000 curves at 50,000 points.
        Assert.Throws<ArgumentOutOfRangeException>(
            "pointCount", () => RankBand.Create(50_000, 1, rng, pointCount: 50_000, iterations: 1, cancellationToken: Token));

        Assert.Throws<OperationCanceledException>(
            () => RankBand.Create(2, 10, rng, cancellationToken: new CancellationToken(canceled: true)));

        var band = RankBand.Create(2, 2, rng, cancellationToken: Token);
        var curves = band.Compare([1, 2, 3, 4], rng);
        Assert.Throws<ArgumentNullException>("rng", () => band.Compare([1, 2, 3, 4], null!));
        Assert.Throws<NumericsArgumentException>("values", () => band.Compare([1, 2, 3], rng));
        Assert.Throws<NumericsArgumentException>("values", () => band.Compare([1, 2, 3, double.NaN], rng));
        Assert.Throws<ArgumentOutOfRangeException>("sample", () => curves.GetCurve(2).Length);
        Assert.Throws<ArgumentOutOfRangeException>("sample", () => curves.IsInside(-1));
    }

    /// <summary>Gets the smaller of P(X ≤ count) and P(X ≥ count) for each count, from whole numbers of selections.</summary>
    private static double[] GetSmallerTails(int sampleSize, int total, int rank)
    {
        var ways = new BigInteger[sampleSize + 1];
        for (var count = 0; count <= sampleSize; count++)
        {
            ways[count] = Choose(sampleSize, count) * Choose(total - sampleSize, rank - count);
        }

        var all = Choose(total, rank);
        var result = new double[ways.Length];
        var below = BigInteger.Zero;
        for (var count = 0; count <= sampleSize; count++)
        {
            var above = all - below;
            below += ways[count];
            result[count] = Math.Exp(BigInteger.Log(BigInteger.Min(below, above)) - BigInteger.Log(all));
        }

        return result;

        static BigInteger Choose(int n, int k)
        {
            if (k < 0 || k > n)
            {
                return BigInteger.Zero;
            }

            var product = BigInteger.One;
            for (var i = 1; i <= k; i++)
            {
                product = product * (n - k + i) / i;
            }

            return product;
        }
    }

    /// <summary>
    /// Gets the exact probability that no curve reaches a tail below a limit. It follows every way to share out the ranks,
    /// one rank at a time.
    /// </summary>
    private static double GetProbability(int sampleCount, int sampleSize, int[] ranks, double[][] tails, double limit)
    {
        // The state holds the counts of all samples but the last, as the digits of a number.
        var radix = sampleSize + 1;
        var states = new Dictionary<int, double> { [0] = 1.0 };
        var total = sampleCount * sampleSize;
        var counts = new int[sampleCount];
        var point = 0;
        for (var rank = 1; rank <= total; rank++)
        {
            var next = new Dictionary<int, double>();
            foreach (var (state, probability) in states)
            {
                Read(state, rank - 1);
                for (var (sample, place) = (0, 1); sample < sampleCount; sample++, place *= radix)
                {
                    if (counts[sample] < sampleSize)
                    {
                        // The next value belongs to a sample in proportion to the values that it has left.
                        var key = sample == sampleCount - 1 ? state : state + place;
                        next[key] = next.GetValueOrDefault(key)
                            + (probability * (sampleSize - counts[sample]) / (total - rank + 1));
                    }
                }
            }

            if (rank == ranks[point])
            {
                foreach (var state in next.Keys)
                {
                    Read(state, rank);
                    if (counts.Any(count => tails[point][count] < limit))
                    {
                        next.Remove(state);
                    }
                }

                point++;
            }

            states = next;
        }

        return states.Values.Sum();

        void Read(int state, int rank)
        {
            for (var sample = 0; sample < sampleCount - 1; sample++, state /= radix)
            {
                counts[sample] = state % radix;
                rank -= counts[sample];
            }

            counts[^1] = rank;
        }
    }

    private sealed class ShuffleDraws(params uint[] draws) : IRandomSource
    {
        private int _next;

        public uint NextUInt32() => draws[_next++];

        public ulong NextUInt64() => throw new InvalidOperationException();
    }

    private static double[] Draw(int size, Philox rng)
    {
        var values = new double[size];
        rng.Fill(values.AsSpan());
        return values;
    }
}
