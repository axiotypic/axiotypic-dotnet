// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares the statistics of the hypothesis tests with exact answers, on samples of every size of number.
/// </summary>
public sealed class HypothesisTestExactTests
{
    private const int Samples = 100;
    private const double Step = 1.0 / (1L << 53);

    // A few times the largest error seen.
    private const double StatisticLimit = 64 * Step;

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void OneSample_MatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var values = GeneratedSamples.Create(kind, seed);

            // Test a value near the mean, where the subtraction cancels, and one that is not.
            foreach (var mean in new[] { SpanPrimitives.Mean<double>(values), values[0], 0.0 })
            {
                var result = TTest.OneSample(values, mean);
                CheckOneSample(
                    Array.ConvertAll(values, v => (ExactFraction)v), mean, result, 1L, $"{kind} {seed}, mean {mean:R}");
            }
        }
    }

    [Fact]
    public void OneSample_OfManySortedValues_KeepsItsDigits()
    {
        // The total is large halfway through and then returns to zero, so a plain sum would lose digits.
        double[] values = [.. Enumerable.Range(0, 4_000)
            .SelectMany(seed => GeneratedSamples.Create(SampleKind.Ordinary, seed))
            .Order()];
        var exact = Exact(values);
        var error = ExactFraction.Sqrt(exact.Variance / (long)values.Length);

        Assert.Equal((exact.Mean / error).ToDouble(), TTest.OneSample(values, 0.0).Statistic, 2e-14);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Paired_IsTheOneSampleTestOfTheDifferences(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(kind, seed);
            var count = Math.Min(x.Length, y.Length);
            var differences = new ExactFraction[count];

            for (var i = 0; i < count; i++)
            {
                differences[i] = (ExactFraction)x[i] - y[i];
            }

            // Each difference rounds once, which matters more when they are large for their spread.
            var deviation = ExactFraction.Sqrt(new ExactSample(differences).Variance);
            var largest = differences.Select(ExactFraction.Abs).Aggregate(ExactFraction.Max);
            var rounding = deviation.Numerator.IsZero ? 1L : (largest / deviation) + 1L;

            var result = TTest.Paired(x.AsSpan(0, count), y.AsSpan(0, count), 1.0);
            CheckOneSample(differences, 1.0, result, rounding, $"{kind} {seed}");
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TwoSample_MatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(kind, seed);
            var (exactX, exactY) = (Exact(x), Exact(y));
            var name = $"{kind} {seed}";

            var partX = exactX.Variance / (long)x.Length;
            var partY = exactY.Variance / (long)y.Length;
            var total = partX + partY;

            if (total.Numerator.IsZero)
            {
                continue;
            }

            var freedom = total * total
                / ((partX * partX / (long)(x.Length - 1)) + (partY * partY / (long)(y.Length - 1)));
            var pooledFreedom = (long)x.Length + y.Length - 2;
            var pooled = ((exactX.Variance * (long)(x.Length - 1)) + (exactY.Variance * (long)(y.Length - 1)))
                / pooledFreedom * (new ExactFraction(1, x.Length) + new ExactFraction(1, y.Length));

            // Rounding grows with the spread and with the gap between the means, and not with the means themselves.
            var size = GetDistance(x, exactX.Mean) + GetDistance(y, exactX.Mean);
            var distance = exactX.Mean - exactY.Mean;

            var welch = TTest.TwoSample(x, y);
            CheckStatistic(distance, total, size, welch, name);
            AssertClose(freedom, welch.DegreesOfFreedom, freedom, name);

            var equal = TTest.TwoSample(x, y, equalVariances: true);
            CheckStatistic(distance, pooled, size, equal, name);
            Assert.Equal(pooledFreedom, equal.DegreesOfFreedom);

            // Exchanging the samples changes only the sign.
            var exchanged = TTest.TwoSample(y, x);
            CheckStatistic(exactY.Mean - exactX.Mean, total, size, exchanged, name);
        }
    }

    [Fact]
    public void GoodnessOfFit_MatchesTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var counts = GetCounts(seed, seed % 7 == 0 ? 30 : 5);
            var total = new ExactFraction(counts.Aggregate(BigInteger.Zero, (s, c) => s + c), 1);
            var expected = total / (long)counts.Length;
            var exact = ExactFraction.Zero;

            foreach (var count in counts)
            {
                var distance = (ExactFraction)count - expected;
                exact += distance * distance / expected;
            }

            AssertClose(exact, ChiSquaredTest.GoodnessOfFit(counts).Statistic, exact, $"Seed {seed}");
        }
    }

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(2, 2, true)]
    [InlineData(3, 4, true)]
    public void Independence_MatchesTheExactAnswer(int rowCount, int columnCount, bool continuityCorrection)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var counts = GetCounts(seed, rowCount * columnCount);
            var rows = Enumerable.Range(0, rowCount)
                .Select(r => (ExactFraction)Enumerable.Range(0, columnCount).Sum(c => counts[(r * columnCount) + c]))
                .ToArray();
            var columns = Enumerable.Range(0, columnCount)
                .Select(c => (ExactFraction)Enumerable.Range(0, rowCount).Sum(r => counts[(r * columnCount) + c]))
                .ToArray();
            var total = rows.Aggregate((a, b) => a + b);
            var exact = ExactFraction.Zero;

            for (var i = 0; i < counts.Length; i++)
            {
                var expected = rows[i / columnCount] * columns[i % columnCount] / total;
                var distance = ExactFraction.Abs(counts[i] - expected);

                if (continuityCorrection && counts.Length == 4)
                {
                    distance = ExactFraction.Max(distance - 0.5, 0L);
                }

                exact += distance * distance / expected;
            }

            var table = new NumericMatrix<long>(counts, rowCount, columnCount);
            var actual = ChiSquaredTest.Independence(table, continuityCorrection).Statistic;

            // The correction subtracts a half, so what is left can be smaller than its rounding.
            var scale = continuityCorrection ? ExactFraction.Max(exact, 1L) : exact;
            AssertClose(exact, actual, scale, $"Seed {seed}");
        }
    }

    private static void CheckOneSample(
        ExactFraction[] values, double mean, TTestResult result, ExactFraction rounding, string name)
    {
        var sample = new ExactSample(values);
        Assert.Equal(values.Length - 1, result.DegreesOfFreedom);

        if (!sample.IsConstant)
        {
            CheckStatistic(
                sample.Mean - mean,
                sample.Variance / (long)values.Length,
                GetDistance(values, mean),
                result,
                name,
                rounding);
        }
    }

    private static void CheckStatistic(
        ExactFraction distance,
        ExactFraction variance,
        ExactFraction size,
        TTestResult result,
        string name,
        ExactFraction? rounding = null)
    {
        var steps = rounding ?? 1L;
        var error = ExactFraction.Sqrt(variance);
        var exact = distance / error;
        var scale = ExactFraction.Max(ExactFraction.Abs(exact), size / error);
        AssertClose(exact, result.Statistic, scale * steps, name);
        AssertClose(error, result.StandardError, error * steps, name);
    }

    /// <summary>Gets the mean distance of the values from an origin.</summary>
    private static ExactFraction GetDistance(IEnumerable<ExactFraction> values, ExactFraction origin)
    {
        return new ExactSample(values.Select(v => ExactFraction.Abs(v - origin))).Mean;
    }

    private static ExactFraction GetDistance(double[] values, ExactFraction origin)
    {
        return GetDistance(values.Select(v => (ExactFraction)v), origin);
    }

    private static ExactSample Exact(double[] values)
    {
        return new(values.Select(v => (ExactFraction)v));
    }

    private static (double[] X, double[] Y) CreatePair(SampleKind kind, int seed)
    {
        return (GeneratedSamples.Create(kind, seed), GeneratedSamples.Create(kind, seed + Samples));
    }

    /// <summary>Makes counts that are small, or large and close together.</summary>
    private static long[] GetCounts(int seed, int length)
    {
        var values = Enumerable.Range(0, length)
            .SelectMany(i => GeneratedSamples.CreateIntegers((4 * ((seed * 50) + i)) + 1).Take(1));
        var origin = seed % 2 == 0 ? 1 : 1_000_000_000;
        return [.. values.Select(v => origin + (long)((ulong)v % 100))];
    }

    private static void AssertClose(ExactFraction expected, double actual, ExactFraction scale, string name)
    {
        var nearest = expected.ToDouble();

        if (double.IsInfinity(nearest))
        {
            Assert.True(actual == nearest, $"{name}: expected {nearest}, got {actual:R}.");
            return;
        }

        Assert.True(double.IsFinite(actual), $"{name}: expected {nearest:R}, got {actual}.");
        var allowed = (scale * StatisticLimit) + double.Epsilon;
        var error = ExactFraction.Abs(actual - expected);
        Assert.False(error > allowed, $"{name}: expected {nearest:R}, got {actual:R}. Off by {error}.");
    }
}
