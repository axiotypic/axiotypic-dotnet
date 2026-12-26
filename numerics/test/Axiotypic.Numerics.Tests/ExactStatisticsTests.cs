// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.DecimalNumbers;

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

    // The direct variance allows a spread of a thousandth of the mean, which magnifies the rounding of values that
    // double cannot hold.
    private const double ConvertedSpreadLimit = 4_096;
    private const double ShapeLimit = 256;
    private const double CorrelationLimit = 16;
    private const double AssociationLimit = 64;
    private const double QuantileLimit = 32;

    private const double Step = 1.0 / (1L << 53);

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
    [Trait("Tier", "Slow")]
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
    public void KendallCorrelation_MatchesTheExactAnswer(SampleKind kind)
    {
        ForEachPair(kind, (x, y, name) => AssertAssociation(
            ExactAssociation.KendallCorrelation(x, y),
            SpanPrimitives.KendallCorrelation<double>(x, y),
            CorrelationLimit,
            name));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Kinds))]
    public void DistanceCorrelations_MatchTheExactAnswer(SampleKind kind)
    {
        ForEachPair(kind, (x, y, name) =>
        {
            // The root of a square near zero magnifies its rounding, so compare the squares.
            var root = SpanPrimitives.DistanceCorrelation<double>(x, y);

            AssertAssociation(
                ExactAssociation.SquaredDistanceCorrelation(x, y, isCorrected: false),
                root * root,
                AssociationLimit,
                name);

            AssertAssociation(
                ExactAssociation.SquaredDistanceCorrelation(x, y, isCorrected: true),
                SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(x, y),
                AssociationLimit,
                $"{name}, corrected");
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void CorrelationRatio_MatchesTheExactAnswer(SampleKind kind)
    {
        var seed = 0;

        ForEachSample(kind, (values, _, name) =>
        {
            // From one group to nearly one for each value.
            var groups = GeneratedSamples.CreateChoices(seed, values.Length, 1 + (seed++ % values.Length));
            var square = ExactAssociation.SquaredCorrelationRatio(groups, values);

            AssertAssociation(
                square is null ? null : ExactFraction.Sqrt(square.Value),
                SpanPrimitives.CorrelationRatio(groups, values),
                AssociationLimit,
                name);
        });
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Kinds))]
    public void Quantiles_MatchTheirDefinitions(SampleKind kind)
    {
        ForEachSample(kind, (values, exact, name) => AssertQuantiles(values, exact, name));
    }

    [Fact]
    public void Statistics_OfLongIntegers_MatchTheExactAnswers()
    {
        for (var seed = 0; seed < 4 * Samples; seed++)
        {
            var values = GeneratedSamples.CreateIntegers(seed);
            AssertStatistics(values, v => (long)v, ConvertedSpreadLimit, $"integers {seed}");
            AssertStatistics(
                Array.ConvertAll(values, v => new NaInt<long>(v)),
                v => (long)v,
                ConvertedSpreadLimit,
                $"NA integers {seed}");
        }
    }

    [Fact]
    public void Statistics_OfIntegersBeyondTheRangeOfADouble_MatchTheExactAnswers()
    {
        var correlations = 0;

        for (var seed = 0; seed < 4 * Samples; seed++)
        {
            // The mean is infinite, and the distances between the values fit.
            var name = $"huge integers {seed}";
            var origin = seed % 8 < 4 ? BigInteger.One << 1100 : -(BigInteger.One << 1100);
            var values = Array.ConvertAll(GeneratedSamples.CreateIntegers(seed), v => origin + v);
            AssertStatistics(values, Convert, SpreadLimit, name);

            // The other side is large in one half of the pairs.
            var other = Array.ConvertAll(
                GeneratedSamples.CreateIntegers(seed + 101), v => seed % 2 == 0 ? v : v - origin);
            var length = Math.Min(values.Length, other.Length);
            var x = new ExactSample(values.Take(length).Select(Convert));
            var y = new ExactSample(other.Take(length).Select(Convert));

            if (!x.IsConstant && !y.IsConstant)
            {
                correlations++;
                AssertClose(
                    ExactSample.Correlation(x, y),
                    SpanPrimitives.PearsonCorrelation<BigInteger, BigInteger, double>(
                        values.AsSpan(0, length), other.AsSpan(0, length)),
                    1L,
                    CorrelationLimit * Step,
                    name);
            }
        }

        Assert.True(correlations > 3 * Samples);

        static ExactFraction Convert(BigInteger value)
        {
            return new(value, 1);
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
            AssertStatistics(values, v => v, ConvertedSpreadLimit, $"decimals {seed}");
        }
    }

    [Fact]
    public void Statistics_OfDecimal32_MatchTheExactAnswers()
    {
        for (var seed = 0; seed < 3 * Samples; seed++)
        {
            // Values that share all but their last digits or most of them, and values of both signs up to all seven digits.
            var (origin, limit) = (seed % 3) switch
            {
                0 => (1_000_000 + (seed * 10_000), 20),
                1 => (-1_000_000 - (seed * 10_000), 10_000),
                _ => (0, 10_000_000),
            };
            var exponent = seed % 2 == 0 ? -7 : 80;
            var digits = Array.ConvertAll(GeneratedSamples.CreateIntegers(seed), v => origin + (v % limit));
            var exact = Array.ConvertAll(digits, v => v * PowerOfTen(exponent));

            Check(Array.ConvertAll(digits, v => ParseDecimal<Decimal32>(v, exponent)));
            Check(Array.ConvertAll(digits, v => ParseDecimal<NaFloat<Decimal32>>(v, exponent)));

            void Check<T>(T[] values)
                where T : struct, INumber<T>
            {
                var name = $"{typeof(T).Name} {seed}";
                var index = 0;
                AssertStatistics(values, _ => exact[index++], ConvertedSpreadLimit, name);

                // Around a value of the sample instead of its mean.
                var squares = exact.Select(v => (v - exact[0]) * (v - exact[0])).Aggregate((a, b) => a + b);
                var variance = squares / (long)(values.Length - 1);
                var actual = SpanPrimitives.Variance<T, double>(values, values[0]);
                AssertClose(variance, actual, variance, SpreadLimit * Step, $"{name}, about a value");
            }
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void Statistics_OfNarrowTypes_AreRoundedOnce()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var ordinary = GeneratedSamples.Create(SampleKind.Ordinary, seed);
            var halves = Array.ConvertAll(ordinary, v => (Half)(v * 600));
            var bfloats = Array.ConvertAll(ordinary, v => (BFloat16)(v * 1e36));
            var floats = Array.ConvertAll(ordinary, v => (float)(v * 1e36));
            var decimals = Array.ConvertAll(ordinary, v => (Decimal32)(v * 1e90));

            AssertNarrow(halves, $"Half {seed}");
            AssertNarrow(bfloats, $"BFloat16 {seed}");
            AssertNarrow(floats, $"float {seed}");

            // The mean can lie exactly between two decimals, which a double cannot tell. Without the power of ten, the
            // values have few enough digits for an exact sum.
            var scale = Decimal32.Parse("1E90", CultureInfo.InvariantCulture);
            var mean = (Decimal32)(decimals.Sum(v => (decimal)(v / scale)) / decimals.Length) * scale;
            AssertNarrow(decimals, $"Decimal32 {seed}", mean);
        }
    }

    /// <summary>
    /// Checks that each result is the <see cref="double"/> one rounded to the narrow type, and that the
    /// <see cref="double"/> one is as close to the exact answer as for any other sample. A mean that is given replaces
    /// the <see cref="double"/> one.
    /// </summary>
    private static void AssertNarrow<T>(T[] values, string name, T? mean = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        static ExactFraction Convert(T value)
        {
            return double.CreateChecked(value);
        }

        AssertStatistics(values, Convert, SpreadLimit, name);
        AssertQuantiles(values, new ExactSample(values.Select(Convert)), name);

        ReadOnlySpan<T> span = values;
        var narrow = SpanPrimitives.Describe(span);
        var wide = SpanPrimitives.Describe<T, double>(span);

        var expectedMean = mean ?? T.CreateChecked(wide.Mean);
        Assert.Equal(expectedMean, narrow.Mean);
        Assert.Equal(expectedMean, SpanPrimitives.Mean(span));
        AssertRounded(wide.StandardDeviation, narrow.StandardDeviation);
        AssertRounded(wide.StandardDeviation, SpanPrimitives.StandardDeviation(span));
        AssertRounded(SpanPrimitives.Variance<T, double>(span), SpanPrimitives.Variance(span));
        AssertRounded(wide.LowerQuartile, narrow.LowerQuartile);
        AssertRounded(wide.Median, narrow.Median);
        AssertRounded(wide.Median, SpanPrimitives.Median(span));
        AssertRounded(wide.UpperQuartile, narrow.UpperQuartile);
        AssertRounded(wide.Skewness, narrow.Skewness);
        AssertRounded(wide.Skewness, SpanPrimitives.Skewness(span));
        AssertRounded(wide.Kurtosis, narrow.Kurtosis);
        AssertRounded(wide.Kurtosis, SpanPrimitives.Kurtosis(span));

        var cutPoints = new T[6];
        var wideCutPoints = new double[6];

        foreach (var method in Enum.GetValues<QuantileMethod>())
        {
            SpanPrimitives.Quantiles<T>(span, cutPoints, method);
            SpanPrimitives.Quantiles<T, double>(span, wideCutPoints, method);

            for (var i = 0; i < cutPoints.Length; i++)
            {
                AssertRounded(wideCutPoints[i], cutPoints[i]);
            }
        }

        void AssertRounded(double expected, T actual)
        {
            Assert.True(
                T.CreateChecked(expected).Equals(actual), $"{name}: expected {expected:R} rounded, got {actual}.");
        }
    }

    private static void AssertQuantiles<T>(T[] values, ExactSample exact, string name)
        where T : struct, INumber<T>
    {
        // These are exact in binary, so the positions are too.
        double[] probabilities = [.. Enumerable.Range(0, 17).Select(i => i / 16.0)];
        var quantiles = new double[probabilities.Length];
        var cutPoints = new double[6];

        foreach (var method in Enum.GetValues<QuantileMethod>())
        {
            SpanPrimitives.Quantiles<T, double>(values, probabilities, quantiles, method);
            SpanPrimitives.Quantiles<T, double>(values, cutPoints, method);

            for (var i = 0; i < quantiles.Length; i++)
            {
                AssertQuantile(exact.Quantile(probabilities[i], method), quantiles[i], $"{method} at {i}/16");
            }

            for (var i = 0; i < cutPoints.Length; i++)
            {
                AssertQuantile(exact.Quantile(new(i + 1, 7), method), cutPoints[i], $"{method} at {i + 1}/7");
            }
        }

        void AssertQuantile(
            (ExactFraction Value, ExactFraction Magnitude) expected, double actual, string position)
        {
            // A quantile that falls on a value must be that value.
            var limit = exact.Contains(expected.Value) ? 0.0 : QuantileLimit * Step;
            AssertClose(expected.Value, actual, expected.Magnitude, limit, $"{name}, {position}");
        }
    }

    /// <summary>Checks the <see cref="double"/> statistics of values of any type.</summary>
    private static void AssertStatistics<T>(
        T[] values, Func<T, ExactFraction> convert, double spreadLimit, string name)
        where T : struct, INumber<T>
    {
        var limit = spreadLimit * Step;
        var exact = new ExactSample(values.Select(convert));
        var deviation = ExactFraction.Sqrt(exact.Variance);

        AssertClose(
            exact.Mean,
            SpanPrimitives.Mean<T, double>(values),
            exact.MeanMagnitude,
            ((2 * values.Length) + 2) * Step,
            name);
        AssertClose(exact.Variance, SpanPrimitives.Variance<T, double>(values), exact.Variance, limit, name);
        AssertClose(deviation, SpanPrimitives.StandardDeviation<T, double>(values), deviation, limit, name);

        if (!exact.IsConstant)
        {
            AssertShape(exact.Skewness, SpanPrimitives.Skewness<T, double>(values), name);
            AssertShape(exact.Kurtosis, SpanPrimitives.Kurtosis<T, double>(values), name);
        }
    }

    /// <summary>Checks a measure from -1 to 1 that is NaN where it is undefined.</summary>
    private static void AssertAssociation(ExactFraction? expected, double actual, double limit, string name)
    {
        if (expected is null)
        {
            Assert.True(double.IsNaN(actual), $"{name}: expected NaN, got {actual:R}.");
            return;
        }

        AssertClose(expected.Value, actual, 1L, limit * Step, name);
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

        // Near zero the representable values stop getting closer together, so a result can also be one of them out.
        var allowed = limit == 0.0 ? ExactFraction.Zero : (scale * limit) + double.Epsilon;
        var error = ExactFraction.Abs(actual - expected);

        Assert.False(
            error > allowed, $"{name}: expected {nearest:R}, got {actual:R}. Off by {error}, limit {allowed}.");
    }

    /// <summary>Pairs samples of one kind with samples of each kind in turn.</summary>
    private static void ForEachPair(SampleKind kind, Action<double[], double[], string> check)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var otherKind = (SampleKind)(seed % Enum.GetValues<SampleKind>().Length);
            var x = GeneratedSamples.Create(kind, seed);
            var y = GeneratedSamples.Create(otherKind, Samples + seed);
            var length = Math.Min(x.Length, y.Length);
            check(x[..length], y[..length], $"{kind} {seed} with {otherKind}");
        }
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
