// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the matrices of <see cref="ColumnStatistics"/> with pandas and SciPy. The expected values come from
/// <c>ReferenceValues/columns.py</c>.
/// </summary>
public sealed class ColumnStatisticsReferenceTests
{
    private const double Tolerance = 1e-12;

    // The regressions in the script lose the digits that columns lose by nearly determining each other.
    private const double PartialTolerance = 1e-9;

    private static readonly JsonElement s_reference = ReferenceFile.Load("columns.json");

    public static TheoryData<string> Tables => ReferenceFile.Names(s_reference.GetProperty("tables"));

    [Theory]
    [MemberData(nameof(Tables))]
    public void Covariance_MatchesPandas(string name)
    {
        var table = LoadTable(name, out var entry);
        var expected = ReferenceFile.Doubles(entry.GetProperty("covariance"));
        var actual = ColumnStatistics.CovarianceMatrix(table);
        var count = (int)table.Lengths[1];

        for (var i = 0; i < expected.Length; i++)
        {
            var scale = Math.Sqrt(expected[i / count * (count + 1)] * expected[i % count * (count + 1)]);
            Assert.Equal(expected[i] / scale, actual[i / count, i % count] / scale, Tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void Correlations_MatchPandas(string name)
    {
        var table = LoadTable(name, out var entry);
        AssertMatches(entry, "pearson", ColumnStatistics.CorrelationMatrix(table), Tolerance);
        AssertMatches(
            entry, "spearman", ColumnStatistics.CorrelationMatrix(table, CorrelationMethod.Spearman), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void PartialCorrelations_MatchTheResidualsOfSciPy(string name)
    {
        var table = LoadTable(name, out var entry);
        AssertMatches(entry, "partialPearson", ColumnStatistics.PartialCorrelationMatrix(table), PartialTolerance);
        AssertMatches(
            entry,
            "partialSpearman",
            ColumnStatistics.PartialCorrelationMatrix(table, CorrelationMethod.Spearman),
            PartialTolerance);
    }

    private static void AssertMatches(JsonElement entry, string property, NumericMatrix<double> actual, double tolerance)
    {
        var expected = ReferenceFile.Doubles(entry.GetProperty(property));
        var count = actual.ColumnCount;
        Assert.Equal(expected.Length, actual.RowCount * count);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i / count, i % count], tolerance);
        }
    }

    private static ReadOnlyTensorSpan<double> LoadTable(string name, out JsonElement entry)
    {
        entry = ReferenceFile.Find(s_reference.GetProperty("tables"), name);
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var columns = entry.GetProperty("columnCount").GetInt32();
        return new ReadOnlyTensorSpan<double>(values, [values.Length / columns, columns]);
    }
}
