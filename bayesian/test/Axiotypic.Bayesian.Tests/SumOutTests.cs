// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Bayesian.Functions;

namespace Axiotypic.Bayesian;

/// <summary>
/// Fits the two examples of the README that sum out an unknown with a few possible values, and compares them with
/// results that do not use our code. <c>ReferenceValues/README.md</c> describes the data and the tolerances.
/// </summary>
public sealed class SumOutTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("sum_out.json");
    private static readonly int[] s_accidents = [.. s_data.GetProperty("accidents").EnumerateArray().Select(y => y.GetInt32())];
    private static readonly string[] s_mixtureParameters = ["share", "low", "gap", "sd"];
    private static readonly double[] s_readings = ReferenceFile.Doubles(s_data.GetProperty("readings"));

    public static TheoryData<string> Coal => ReferenceFile.Names(s_data.GetProperty("coal"));
    public static TheoryData<string> Mixture => ReferenceFile.Names(s_data.GetProperty("mixture"));

    [Theory]
    [MemberData(nameof(Coal))]
    public void TheDensityOfAYearOfChangeMatches(string name) =>
        Check(ReferenceFile.Find(s_data.GetProperty("coal"), name), Accidents().Compile());

    // For a given year each rate has a gamma distribution, so the exact answer is a sum over 111 years. The bounds were
    // set before the first fit. With the required sample size, each is at least four standard errors of a mean.
    [Fact]
    public void AFitFindsTheYearOfChange()
    {
        var fit = Accidents().Sample(new NutsOptions(1851) { Chains = 4, Warmup = 1000, Draws = 1000 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, fit.Divergences);
        var exact = s_data.GetProperty("coalPosterior");
        foreach (var name in new[] { "before", "after" })
        {
            var summary = fit[name].Summary();
            Assert.True(summary.EffectiveSampleSize >= 1600, $"The sample size of {name} is {summary.EffectiveSampleSize}.");
            var sd = exact.GetProperty(name + "Sd").GetDouble();
            Assert.Equal(exact.GetProperty(name + "Mean").GetDouble(), summary.Mean, 0.1 * sd);
            Assert.Equal(sd, summary.StandardDeviation, 0.1 * sd);
        }

        var years = fit["year"];
        var expected = ReferenceFile.Doubles(exact.GetProperty("yearProbabilities"));
        var chances = new double[expected.Length];
        for (var i = 0; i < chances.Length; i++)
        {
            chances[i] = years.Summary(i).Mean;
            Assert.Equal(expected[i], chances[i], 0.015);
        }

        Assert.Equal(1, chances.Sum(), 1e-12);
        Assert.Equal("year[1891]", years.Summary(40).Name);
        var mean = chances.Select((p, i) => p * (1851 + i)).Sum();
        var spread = Math.Sqrt(chances.Select((p, i) => p * Math.Pow(1851 + i - mean, 2)).Sum());
        var exactSpread = exact.GetProperty("yearSd").GetDouble();
        Assert.Equal(exact.GetProperty("yearMean").GetDouble(), mean, 0.1 * exactSpread);
        Assert.Equal(exactSpread, spread, 0.1 * exactSpread);
    }

    [Theory]
    [MemberData(nameof(Mixture))]
    public void TheDensityOfAMixtureOfTwoNormalDistributionsMatches(string name)
    {
        var model = new Model();
        var logit = model.Parameter("logit");
        var low = model.Parameter("low");
        var high = low + Exp(model.Parameter("logGap"));
        var sd = Exp(model.Parameter("logSd"));
        model.AddLogDensity(Sum(LogAddExp(
            LogLogistic(logit) + new Normal(low, sd).LogDensity(s_readings),
            Log1mLogistic(logit) + new Normal(high, sd).LogDensity(s_readings))));
        Check(ReferenceFile.Find(s_data.GetProperty("mixture"), name), model.Compile());
    }

    [Fact]
    public void AMixtureOfOrderedGroupsPlacesEachReading()
    {
        var model = new Model();
        var share = model.Parameter("share", new Beta(2, 2));
        var low = model.Parameter("low", new Normal(3, 3));
        var gap = model.Parameter("gap", new HalfNormal(3));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var first = Log(share) + new Normal(low, sd).LogDensity(s_readings);
        var second = Log(1 - share) + new Normal(low + gap, sd).LogDensity(s_readings);
        model.AddLogDensity(Sum(LogAddExp(first, second)));
        model.Deterministic("fromFirst", Exp(first - LogAddExp(first, second)));
        var fit = model.Sample(new NutsOptions(7) { Chains = 4, Warmup = 1000, Draws = 1000 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.All(s_mixtureParameters, name => Assert.InRange(fit[name].Summary().RHat, 0.99, 1.01));
        var chances = fit["fromFirst"];
        for (var i = 0; i < s_readings.Length; i++)
        {
            // Every reading but the one at 3.5 is close to one group and far from the other.
            var chance = chances.Summary(i).Mean;
            if (s_readings[i] < 3)
            {
                Assert.InRange(chance, 0.9, 1);
            }
            else if (s_readings[i] > 4)
            {
                Assert.InRange(chance, 0, 0.1);
            }
            else
            {
                Assert.InRange(chance, 0.1, 0.9);
            }
        }
    }

    // The README says that a model cannot tell two groups with the same prior apart.
    [Fact]
    public void WithoutAnOrderTheTwoGroupsCanSwap()
    {
        var model = new Model();
        var logit = model.Parameter("logit", new Normal(0, 1.5));
        var means = model.Parameter("mean", new Normal(3, 3), new Dimension("group", 2));
        model.AddLogDensity(Sum(LogAddExp(
            LogLogistic(logit) + new Normal(Gather(means, [0]), 0.7).LogDensity(s_readings),
            Log1mLogistic(logit) + new Normal(Gather(means, [1]), 0.7).LogDensity(s_readings))));
        var target = model.Compile();
        var gradient = new double[3];
        var density = target.Evaluate([-0.4, 2, 5], gradient);
        Assert.Equal(density, target.Evaluate([0.4, 5, 2], gradient), 1e-11);
        // More readings are near 5, so the larger group belongs there.
        Assert.True(density > target.Evaluate([0.4, 2, 5], gradient) + 0.1);
    }

    private static Model Accidents()
    {
        var model = new Model();
        var logBefore = model.Parameter("logBefore");
        var logAfter = model.Parameter("logAfter");
        // Each rate has an exponential prior with a mean of 1. The first term is the change of variables.
        model.AddLogDensity(logBefore - Exp(logBefore) + logAfter - Exp(logAfter));

        // The Poisson log probability of each year's count under each of the two rates.
        var counts = Expr.Constant([.. s_accidents.Select(y => (double)y)]);
        var response = Response.Poisson(s_accidents);
        var logFactorials = Expr.Constant([.. Enumerable.Range(0, s_accidents.Length).Select(response.LogFactorial)]);
        var old = counts * logBefore - Exp(logBefore) - logFactorials;
        var changed = counts * logAfter - Exp(logAfter) - logFactorials;

        // Row k says which rate applies in each year if the change comes in year k.
        var years = s_accidents.Length;
        var isOld = new double[years * years];
        var isNew = new double[years * years];
        for (var k = 0; k < years; k++)
        {
            for (var year = 0; year < years; year++)
            {
                (isOld[(k * years) + year], isNew[(k * years) + year]) = year < k ? (1, 0) : (0, 1);
            }
        }

        nint[] shape = [years, years];
        var byYear = Dot(new ReadOnlyTensorSpan<double>(isOld, shape), old)
            + Dot(new ReadOnlyTensorSpan<double>(isNew, shape), changed) - Math.Log(years);
        var total = LogSumExp(byYear);
        model.AddLogDensity(total);
        model.Deterministic("before", Exp(logBefore));
        model.Deterministic("after", Exp(logAfter));
        model.Deterministic("year", Exp(byYear - total),
            new Dimension("year", [.. Enumerable.Range(1851, years).Select(year => $"{year}")]));
        return model;
    }

    private static void Check(JsonElement test, CompiledModel target)
    {
        var position = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var gradient = new double[position.Length];
        var value = target.Evaluate(position, gradient);
        Assert.Equal(test.GetProperty("value").GetDouble(), value, test.GetProperty("tolerance").GetDouble());
        var expected = ReferenceFile.Doubles(test.GetProperty("gradient"));
        var tolerance = ReferenceFile.Doubles(test.GetProperty("gradientTolerance"));
        for (var i = 0; i < gradient.Length; i++)
        {
            Assert.Equal(expected[i], gradient[i], tolerance[i]);
        }
    }
}
