// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Compares lags, changes and rolling statistics with the pandas results in <c>../Axiotypic.Numerics.Tests/ReferenceValues/time_series.json</c>.
/// </summary>
public sealed class TimeSeriesReferenceTests
{
    // pandas subtracts one from a ratio, so its rounding error grows with the ratio.
    private const double ChangeTolerance = 1e-15;

    // pandas updates running sums, so the error of a variance depends on the largest one. The script requires pandas to
    // agree with NumPy to the same tolerances.
    private const double VarianceTolerance = 1e-13;
    private const double CorrelationTolerance = 1e-12;

    private static readonly JsonElement s_series = ReferenceFile.Load("time_series.json").GetProperty("series");

    public static TheoryData<string> Names => ReferenceFile.Names(s_series);

    [Theory]
    [MemberData(nameof(Names))]
    public void LagsAndChanges_MatchPandas(string name)
    {
        var entry = ReferenceFile.Find(s_series, name);
        var x = Read(entry, "x");

        foreach (var expected in entry.GetProperty("changes").EnumerateArray())
        {
            var rows = expected.GetProperty("rows").GetInt32();

            AssertClose(Read(expected, "lag"), x.Lag(rows), static _ => 0);
            AssertClose(Read(expected, "difference"), x.Difference(rows), static _ => 0);
            AssertClose(
                Read(expected, "relativeChange"),
                x.RelativeChange(rows),
                static change => (Math.Abs(change) + 1) * ChangeTolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void RollingStatistics_MatchPandas(string name)
    {
        var entry = ReferenceFile.Find(s_series, name);
        var x = Read(entry, "x");
        var y = Read(entry, "y");

        foreach (var expected in entry.GetProperty("rolling").EnumerateArray())
        {
            var window = expected.GetProperty("window").GetInt32();
            var variances = Read(expected, "variance");
            var largest = variances.ToArray().Where(double.IsFinite).DefaultIfEmpty().Max();

            AssertClose(variances, x.RollingVariance(window), _ => largest * VarianceTolerance);
            AssertClose(Read(expected, "correlation"), x.RollingCorrelation(y, window), static _ => CorrelationTolerance);
        }
    }

    private static Series<double> Read(JsonElement entry, string property)
    {
        double[] values =
        [
            .. entry.GetProperty(property).EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.Null ? double.NaN : e.GetDouble()),
        ];

        return Series.Create(values, property);
    }

    private static void AssertClose(Series<double> expected, Series<double> actual, Func<double, double> tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            if (double.IsNaN(expected[i]))
            {
                Assert.True(double.IsNaN(actual[i]), $"Row {i} should be missing.");
            }
            else
            {
                Assert.Equal(expected[i], actual[i], tolerance(expected[i]));
            }
        }
    }
}
