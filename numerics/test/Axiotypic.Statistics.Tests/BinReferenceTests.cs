// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares bins with the pandas intervals in <c>../Axiotypic.Numerics.Tests/ReferenceValues/bins.json</c>, which
/// <c>bins.py</c> in the same directory writes. A code is the position of an interval, and null stands for a missing value
/// or one outside the edges.
/// </summary>
public sealed class BinReferenceTests
{
    private static readonly JsonElement s_samples = ReferenceFile.Load("bins.json").GetProperty("samples");
    private static readonly ColumnRef<double> s_value = Col.Named<double>("value");
    private static readonly ColumnRef<NaValue<string>> s_bin = Col.Named<NaValue<string>>("bin");

    public static TheoryData<string> Samples => ReferenceFile.Names(s_samples);

    [Theory]
    [MemberData(nameof(Samples))]
    public void PositionsBetweenGivenEdgesMatchPandas(string name)
    {
        var sample = ReferenceFile.Find(s_samples, name);
        var values = Values(sample);
        var edges = ReferenceFile.Doubles(sample.GetProperty("edges"));
        foreach (var side in Enum.GetValues<ClosedSide>())
        {
            var key = side == ClosedSide.Left ? "left" : "right";
            Assert.Equal(Codes(sample.GetProperty(key + "Open")), Codes(values, NumericBins.FromEdges(edges, side, openEnds: true)));

            // pandas marks a value outside the edges as missing. Here it is an error.
            var expected = Codes(sample.GetProperty(key));
            var closed = NumericBins.FromEdges(edges, side);
            var outside = 0;
            for (var i = 0; i < values.Length; i++)
            {
                if (expected[i] is null && !double.IsNaN(values[i]))
                {
                    outside++;
                    Assert.Throws<InvalidOperationException>(() => Codes([values[i]], closed));
                }
                else
                {
                    Assert.Equal([expected[i]], Codes([values[i]], closed));
                }
            }

            Assert.InRange(outside, 1, values.Length - 1);
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void QuantileGroupsMatchPandas(string name)
    {
        var sample = ReferenceFile.Find(s_samples, name);
        var values = Values(sample);
        var series = Series.Create(values, "value");
        foreach (var expected in sample.GetProperty("quantiles").EnumerateArray())
        {
            var groups = expected.GetProperty("groups").GetInt32();
            var count = expected.GetProperty("count").GetInt32();
            var side = expected.GetProperty("right").GetBoolean() ? ClosedSide.Right : ClosedSide.Left;
            if (count == 1)
            {
                Assert.Throws<ArgumentException>("series", () => series.CreateQuantileBins(groups, side, allowFewer: true));
                continue;
            }

            var bins = series.CreateQuantileBins(groups, side, allowFewer: true);
            Assert.Equal(count, bins.Count);
            Assert.Equal(Codes(expected.GetProperty("codes")), Codes(values, bins));
            if (count < groups)
            {
                Assert.Throws<ArgumentException>("groups", () => series.CreateQuantileBins(groups, side));
            }
            else
            {
                Assert.Equal(bins.Edges, series.CreateQuantileBins(groups, side).Edges);
            }
        }
    }

    private static double[] Values(JsonElement sample) =>
        [.. sample.GetProperty("values").EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble())];

    private static int?[] Codes(JsonElement codes) =>
        [.. codes.EnumerateArray().Select(code => code.ValueKind == JsonValueKind.Null ? (int?)null : code.GetInt32())];

    private static int?[] Codes(double[] values, NumericBins bins)
    {
        var column = (ReadOnlySeries<NaValue<string>>)DataFrame.Create(Series.Create(values, "value"))
            .WithColumn(s_value.Bin(s_bin, bins)).Column(s_bin);
        return Array.ConvertAll(column.CategoryCodes().ToArray(), code => code.IsNa ? (int?)null : (int)code);
    }
}
