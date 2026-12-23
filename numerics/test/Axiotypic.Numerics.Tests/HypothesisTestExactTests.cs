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
    [Trait("Tier", "Slow")]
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
                CheckOneSample(Fractions(values), mean, result, 1L, $"{kind} {seed}, mean {mean:R}");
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
        var exact = new ExactSample(Fractions(values));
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
            var result = TTest.Paired(x.AsSpan(0, count), y.AsSpan(0, count), 1.0);
            CheckPaired(Fractions(x[..count]), Fractions(y[..count]), 1.0, result, $"{kind} {seed}");
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Kinds))]
    public void TwoSample_MatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(kind, seed);
            var (exactX, exactY) = (Fractions(x), Fractions(y));

            CheckTwoSample(exactX, exactY, 0.0, TTest.TwoSample(x, y), $"{kind} {seed}");
            CheckTwoSample(exactY, exactX, 0.0, TTest.TwoSample(y, x), $"{kind} {seed}, exchanged");
            CheckTwoSample(
                exactX,
                exactY,
                0.0,
                TTest.TwoSample(x, y, equalVariances: true),
                $"{kind} {seed}, equal variances",
                equalVariances: true);
        }
    }

    [Fact]
    public void TwoSample_OfADifferenceThatCancelsALargeGap_MatchesTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(SampleKind.Ordinary, seed);
            var gap = double.ScaleB(1.0, seed % 50);
            var far = Array.ConvertAll(x, v => v + gap);

            CheckTwoSample(Fractions(far), Fractions(y), gap, TTest.TwoSample(far, y, gap), $"Seed {seed}");
            CheckTwoSample(Fractions(y), Fractions(far), -gap, TTest.TwoSample(y, far, -gap), $"Seed {seed}");
        }
    }

    [Fact]
    public void TwoSample_OfAGapAsLargeAsTheDifference_KeepsTheSmallPart()
    {
        double[] x = [1e16, 1e16 + 2.0, 1e16 + 2.0];
        double[] y = [0.0, 0.0, 0.0];
        var result = TTest.TwoSample(x, y, 1e16);

        Assert.Equal(2.0, result.Statistic, 1e-14);
        Assert.Equal(2.0, result.DegreesOfFreedom, 1e-14);
        Assert.Equal(1.0 - Math.Sqrt(2.0 / 3.0), result.PValue, 1e-14);
    }

    [Fact]
    public void TTests_OfWholeNumbers_MatchTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            // Samples that differ by a multiple of four are of the same kind.
            var (x, y) = (GeneratedSamples.CreateIntegers(seed), GeneratedSamples.CreateIntegers(seed + Samples));

            if (seed % 4 == 2)
            {
                // Bring these together, because each has an origin of its own.
                var origin = x[0];
                y = Array.ConvertAll(y, v => origin + (v % 100));
            }

            Check(x, y, v => v, $"Seed {seed}");
            Check(x, Array.ConvertAll(y, v => (Int128)v), v => (ExactFraction)(long)v, $"Seed {seed}, two types");

            if (seed % 4 != 1)
            {
                // Unsigned values cannot be subtracted in either order.
                var (unsignedX, unsignedY) = (Array.ConvertAll(x, Unsign), Array.ConvertAll(y, Unsign));
                Check(unsignedX, unsignedY, v => new ExactFraction(v, 1), $"Seed {seed}, unsigned");
            }
        }

        static ulong Unsign(long value)
        {
            return (ulong)value ^ (1UL << 63);
        }

        static void Check<TX, TY>(TX[] x, TY[] y, Func<TY, ExactFraction> convert, string name)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            var exactX = Array.ConvertAll(x, v => convert(TY.CreateChecked(v)));
            var exactY = Array.ConvertAll(y, v => convert(v));
            var mean = double.CreateChecked(x[0]);
            var count = Math.Min(x.Length, y.Length);

            CheckOneSample(exactX, mean, TTest.OneSample(x, mean), 1L, name);
            CheckTwoSample(exactX, exactY, 1.0, TTest.TwoSample(x, y, 1.0), name);
            CheckTwoSample(exactY, exactX, 1.0, TTest.TwoSample(y, x, 1.0), name);
            CheckPaired(
                exactX[..count], exactY[..count], 1.0, TTest.Paired(x.AsSpan(0, count), y.AsSpan(0, count), 1.0), name);
            CheckPaired(
                exactY[..count], exactX[..count], 1.0, TTest.Paired(y.AsSpan(0, count), x.AsSpan(0, count), 1.0), name);
        }
    }

    [Fact]
    public void TTests_OfDecimalsThatRoundToTheSameDouble_KeepTheirDifferences()
    {
        const decimal Origin = 1_234_567_890_123_456.7m;
        decimal[] x = [Origin + 0.01m, Origin + 0.02m, Origin + 0.04m];
        decimal[] y = [Origin + 0.06m, Origin + 0.07m, Origin + 0.05m];
        var (exactX, exactY) = (Array.ConvertAll(x, v => (ExactFraction)v), Array.ConvertAll(y, v => (ExactFraction)v));

        CheckTwoSample(exactX, exactY, 0.0, TTest.TwoSample(x, y), "Two samples");
        CheckPaired(exactX, exactY, 0.0, TTest.Paired(x, y), "Pairs");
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

    private static void CheckPaired(
        ExactFraction[] x, ExactFraction[] y, double difference, TTestResult result, string name)
    {
        ExactFraction[] differences = [.. x.Zip(y, (a, b) => a - b)];

        // Each difference rounds once, which matters more when they are large for their spread.
        var deviation = ExactFraction.Sqrt(new ExactSample(differences).Variance);
        var largest = differences.Select(ExactFraction.Abs).Aggregate(ExactFraction.Max);
        var rounding = deviation.Numerator.IsZero ? 1L : (largest / deviation) + 1L;

        CheckOneSample(differences, difference, result, rounding, name);
    }

    private static void CheckTwoSample(
        ExactFraction[] x,
        ExactFraction[] y,
        double difference,
        TTestResult result,
        string name,
        bool equalVariances = false)
    {
        var (sampleX, sampleY) = (new ExactSample(x), new ExactSample(y));
        var (freedomX, freedomY) = (x.Length - 1L, y.Length - 1L);
        var partX = sampleX.Variance / (long)x.Length;
        var partY = sampleY.Variance / (long)y.Length;
        var variance = partX + partY;

        if (variance.Numerator.IsZero)
        {
            return;
        }

        if (equalVariances)
        {
            variance = ((sampleX.Variance * freedomX) + (sampleY.Variance * freedomY)) / (freedomX + freedomY)
                * (new ExactFraction(1, x.Length) + new ExactFraction(1, y.Length));
            Assert.Equal(freedomX + freedomY, result.DegreesOfFreedom);
        }
        else
        {
            var freedom = variance * variance / ((partX * partX / freedomX) + (partY * partY / freedomY));
            AssertClose(freedom, result.DegreesOfFreedom, freedom, name);
        }

        // Rounding grows with the spread of each sample, and not with the means.
        var size = GetDistance(x, sampleX.Mean) + GetDistance(y, sampleY.Mean);
        var estimate = sampleX.Mean - sampleY.Mean;
        CheckStatistic(estimate - difference, variance, size, result, name);
        AssertClose(estimate, result.Estimate, ExactFraction.Max(ExactFraction.Abs(estimate), size), name);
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

    private static ExactFraction[] Fractions(double[] values)
    {
        return Array.ConvertAll(values, v => (ExactFraction)v);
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
