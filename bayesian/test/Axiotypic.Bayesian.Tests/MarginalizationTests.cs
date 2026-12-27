// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Bayesian.Functions;

namespace Axiotypic.Bayesian;

public sealed class MarginalizationTests
{
    // earlier[i] counts the observed years strictly before candidate i. Starting with all rows at the
    // late rate, each step replaces one late log probability with the corresponding early one.
    private static Model ChangeYear(int[] observed, int[] earlier)
    {
        var model = new Model();
        var before = model.Parameter("before", new Exponential(1));
        var after = model.Parameter("after", new Exponential(1));
        var counts = Response.Poisson(observed);
        var early = new Poisson(before).LogProbabilities(counts);
        var late = new Poisson(after).LogProbabilities(counts);
        var changes = CumulativeSum(Concat(0, early - late));
        var joint = Sum(late) + Gather(changes, earlier) - Math.Log(earlier.Length);
        var total = LogSumExp(joint);
        model.AddLogDensity(total);
        model.Deterministic("year", Exp(joint - total));
        return model;
    }

    [Fact]
    public void OneChangeYearIsSharedByAllRows()
    {
        var target = ChangeYear([3, 1, 0], [0, 1, 2]).Compile();
        var gradient = new double[2];
        const double Early = 3, Late = 0.5;
        var actual = target.Evaluate([Math.Log(Early), Math.Log(Late)], gradient);

        // Enumerate the three possible sequences of rates in ordinary probability space.
        static double Three(double rate) => Math.Exp(-rate) * rate * rate * rate / 6;
        static double One(double rate) => Math.Exp(-rate) * rate;
        var a = Three(Late) * One(Late) * Math.Exp(-Late);
        var b = Three(Early) * One(Late) * Math.Exp(-Late);
        var c = Three(Early) * One(Early) * Math.Exp(-Late);
        var likelihood = (a + b + c) / 3;
        var independent = (Three(Late) + 2 * Three(Early)) / 3 * (2 * One(Late) + One(Early)) / 3 * Math.Exp(-Late);
        Assert.True(Math.Abs(likelihood - independent) > 1e-4);

        // Both exponential priors include the Jacobian for the log rate.
        Assert.Equal(Math.Log(likelihood * Early * Late) - Early - Late, actual, 1e-12);
        Assert.Equal(1 - Early + (b * (3 - Early) + c * (4 - 2 * Early)) / (a + b + c), gradient[0], 1e-12);
        Assert.Equal(1 - Late + (a * (4 - 3 * Late) + b * (1 - 2 * Late) - c * Late) / (a + b + c), gradient[1], 1e-12);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void CoalMiningMatchesTheExactPosteriorOverAllYears()
    {
        var data = ReferenceFile.Load("coal.json");
        var start = data.GetProperty("firstYear").GetInt32();
        int?[] annual = [.. data.GetProperty("counts").EnumerateArray()
            .Select(x => x.ValueKind == JsonValueKind.Null ? (int?)null : x.GetInt32())];
        var observed = new List<int>();
        var earlier = new int[annual.Length];
        for (var i = 0; i < annual.Length; i++)
        {
            earlier[i] = observed.Count;
            if (annual[i] is int count)
            {
                observed.Add(count);
            }
        }

        Assert.Equal(111, annual.Length);
        Assert.Equal(109, observed.Count);
        Assert.Equal(188, observed.Sum());
        var model = ChangeYear([.. observed], earlier);
        var fit = model.Sample(new NutsOptions(279), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, fit.Divergences);
        foreach (var rate in new[] { "before", "after" })
        {
            var summary = fit[rate].Summary();
            Assert.InRange(summary.RankNormalizedRHat, 0.95, 1.05);
            Assert.True(summary.BulkEffectiveSampleSize > 400);
        }

        // Integrate out both rates independently at each split, using the original calendar, including gaps.
        var years = Enumerable.Range(0, annual.Length).ToArray();
        var left = years.Select(i => Integrate(annual[..i])).ToArray();
        var right = years.Select(i => Integrate(annual[i..])).ToArray();
        var mass = years.Select(i => left[i].Evidence * right[i].Evidence).ToArray();
        var total = mass.Sum();
        var exact = mass.Select(x => x / total).ToArray();
        var probability = fit["year"].Summaries().Select(s => s.Mean).ToArray();
        Assert.Equal(1, probability.Sum(), 1e-12);
        foreach (var i in years)
        {
            Assert.Equal(exact[i], probability[i], 0.012);
        }

        var mean = years.Sum(i => exact[i] * (start + i));
        var estimate = years.Sum(i => probability[i] * (start + i));
        var sd = Math.Sqrt(years.Sum(i => exact[i] * Math.Pow(start + i - mean, 2)));
        var spread = Math.Sqrt(years.Sum(i => probability[i] * Math.Pow(start + i - estimate, 2)));
        Assert.Equal(mean, estimate, 0.18);
        Assert.Equal(sd, spread, 0.20);
        Assert.Equal(years.Sum(i => exact[i] * left[i].Mean), fit["before"].Summary().Mean, 0.05);
        Assert.Equal(years.Sum(i => exact[i] * right[i].Mean), fit["after"].Summary().Mean, 0.025);
    }

    // With n years and s events, the posterior is Gamma(s + 1, n + 1). Divide as we multiply to keep
    // s! / (n + 1)^(s + 1) in range. The product of the count factorials cancels between years.
    private static (double Evidence, double Mean) Integrate(int?[] counts)
    {
        var rate = 1.0 + counts.Count(x => x.HasValue);
        var events = counts.Sum() ?? 0;
        var evidence = 1 / rate;
        for (var k = 1; k <= events; k++)
        {
            evidence *= k / rate;
        }

        return (evidence, (events + 1) / rate);
    }

    private static Model Instruments(double[] readings)
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 1));
        var precise = Log(p) + new Normal(0, 1).LogDensities(readings);
        var coarse = Log(1 - p) + new Normal(0, 5).LogDensities(readings);
        var rows = LogAddExp(precise, coarse);
        model.AddLogDensity(Sum(rows));
        model.Deterministic("precise", Exp(precise - rows));
        return model;
    }

    [Fact]
    public void EachReadingChoosesItsOwnInstrument()
    {
        var target = Instruments([0, 4]).Compile();
        var gradient = new double[1];
        const double P = 0.25;
        var actual = target.Evaluate([Math.Log(P / (1 - P))], gradient);

        static double Density(double x, double scale) =>
            Math.Exp(-x * x / (2 * scale * scale)) / (scale * Math.Sqrt(2 * Math.PI));

        // Enumerate all four assignments. A single choice for both rows would omit the cross terms.
        var pp = P * P * Density(0, 1) * Density(4, 1);
        var pc = P * (1 - P) * Density(0, 1) * Density(4, 5);
        var cp = (1 - P) * P * Density(0, 5) * Density(4, 1);
        var cc = (1 - P) * (1 - P) * Density(0, 5) * Density(4, 5);
        var likelihood = pp + pc + cp + cc;
        Assert.True(Math.Abs(likelihood - (pp / P + cc / (1 - P))) > 1e-4);
        Assert.Equal(Math.Log(likelihood * P * (1 - P)), actual, 1e-12);
        Assert.Equal(1 - 2 * P + (2 * pp + pc + cp) / likelihood - 2 * P, gradient[0], 1e-12);
    }

    [Fact]
    public void MembershipProbabilitiesUseTheWeightOfEachDraw()
    {
        var token = TestContext.Current.CancellationToken;
        double[] readings = [0.1, -0.2, 4];
        var fit = Instruments(readings).Sample(new NutsOptions(279) { Chains = 2, Draws = 300 }, cancellationToken: token);
        var weighted = fit.Reweight(draw => Math.Log(draw["p"]), smooth: false, cancellationToken: token);
        var weights = weighted.Weights();
        var p = weighted["p"].Draws();
        for (var i = 0; i < readings.Length; i++)
        {
            var square = readings[i] * readings[i];
            var ratio = Math.Exp(square / 2 - square / 50) / 5;
            var expected = p.Zip(weights, (q, w) => w * q / (q + (1 - q) * ratio)).Sum();
            Assert.Equal(expected, weighted["precise"].Summary(i).Mean, 1e-12);
        }
    }
}
