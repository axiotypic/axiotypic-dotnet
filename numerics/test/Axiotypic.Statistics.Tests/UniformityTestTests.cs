// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class UniformityTestTests
{
    private const int SampleCount = 10_000;

    // https://github.com/axiotypic/axiotypic-dotnet/issues/683 set this limit before the test was written.
    private const double LargestError = 0.025;

    [Fact]
    public void OnlyTheResultNeedsStorageAfterWarmup()
    {
        // A missing value skips all rank calculations but returns the same size result.
        var values = Enumerable.Range(1, 128).Select(i => i / 129.0).ToArray();
        var missing = (double[])values.Clone();
        missing[0] = double.NaN;
        var result = AllocationCounter.Allocated(() => UniformityTest.PitValues(missing));

        Assert.Equal(result, AllocationCounter.Allocated(() => UniformityTest.PitValues(values)));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(1_000)]
    public void AnEvenSpreadIsRejectedAtCloseToTheNominalRate(int size)
    {
        var rate = GetRejectionRate(SampleCount, rng => Draw(size, rng));

        Assert.InRange(rate, 0.05 - LargestError, 0.05 + LargestError);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(10)]
    public void ExactLeaveOneOutValuesOfGroupsAreNotRejectedTooOften(int groupSize)
    {
        // The data are normal with a known standard deviation of 1, and each of 50 groups has its own mean with a flat
        // prior. The other rows of a group then predict a row with their mean and a variance of 1 + 1 / (groupSize - 1).
        // Each value has an even spread, and the values of a group depend on each other.
        const int Groups = 50;
        var rate = GetRejectionRate(SampleCount, rng =>
        {
            var y = DrawNormal(Groups * groupSize, rng);
            var values = new double[y.Length];
            for (var start = 0; start < y.Length; start += groupSize)
            {
                var sum = Stats.SumChecked<double>(y.AsSpan(start, groupSize));
                for (var i = start; i < start + groupSize; i++)
                {
                    var prediction = (sum - y[i]) / (groupSize - 1);
                    values[i] = NormalDistribution.Standard.CumulativeProbability(
                        (y[i] - prediction) / Math.Sqrt(1.0 + (1.0 / (groupSize - 1))));
                }
            }

            return values;
        });

        // Dependence makes the test conservative. Rejection should still occur occasionally.
        Assert.InRange(rate, 0.001, 0.05 + LargestError);
    }

    [Theory]
    [InlineData(0.05, 0.37, 0.45)]
    [InlineData(0.5, 0.96, 1.0)]
    public void ValuesThatRiseAndFallTogetherAreRejectedTooOften(double correlation, double least, double most)
    {
        // The documentation warns about this. Each value has an even spread, but all 100 share a random shift. The rates are
        // 0.41 and 0.98.
        var rate = GetRejectionRate(2_000, rng =>
        {
            var z = DrawNormal(101, rng);
            return Array.ConvertAll(z[1..], own => NormalDistribution.Standard.CumulativeProbability(
                (Math.Sqrt(correlation) * z[0]) + (Math.Sqrt(1.0 - correlation) * own)));
        });

        Assert.InRange(rate, least, most);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AShareOfDrawsNeedsItsCorrection()
    {
        // Each of 100 observations has 1,000 draws from its true distribution. A share is 0 or 1 by chance twice in 1,001
        // times, so 18% of the samples hold one. The documentation gives the correction.
        const int Draws = 1_000;
        var raw = GetRejectionRate(SampleCount, rng => GetShares(rng));
        var corrected = GetRejectionRate(
            SampleCount, rng => Array.ConvertAll(GetShares(rng), s => ((Draws * s) + rng.NextDouble()) / (Draws + 1)));

        Assert.InRange(raw, 0.18, 0.30);
        Assert.InRange(corrected, 0.05 - LargestError, 0.05 + LargestError);

        static double[] GetShares(Philox rng)
        {
            var shares = new double[100];
            for (var i = 0; i < shares.Length; i++)
            {
                // A draw is at or below an observation with a probability of the observation's own PIT value.
                var pit = rng.NextDouble();
                shares[i] = (double)new BinomialDistribution(Draws, pit).Sample(rng) / Draws;
            }

            return shares;
        }
    }

    [Theory]
    [InlineData(20, 0.95, 0.98)]
    [InlineData(100, 1.0, 1.0)]
    public void HalfTheTrueSpreadIsRejected(int size, double least, double most)
    {
        // A standard normal value seen by a model with a standard deviation of 0.5. The rate for 20 values is 0.967.
        var rate = GetRejectionRate(2_000, rng => Array.ConvertAll(
            DrawNormal(size, rng), z => NormalDistribution.Standard.CumulativeProbability(z / 0.5)));

        Assert.InRange(rate, least, most);
    }

    [Theory]
    [InlineData(20, 0.31, 0.35)]
    [InlineData(100, 1.0, 1.0)]
    public void TwiceTheTrueSpreadIsHarderToFind(int size, double least, double most)
    {
        // The documentation warns about this. The rate for 20 values is 0.33.
        var rate = GetRejectionRate(2_000, rng => Array.ConvertAll(
            DrawNormal(size, rng), z => NormalDistribution.Standard.CumulativeProbability(z / 2.0)));

        Assert.InRange(rate, least, most);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.9)]
    [InlineData(1e-200)]
    public void ASingleValueHasAnExactPValue(double value)
    {
        // Both tails count, and one Cauchy value has a Cauchy distribution. The beta distribution takes the exponential of a
        // logarithm, which is near -460 for the smallest value. Its rounding allows a relative error of 5e-14.
        var expected = 2.0 * Math.Min(value, 1.0 - value);
        var result = UniformityTest.PitValues([value]);

        Assert.Equal(expected, result.PValue, 1e-13 * expected);
        Assert.Equal(result.Statistic, Assert.Single(result.Contributions.ToArray()));
    }

    [Fact]
    public void APerfectlyEvenSpreadGivesTheLargestPValue()
    {
        double[] values = [.. Enumerable.Range(1, 99).Select(i => i / 100.0)];
        var result = UniformityTest.PitValues(values);

        Assert.Equal(0.5, result.PValue);
        Assert.Equal(0.0, result.Statistic);
        Assert.All(result.Contributions.ToArray(), c => Assert.Equal(0.0, c));
    }

    [Fact]
    public void ContributionsFollowTheirValuesAndAddUpToTheStatistic()
    {
        double[] values = [0.5, 0.002, 0.75, 0.001, 0.002, 0.25, 0.003];
        var original = values.ToArray();
        var result = UniformityTest.PitValues(values);
        double[] reversed = [.. values.Reverse()];
        double[] expected = [.. result.Contributions.ToArray().Reverse()];

        Assert.Equal(original, values);
        Assert.Equal(expected, UniformityTest.PitValues(reversed).Contributions.ToArray());
        Assert.Equal(result.Contributions[1], result.Contributions[4]);
        Assert.Equal(result.Statistic, result.Contributions.ToArray().Sum(), 1e-12 * result.Statistic);
        Assert.True(result.PValue < 0.01);

        // Four values this small are the least likely of all, so the largest of them gets the credit. The others would lower
        // the mean.
        Assert.True(result.Contributions[6] > 0.0);
        Assert.Equal(6, result.Contributions.ToArray().Count(c => c < 0.0));
    }

    [Fact]
    public void MirroredValuesGiveTheSameResult()
    {
        // These fractions and 1 minus them are exact.
        double[] values = [1 / 64.0, 3 / 64.0, 5 / 64.0, 0.25, 0.625];
        var result = UniformityTest.PitValues(values);
        var mirrored = UniformityTest.PitValues(Array.ConvertAll(values, u => 1.0 - u));

        Assert.InRange(result.PValue, 0.001, 0.2);
        Assert.Equal(result.PValue, mirrored.PValue, 1e-13);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(result.Contributions[i], mirrored.Contributions[i], 1e-11);
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void AValueAtAnEndMakesThePValueAlmostZeroAndEveryResultFinite(double end)
    {
        var result = UniformityTest.PitValues([0.3, end, 0.6, end]);

        Assert.InRange(result.PValue, double.Epsilon, 1e-280);
        Assert.True(double.IsFinite(result.Statistic));
        Assert.All(result.Contributions.ToArray(), c => Assert.True(double.IsFinite(c)));
        Assert.True(result.Contributions[1] > 0.0);
        Assert.True(result.Contributions[0] < 0.0);
    }

    [Fact]
    public void AMissingValueMakesEveryResultMissing()
    {
        var result = UniformityTest.PitValues([0.3, double.NaN, 0.6]);

        Assert.Equal(double.NaN, result.Statistic);
        Assert.Equal(double.NaN, result.PValue);
        Assert.Equal([double.NaN, double.NaN, double.NaN], result.Contributions.ToArray());
    }

    [Fact]
    public void ASeriesAndATensorGiveTheResultOfASpan()
    {
        double[] values = [0.01, 0.4, 0.02, 0.9];
        var expected = UniformityTest.PitValues(values);
        double[] spaced = [0.01, 7, 0.4, 7, 0.02, 7, 0.9, 7];

        foreach (var result in new[]
        {
            UniformityTest.PitValues(Series.Create(values)),
            UniformityTest.PitValues(new ReadOnlyTensorSpan<double>(spaced, [4], [2])),
        })
        {
            Assert.Equal(expected.PValue, result.PValue);
            Assert.Equal(expected.Contributions.ToArray(), result.Contributions.ToArray());
        }
    }

    [Fact]
    public void InvalidValuesAreRefused()
    {
        Assert.Throws<ArgumentNullException>("values", () => UniformityTest.PitValues((IReadOnlySeries<double>)null!));
        Assert.Throws<EmptySequenceException>(() => UniformityTest.PitValues(Array.Empty<double>()));
        foreach (var value in new[] { -double.Epsilon, Math.BitIncrement(1.0), double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<NumericsArgumentException>("values", () => UniformityTest.PitValues([0.5, double.NaN, value]));
        }
    }

    private static double GetRejectionRate(int samples, Func<Philox, double[]> draw)
    {
        // The seed and the numbers of the streams make each run the same.
        var rejected = 0;
        Parallel.For(0, samples, i =>
        {
            var probability = UniformityTest.PitValues(draw(new Philox(683, (uint)i))).PValue;
            Assert.InRange(probability, 0.0, 0.5);
            if (probability <= 0.05)
            {
                Interlocked.Increment(ref rejected);
            }
        });
        return (double)rejected / samples;
    }

    private static double[] Draw(int size, Philox rng)
    {
        var values = new double[size];
        rng.Fill(values.AsSpan());
        return values;
    }

    private static double[] DrawNormal(int size, Philox rng)
    {
        var values = new double[size];
        NormalDistribution.Standard.Sample(values.AsSpan(), rng);
        return values;
    }
}
