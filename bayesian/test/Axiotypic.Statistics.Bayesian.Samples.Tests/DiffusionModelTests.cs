// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>ReferenceValues/README.md gives the sources of the references and the tolerances.</summary>
public sealed class DiffusionModelTests
{
    private static readonly Case[] s_cases = JsonElement
        .Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "diffusion.json")))
        .GetProperty("cases").Deserialize<Case[]>(JsonSerializerOptions.Web)!;

    [Fact]
    public void TheLogDensityAndItsSlopesMatchTheReferences()
    {
        Assert.Equal(20, s_cases.Length);
        Assert.Contains(s_cases, row => row.Ratio == 0.5);
        Assert.All(s_cases, row => Assert.InRange(Error(row, DiffusionModel.Trial), 0, 1e-12));
    }

    /// <summary>
    /// The series for short times cannot replace both. More terms do not help, because the terms are near 1 and must
    /// cancel down to a value below the rounding error of a double.
    /// </summary>
    [Theory]
    [InlineData(11, 4)]
    [InlineData(31, 8)]
    [InlineData(200, 8)]
    public void TheSeriesForShortTimesAloneFailsTheSameCheck(int terms, double failsFrom)
    {
        CustomDistribution Trial(Expr drift, Expr boundary, Expr delay) =>
            DiffusionModel.ShortSeriesOnly(drift, boundary, delay, terms);

        // It passes where the ratio is small, so the failures come from the ratio and not from another mistake.
        Assert.All(s_cases.Where(row => row.Ratio <= 1), row => Assert.InRange(Error(row, Trial), 0, 1e-12));
        Assert.All(s_cases.Where(row => row.Ratio >= failsFrom), row => Assert.False(Error(row, Trial) < 1e-3));
    }

    [Theory]
    [InlineData(1, 1.3)]
    [InlineData(0, 1)]
    [InlineData(-3, 2)]
    [InlineData(6, 0.4)]
    public void TheDensityAgreesWithTheClosedForms(double drift, double boundary)
    {
        var exact = ClosedForm(drift, boundary);
        var density = Density(drift, boundary, 0);
        var upper = Moments(density, 1);
        var lower = Moments(density, -1);
        Assert.Equal(exact.Chance, upper.Mass, 1e-10);
        Assert.Equal(1 - exact.Chance, lower.Mass, 1e-10);
        Assert.Equal(exact.Mean, upper.Mean, 1e-10);
        Assert.Equal(exact.Mean, lower.Mean, 1e-10);
        Assert.Equal(exact.Variance, upper.Variance, 1e-10);
    }

    [Fact]
    public void TheClosedFormsGiveThePublishedExample()
    {
        var exact = ClosedForm(1, 1.3);
        Assert.Equal(0.785835, exact.Chance, 5e-7);
        Assert.Equal(0.371585, exact.Mean, 5e-7);
    }

    [Theory]
    [InlineData(1, 1.3, 0)]
    [InlineData(0, 1, 0.3)]
    [InlineData(-3, 2, 0.3)]
    [InlineData(6, 0.4, 0.2)]
    public void SimulatedTrialsFollowTheDensity(double drift, double boundary, double delay)
    {
        const int Draws = 100_000;
        var random = new Philox(1433);
        var trials = new double[Draws];
        for (var i = 0; i < Draws; i++)
        {
            trials[i] = DiffusionModel.Draw([drift, boundary, delay], random);
        }

        // Allow four standard errors everywhere.
        var exact = ClosedForm(drift, boundary);
        CheckShare(exact.Chance, trials.Count(trial => trial > 0));
        Assert.Equal(delay + exact.Mean, trials.Average(Math.Abs), 4 * Math.Sqrt(exact.Variance / Draws));

        // Then compare the whole distribution for each choice, not only its mean.
        var density = Density(drift, boundary, delay);
        foreach (var choice in new[] { 1, -1 })
        {
            foreach (var multiple in new[] { 0.25, 0.5, 1, 2, 4 })
            {
                var time = multiple * exact.Mean;
                CheckShare(Integrate(t => density(choice * (delay + t)), time),
                    trials.Count(trial => choice * trial > 0 && Math.Abs(trial) <= delay + time));
            }
        }

        static void CheckShare(double chance, int count) =>
            Assert.Equal(chance, count / (double)Draws, 4 * Math.Sqrt(chance * (1 - chance) / Draws));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, 1, 1.3, 0.3)]
    [InlineData(2, 2.5, 0.8, 0.2)]
    [InlineData(3, 0, 2, 0.4)]
    public void ChainsFromTheFalseAnswerAndFromElsewhereAgree(ulong seed, double drift, double boundary, double delay)
    {
        var random = new Philox(seed);
        double[] trials = [.. Enumerable.Range(0, 200).Select(_ => DiffusionModel.Draw([drift, boundary, delay], random))];
        double[] starts = [0.03, 0.03, 1, 1];
        var cancel = TestContext.Current.CancellationToken;
        var fit = DiffusionModel.Build(trials, DiffusionModel.Trial).Sample(
            new NutsOptions(seed), [.. starts.Select(DiffusionModel.Start)], cancel);

        var check = fit.CheckSampling(null, cancel);
        Assert.True(check.Passed, check.ToString());
        var summary = fit["boundary"].Summary(0, 0.9, cancel);
        Assert.InRange(summary.RankNormalizedRHat, 0.99, 1.01);

        // Set the tolerance assuming 100 effective draws per chain, a quarter of the required total.
        Assert.All(fit["boundary"].ByChain(), chain =>
            Assert.Equal(summary.Mean, chain.Average(), 5 * summary.StandardDeviation / Math.Sqrt(100)));
        Assert.Equal(boundary, summary.Mean, 5 * summary.StandardDeviation);
    }

    // The largest error in the log density and its three slopes, relative to one plus the size of the reference.
    private static double Error(Case row, Func<Expr, Expr, Expr, CustomDistribution> trial)
    {
        var model = new Model();
        var distribution = trial(model.FreeParameter("drift"), model.FreeParameter("boundary"), model.FreeParameter("delay"));
        model.Observe("trial", distribution, [row.Trial]);
        var slopes = new double[3];
        var value = model.Compile().Evaluate([row.Drift, row.Boundary, row.Delay], slopes);
        return slopes.Zip(row.Slopes, Difference).Append(Difference(value, row.LogDensity)).Max();

        static double Difference(double actual, double expected) =>
            double.IsFinite(actual) ? Math.Abs(actual - expected) / (1 + Math.Abs(expected)) : double.PositiveInfinity;
    }

    // As a prior on the real line, the distribution gives its density at any trial.
    private static Func<double, double> Density(double drift, double boundary, double delay)
    {
        var model = new Model();
        model.Parameter("trial", DiffusionModel.Trial(drift, boundary, delay));
        var target = model.Compile();
        return trial => Math.Exp(target.Evaluate([trial], new double[1]));
    }

    private static (double Mass, double Mean, double Variance) Moments(Func<double, double> density, int choice)
    {
        var mass = Integrate(t => density(choice * t), 200);
        var mean = Integrate(t => t * density(choice * t), 200) / mass;
        return (mass, mean, Integrate(t => (t - mean) * (t - mean) * density(choice * t), 200) / mass);
    }

    // Tanh-sinh quadrature from zero to the upper limit. The points gather at both ends.
    private static double Integrate(Func<double, double> f, double upper)
    {
        const double Step = 1.0 / 64;
        var sum = 0.0;
        for (var i = -256; i <= 256; i++)
        {
            var x = i * Step;
            var angle = Math.PI / 2 * Math.Sinh(x);
            var t = upper / (1 + Math.Exp(-2 * angle));
            var cosh = Math.Cosh(angle);
            sum += t > 0 ? f(t) * Math.PI / 4 * Math.Cosh(x) / (cosh * cosh) : 0;
        }

        return upper * Step * sum;
    }

    // The chance of the upper boundary, and the mean and variance of the decision time, which is the same for both.
    // README.md derives the last two from the Laplace transform of the time.
    private static (double Chance, double Mean, double Variance) ClosedForm(double drift, double boundary)
    {
        var half = boundary / 2;
        if (drift == 0)
        {
            return (0.5, half * half, 2 * Math.Pow(half, 4) / 3);
        }

        var mean = half * Math.Tanh(half * drift) / drift;
        var spread = half / (drift * Math.Cosh(half * drift));
        return (1 / (1 + Math.Exp(-drift * boundary)), mean, (mean / (drift * drift)) - (spread * spread));
    }

    private sealed record Case(double Ratio, double Trial, double Drift, double Boundary, double Delay, double LogDensity, double[] Slopes);
}
