// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares the statistics with the Python results in <c>ReferenceValues/statistics.json</c>, which
/// <c>generate.py</c> beside it writes.
/// </summary>
public sealed class StatisticsReferenceTests
{
    // Relative to the expected value. AssertClose takes the larger of that and one.
    private const double Tolerance = 1e-12;

    private static readonly JsonElement s_reference = ReferenceFile.Load("statistics.json");

    private static readonly Dictionary<string, QuantileMethod> s_methods = new()
    {
        ["linear"] = QuantileMethod.Linear,
        ["inverted_cdf"] = QuantileMethod.InvertedCdf,
        ["averaged_inverted_cdf"] = QuantileMethod.AveragedInvertedCdf,
        ["closest_observation"] = QuantileMethod.ClosestObservation,
        ["interpolated_inverted_cdf"] = QuantileMethod.InterpolatedInvertedCdf,
        ["hazen"] = QuantileMethod.Hazen,
        ["weibull"] = QuantileMethod.Weibull,
        ["median_unbiased"] = QuantileMethod.MedianUnbiased,
        ["normal_unbiased"] = QuantileMethod.NormalUnbiased,
    };

    public static TheoryData<string> Samples => ReferenceFile.Names(s_reference.GetProperty("samples"));

    public static TheoryData<string> Pairs => ReferenceFile.Names(s_reference.GetProperty("pairs"));

    public static TheoryData<string> WholeNumberSamples => ["one_to_four", "one_to_ten", "ties"];

    [Fact]
    public void EveryQuantileMethodHasReferenceValues()
    {
        Assert.Equal(Enum.GetValues<QuantileMethod>(), s_methods.Values.Order());
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void SumsAndMeans_MatchPython(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));
        var series = Series.Create(values);

        var sum = sample.GetProperty("sum").GetDouble();
        AssertRelative(
            sum, SpanPrimitives.SumChecked<double>(values), series.Sum(), Sequence.SumChecked(Lazy(values)));

        foreach (var compensation in Enum.GetValues<SummationCompensation>())
        {
            AssertRelative(
                sum,
                SpanPrimitives.SumChecked<double>(values, compensation),
                Sequence.SumChecked(Lazy(values), compensation));
        }

        AssertRelative(
            sample.GetProperty("mean").GetDouble(),
            SpanPrimitives.Mean<double>(values),
            series.Mean(),
            Sequence.Mean(Lazy(values)));

        // These two are recorded only for samples of positive values.
        if (sample.GetProperty("geometricMean") is { ValueKind: JsonValueKind.Number } geometric)
        {
            AssertRelative(
                geometric.GetDouble(),
                SpanPrimitives.GeometricMean<double>(values),
                series.GeometricMean(),
                Sequence.GeometricMean(Lazy(values)));
            AssertRelative(
                sample.GetProperty("harmonicMean").GetDouble(),
                SpanPrimitives.HarmonicMean<double>(values),
                series.HarmonicMean(),
                Sequence.HarmonicMean(Lazy(values)));
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void MedianAndMode_MatchNumPy(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));
        var series = Series.Create(values);

        AssertRelative(
            sample.GetProperty("median").GetDouble(), SpanPrimitives.Median<double>(values), series.Median());

        // The mode is recorded only where one value is the most frequent.
        if (sample.GetProperty("mode") is { ValueKind: JsonValueKind.Number } mode)
        {
            Assert.Equal(mode.GetDouble(), SpanPrimitives.Mode<double>(values));
            Assert.Equal(mode.GetDouble(), series.Mode());
            Assert.Equal(mode.GetDouble(), Sequence.Mode(Lazy(values)));
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void VariancesAndStandardDeviations_MatchNumPy(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));
        var series = Series.Create(values);

        AssertRelative(
            sample.GetProperty("variance").GetDouble(),
            SpanPrimitives.Variance<double>(values),
            series.Variance(),
            Sequence.Variance(Lazy(values)));
        AssertRelative(
            sample.GetProperty("populationVariance").GetDouble(),
            SpanPrimitives.PopulationVariance<double>(values),
            series.PopulationVariance(),
            Sequence.PopulationVariance(Lazy(values)));
        AssertRelative(
            sample.GetProperty("standardDeviation").GetDouble(),
            SpanPrimitives.StandardDeviation<double>(values),
            series.StandardDeviation(),
            Sequence.StandardDeviation(Lazy(values)));
        AssertRelative(
            sample.GetProperty("populationStandardDeviation").GetDouble(),
            SpanPrimitives.PopulationStandardDeviation<double>(values),
            series.PopulationStandardDeviation(),
            Sequence.PopulationStandardDeviation(Lazy(values)));
    }

    [Theory]
    [MemberData(nameof(WholeNumberSamples))]
    public void Statistics_OfWholeNumbers_MatchPython(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));

        AssertWholeNumbers(sample, Array.ConvertAll(values, v => (int)v));
        AssertWholeNumbers(sample, Array.ConvertAll(values, v => (NaInt<int>)(int)v));
        AssertWholeNumbers(sample, Array.ConvertAll(values, v => (NaFloat<double>)v));
        AssertWholeNumbers(sample, Array.ConvertAll(values, v => (decimal)v));
        AssertWholeNumbers(sample, Array.ConvertAll(values, v => (Half)v));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Quantiles_MatchNumPy(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));
        var probabilities = ReferenceFile.Doubles(s_reference.GetProperty("probabilities"));
        var references = sample.GetProperty("quantiles").EnumerateObject().ToArray();

        Assert.Equal(s_methods.Count, references.Length);

        foreach (var reference in references)
        {
            var method = s_methods[reference.Name];
            var expected = ReferenceFile.Doubles(reference.Value);
            var actual = Series.Create(values).Quantiles(probabilities, method);

            for (var i = 0; i < expected.Length; i++)
            {
                // The samples reach 1e120, so the tolerance follows the size of the expected value.
                Assert.True(
                    Math.Abs(expected[i] - actual[i]) <= Tolerance * Math.Abs(expected[i]),
                    $"{method} at {probabilities[i]}: expected {expected[i]:R}, got {actual[i]:R}.");
                Assert.Equal(actual[i], SpanPrimitives.Quantile<double>(values, probabilities[i], method));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void SkewnessAndKurtosis_MatchSciPy(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));

        AssertClose(sample.GetProperty("skewness").GetDouble(), SpanPrimitives.Skewness<double>(values));
        AssertClose(
            sample.GetProperty("populationSkewness").GetDouble(), SpanPrimitives.PopulationSkewness<double>(values));
        AssertClose(sample.GetProperty("kurtosis").GetDouble(), SpanPrimitives.Kurtosis<double>(values));
        AssertClose(
            sample.GetProperty("populationKurtosis").GetDouble(), SpanPrimitives.PopulationKurtosis<double>(values));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Describe_MatchesNumPyAndSciPy(string name)
    {
        var sample = Find("samples", name);
        var values = ReferenceFile.Doubles(sample.GetProperty("values"));

        var summary = Series.Create(values).Describe();

        Assert.Equal(values.Length, summary.Count);
        Assert.Equal(values.Min(), summary.Minimum);
        Assert.Equal(values.Max(), summary.Maximum);

        var mean = sample.GetProperty("mean").GetDouble();
        var deviation = sample.GetProperty("standardDeviation").GetDouble();
        Assert.Equal(1.0, summary.Mean / mean, Tolerance);
        Assert.Equal(1.0, summary.StandardDeviation / deviation, Tolerance);

        Assert.Equal(SpanPrimitives.Quantile<double>(values, 0.25), summary.LowerQuartile);
        Assert.Equal(SpanPrimitives.Quantile<double>(values, 0.5), summary.Median);
        Assert.Equal(SpanPrimitives.Quantile<double>(values, 0.75), summary.UpperQuartile);
        Assert.Equal(SpanPrimitives.Skewness<double>(values), summary.Skewness);
        Assert.Equal(SpanPrimitives.Kurtosis<double>(values), summary.Kurtosis);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Correlations_MatchSciPy(string name)
    {
        var pair = Find("pairs", name);
        var x = Series.Create(ReferenceFile.Doubles(pair.GetProperty("x")));
        var y = Series.Create(ReferenceFile.Doubles(pair.GetProperty("y")));

        AssertClose(pair.GetProperty("pearson").GetDouble(), x.PearsonCorrelation(y));
        AssertClose(pair.GetProperty("pearson").GetDouble(), y.PearsonCorrelation(x));
        AssertClose(pair.GetProperty("spearman").GetDouble(), x.SpearmanCorrelation(y));
        AssertClose(pair.GetProperty("spearman").GetDouble(), y.SpearmanCorrelation(x));
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.Equal(expected, actual, Tolerance * Math.Max(1.0, Math.Abs(expected)));
    }

    private static void AssertWholeNumbers<T>(JsonElement sample, T[] values)
        where T : struct, INumber<T>
    {
        AssertRelative(
            sample.GetProperty("sum").GetDouble(), SpanPrimitives.SumChecked<T, double>((ReadOnlySpan<T>)values));
        AssertRelative(sample.GetProperty("mean").GetDouble(), SpanPrimitives.Mean<T, double>(values));
        AssertRelative(
            sample.GetProperty("geometricMean").GetDouble(), SpanPrimitives.GeometricMean<T, double>(values));
        AssertRelative(sample.GetProperty("harmonicMean").GetDouble(), SpanPrimitives.HarmonicMean<T, double>(values));
        AssertRelative(sample.GetProperty("median").GetDouble(), SpanPrimitives.Median<T, double>(values));
        AssertRelative(sample.GetProperty("variance").GetDouble(), SpanPrimitives.Variance<T, double>(values));
        AssertRelative(
            sample.GetProperty("populationVariance").GetDouble(), SpanPrimitives.PopulationVariance<T, double>(values));
        AssertRelative(
            sample.GetProperty("standardDeviation").GetDouble(), SpanPrimitives.StandardDeviation<T, double>(values));
        AssertRelative(
            sample.GetProperty("populationStandardDeviation").GetDouble(),
            SpanPrimitives.PopulationStandardDeviation<T, double>(values));
    }

    /// <summary>Compares each result with the expected value, relative to its size.</summary>
    private static void AssertRelative(double expected, params ReadOnlySpan<double> results)
    {
        foreach (var actual in results)
        {
            Assert.Equal(expected, actual, Tolerance * Math.Abs(expected));
        }
    }

    private static JsonElement Find(string property, string name)
    {
        return ReferenceFile.Find(s_reference.GetProperty(property), name);
    }

    private static IEnumerable<T> Lazy<T>(T[] values)
    {
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
