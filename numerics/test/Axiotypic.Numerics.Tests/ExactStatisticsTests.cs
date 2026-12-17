// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares the statistics with exact answers from <see cref="ExactSample"/>, on samples of every size of number.
/// </summary>
/// <remarks>
/// Each limit counts rounding steps of 2⁻⁵³, the most that one operation on a <see cref="double"/> can round by
/// for its size. They are a few times the largest error seen, so they fail when a calculation loses a digit.
/// </remarks>
public sealed class ExactStatisticsTests
{
    private const int Samples = 200;

    // The limits for a double result, in rounding steps.
    private const double SpreadLimit = 64;
    private const double ShapeLimit = 256;
    private const double CorrelationLimit = 16;
    private const double QuantileLimit = 32;

    private const double Step = 1.0 / (1L << 53);
    private const double HalfStep = 1.0 / (1L << 11);
    private const double SingleStep = 1.0 / (1L << 24);
    private const double SmallestNormal = 2.2250738585072014E-308;

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Mean_IsWithinTheRoundingOfItsSum(SampleKind kind)
    {
        ForEachSample(kind, (values, exact, name) =>
        {
            // Each of n additions rounds by up to a step of the running total, and the division by one more.
            var limit = (values.Length + 2) * Step;

            AssertClose(exact.Mean, SpanPrimitives.Mean<double>(values), exact.MeanMagnitude, limit, name);
            AssertClose(exact.Mean, Sequence.Mean(values.Select(v => v)), exact.MeanMagnitude, limit, name);
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Spread_MatchesTheExactAnswer(SampleKind kind)
    {
        const double Limit = SpreadLimit * Step;

        ForEachSample(kind, (values, exact, name) =>
        {
            var variance = exact.Variance;
            var population = exact.PopulationVariance;

            AssertClose(variance, SpanPrimitives.Variance<double>(values), variance, Limit, name);
            AssertClose(population, SpanPrimitives.PopulationVariance<double>(values), population, Limit, name);

            var deviation = ExactFraction.Sqrt(variance);
            var populationDeviation = ExactFraction.Sqrt(population);

            AssertClose(deviation, SpanPrimitives.StandardDeviation<double>(values), deviation, Limit, name);
            AssertClose(
                populationDeviation,
                SpanPrimitives.PopulationStandardDeviation<double>(values),
                populationDeviation,
                Limit,
                name);
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Shape_MatchesTheExactAnswer(SampleKind kind)
    {
        ForEachSample(kind, (values, exact, name) =>
        {
            if (exact.IsConstant)
            {
                Assert.Equal(double.NaN, SpanPrimitives.Skewness<double>(values));
                Assert.Equal(double.NaN, SpanPrimitives.Kurtosis<double>(values));
                return;
            }

            AssertShape(exact.Skewness, SpanPrimitives.Skewness<double>(values), name);
            AssertShape(exact.PopulationSkewness, SpanPrimitives.PopulationSkewness<double>(values), name);
            AssertShape(exact.Kurtosis, SpanPrimitives.Kurtosis<double>(values), name);
            AssertShape(exact.PopulationKurtosis, SpanPrimitives.PopulationKurtosis<double>(values), name);
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void PearsonCorrelation_MatchesTheExactAnswer(SampleKind kind)
    {
        var seed = 0;

        ForEachSample(kind, (values, _, name) =>
        {
            // The other side is of each kind in turn.
            var otherKind = (SampleKind)(seed % Enum.GetValues<SampleKind>().Length);
            var other = GeneratedSamples.Create(otherKind, Samples + seed++);
            var length = Math.Min(values.Length, other.Length);
            var x = new ExactSample(values.Take(length).Select(v => (ExactFraction)v));
            var y = new ExactSample(other.Take(length).Select(v => (ExactFraction)v));
            var actual = SpanPrimitives.PearsonCorrelation<double>(values.AsSpan(0, length), other.AsSpan(0, length));

            if (x.IsConstant || y.IsConstant)
            {
                Assert.Equal(double.NaN, actual);
                return;
            }

            AssertClose(ExactSample.Correlation(x, y), actual, 1L, CorrelationLimit * Step, $"{name} with {otherKind}");
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Quantiles_MatchTheirDefinitions(SampleKind kind)
    {
        // These are exact in binary, so the positions are too.
        double[] probabilities = [.. Enumerable.Range(0, 17).Select(i => i / 16.0)];
        var quantiles = new double[probabilities.Length];
        var cutPoints = new double[6];

        ForEachSample(kind, (values, exact, name) =>
        {
            ExactFraction largest = values.Max(Math.Abs);

            foreach (var method in Enum.GetValues<QuantileMethod>())
            {
                SpanPrimitives.Quantiles<double>(values, probabilities, quantiles, method);
                SpanPrimitives.Quantiles<double>(values, cutPoints, method);

                for (var i = 0; i < quantiles.Length; i++)
                {
                    AssertQuantile(exact.Quantile(probabilities[i], method), quantiles[i], $"{method} at {i}/16");
                }

                for (var i = 0; i < cutPoints.Length; i++)
                {
                    AssertQuantile(exact.Quantile(new(i + 1, 7), method), cutPoints[i], $"{method} at {i + 1}/7");
                }
            }

            void AssertQuantile(ExactFraction expected, double actual, string position)
            {
                // A quantile that falls on a value must be that value.
                var limit = exact.Contains(expected) ? 0.0 : QuantileLimit * Step;
                AssertClose(expected, actual, largest, limit, $"{name}, {position}");
            }
        });
    }

    [Fact]
    public void Statistics_OfLongIntegers_MatchTheExactAnswers()
    {
        for (var seed = 0; seed < 4 * Samples; seed++)
        {
            var values = GeneratedSamples.CreateIntegers(seed);
            AssertStatistics(values, v => (long)v, $"integers {seed}");
            AssertStatistics(Array.ConvertAll(values, v => new NaInt<long>(v)), v => (long)v, $"NA integers {seed}");
        }
    }

    [Fact]
    public void Statistics_OfDecimals_MatchTheExactAnswers()
    {
        for (var seed = 0; seed < 4 * Samples; seed++)
        {
            // Hundredths, which double cannot hold, at sizes up to the 28 digits of a decimal.
            var unit = seed % 2 == 0 ? 0.01m : 1_000_000.01m;
            var values = Array.ConvertAll(GeneratedSamples.CreateIntegers(seed), v => v * unit);
            AssertStatistics(values, v => v, $"decimals {seed}");
        }
    }

    [Fact]
    public void Statistics_OfNarrowTypes_AreRoundedOnce()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var ordinary = GeneratedSamples.Create(SampleKind.Ordinary, seed);
            var halves = Array.ConvertAll(ordinary, v => (Half)(v * 600));
            var floats = Array.ConvertAll(ordinary, v => (float)(v * 1e36));

            AssertNarrow(halves, HalfStep, $"Half {seed}");
            AssertNarrow(floats, SingleStep, $"float {seed}");
        }
    }

    private static void AssertNarrow<T>(T[] values, double step, string name)
        where T : struct, IFloatingPointIeee754<T>
    {
        var exact = new ExactSample(values.Select(v => (ExactFraction)double.CreateChecked(v)));
        var summary = SpanPrimitives.Describe<T>(values);
        var cutPoints = new T[6];

        // A quantile near zero can come from large values, whose rounding in double still counts.
        var smallest = (ExactFraction)(values.Max(v => Math.Abs(double.CreateChecked(v))) / (1L << 30));

        // One rounding to the narrow type, and the far smaller errors of double before it.
        var limit = step * 1.0001;

        AssertClose(exact.Mean, Wide(SpanPrimitives.Mean<T>(values)), exact.MeanMagnitude, limit, name);
        AssertClose(exact.Mean, Wide(summary.Mean), exact.MeanMagnitude, limit, name);
        AssertClose(
            ExactFraction.Sqrt(exact.Variance),
            Wide(summary.StandardDeviation),
            ExactFraction.Sqrt(exact.Variance),
            limit,
            name);
        AssertClose(exact.Skewness, Wide(summary.Skewness), Scale(exact.Skewness), limit, name);
        AssertClose(exact.Kurtosis, Wide(summary.Kurtosis), Scale(exact.Kurtosis), limit, name);
        AssertQuantile(exact.Quantile(0.25, QuantileMethod.Linear), summary.LowerQuartile);
        AssertQuantile(exact.Quantile(0.5, QuantileMethod.Linear), summary.Median);

        foreach (var method in Enum.GetValues<QuantileMethod>())
        {
            SpanPrimitives.Quantiles<T>(values, cutPoints, method);

            for (var i = 0; i < cutPoints.Length; i++)
            {
                AssertQuantile(exact.Quantile(new(i + 1, 7), method), cutPoints[i]);
            }
        }

        void AssertQuantile(ExactFraction expected, T actual)
        {
            AssertClose(
                expected, Wide(actual), ExactFraction.Max(ExactFraction.Abs(expected), smallest), limit, name);
        }

        static double Wide(T value)
        {
            return double.CreateChecked(value);
        }
    }

    /// <summary>Checks the statistics of a type whose values can round when they become double.</summary>
    private static void AssertStatistics<T>(T[] values, Func<T, ExactFraction> convert, string name)
        where T : struct, INumber<T>
    {
        // The direct variance allows a spread of a thousandth of the mean, which magnifies that rounding.
        const double Limit = 4_096 * Step;

        var exact = new ExactSample(values.Select(convert));
        var deviation = ExactFraction.Sqrt(exact.Variance);

        AssertClose(
            exact.Mean,
            SpanPrimitives.Mean<T, double>(values),
            exact.MeanMagnitude,
            ((2 * values.Length) + 2) * Step,
            name);
        AssertClose(exact.Variance, SpanPrimitives.Variance<T, double>(values), exact.Variance, Limit, name);
        AssertClose(deviation, SpanPrimitives.StandardDeviation<T, double>(values), deviation, Limit, name);

        if (!exact.IsConstant)
        {
            AssertShape(exact.Skewness, SpanPrimitives.Skewness<T, double>(values), name);
            AssertShape(exact.Kurtosis, SpanPrimitives.Kurtosis<T, double>(values), name);
        }
    }

    private static void AssertShape(ExactFraction expected, double actual, string name)
    {
        AssertClose(expected, actual, Scale(expected), ShapeLimit * Step, name);
    }

    /// <summary>Gets the size to measure an error against, for a statistic that can be near zero.</summary>
    private static ExactFraction Scale(ExactFraction value)
    {
        return ExactFraction.Max(ExactFraction.Abs(value), 1L);
    }

    private static void AssertClose(
        ExactFraction expected, double actual, ExactFraction scale, double limit, string name)
    {
        var nearest = expected.ToDouble();

        if (double.IsInfinity(nearest))
        {
            Assert.True(actual == nearest, $"{name}: expected {nearest}, got {actual:R}.");
            return;
        }

        Assert.True(double.IsFinite(actual), $"{name}: expected {nearest:R}, got {actual}.");

        // Below the smallest normal number the representable values stop getting closer together.
        var allowed = ExactFraction.Max(scale, SmallestNormal) * limit;
        var error = ExactFraction.Abs(actual - expected);

        Assert.False(
            error > allowed, $"{name}: expected {nearest:R}, got {actual:R}. Off by {error}, limit {allowed}.");
    }

    private static void ForEachSample(SampleKind kind, Action<double[], ExactSample, string> check)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var values = GeneratedSamples.Create(kind, seed);
            check(values, new ExactSample(values.Select(v => (ExactFraction)v)), $"{kind} {seed}");
        }
    }
}
