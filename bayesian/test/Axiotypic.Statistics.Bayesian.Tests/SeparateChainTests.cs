// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class SeparateChainTests
{
    private const int Chains = 4;
    private const int Draws = 500;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachChainHoldsOnlyItsOwnDraws()
    {
        var fit = Fit();
        var (group, weighted) = Expand(fit, 2.5, 0.01);
        var moved = group.ResampleAndMove(weighted, 4, cancellationToken: Token);
        Assert.True(moved.HasSeparateChains);
        var rows = weighted.Draws;
        Assert.All(moved.Ancestors.Select((ancestor, i) => (ancestor, i)), item =>
            Assert.Equal(item.i / Draws, item.ancestor / rows));
        for (var chain = 0; chain < Chains; chain++)
        {
            Assert.Subset(fit["c"].ByChain()[chain].ToHashSet(), moved["c"].ByChain()[chain].ToHashSet());
        }

        Assert.True(moved.Keep("e").HasSeparateChains);
        Assert.True(double.IsFinite(group.Simulate(moved, 3, Token)["e.next"].Summary(0, 0.9, Token).RHat));
    }

    // With a table of every row for each chain, the cost would grow with the square of the number of chains.
    [Fact]
    public void AChainTakesMemoryOnlyForItsOwnRows()
    {
        var weighted = Fit().Reweight(draw => draw["c"], cancellationToken: Token);
        _ = new ParticleDistribution(weighted, chain: 0);
        var before = AllocationCounter.Start();
        var distribution = new ParticleDistribution(weighted, chain: 2);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 8 * Draws, (8 * Draws) + 1000);

        // The rows still count from the first chain.
        var rng = InferenceStreams.Create(1, InferenceOperation.Resample, 0, 0);
        Assert.All(distribution.Systematic(Draws, rng, Token), row => Assert.Equal(2, row / Draws));
        Assert.All(Enumerable.Range(0, Draws), _ => Assert.Equal(2, distribution.Sample(rng) / Draws));
    }

    // Every parameter is normal given the fitted row, so the target of a chain is a weighted sum over its rows, with no
    // sampling error. The weights of the source are uneven, and the scales of the new parameters differ by about 1,000.
    // The standard error of a mean of 500 draws is 0.045 standard deviations, and that of a standard deviation is 3%.
    // The bounds were set first. Without the weights of the source, the mean of c would be off by about 0.4.
    [Fact]
    [Trait("Tier", "Slow")]
    public void EachChainHasTheExactTargetOfItsOwnWeightedRows()
    {
        const double Near = 1.2, Small = 0.001, Far = 2, Large = 5;
        var fit = Fit(25);
        var source = fit.Reweight(draw => Ratio(draw.Draw, draw["c"]), cancellationToken: Token);
        var group = source.BeginUpdate();
        var center = group.Retain("c");
        group.Observe("near", new Normal(group.Parameter("narrow", new Normal(center, 1)), Small), [Near]);
        group.Observe("far", new Normal(group.Parameter("wide", new Normal(2 * center, 1)), Large), [Far]);
        var moved = group.ResampleAndMove(group.Update(2, cancellationToken: Token), 12, cancellationToken: Token);
        double narrow = 1 / (1 + (1 / (Small * Small))), wide = 1 / (1 + (1 / (Large * Large)));
        for (var chain = 0; chain < Chains; chain++)
        {
            var rows = fit["c"].ByChain()[chain];
            var logs = rows.Select((c, draw) => Ratio(draw, c) - (0.5 * (Near - c) * (Near - c) / (1 + (Small * Small)))
                - (0.5 * (Far - (2 * c)) * (Far - (2 * c)) / (1 + (Large * Large)))).ToArray();
            var masses = logs.Select(value => Math.Exp(value - logs.Max())).ToArray();
            AssertMoments("c", c => c, 0);
            AssertMoments("narrow", c => narrow * (c + (Near / (Small * Small))), narrow);
            AssertMoments("wide", c => wide * ((2 * c) + (Far / (Large * Large))), wide);

            void AssertMoments(string name, Func<double, double> conditionalMean, double conditionalVariance)
            {
                var means = rows.Select(conditionalMean).ToArray();
                var mean = means.Zip(masses, (value, mass) => value * mass).Sum() / masses.Sum();
                var deviation = Math.Sqrt(conditionalVariance +
                    (means.Zip(masses, (value, mass) => (value - mean) * (value - mean) * mass).Sum() / masses.Sum()));
                var values = moved[name].ByChain()[chain];
                Assert.InRange((values.Average() - mean) / deviation, -0.2, 0.2);
                Assert.InRange(Math.Sqrt(values.Average(value => (value - mean) * (value - mean))) / deviation, 0.85, 1.15);
            }
        }

        static double Ratio(int draw, double c) => draw % 10 == 3 ? double.NegativeInfinity : (0.8 * c) + (0.3 * (draw % 4));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void RHatNeedsFourDrawsInEachChain(int draws)
    {
        var model = new Model();
        model.Parameter("c", new Normal(0, 1));
        var (group, weighted) = Expand(model.Sample(Options(24) with { Draws = draws }, cancellationToken: Token), 1.0, 1.0);
        var moved = group.ResampleAndMove(weighted, 1, 0.5, cancellationToken: Token);
        Assert.True(moved.HasSeparateChains);
        Assert.Equal(draws < 4, double.IsNaN(moved["e"].Summary(0, 0.9, Token).RHat));
        Assert.Equal(draws < 4, moved.RHatUnavailableReason?.Contains("at least four draws", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void RHatIsNearOneAfterGoodMoves()
    {
        var (group, weighted) = Expand(Fit(), 1.0, 1.0);
        var moved = group.ResampleAndMove(weighted, 5, cancellationToken: Token);
        foreach (var name in (string[])["c", "e"])
        {
            var summary = moved[name].Summary(0, 0.9, Token);
            Assert.InRange(summary.RHat, 0.99, 1.02);
            Assert.InRange(summary.RankNormalizedRHat, 0.99, 1.02);
            Assert.True(double.IsNaN(summary.EffectiveSampleSize));
            Assert.True(double.IsNaN(summary.BulkEffectiveSampleSize));
            Assert.True(double.IsNaN(summary.TailEffectiveSampleSize));
        }
    }

    // One chain of the fit sits in the other mode. No swap between chains may hide that.
    [Fact]
    public void RHatStillShowsThatTheOriginalChainsDisagree()
    {
        var fit = FitTwoModes(21, -4, 4, 4, 4);
        Assert.True(fit["c"].Summary(0, 0.9, Token).RankNormalizedRHat > 1.2);
        var group = fit.BeginUpdate();
        group.Retain("c");
        group.Parameter("e", new Normal(0, 1));
        var moved = group.ResampleAndMove(group.Update(cancellationToken: Token), 10, cancellationToken: Token);
        Assert.True(moved["c"].Summary(0, 0.9, Token).RankNormalizedRHat > 1.2);
        Assert.InRange(moved["e"].Summary(0, 0.9, Token).RankNormalizedRHat, 0.99, 1.02);
    }

    // In the lowest rows of the first chain, the prior is narrower than one rounding step, so those draws never move, and
    // no other row takes them. With this seed, tuning itself succeeds, so only the recorded sweeps can show it.
    [Theory]
    [InlineData(200, false)]
    [InlineData(100, true)]
    public void OneChainWithTooManyDrawsInPlaceIsAFailure(int stuck, bool succeeded)
    {
        var fit = FitTwoModes(26, -4, 4, 4, 4);
        var ordered = fit["c"].Draws().Order().ToArray();
        var group = fit.BeginUpdate();
        var center = group.Retain("c");
        var below = Functions.Logistic(1e12 * ((0.5 * (ordered[stuck - 1] + ordered[stuck])) - center));
        group.Parameter("e", new Normal(10 + center, 0.01 * Functions.Exp(-50 * below)));
        var weighted = group.Update(cancellationToken: Token);
        var moved = group.ResampleAndMove(weighted, 5, cancellationToken: Token);
        double[] before = weighted["e"].Draws(), after = moved["e"].Draws();
        var inPlace = Enumerable.Range(0, after.Length).Where(i => after[i] == before[moved.Ancestors[i]]).ToArray();
        Assert.Equal(stuck, inPlace.Length);
        Assert.All(inPlace, i => Assert.InRange(i, 0, Draws - 1));

        // Over all the chains, less than a quarter of the draws stay in place in both cases.
        Assert.True(inPlace.Length < 0.25 * after.Length);
        var tuning = moved.MoveDiagnostics!.Tuning!;
        Assert.Equal(800, tuning.Transitions);
        Assert.Equal(succeeded, tuning.Succeeded);
        Assert.Equal(succeeded, tuning.Warning is null);
    }

    // The target lies far from every fitted row, and the limit on depth keeps the chains near their own ancestors.
    [Fact]
    public void RHatShowsMovesThatAreTooFew()
    {
        var (group, weighted) = Expand(Fit(), 9.0, 0.1);
        var moved = group.ResampleAndMove(weighted, 1, maxDepth: 1, cancellationToken: Token);
        Assert.True(moved["c"].Summary(0, 0.9, Token).RankNormalizedRHat > 1.05);
    }

    [Fact]
    public void AFixedStepSizeAlsoKeepsTheChainsApart()
    {
        var (group, weighted) = Expand(Fit(), 1.0, 0.1);
        var moved = group.ResampleAndMove(weighted, 1, 0.1, cancellationToken: Token);
        Assert.Null(moved.MoveDiagnostics!.Tuning);
        Assert.True(moved.HasSeparateChains);
        Assert.Null(moved.RHatUnavailableReason);
        Assert.All(moved.Ancestors.Select((ancestor, i) => (ancestor, i)), item =>
            Assert.Equal(item.i / Draws, item.ancestor / weighted.Draws));
        Assert.True(double.IsFinite(moved["e"].Summary(0, 0.9, Token).RankNormalizedRHat));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.1)]
    public void OneChainHasNoRHatAndSaysWhy(double? stepSize)
    {
        var model = new Model();
        model.Parameter("c", new Normal(0, 1));
        var (group, weighted) = Expand(model.SamplePrior(Draws, 22, Token), 1.0, 1.0);
        var moved = group.ResampleAndMove(weighted, 1, stepSize, cancellationToken: Token);
        AssertNoRHat(moved, "only one chain");
        Assert.Equal(weighted.Resample(cancellationToken: Token).Ancestors, moved.Ancestors);
    }

    // An earlier selection from one pool can put copies of a draw in several chains.
    [Fact]
    public void DrawsThatWentThroughResampleHaveNoRHatAndSayWhy()
    {
        var resampled = Fit().Reweight(draw => 3 * draw["c"], cancellationToken: Token).Resample(cancellationToken: Token);
        AssertNoRHat(resampled, "Resample selected across all chains", "c");
        var (group, weighted) = Expand(resampled, 1.0, 1.0);
        var moved = group.ResampleAndMove(weighted, 1, cancellationToken: Token);
        AssertNoRHat(moved, "Resample selected across all chains");

        // Each chain still selects only from its own draws.
        Assert.All(moved.Ancestors.Select((ancestor, i) => (ancestor, i)), item =>
            Assert.Equal(item.i / Draws, item.ancestor / weighted.Draws));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.1)]
    public void AChainWithoutWeightIsAnErrorThatNamesIt(double? stepSize)
    {
        var source = Fit().Reweight(draw => draw.Chain == 2 ? double.NegativeInfinity : 0, cancellationToken: Token);
        var (group, weighted) = Expand(source, 1.0, 1.0);
        var error = Assert.Throws<InvalidOperationException>(() =>
            group.ResampleAndMove(weighted, 1, stepSize, cancellationToken: Token));
        Assert.StartsWith("Chain 2 has no valid draw", error.Message, StringComparison.Ordinal);
        Assert.Contains("zero weight", error.Message, StringComparison.Ordinal);
    }

    // The likelihood is finite, but a step of its calculation overflows for every draw of the second chain.
    [Fact]
    public void AChainWithoutAFiniteStartIsAnErrorThatNamesIt()
    {
        var fit = FitTwoModes(23, -4, 4);
        var group = fit.BeginUpdate();
        var effect = group.Parameter("e", new Normal(0, 1));
        group.AddLogLikelihood(1 / (1 + Functions.Exp((300 * group.Retain("c")) + effect)));
        var weighted = group.Update(cancellationToken: Token);
        var error = Assert.Throws<InvalidOperationException>(() => group.ResampleAndMove(weighted, 1, cancellationToken: Token));
        Assert.StartsWith("Chain 1 has no valid draw", error.Message, StringComparison.Ordinal);
        Assert.Contains("chain 1, draw 0", error.Message, StringComparison.Ordinal);
    }

    // The calculation overflows for about half of the draws of the second chain. That chain has almost no weight, but it
    // still gives half of the moved draws.
    [Fact]
    public void RejectedMassCountsEveryChainEqually()
    {
        const double Slope = 177.5;
        var fit = FitTwoModes(23, -4, 4);
        var group = fit.Reweight(draw => draw.Chain == 1 ? -50 : 0, cancellationToken: Token).BeginUpdate();
        group.Parameter("e", new Normal(0, 1));
        group.AddLogLikelihood(1 / (1 + Functions.Exp(Slope * group.Retain("c"))));
        var weighted = group.Update(cancellationToken: Token);
        var diagnostics = group.ResampleAndMove(weighted, 1, 0.1, cancellationToken: Token).MoveDiagnostics!;
        var expected = Enumerable.Range(0, 2).Average(chain =>
        {
            var masses = Enumerable.Range(0, Draws).Select(draw =>
                Math.Exp(weighted.RawLogWeights()[chain, draw] + (50 * chain))).ToArray();
            return masses.Where((_, draw) => Overflows(fit["c"].ByChain()[chain][draw])).Sum() / masses.Sum();
        });
        Assert.All(fit["c"].ByChain()[0], value => Assert.True(value < 0));
        Assert.InRange(expected, 0.125, 0.375);
        Assert.Equal(expected, diagnostics.RejectedMass, 11);

        static bool Overflows(double center) => double.IsInfinity(Math.Exp(Slope * center));
    }

    // The bounds and the threshold were set before these seeds ran.
    [Fact]
    [Trait("Tier", "Slow")]
    public void RHatIsAtLeastOnePointZeroOneWheneverShortMovesGiveAWrongResult()
    {
        const double Error = 0.001;
        var precision = 1 / (2 + (Error * Error));
        var wrong = 0;
        for (var seed = 5000UL; seed < 5020; seed++)
        {
            var (group, weighted) = Expand(Fit(seed), 2.5, Error);
            var moved = group.ResampleAndMove(weighted, 1, maxDepth: 1, cancellationToken: Token);
            var fitted = moved["c"].Summary(0, 0.9, Token);
            var effect = moved["e"].Summary(0, 0.9, Token);
            var deviation = Error * Math.Sqrt(2 * precision);
            if (Math.Abs(effect.Mean - (5 * precision)) > 0.25 * deviation ||
                effect.StandardDeviation / deviation is not (> 0.75 and < 1.25))
            {
                wrong++;
                Assert.True(Math.Max(fitted.RankNormalizedRHat, effect.RankNormalizedRHat) >= 1.01, $"Seed {seed}.");
            }
        }

        Assert.InRange(wrong, 10, 20);
    }

    [Fact]
    public void ALaterSelectionFromOnePoolEndsTheSeparation()
    {
        var (group, weighted) = Expand(Fit(), 1.0, 1.0);
        var next = group.ResampleAndMove(weighted, 1, cancellationToken: Token).Reweight(_ => 0, cancellationToken: Token);
        Assert.True(double.IsNaN(next["e"].Summary(0, 0.9, Token).RHat));
        AssertNoRHat(next.Resample(cancellationToken: Token), "Resample selected across all chains");
    }

    private static void AssertNoRHat(ResampledPosterior draws, string reason, string name = "e")
    {
        Assert.False(draws.HasSeparateChains);
        Assert.Contains(reason, draws.RHatUnavailableReason, StringComparison.Ordinal);
        Assert.True(double.IsNaN(draws[name].Summary().RHat));
        Assert.True(double.IsNaN(draws[name].Summary().RankNormalizedRHat));
    }

    private static NutsOptions Options(ulong seed) => new(seed) { Chains = Chains, Warmup = 200, Draws = Draws };

    private static Posterior Fit(ulong seed = 20)
    {
        var model = new Model();
        model.Parameter("c", new Normal(0, 1));
        return model.Sample(Options(seed), cancellationToken: Token);
    }

    // Each chain stays in the mode that it starts from. The modes lie at -4 and 4, with a standard deviation of 0.3.
    private static Posterior FitTwoModes(ulong seed, params double[] starts)
    {
        var model = new Model();
        var center = model.Parameter("c", new Normal(0, 1));
        model.AddLogDensity((0.5 * center * center) + Functions.Log(Peak(center - 4) + Peak(center + 4)));
        // These seeds and this target keep the chains in their starting modes during warm-up.
        return model.Sample(Options(seed) with { Chains = starts.Length, TargetAcceptance = 0.8 },
            initialPositions: Array.ConvertAll(starts, start => new[] { start }), cancellationToken: Token);

        static Expr Peak(Expr distance) => Functions.Exp(-0.5 * distance * distance / 0.09);
    }

    private static (UpdateModel Group, UpdatedPosterior Weighted) Expand(ParameterDraws source, double y, double error)
    {
        var group = source.BeginUpdate();
        var effect = group.Parameter("e", new Normal(group.Retain("c"), 1));
        group.Observe("y", new Normal(effect, error), [y]);
        group.Outcome("e.next", new Normal(effect, 1), 1);
        return (group, group.Update(2, cancellationToken: Token));
    }
}
