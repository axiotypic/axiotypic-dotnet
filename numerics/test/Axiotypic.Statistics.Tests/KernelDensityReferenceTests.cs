// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares density curves with SciPy and NumPy. The expected values come from <c>ReferenceValues/kernel_density.py</c>.
/// </summary>
public sealed class KernelDensityReferenceTests
{
    // A value 1e4 from zero leaves a position 12 digits after the point, and a height changes by up to 0.7 of that.
    private const double Tolerance = 1e-10;

    private static readonly JsonElement s_cases = ReferenceFile.Load("kernel_density.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Cases))]
    public void Heights_MatchSciPyAtAFixedBandwidth(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        var points = ReferenceFile.Doubles(entry.GetProperty("points"));
        var curve = Estimate(entry, new KernelDensityOptions
        {
            Bandwidth = entry.GetProperty("bandwidth").GetDouble(),
            Lower = Limit(entry, "lower", double.NegativeInfinity),
            Upper = Limit(entry, "upper", double.PositiveInfinity),
            PointCount = points.Length,
        });

        Assert.Equal(points, curve.Points.ToArray(), (x, y) => Math.Abs(x - y) <= Tolerance);
        Assert.Equal(
            ReferenceFile.Doubles(entry.GetProperty("heights")), curve.Heights.ToArray(),
            (x, y) => Math.Abs(x - y) <= Tolerance);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Rules_MatchNumPyAndSciPy(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);

        Assert.Equal(
            entry.GetProperty("silverman").GetDouble(),
            Estimate(entry, new KernelDensityOptions { Rule = BandwidthRule.Silverman }).Bandwidth, Tolerance);
        Assert.Equal(
            entry.GetProperty("normalReference").GetDouble(),
            Estimate(entry, new KernelDensityOptions { Rule = BandwidthRule.NormalReference }).Bandwidth, Tolerance);

        // This rule moves the values to a grid, and the script does not.
        var expected = entry.GetProperty("sheatherJones").GetDouble();
        Assert.Equal(
            expected, Estimate(entry, new KernelDensityOptions { Rule = BandwidthRule.SheatherJones }).Bandwidth,
            1e-5 * expected);
    }

    private static DensityCurve Estimate(JsonElement entry, KernelDensityOptions options)
    {
        var sample = ReferenceFile.Doubles(entry.GetProperty("sample"));
        var weights = entry.GetProperty("weights");
        return weights.ValueKind == JsonValueKind.Null
            ? KernelDensity.Estimate(sample, options)
            : KernelDensity.Estimate(sample, ReferenceFile.Doubles(weights), options);
    }

    private static double Limit(JsonElement entry, string name, double otherwise)
    {
        var limit = entry.GetProperty(name);
        return limit.ValueKind == JsonValueKind.Null ? otherwise : limit.GetDouble();
    }
}
