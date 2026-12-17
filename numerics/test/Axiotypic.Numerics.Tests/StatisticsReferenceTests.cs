// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares the statistics with the NumPy and SciPy results in <c>ReferenceValues/statistics.json</c>, which
/// <c>generate.py</c> beside it writes.
/// </summary>
public sealed class StatisticsReferenceTests
{
    // Relative to the larger of the expected value and one.
    private const double Tolerance = 1e-12;

    private static readonly JsonElement s_reference = JsonElement.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "statistics.json")));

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

    public static TheoryData<string> Samples => Names("samples");

    public static TheoryData<string> Pairs => Names("pairs");

    [Fact]
    public void EveryQuantileMethodHasReferenceValues()
    {
        Assert.Equal(Enum.GetValues<QuantileMethod>(), s_methods.Values.Order());
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Quantiles_MatchNumPy(string name)
    {
        var sample = Find("samples", name);
        var values = Doubles(sample.GetProperty("values"));
        var probabilities = Doubles(s_reference.GetProperty("probabilities"));
        var references = sample.GetProperty("quantiles").EnumerateObject().ToArray();

        Assert.Equal(s_methods.Count, references.Length);

        foreach (var reference in references)
        {
            var method = s_methods[reference.Name];
            var expected = Doubles(reference.Value);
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
        var values = Doubles(sample.GetProperty("values"));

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
        var values = Doubles(sample.GetProperty("values"));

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
        var x = Series.Create(Doubles(pair.GetProperty("x")));
        var y = Series.Create(Doubles(pair.GetProperty("y")));

        AssertClose(pair.GetProperty("pearson").GetDouble(), x.PearsonCorrelation(y));
        AssertClose(pair.GetProperty("pearson").GetDouble(), y.PearsonCorrelation(x));
        AssertClose(pair.GetProperty("spearman").GetDouble(), x.SpearmanCorrelation(y));
        AssertClose(pair.GetProperty("spearman").GetDouble(), y.SpearmanCorrelation(x));
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.Equal(expected, actual, Tolerance * Math.Max(1.0, Math.Abs(expected)));
    }

    private static TheoryData<string> Names(string property)
    {
        return [.. s_reference.GetProperty(property).EnumerateArray().Select(e => e.GetProperty("name").GetString()!)];
    }

    private static JsonElement Find(string property, string name)
    {
        return s_reference.GetProperty(property).EnumerateArray()
            .Single(e => e.GetProperty("name").GetString() == name);
    }

    private static double[] Doubles(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(e => e.GetDouble())];
    }
}
