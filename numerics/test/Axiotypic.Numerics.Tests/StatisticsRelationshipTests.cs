// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Checks relationships between results that hold for any sample, without knowing the right answer.
/// </summary>
public sealed class StatisticsRelationshipTests
{
    private const int Samples = 200;

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Kinds))]
    public void Quantiles_RiseWithTheProbability_AndStayInTheSample(SampleKind kind)
    {
        // Pairs of neighboring probabilities show a step back that a coarse grid would miss.
        double[] probabilities =
        [
            .. Enumerable.Range(0, 101).Select(i => i / 100.0)
                .SelectMany(p => new[] { p, Math.Min(Math.BitIncrement(p), 1.0) }),
        ];
        var quantiles = new double[probabilities.Length];

        ForEachSample(kind, (values, name) =>
        {
            foreach (var method in Enum.GetValues<QuantileMethod>())
            {
                SpanPrimitives.Quantiles<double>(values, probabilities, quantiles, method);

                Assert.True(quantiles[0] >= values.Min(), $"{name}, {method}: below the sample.");
                Assert.True(quantiles[^1] <= values.Max(), $"{name}, {method}: above the sample.");

                for (var i = 1; i < quantiles.Length; i++)
                {
                    Assert.True(
                        quantiles[i] >= quantiles[i - 1],
                        $"{name}, {method}: {quantiles[i]:R} at {probabilities[i]:R} follows {quantiles[i - 1]:R}.");
                }
            }
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Statistics_OfNegatedValues_AreMirrored(SampleKind kind)
    {
        ForEachSample(kind, (values, name) =>
        {
            var negated = Array.ConvertAll(values, v => -v);
            var summary = SpanPrimitives.Describe<double>(values);
            var mirrored = SpanPrimitives.Describe<double>(negated);

            // Rounding to nearest treats both signs alike, so these are exact.
            AssertSame(-summary.Mean, mirrored.Mean, name);
            AssertSame(summary.StandardDeviation, mirrored.StandardDeviation, name);
            AssertSame(-summary.Skewness, mirrored.Skewness, name);
            AssertSame(summary.Kurtosis, mirrored.Kurtosis, name);
            AssertSame(-summary.Median, mirrored.Median, name);
            AssertSame(-summary.Minimum, mirrored.Maximum, name);
        });
    }

    [Theory]
    [InlineData(SampleKind.Ordinary)]
    [InlineData(SampleKind.Tied)]
    [InlineData(SampleKind.Wide)]
    [InlineData(SampleKind.Offset)]
    [InlineData(SampleKind.Canceling)]
    [InlineData(SampleKind.Outlier)]
    public void Shape_IgnoresAChangeOfUnit(SampleKind kind)
    {
        ForEachSample(kind, (values, name) =>
        {
            foreach (var power in new[] { -900, -300, 1, 300, 900 })
            {
                // A power of two does not round, so neither the shape nor the correlation may change at all.
                var scaled = Array.ConvertAll(values, v => double.ScaleB(v, power));

                AssertSame(SpanPrimitives.Skewness<double>(values), SpanPrimitives.Skewness<double>(scaled), name);
                AssertSame(SpanPrimitives.Kurtosis<double>(values), SpanPrimitives.Kurtosis<double>(scaled), name);
                AssertSame(
                    SpanPrimitives.PearsonCorrelation<double>(values, [.. values.Order()]),
                    SpanPrimitives.PearsonCorrelation<double>(scaled, [.. values.Order()]),
                    name);
                AssertSame(
                    SpanPrimitives.DistanceCorrelation<double>(values, [.. values.Order()]),
                    SpanPrimitives.DistanceCorrelation<double>(scaled, [.. values.Order()]),
                    name);
                AssertSame(
                    SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(values, [.. values.Order()]),
                    SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(scaled, [.. values.Order()]),
                    name);
            }
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Quantiles_IgnoreTheOrderOfTheValues(SampleKind kind)
    {
        ForEachSample(kind, (values, name) =>
        {
            double[] reversed = [.. values.Reverse()];

            foreach (var method in Enum.GetValues<QuantileMethod>())
            {
                Assert.Equal(
                    Series.Create(values).Quantiles(5, method), Series.Create(reversed).Quantiles(5, method));
            }

            AssertSame(SpanPrimitives.Median<double>(values), SpanPrimitives.Median<double>(reversed), name);
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Correlations_FollowTheirRules(SampleKind kind)
    {
        var seed = Samples;

        ForEachSample(kind, (values, name) =>
        {
            double[] other = [.. Repeat(GeneratedSamples.Create(SampleKind.Ordinary, seed++)).Take(values.Length)];
            var negated = Array.ConvertAll(values, v => -v);

            // Cubing would overflow, and this keeps the order of any values.
            double[] ranks = Array.ConvertAll(values, v => (double)values.Count(w => w < v));

            var pearson = SpanPrimitives.PearsonCorrelation<double>(values, other);
            var spearman = SpanPrimitives.SpearmanCorrelation<double>(values, other);

            AssertSame(pearson, SpanPrimitives.PearsonCorrelation<double>(other, values), name);
            AssertSame(spearman, SpanPrimitives.SpearmanCorrelation<double>(other, values), name);
            AssertSame(-pearson, SpanPrimitives.PearsonCorrelation<double>(negated, other), name);
            AssertSame(-spearman, SpanPrimitives.SpearmanCorrelation<double>(negated, other), name);
            AssertSame(spearman, SpanPrimitives.SpearmanCorrelation<double>(ranks, other), name);

            var kendall = SpanPrimitives.KendallCorrelation<double>(values, other);

            AssertSame(kendall, SpanPrimitives.KendallCorrelation<double>(other, values), name);
            AssertSame(-kendall, SpanPrimitives.KendallCorrelation<double>(negated, other), name);
            AssertSame(kendall, SpanPrimitives.KendallCorrelation<double>(ranks, other), name);

            if (values.Distinct().Count() > 1)
            {
                Assert.InRange(pearson, -1.0, 1.0);
                Assert.InRange(spearman, -1.0, 1.0);
                AssertSame(1.0, SpanPrimitives.PearsonCorrelation<double>(values, values), name);
                AssertSame(-1.0, SpanPrimitives.SpearmanCorrelation<double>(values, negated), name);
                Assert.InRange(kendall, -1.0, 1.0);
                AssertSame(1.0, SpanPrimitives.KendallCorrelation<double>(values, values), name);
                AssertSame(-1.0, SpanPrimitives.KendallCorrelation<double>(values, negated), name);
            }
        });

        static IEnumerable<double> Repeat(double[] values)
        {
            return Enumerable.Repeat(values, 10).SelectMany(v => v);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Kurtosis_IsAtLeastWhatTheSkewnessRequires(SampleKind kind)
    {
        ForEachSample(kind, (values, name) =>
        {
            if (values.Distinct().Count() > 1)
            {
                // Pearson's inequality. Samples of two distinct values reach the limit.
                var skewness = SpanPrimitives.PopulationSkewness<double>(values);
                var kurtosis = SpanPrimitives.PopulationKurtosis<double>(values);
                var least = (skewness * skewness) - 2.0;

                var tolerance = (Math.Abs(least) + 1.0) * 1e-13;

                Assert.True(kurtosis >= least - tolerance, $"{name}: {kurtosis:R} < {least:R}.");
            }
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryForm_GivesTheSameResult(SampleKind kind)
    {
        ForEachSample(kind, (values, name) =>
        {
            var series = Series.Create(values);
            var streamed = values.Select(v => v);
            var summary = SpanPrimitives.Describe<double>(values);

            Assert.Equal(summary, series.Describe());

            AssertSame(summary.Mean, SpanPrimitives.Mean<double>(values), name);
            AssertSame(summary.Mean, series.Mean(), name);
            AssertSame(summary.Mean, Sequence.Mean(streamed), name);
            AssertSame(summary.StandardDeviation, SpanPrimitives.StandardDeviation<double>(values), name);
            AssertSame(summary.StandardDeviation, series.StandardDeviation(), name);
            AssertSame(summary.StandardDeviation, Sequence.StandardDeviation(streamed), name);
            AssertSame(summary.Median, SpanPrimitives.Median<double>(values), name);
            AssertSame(summary.LowerQuartile, SpanPrimitives.Quantile<double>(values, 0.25), name);
            AssertSame(summary.UpperQuartile, series.Quantile(0.75), name);
            AssertSame(summary.Skewness, SpanPrimitives.Skewness<double>(values), name);
            AssertSame(summary.Kurtosis, series.Kurtosis(), name);
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void DistanceCorrelations_IgnoreDirectionAndTheOrderOfTheVariables(SampleKind kind)
    {
        var seed = Samples;

        ForEachSample(kind, (values, name) =>
        {
            double[] other = GeneratedSamples.Create(SampleKind.Ordinary, seed++);
            var x = values.AsSpan(0, Math.Min(values.Length, other.Length)).ToArray();
            var y = other.AsSpan(0, x.Length).ToArray();
            var negated = Array.ConvertAll(x, v => -v);

            var plain = SpanPrimitives.DistanceCorrelation<double>(x, y);
            var corrected = SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(x, y);

            AssertSame(plain, SpanPrimitives.DistanceCorrelation<double>(y, x), name);
            AssertSame(plain, SpanPrimitives.DistanceCorrelation<double>(negated, y), name);
            AssertSame(corrected, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(y, x), name);
            AssertSame(corrected, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(negated, y), name);

            // The corrected form ignores how far away the smallest and the largest value are.
            double[] inner = [.. x.Order().Skip(1).SkipLast(1)];

            if (inner[0] != inner[^1])
            {
                Assert.InRange(plain, 0.0, 1.0);
                Assert.InRange(corrected, -1.0, 1.0);
                AssertSame(1.0, SpanPrimitives.DistanceCorrelation<double>(x, negated), name);
                AssertSame(1.0, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(x, negated), name);
            }
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AMissingValueAnywhere_MakesEveryStatisticMissing(SampleKind kind)
    {
        var seed = 0;

        ForEachSample(kind, (values, name) =>
        {
            double[] other = [.. values];
            values[seed++ % values.Length] = double.NaN;
            var summary = SpanPrimitives.Describe<double>(values);
            double[] results =
            [
                summary.Mean, summary.StandardDeviation, summary.Minimum, summary.LowerQuartile, summary.Median,
                summary.UpperQuartile, summary.Maximum, summary.Skewness, summary.Kurtosis,
                SpanPrimitives.Mean<double>(values),
                SpanPrimitives.Median<double>(values),
                SpanPrimitives.PopulationVariance<double>(values),
                SpanPrimitives.PopulationStandardDeviation<double>(values),
                SpanPrimitives.PearsonCorrelation<double>(values, other),
                SpanPrimitives.SpearmanCorrelation<double>(other, values),
                SpanPrimitives.KendallCorrelation<double>(other, values),
                SpanPrimitives.DistanceCorrelation<double>(values, other),
                SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>(other, values),
                SpanPrimitives.CorrelationRatio<double, double>(values, other),
                SpanPrimitives.CorrelationRatio<double, double>(other, values),
            ];

            Assert.Equal(values.Length, summary.Count);
            Assert.All(results, r => Assert.True(double.IsNaN(r), $"{name}: {r:R} is not NaN."));
        });
    }

    private static void AssertSame(double expected, double actual, string name)
    {
        Assert.True(expected.Equals(actual), $"{name}: expected {expected:R}, got {actual:R}.");
    }

    private static void ForEachSample(SampleKind kind, Action<double[], string> check)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            check(GeneratedSamples.Create(kind, seed), $"{kind} {seed}");
        }
    }
}
