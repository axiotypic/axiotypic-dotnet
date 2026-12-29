// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the measures of association in a table of counts with SciPy and mpmath. The expected values come from
/// <c>ReferenceValues/contingency_tables.py</c>.
/// </summary>
public sealed class ContingencyTableReferenceTests
{
    // SciPy rounds many times. mpmath rounds only its result.
    private const double Tolerance = 1e-14;

    private static readonly JsonElement s_reference = ReferenceFile.Load("contingency_tables.json");

    public static TheoryData<string> Tables => ReferenceFile.Names(s_reference.GetProperty("tables"));

    public static TheoryData<string> Rectangles => ReferenceFile.Names(s_reference.GetProperty("rectangles"));

    [Theory]
    [MemberData(nameof(Tables))]
    public void Association_MatchesSciPyAndMpmath(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("tables"), name);
        var counts = ReferenceFile.Doubles(entry.GetProperty("counts"));
        var rows = entry.GetProperty("rowCount").GetInt32();
        var table = new ReadOnlyTensorSpan<double>(counts, [rows, counts.Length / rows]);

        var information = entry.GetProperty("mutualInformation").GetDouble();
        Assert.Equal(
            information, ContingencyTableStatistics.MutualInformation(table), Tolerance * information);
        Assert.Equal(
            entry.GetProperty("polychoric").GetDouble(),
            ContingencyTableStatistics.PolychoricCorrelation(table),
            Tolerance);

        if (entry.TryGetProperty("cramersV", out var expected))
        {
            Assert.Equal(expected.GetDouble(), ContingencyTableStatistics.CramersV(table), Tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Rectangles))]
    public void NormalRectangle_KeepsItsDigits(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("rectangles"), name);
        var limits = entry.GetProperty("limits").EnumerateArray()
            .Select((limit, i) => limit.ValueKind == JsonValueKind.Null
                ? (i % 2 == 0 ? double.NegativeInfinity : double.PositiveInfinity)
                : limit.GetDouble())
            .ToArray();
        var z = Math.Atanh(entry.GetProperty("correlation").GetDouble());
        var expected = entry.GetProperty("probability").GetDouble();

        var slope = entry.GetProperty("slope").GetDouble();

        // A limit of 2 on both sides makes the exponent of the smallest about 90, and the correlation of 0.9999
        // multiplies any rounding of the limits by up to 70.
        AssertMatches(new NormalRectangle(limits[0], limits[1], limits[2], limits[3]));
        AssertMatches(new NormalRectangle(limits[2], limits[3], limits[0], limits[1]));

        void AssertMatches(NormalRectangle rectangle)
        {
            var (value, exponent) = rectangle.GetProbability(z);
            Assert.Equal(expected, value * Math.Exp(exponent), 1e-13 * expected);
            Assert.Equal(slope, rectangle.GetSlopeOfLogProbability(z), 1e-13 * (1.0 + Math.Abs(slope)));
        }
    }
}
