// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Compares the statistics of ordered categories with the Python results in
/// <c>../Axiotypic.Numerics.Tests/ReferenceValues/categories.json</c>, which <c>../Axiotypic.Numerics.Tests/ReferenceValues/generate.py</c> writes. The codes, counts,
/// minimum and maximum are from an ordered pandas categorical, and the quantiles are NumPy's
/// <c>inverted_cdf</c> quantiles of its codes.
/// </summary>
public sealed class CategoryReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("categories.json");

    public static TheoryData<string> Samples => ReferenceFile.Names(s_reference.GetProperty("samples"));

    [Fact]
    public void TheReference_HasSamplesWithAndWithoutMissingValues()
    {
        var samples = s_reference.GetProperty("samples").EnumerateArray().ToArray();

        Assert.True(samples.Length >= 18);
        Assert.Contains(samples, sample => sample.TryGetProperty("quantiles", out _));
        Assert.Contains(samples, sample => !sample.TryGetProperty("quantiles", out _));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void CodesAndCounts_MatchPandas(string name)
    {
        var sample = ReferenceFile.Find(s_reference.GetProperty("samples"), name);
        var series = CreateSeries(sample);

        int?[] expectedCodes = [.. sample.GetProperty("codes").EnumerateArray().Select(
            code => code.ValueKind == JsonValueKind.Null ? (int?)null : code.GetInt32())];
        int[] expectedCounts = [.. sample.GetProperty("counts").EnumerateArray().Select(count => count.GetInt32())];

        Assert.Equal(expectedCodes, Codes(series.CategoryCodes()));
        Assert.Equal(expectedCodes, Codes(series.AsReadOnly().CategoryCodes()));
        Assert.Equal(expectedCounts, series.CategoryCounts());
        Assert.Equal(expectedCounts, series.AsReadOnly().CategoryCounts());

        // The counts do not need the order, and an unordered set lists these categories as given.
        var categories = series.Categories.ToArray();
        var nominal = series.WithCategories(new CategorySet<NaValue<string>>(categories));
        var listed = nominal.Categories.ToArray();
        var nominalCounts = nominal.CategoryCounts();

        for (var i = 0; i < categories.Length; i++)
        {
            Assert.Equal(expectedCounts[i], nominalCounts[Array.IndexOf(listed, categories[i])]);
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void MinimumMaximumAndQuantiles_MatchPandasAndNumPy(string name)
    {
        var sample = ReferenceFile.Find(s_reference.GetProperty("samples"), name);
        var series = CreateSeries(sample);
        var probabilities = ReferenceFile.Doubles(s_reference.GetProperty("probabilities"));

        if (!sample.TryGetProperty("quantiles", out var quantiles))
        {
            // The sample has a missing value, which makes each statistic missing.
            Assert.True(series.CategoryMin().IsNa);
            Assert.True(series.CategoryMax().IsNa);
            Assert.True(series.CategoryMedian().IsNa);
            Assert.All(probabilities, probability => Assert.True(series.CategoryQuantile(probability).IsNa));
            return;
        }

        Assert.Equal(sample.GetProperty("minimum").GetString(), series.CategoryMin().Value);
        Assert.Equal(sample.GetProperty("maximum").GetString(), series.CategoryMax().Value);
        Assert.Equal(sample.GetProperty("median").GetString(), series.CategoryMedian().Value);
        Assert.Equal(sample.GetProperty("median").GetString(), series.AsReadOnly().CategoryMedian().Value);

        // The same statistics for a plain string series, which has no missing value to return.
        var plain = Series.Create(
            [.. series.Select(value => value.Value)],
            "sample",
            new CategorySet<string>(series.Categories.Select(category => category.Value), ordered: true));
        Assert.Equal(sample.GetProperty("minimum").GetString(), plain.CategoryMin());
        Assert.Equal(sample.GetProperty("maximum").GetString(), plain.CategoryMax());

        Assert.Equal(probabilities.Length, quantiles.GetArrayLength());

        for (var i = 0; i < probabilities.Length; i++)
        {
            Assert.Equal(quantiles[i].GetString(), series.CategoryQuantile(probabilities[i]).Value);
            Assert.Equal(quantiles[i].GetString(), plain.CategoryQuantile(probabilities[i]));
        }
    }

    private static int?[] Codes(Series<NaInt<int>> codes)
    {
        return [.. codes.Select(code => code.IsNa ? (int?)null : (int)code)];
    }

    private static Series<NaValue<string>> CreateSeries(JsonElement sample)
    {
        var categories = sample.GetProperty("categories").EnumerateArray()
            .Select(category => (NaValue<string>)category.GetString()!);
        NaValue<string>[] values = [.. sample.GetProperty("values").EnumerateArray().Select(
            value => value.ValueKind == JsonValueKind.Null ? NaValue<string>.Na : (NaValue<string>)value.GetString()!)];

        return Series.Create(values, "sample", new CategorySet<NaValue<string>>(categories, ordered: true));
    }
}
