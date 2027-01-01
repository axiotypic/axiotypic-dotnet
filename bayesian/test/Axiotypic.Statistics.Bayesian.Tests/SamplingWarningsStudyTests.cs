// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Warnings;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SamplingWarningsStudyTests
{
    private static readonly Trial s_trial = new("scalar", "normal", 71000001, 4, 1000, Rho: 0.6);
    private static readonly Estimate s_exact = new(0, 0, 0, false);
    private static readonly Quantity s_pass = new("x", Truth.Gaussian, s_exact, s_exact, s_exact, 1.01, 400, 400, 400, 0.05, 4);
    private static readonly Dictionary<Cell, double> s_limits = new() { [s_trial.Cell] = 1.03 };

    [Fact]
    public void StationaryPrefixesAreChainMajorAndSerializable()
    {
        var full = Simulation.Prefix(s_trial with { Draws = 4000 }, new Philox((ulong)s_trial.Seed));
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        var fit = Simulation.Run(s_trial, writer);
        data.Position = 0;
        using var input = new BinaryReader(data);
        Assert.Equal(4, input.ReadInt32());
        Assert.Equal(1000, input.ReadInt32());
        for (var chain = 0; chain < 4; chain++)
        {
            for (var i = 0; i < 1000; i++)
            {
                Assert.Equal(full[chain * 4000 + i], input.ReadDouble());
            }
        }

        Assert.Equal(4.0 / 1.5, Design.FiniteEss(2, 2, 0.5));
        Assert.Equal(4000, Design.FiniteEss(4, 1000, 0));
        var development = new WarningStudy.StationaryNormal(4, 1000, s_trial.Rho);
        Assert.Equal(development.FiniteMeanEss, fit.FiniteMeanEss!.Value, 9);
        Assert.Null(fit.Nuts);
        var json = JsonSerializer.Serialize(fit, EvaluationJson.Default.Fit);
        Assert.Equal(json, JsonSerializer.Serialize(Simulation.Run(s_trial, null), EvaluationJson.Default.Fit));
        Assert.Equal(fit.Values, JsonSerializer.Deserialize(json, EvaluationJson.Default.Fit)!.Values);
    }

    [Fact]
    public void StrictTailIgnoresTiesAndExactTolerancesPass()
    {
        var counts = new[] { 10, 20, 30, 25, 11, 3, 1 };
        var data = counts.SelectMany((n, i) => Enumerable.Repeat((double)i, n)).ToArray();
        var q = Quantity.Measure("d", data, 4, Truth.Discrete, null);
        Assert.Equal(2.2, q.Mean.Value);
        Assert.Equal(Math.Sqrt(1.68), q.Reference.Sd, 12);
        Assert.Equal(4, q.Q95.Value);
        Assert.Equal(0.01, q.Probability.Value);
        Assert.False(q.Miss);
        var x = new double[200];
        Array.Fill(x, 3.0, 0, 8);
        Assert.False(Quantity.Measure("x", x, 4, Truth.Gaussian, null).Probability.Miss);
        x[8] = 3;
        Assert.True(Quantity.Measure("x", x, 4, Truth.Gaussian, null).Probability.Miss);
        Assert.False(Estimate.Score(0, -0.10, 0.10).Miss);
        Assert.False(Estimate.Score(0, 0.20, 0.20).Miss);
        Assert.Equal(1.95, Design.Quantile([1, 2], 0.95), 12);
    }

    [Fact]
    public void ReferencesMatchIndependentQuadratureAndDistributionValues()
    {
        // Adaptive quadrature in SciPy, integrated over [-15, 15], with a bracketed root solve.
        Assert.Equal(5.305451507257339, Truth.Funnel.Q95, 9);
        Assert.Equal(9.750915339987374, Truth.Funnel.Q975, 9);
        Assert.Equal(2.0150483733330233, Truth.Student.Q95, 9);
        Assert.Equal(5.180251602233013, Truth.Lognormal.Q95, 9);
        foreach (var p in new[] { 0.1, 0.5 })
        {
            var mixture = Truth.Mixture(p);
            var normal = NormalDistribution.Standard;
            double Cdf(double x) => (1 - p) * normal.CumulativeProbability(x + 3) + p * normal.CumulativeProbability(x - 3);
            Assert.Equal(0.95, Cdf(mixture.Q95), 12);
            Assert.Equal(0.975, Cdf(mixture.Q975), 12);
        }
    }

    [Fact]
    public void FaultsShareRandomNumbersAndKeepTheIntendedReference()
    {
        foreach (var name in Design.Faults)
        {
            foreach (var size in new[] { 1, 2, Confirmation.FixedSize })
            {
                var t = new Trial("safety", name, 71000300, 4, 100, Size: size);
                (double[] Values, Truth Reference) Run(int affected) =>
                    Simulation.Fault(t with { Affected = affected }, new Philox((ulong)t.Seed));
                var (control, reference) = Run(0);
                var one = Run(1);
                var all = Run(4);
                Assert.Equal(reference, one.Reference);
                Assert.Equal(reference, all.Reference);
                Assert.Equal(one.Values, Run(1).Values);
                Assert.Equal(control[100..], one.Values[100..]);
                Assert.Equal(one.Values[..100], all.Values[..100]);
                Assert.NotEqual(control, all.Values);
                for (var i = 0; i < all.Values.Length; i++)
                {
                    var j = i % 100;
                    var small = size == 1;
                    var normal = NormalDistribution.Standard;
                    var expected = name switch
                    {
                        "shift" when size == Confirmation.FixedSize => control[i] + 0.5,
                        "stuck" when size == Confirmation.FixedSize => 1,
                        "drift" when size == Confirmation.FixedSize => control[i] + j / 99.0,
                        "shift" => control[i] + (small ? 0.25 : 1),
                        "spread" => control[i] * (small ? 1.5 : 2),
                        "stuck" => control[i - j + (small ? Math.Min(49, j) : 0)],
                        "drift" => control[i] + (small ? 0.5 : 2) * j / 99,
                        "mode" => control[i] - (control[i] == all.Values[i] ? 0 : 6),
                        "tail" => normal.Quantile(normal.CumulativeProbability(control[i]) * (small ? 0.975 : 0.9)),
                        _ => throw new InvalidOperationException()
                    };
                    Assert.Equal(expected, all.Values[i], 9);
                }
            }
        }
    }

    [Fact]
    public void RulesPreserveEveryOtherCheckAndCountNotesSeparately()
    {
        var fit = new Fit(s_trial, [s_pass]);
        Assert.False(fit.Warning);
        Assert.False(fit.Note);
        var advisory = fit with { Values = [s_pass with { RHat = 1.05 }] };
        Assert.True(advisory.Only);
        Assert.True(advisory.Note);
        Assert.False(advisory.Blocks(Rule.Advisory, s_limits));
        Assert.True(advisory.Blocks(Rule.Lookup, s_limits));
        Assert.Null(fit.Blocks(Rule.Lookup, new Dictionary<Cell, double>()));
        Assert.Equal("near", Decision.Band(1.01));
        Assert.Equal("middle", Decision.Band(Math.BitIncrement(1.01)));
        Assert.Equal("high", Decision.Band(Math.BitIncrement(1.05)));
        Assert.Equal("undefined", Decision.Band(double.NaN));
        Assert.Equal("infinite", Decision.Band(double.PositiveInfinity));
        Assert.Equal("unavailable", Decision.Band(null));
        foreach (var precision in new[] { Math.BitIncrement(0.05), double.NaN })
        {
            var imprecise = fit with { Values = [s_pass with { RelativeMcse = precision }] };
            Assert.True(imprecise.Blocks(Rule.Precision, s_limits));
            Assert.False(imprecise.Warning);
        }

        var nuts = fit with { Trial = s_trial with { Warmup = 500 } };
        var ok = new Trajectories([], 0, 0, [0.3, 0.3, 0.3, 0.3], [], null, null);
        Assert.False((nuts with { Nuts = ok }).Warning);
        foreach (var rule in Enum.GetValues<Rule>())
        {
            Assert.False(fit.Blocks(rule, s_limits));
            Assert.True(nuts.Blocks(rule, s_limits));
            foreach (var issue in new[] { ok with { Unavailable = ["missing"] }, ok with { Depth = 1 },
                ok with { Divergences = 1 }, ok with { Energy = [0.29] } })
            {
                Assert.True((nuts with { Nuts = issue }).Blocks(rule, s_limits));
            }

            foreach (var bad in new[] { s_pass with { Bulk = 399 }, s_pass with { Tail = double.NaN },
                s_pass with { RHat = double.NaN }, s_pass with { RHat = double.PositiveInfinity } })
            {
                Assert.True((fit with { Values = [bad] }).Blocks(rule, s_limits));
            }
        }
    }

    [Fact]
    public void IndependentSafetyAndBenefitSamplesUseTheAgreedRules()
    {
        Assert.False(Decision.Benefit(0, 0));
        Assert.True(Decision.Benefit(5, 4));
        Assert.False(Decision.Benefit(6, 5));
        Assert.True(double.IsNaN(Decision.Upper(0, 0)));
        Assert.True(Decision.Upper(0, 669) > 0.01);
        Assert.True(Decision.Upper(0, 670) <= 0.01);
        Assert.True(Decision.Upper(1, 670) > 0.01);
        var plan = Design.Plan(false).ToArray();
        Assert.Empty(plan.Select(t => t.Seed).Intersect(Design.Plan(true).Select(t => t.Seed)));
        var primary = plan.Where(t => t.Group is "safety" or "short").ToArray();
        Assert.Equal(7 * Design.SafetySeeds, primary.Select(t => t.Seed).Distinct().Count());
        Assert.All(primary, t => Assert.Equal((4, 1000), (t.Chains, t.Draws)));
    }

    [Fact]
    public void PanelWarningsAndErrorsApplyToTheWholeFit()
    {
        foreach (var name in new[] { "normal", "lognormal", "discrete", "student" })
        {
            var cell = new Trial("panel", name, 71000025, 4, 100, 2, 0.6, 0.9);
            var panel = Simulation.Run(cell, null);
            var first = Simulation.Run(cell with { Width = 1 }, null);
            Assert.Equal(first.Values[0], panel.Values[0]);
            var overlap = new Fit(cell, [s_pass with { RHat = 1.02 }, s_pass with { Bulk = 399 }]);
            Assert.True(overlap.Warning);
            Assert.False(overlap.Only);
            Assert.True(overlap.Accurate);
            var failed = new Fit(cell, [], Failure: "missing");
            Assert.False(failed.Accurate);
            Assert.False(failed.Miss);
            Assert.True(failed.Unavailable);
            Assert.True(failed.Warning);
        }
    }

    [Fact]
    public void ConfirmationUsesStrictBoundariesAndDoesNotOffsetLostDetections()
    {
        var equal = s_pass with
        {
            Mean = Estimate.Score(-0.05, -0.05, 0.10),
            Q95 = Estimate.Score(1, 0.15, 0.20),
            Probability = Estimate.Score(0.035, 0.01, 0.015)
        };
        Assert.True(Confirmation.Score(new Fit(s_trial, [equal])).Accurate);
        var outside = equal with
        {
            Mean = equal.Mean with { Signed = Math.BitDecrement(-0.05) },
            Q95 = equal.Q95 with { Signed = Math.BitIncrement(0.15) },
            Probability = equal.Probability with { Signed = Math.BitIncrement(0.01) }
        };
        var strict = Confirmation.Score(new Fit(s_trial, [outside]));
        Assert.True(strict.Values[0].MeanMiss);
        Assert.True(strict.Values[0].QuantileMiss);
        Assert.True(strict.Values[0].TailMiss);
        Assert.False(strict.Accurate);
        Assert.True(Confirmation.Qualifies(20, 19, 0, 0));
        Assert.False(Confirmation.Qualifies(20, 19, 1, 0));
        Assert.False(Confirmation.Qualifies(20, 20, 0, 0));
        Assert.False(Confirmation.Qualifies(20, 15, 0, 1));
    }

    [Fact]
    public void ConfirmationUsesFreshPairsAndTenWarmupSteps()
    {
        var cases = Confirmation.Plan(false).ToArray();
        Assert.Equal(22272, cases.Length);
        Assert.Equal(75000001, cases.Min(t => t.Seed));
        Assert.Equal(75011008, cases.Max(t => t.Seed));
        Assert.Empty(cases.Select(t => t.Seed).Intersect(Design.Plan(false).Select(t => t.Seed)));
        foreach (var pair in cases.Where(t => t.Group == "short" || t.Group == "matched").Chunk(2))
        {
            Assert.Equal(500, pair[0].Warmup);
            Assert.Equal(pair[0] with { Group = "short", Warmup = 10 }, pair[1]);
        }
    }

    [Fact]
    public void CostTracksReversalsUnresolvedWarningsAndFirstPassErrors()
    {
        var pass = new Fit(s_trial, [s_pass]);
        var warned = pass with { Values = [s_pass with { RHat = 1.02 }] };
        var missed = pass with { Values = [s_pass with { Mean = Estimate.Score(0.2, 0.2, 0.1) }] };
        Assert.Equal(new Cost(2000, true, false), Cost.Check(pass, warned));
        Assert.Equal(new Cost(4000, false, true), Cost.Check(warned, missed));
        Assert.Equal(new Cost(null, false, false), Cost.Check(warned, warned));
    }

    [Fact]
    public void WarmupAndRetainedDrawsMatchTheSampler()
    {
        var trial = new Trial("nuts", "rotated", 71000500, 2, 32, 4, Warmup: 50);
        var fit = NutsStudy.Run(trial, null);
        var model = Comparison.Target.Gaussian(true).Model;
        var posterior = model.Sample(new NutsOptions((ulong)trial.Seed) { Chains = 2, Warmup = 50, Draws = 32 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(posterior.CheckSampling(null, TestContext.Current.CancellationToken).Passed, !fit.Warning);
        Assert.Equal(posterior.Quantities.Select(q => q.Name), fit.Values.Select(q => q.Name));
        Assert.Equal(posterior.Quantities.Select(q => q.Draws().Average()), fit.Values.Select(q => q.Mean.Value));
        var cold = NutsStudy.Run(trial with { Warmup = 0 }, null);
        Assert.Equal(fit.Nuts!.Work[0].Start, cold.Nuts!.Work[0].Start);
    }

    // The study ran before the check looked at the number of warm-up steps. Its fits with 10 steps must still be able to pass.
    [Fact]
    public void AShortWarmupIsNotAWarningInTheStudy()
    {
        // The first seed passes here. The others are for a processor that rounds differently.
        Assert.Contains(Enumerable.Range(71000503, 20), seed =>
            !NutsStudy.Run(new Trial("short", "independent", seed, 4, 1000, Design.Width("independent"), Warmup: 10), null).Warning);
    }
}
