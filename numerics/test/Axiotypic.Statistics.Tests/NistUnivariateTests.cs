// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.SignalProcessing;

namespace Axiotypic.Statistics;

public sealed class NistUnivariateTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("nist_univariate.json").GetProperty("cases");

    public static TheoryData<string> Datasets => ReferenceFile.Names(s_cases);

    [Fact]
    public void ReferenceCollectionContainsAllUnivariateDatasets()
    {
        Assert.Equal(9, Datasets.Count);
        Assert.Equal(8574, Datasets.Sum(row => Observations(row.Data).Length));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void MeanMatchesCertifiedValue(string name)
    {
        Check(name, "mean", Stats.Mean<double>(Observations(name)));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void StandardDeviationMatchesCertifiedValue(string name)
    {
        Check(name, "standardDeviation", Stats.StandardDeviation<double>(Observations(name)));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void AutocorrelationMatchesCertifiedValue(string name)
    {
        // NIST also centers on the mean of all n values and divides n - 1 products by n squares, so do not adjust.
        Check(name, "autocorrelation", Signal.Autocorrelation(Observations(name), maxLag: 1)[1]);
    }

    private static double[] Observations(string name)
    {
        return ReferenceFile.Doubles(ReferenceFile.Find(s_cases, name).GetProperty("y"));
    }

    private static void Check(string name, string statistic, double actual)
    {
        var entry = ReferenceFile.Find(s_cases, name).GetProperty(statistic);
        var certified = entry.GetProperty("certified").GetDouble();

        // nist_univariate.py sets the required digits from the data, not from our results.
        var required = entry.GetProperty("digits").GetInt32();

        // The log relative error counts the correct digits. An exact match gives infinity.
        var digits = -Math.Log10(Math.Abs((actual - certified) / certified));
        Assert.True(digits >= required,
            $"{name} {statistic}: {digits:F2} correct digits, {required} required. "
            + $"NIST certifies {certified:R}, got {actual:R}.");
    }
}
