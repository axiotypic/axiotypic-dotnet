// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Integration;

public sealed class IntegrationReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("integration.json");

    public static TheoryData<string> SampleCases => ReferenceFile.Names(s_data.GetProperty("samples"));

    public static TheoryData<string> Integrals => ReferenceFile.Names(s_data.GetProperty("integrals"));

    public static TheoryData<string> BreakpointIntegrals =>
        ReferenceFile.Names(s_data.GetProperty("breakpointIntegrals"));

    public static TheoryData<string> SingularIntegrals =>
        ReferenceFile.Names(s_data.GetProperty("singularIntegrals"));

    public static TheoryData<int> Orders =>
        [.. s_data.GetProperty("legendre").EnumerateArray().Select(e => e.GetProperty("order").GetInt32())];

    public static TheoryData<int> HermiteOrders =>
        [.. s_data.GetProperty("hermite").EnumerateArray().Select(e => e.GetProperty("order").GetInt32())];

    [Theory]
    [MemberData(nameof(SampleCases))]
    public void SampledRulesMatchSciPyAndNumPy(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("samples"), name);
        var x = ReferenceFile.Doubles(row.GetProperty("x"));
        var y = ReferenceFile.Doubles(row.GetProperty("y"));
        var trap = row.GetProperty("trapezoid").GetDouble();
        var simpson = row.GetProperty("simpson").GetDouble();
        var traps = ReferenceFile.Doubles(row.GetProperty("cumulativeTrapezoid"));
        var parabolas = ReferenceFile.Doubles(row.GetProperty("cumulativeSimpson"));
        var buffer = new double[y.Length + 1];
        buffer[^1] = 1234;

        Assert.Equal(trap, Integrate.Trapezoid(y, x), 2e-13);
        Assert.Equal(simpson, Integrate.Simpson(y, x), 2e-13);
        Check(traps, Integrate.CumulativeTrapezoid(y, x));
        Check(parabolas, Integrate.CumulativeSimpson(y, x));
        Integrate.CumulativeTrapezoid(y, x, buffer);
        Check(traps, buffer.AsSpan(0, y.Length));
        Integrate.CumulativeSimpson(y, x, buffer);
        Check(parabolas, buffer.AsSpan(0, y.Length));

        if (row.GetProperty("uniform").GetBoolean())
        {
            var dx = row.GetProperty("dx").GetDouble();
            Assert.Equal(trap, Integrate.Trapezoid(y, dx), 2e-13);
            Assert.Equal(simpson, Integrate.Simpson(y, dx), 2e-13);
            Check(traps, Integrate.CumulativeTrapezoid(y, dx));
            Check(parabolas, Integrate.CumulativeSimpson(y, dx));
            Integrate.CumulativeTrapezoid(y, dx, buffer);
            Check(traps, buffer.AsSpan(0, y.Length));
            Integrate.CumulativeSimpson(y, dx, buffer);
            Check(parabolas, buffer.AsSpan(0, y.Length));
        }

        Assert.Equal(1234, buffer[^1]);

        static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
        {
            Assert.Equal(expected.Length, actual.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], 2e-13);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void LegendreNodesWeightsAndFixedIntegralMatchSciPy(int order)
    {
        var row = s_data.GetProperty("legendre").EnumerateArray().Single(e => e.GetProperty("order").GetInt32() == order);
        var nodes = ReferenceFile.Doubles(row.GetProperty("nodes"));
        var weights = ReferenceFile.Doubles(row.GetProperty("weights"));
        var rule = GaussLegendreRule.Create(order);
        Assert.Equal(order, rule.Nodes.Length);
        Assert.Equal(order, rule.Weights.Length);
        for (var i = 0; i < order; i++)
        {
            Assert.Equal(nodes[i], rule.Nodes[i], 5e-16);
            Assert.Equal(weights[i], rule.Weights[i], 5e-14);
        }

        var value = Integrate.GaussLegendre(x => Math.Exp(-x * x) * Math.Cos(3 * x), -2, 3, order);
        Assert.Equal(row.GetProperty("value").GetDouble(), value, 7e-14);
    }

    [Theory]
    [MemberData(nameof(HermiteOrders))]
    public void HermiteNodesWeightsAndAverageMatchHighPrecisionValues(int order)
    {
        var row = s_data.GetProperty("hermite").EnumerateArray().Single(e => e.GetProperty("order").GetInt32() == order);
        var nodes = ReferenceFile.Doubles(row.GetProperty("nodes"));
        var weights = ReferenceFile.Doubles(row.GetProperty("weights"));
        var rule = GaussHermiteRule.Create(order);
        Assert.Equal(order, rule.Nodes.Length);
        Assert.Equal(order, rule.Weights.Length);
        for (var i = 0; i < order; i++)
        {
            Assert.Equal(nodes[i], rule.Nodes[i], 4e-16 * Math.Max(1, Math.Abs(nodes[i])));
            // The outer weights fall below 1e-200, so compare ratios.
            Assert.Equal(1, rule.Weights[i] / weights[i], 1e-12);
        }

        var value = Integrate.GaussHermite(x => Math.Exp(-x * x) * Math.Cos(3 * x + 1), order: order);
        Assert.Equal(row.GetProperty("value").GetDouble(), value, 1e-14);
    }

    [Theory]
    [MemberData(nameof(Integrals))]
    public void AdaptiveIntegralMatchesAnalyticalSolutionAndSciPyInBothDirections(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("integrals"), name);
        var lower = row.GetProperty("lower");
        var upper = row.GetProperty("upper");
        var a = lower.ValueKind == JsonValueKind.Null ? double.NegativeInfinity : lower.GetDouble();
        var b = upper.ValueKind == JsonValueKind.Null ? double.PositiveInfinity : upper.GetDouble();
        var expected = row.GetProperty("expected").GetDouble();
        var scipy = row.GetProperty("scipy").GetDouble();
        var referenceError = row.GetProperty("scipyError").GetDouble();
        var function = Integrand(name);
        var options = new IntegrationOptions { AbsoluteTolerance = 1e-11, RelativeTolerance = 1e-11 };
        var fit = Integrate.GaussKronrod(function, a, b, options);
        var reverse = Integrate.GaussKronrod(function, b, a, options);

        Assert.True(fit.Converged, fit.ToString());
        Assert.Equal(fit with { Value = -fit.Value }, reverse);
        var tolerance = Math.Max(options.AbsoluteTolerance, Math.Abs(fit.Value) * options.RelativeTolerance);
        Assert.InRange(fit.EstimatedAbsoluteError, 0, tolerance);
        Assert.Equal(expected, fit.Value, tolerance);
        Assert.Equal(scipy, fit.Value, tolerance + referenceError);
        Assert.Equal(expected, fit.Value, 4 * fit.EstimatedAbsoluteError + 1e-14);
        var initial = double.IsInfinity(a) && double.IsInfinity(b) ? 2 : 1;
        Assert.Equal(15 * (2 * fit.Subintervals - initial), fit.Evaluations);
    }

    [Theory]
    [MemberData(nameof(BreakpointIntegrals))]
    public void IntegralWithBreakpointsMatchesAnalyticalSolutionAndSciPyInBothDirections(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("breakpointIntegrals"), name);
        var a = row.GetProperty("lower").GetDouble();
        var b = row.GetProperty("upper").GetDouble();
        var points = ReferenceFile.Doubles(row.GetProperty("points"));
        var expected = row.GetProperty("expected").GetDouble();
        var scipy = row.GetProperty("scipy").GetDouble();
        var referenceError = row.GetProperty("scipyError").GetDouble();
        var function = Integrand(name);
        var options = new IntegrationOptions
        {
            AbsoluteTolerance = 1e-11,
            RelativeTolerance = 1e-11,
            Breakpoints = points,
        };
        var fit = Integrate.GaussKronrod(function, a, b, options);

        Assert.True(fit.Converged, fit.ToString());
        Assert.Equal(fit with { Value = -fit.Value }, Integrate.GaussKronrod(function, b, a, options));
        var tolerance = Math.Max(options.AbsoluteTolerance, Math.Abs(fit.Value) * options.RelativeTolerance);
        Assert.InRange(fit.EstimatedAbsoluteError, 0, tolerance);
        Assert.Equal(expected, fit.Value, tolerance);
        Assert.Equal(scipy, fit.Value, tolerance + referenceError);
        Assert.Equal(15 * (2 * fit.Subintervals - (points.Length + 1)), fit.Evaluations);
    }

    [Theory]
    [MemberData(nameof(SingularIntegrals))]
    public void SingularIntegralMatchesAnalyticalSolutionAndSciPyInBothDirections(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("singularIntegrals"), name);
        var a = row.GetProperty("lower").GetDouble();
        var upper = row.GetProperty("upper");
        var b = upper.ValueKind == JsonValueKind.Null ? double.PositiveInfinity : upper.GetDouble();
        var expected = row.GetProperty("expected").GetDouble();
        var function = Integrand(name);
        var fit = Integrate.GaussKronrod(function, a, b);

        Assert.True(fit.Converged, fit.ToString());
        Assert.Equal(fit with { Value = -fit.Value }, Integrate.GaussKronrod(function, b, a));
        var tolerance = 1e-10 * Math.Max(1, expected);
        Assert.InRange(fit.EstimatedAbsoluteError, 0, tolerance);
        Assert.Equal(expected, fit.Value, tolerance);
        Assert.Equal(row.GetProperty("scipy").GetDouble(), fit.Value,
            tolerance + row.GetProperty("scipyError").GetDouble());
    }

    private static Func<double, double> Integrand(string name) => name switch
    {
        "exponential" or "negative" => Math.Exp,
        "sine" => Math.Sin,
        "normal" or "gaussian" => x => Math.Exp(-x * x),
        "oscillating" => x => Math.Sin(137 * x),
        "peak" => x => 1 / (1 + 10000 * (x - 0.37) * (x - 0.37)),
        "corner" => x => Math.Abs(x - 0.3),
        "root" => Math.Sqrt,
        "inverse-root" => x => 1 / Math.Sqrt(x),
        "log" => Math.Log,
        "beta" => x => Math.Sqrt(x * (1 - x)) * (1 - x),
        "decay" => x => Math.Exp(-x),
        "cauchy" => x => 1 / (1 + x * x),
        "asymmetric" => x => Math.Exp(-(x - 2) * (x - 2)),
        "tail" => x => 1 / (x * x),
        "power-tail" => x => Math.Pow(x, -1.5),
        "slow-tail" => x => Math.Pow(x, -1.1),
        "two-tails" => x => Math.Pow(1 + x * x, -0.75),
        "singular-tail" => x => Math.Exp(-x) / Math.Sqrt(x),
        "steps" => x => x < 0.3 ? 1 : x < 0.7 ? 5 : -2,
        "corners" => x => Math.Abs(x - 0.3) + Math.Abs(x - 0.7),
        "interior-log" => x => Math.Log(Math.Abs(x - 0.3)),
        "interior-root" => x => 1 / Math.Sqrt(Math.Abs(x)),
        "far-peak" => x => Math.Exp(-(x - 1000) * (x - 1000)),
        "two-peaks" => x => Math.Exp(-(x - 1000) * (x - 1000)) + Math.Exp(-(x - 2200) * (x - 2200)),
        "shifted-root" => x => 1 / Math.Sqrt(x - 1),
        "arcsine" => x => 1 / Math.Sqrt(x * (1 - x)),
        "shifted-beta" => x => Math.Pow(x - 5, -0.4) * Math.Pow(6 - x, -0.6),
        "shifted-gamma" => x => Math.Exp(2 - x) * Math.Pow(x - 2, -0.4),
        "shifted-tail" => x => 1 / (Math.Pow(x - 2, 0.6) * (x - 1)),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
