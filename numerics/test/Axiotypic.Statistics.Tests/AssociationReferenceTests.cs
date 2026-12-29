// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the measures of association with SciPy and NumPy. The expected values come from
/// <c>../Axiotypic.Numerics.Tests/ReferenceValues/association.py</c>.
/// </summary>
public sealed class AssociationReferenceTests
{
    // The same limit as for the other correlations.
    private const double Tolerance = 1e-12;

    private static readonly JsonElement s_reference = ReferenceFile.Load("association.json");

    public static TheoryData<string> Pairs => ReferenceFile.Names(s_reference.GetProperty("pairs"));

    public static TheoryData<string> Groups => ReferenceFile.Names(s_reference.GetProperty("groups"));

    [Theory]
    [MemberData(nameof(Pairs))]
    public void KendallCorrelation_MatchesSciPy(string name)
    {
        var (x, y, pair) = LoadPair(name);
        var expected = pair.GetProperty("kendall").GetDouble();

        Assert.Equal(expected, x.KendallCorrelation(y), Tolerance);
        Assert.Equal(expected, y.KendallCorrelation(x), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void DistanceCorrelations_MatchNumPy(string name)
    {
        var (x, y, pair) = LoadPair(name);
        var plain = pair.GetProperty("distance").GetDouble();
        var corrected = pair.GetProperty("correctedSquare").GetDouble();

        Assert.Equal(plain, x.DistanceCorrelation(y), Tolerance);
        Assert.Equal(plain, y.DistanceCorrelation(x), Tolerance);
        Assert.Equal(corrected, x.BiasCorrectedSquaredDistanceCorrelation(y), Tolerance);
        Assert.Equal(corrected, y.BiasCorrectedSquaredDistanceCorrelation(x), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public void CorrelationRatio_MatchesSciPy(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("groups"), name);
        var labels = Array.ConvertAll(ReferenceFile.Doubles(entry.GetProperty("labels")), v => (int)v);
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));

        var expected = entry.GetProperty("ratio").GetDouble();

        Assert.Equal(expected, Stats.CorrelationRatio(labels, values), Tolerance);
    }

    private static (Series<double> X, Series<double> Y, JsonElement Pair) LoadPair(string name)
    {
        var pair = ReferenceFile.Find(s_reference.GetProperty("pairs"), name);
        return (
            Series.Create(ReferenceFile.Doubles(pair.GetProperty("x"))),
            Series.Create(ReferenceFile.Doubles(pair.GetProperty("y"))),
            pair);
    }
}
