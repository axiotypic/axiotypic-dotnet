// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using static Axiotypic.Statistics.Bayesian.SamplingDiagnostic;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks that one chain never gives a clean sampling check, and that nothing which needs a clean check accepts it.</summary>
public sealed class OneChainTests
{
    private const string Reason = "One chain cannot show whether chains from other starts agree. Run at least two, and preferably four.";

    // Only a missing comparison can fail a check with these limits.
    private static readonly SamplingCheckOptions s_loose =
        new(maxRHat: 100, minEssPerChain: 0, minEbfmi: 0, maxDivergencesPerChain: int.MaxValue, maxDepthHitsPerChain: int.MaxValue);

    private static readonly ObservationTarget s_observations = new("y", ["a", "b", "c", "d"], "measurement", "common mean");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The model of issue 1832, where one chain used to pass.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void OnlySeveralChainsCanPass(int chains)
    {
        var model = new Model();
        var m = model.Parameter("m", new Normal(0, 1));
        model.Observe("y", new Normal(m, 1), [0d]);
        var fit = model.Sample(new NutsOptions(42) { Chains = chains, Warmup = 500, Draws = 2000 }, cancellationToken: Token);
        foreach (var draws in new[] { fit, SavedPosteriorFiles.Reload(fit) })
        {
            var check = draws.CheckSampling(null, Token);
            Assert.Empty(check.Findings);
            Assert.Equal(chains > 1, check.Passed);
            Assert.Equal(chains > 1, draws.Trace(draws.Quantities[0]).Check.Passed);
            Assert.InRange(draws["m"].Summary(0, 0.9, Token).RankNormalizedRHat, 0.99, 1.01);
            if (chains == 1)
            {
                AssertOnlyTheChainsAreMissing(check);
                Assert.Equal($"The sampling check did not pass. It found no problem, and 1 check was incomplete.\n\nWarning: The check of rank R-hat is incomplete. {Reason}\n",
                    check.ToString());
            }
        }
    }

    // A chain cannot cross between the peaks at -10 and 10. The true mean is 0, and the halves of the chain agree about a wrong one.
    [Fact]
    public void AChainThatMissesHalfOfThePosteriorCannotPass()
    {
        var model = new Model();
        var b = model.Parameter("b", new Normal(0, 100));
        model.AddLogDensity(Functions.LogAddExp(-0.5 * (b + 10) * (b + 10), -0.5 * (b - 10) * (b - 10)));
        var fit = model.Sample(new NutsOptions(1) { Chains = 1 }, cancellationToken: Token);
        Assert.InRange(Math.Abs(fit["b"].Draws().Average()), 9, 11);
        var check = fit.CheckSampling(null, Token);
        Assert.Empty(check.Findings);
        AssertOnlyTheChainsAreMissing(check);
    }

    [Fact]
    public void DriftIsStillAFindingAndItsLimitIsApartFromTheMissingChains()
    {
        var fit = Fit(draw => draw < 500 ? 0 : 1);
        var check = fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 0), Token);
        AssertOnlyTheChainsAreMissing(check);
        var finding = Assert.Single(check.Findings);
        Assert.Equal((RankNormalizedRHat, 1.01), (finding.Diagnostic, finding.Limit));
        Assert.True(finding.Value > 1.01);
        Assert.StartsWith("x  one-chain rank R-hat ", finding.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("x: one-chain rank R-hat ", finding.Describe(ContentOptions.Default).ToString(), StringComparison.Ordinal);
        Assert.Contains("at least two chains", finding.Advice, StringComparison.Ordinal);

        // A higher limit clears the finding and no more.
        var loose = fit.CheckSampling(new SamplingCheckOptions(maxRHat: finding.Value, minEssPerChain: 0), Token);
        Assert.Empty(loose.Findings);
        AssertOnlyTheChainsAreMissing(loose);
    }

    [Fact]
    public void AConstantChainHasUndefinedMeasuresAndNoComparison()
    {
        var check = Fit(_ => 1, noise: 0).CheckSampling(null, Token);
        AssertOnlyTheChainsAreMissing(check);
        Assert.Equal([RankNormalizedRHat, BulkEffectiveSampleSize, TailEffectiveSampleSize], check.Findings.Select(item => item.Diagnostic));
        Assert.All(check.Findings, item => Assert.True(double.IsNaN(item.Value)));
        Assert.Contains("one-chain rank R-hat undefined", check.Findings[0].ToString(), StringComparison.Ordinal);
    }

    // A longer run alone would not help, so the reason names both problems.
    [Theory]
    [InlineData(1, "Rank R-hat needs at least four draws per chain. " + Reason, "unavailable")]
    [InlineData(3, "Rank R-hat needs at least four draws per chain. " + Reason, "unavailable")]
    [InlineData(5, Reason, "incomplete")]
    public void AShortChainNamesEachThingThatIsMissing(int draws, string reason, string state)
    {
        var check = Fit(_ => 0, draws: draws).CheckSampling(s_loose, Token);
        Assert.False(check.Passed);
        var missing = Assert.Single(check.Unavailable, item => item.Diagnostic == RankNormalizedRHat);
        Assert.Equal(reason, missing.Reason);
        Assert.Equal($"rank R-hat {state}. {reason}", missing.ToString());
        Assert.Equal(draws < 2 ? 4 : 3, check.Unavailable.Count);
    }

    // The guide gives this test to callers who explore with one chain. It must not hide a dropped parameter or a short chain.
    [Fact]
    public void TheTestForExploringGivesTheEarlierResult()
    {
        var model = new Model();
        model.Parameter("a", new Normal(0, 1));
        model.Parameter("b", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(5) { Chains = 1 }, cancellationToken: Token);
        Assert.True(IsCleanSoFar(fit.CheckSampling(null, Token)));
        Assert.False(IsCleanSoFar(fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 100_000), Token)));
        var kept = fit.Keep("a").CheckSampling(null, Token);
        Assert.False(IsCleanSoFar(kept));
        Assert.Equal($"{Reason} The draws omit the parameter 'b'. Check the fit before calling Keep.", kept.Unavailable[0].Reason);
        Assert.Equal("The draws omit the parameter 'b'. Check the fit before calling Keep.", kept.Unavailable[1].Reason);
        Assert.False(IsCleanSoFar(Fit(_ => 0, draws: 3).CheckSampling(s_loose, Token)));

        static bool IsCleanSoFar(SamplingCheck check) =>
            check.Findings.Count == 0 && check.Unavailable.All(missing => missing.Diagnostic == RankNormalizedRHat);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RefitsOfFlaggedRowsNeedSeveralChains(int chains)
    {
        var model = Observed();
        // Three draws are too few to fit a tail, so each row has a warning.
        var fit = model.Sample(new NutsOptions(17) { Warmup = 30, Draws = 3 }, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "y", Token).Loo(Token);
        var report = model.RefitFlagged(score, Short(chains), checks: s_loose, cancellationToken: Token);
        Assert.Equal(4, report.Attempts.Count);
        Assert.Equal(chains > 1, report.IsComplete);
        Assert.All(report.Attempts, attempt => AssertGate(chains, attempt.Status, attempt.Check, attempt.Elpd));
        Assert.Equal(chains == 1, ReferenceEquals(score, report.Score));
        AssertReportNamesTheCause(chains, report);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void CrossValidationNeedsSeveralChains(int chains)
    {
        var report = Observed().CrossValidate("y", [0, 0, 1, 1], Short(chains), checks: s_loose, cancellationToken: Token);
        Assert.Equal(chains > 1, report.Elpd is not null);
        Assert.Equal(2, report.Attempts.Count);
        Assert.All(report.Attempts, attempt => Assert.All(attempt.Units, unit => AssertGate(chains, attempt.Status, attempt.Check, unit.Elpd)));
        AssertReportNamesTheCause(chains, report);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ForecastsNeedSeveralChains(int chains)
    {
        var report = Observed().ValidateForecasts("y", 1, 2, Short(chains), refitEveryOrigin: true, checks: s_loose, cancellationToken: Token);
        Assert.Equal(chains > 1, report.Elpd is not null);
        Assert.Equal(2, report.Attempts.Count);
        Assert.All(report.Attempts, attempt => AssertGate(chains, attempt.Status, attempt.Check, attempt.Elpd));
        AssertReportNamesTheCause(chains, report);
    }

    [Fact]
    public void InfluenceNeedsSeveralChainsInTheFullFitAndInEachRefit()
    {
        var model = Observed();
        var target = new InfluenceTarget(s_observations, "mu", "mean");
        var single = model.Sample(Short(1), cancellationToken: Token);
        var error = Assert.Throws<InvalidOperationException>(() => model.LogLikelihood(single, "y", Token).Loo(Token)
            .Influence(single, target, ["a"], Short(2) with { Seed = 200 }, model.LeaveOut, checks: s_loose, cancellationToken: Token));
        Assert.Equal($"The full fit failed its sampling check. rank R-hat incomplete. {Reason}", error.Message);

        var full = model.Sample(Short(2), cancellationToken: Token);
        foreach (var chains in new[] { 1, 2 })
        {
            var report = model.LogLikelihood(full, "y", Token).Loo(Token)
                .Influence(full, target, ["a", "b"], Short(chains) with { Seed = 200 }, model.LeaveOut, checks: s_loose, cancellationToken: Token);
            Assert.All(report.Rows, row => AssertGate(chains, row.Attempt.Status, row.Attempt.Check, row.Change));
            AssertReportNamesTheCause(chains, report);
        }
    }

    private static void AssertGate(int chains, RefitStatus status, SamplingCheck? check, double? result)
    {
        Assert.Equal(chains == 1 ? RefitStatus.CheckFailed : RefitStatus.Succeeded, status);
        Assert.Equal(chains > 1, result is not null);
        Assert.Empty(check!.Findings);
        if (chains == 1)
        {
            AssertOnlyTheChainsAreMissing(check);
        }
    }

    // The checks have no finding, so the report is the only text that says what to change. It says so once.
    private static void AssertReportNamesTheCause(int chains, IContentSource report)
    {
        foreach (var options in new[] { ContentOptions.Default, new ContentOptions { MaxRows = 1 } })
        {
            var text = TextContentWriter.Render(report, options);
            Assert.Equal(chains == 1 ? 2 : 1, text.Split("Set Chains to at least two.").Length);
            Assert.Equal(chains == 1, text.Contains("CheckFailed accounts for", StringComparison.Ordinal));
        }
    }

    private static void AssertOnlyTheChainsAreMissing(SamplingCheck check)
    {
        Assert.False(check.Passed);
        var missing = Assert.Single(check.Unavailable);
        Assert.Equal((RankNormalizedRHat, Reason), (missing.Diagnostic, missing.Reason));
    }

    private static NutsOptions Short(int chains) => new(100) { Chains = chains, Warmup = 75, Draws = 60 };

    private static Model Observed()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [-0.5, 0.1, 0.6, 1.2]);
        model.IdentifyObservations(s_observations);
        return model;
    }

    /// <summary>One chain of independent normal draws around a mean that can depend on the draw.</summary>
    private static Posterior Fit(Func<int, double> mean, double noise = 1, int draws = 1000)
    {
        var random = new Numerics.RandomNumbers.Philox(1832);
        var variable = new VariableDraws(1, draws, "x", 1, null, null, derived: false);
        var records = new NutsDrawDiagnostics[draws];
        for (var draw = 0; draw < draws; draw++)
        {
            variable.Store(0, draw, [mean(draw) + (noise * Distributions.NormalDistribution.Standard.Sample(random))], ParameterTransform.Identity);
            records[draw] = new NutsDrawDiagnostics(-1, draw % 2, Sampling.NutsTermination.Turning, 1, 1, 0.9, 0);
        }

        var sampler = new SamplerDiagnostics(new NutsOptions(1832) { Chains = 1, Draws = draws }, [records]);
        return new Posterior(new SavedDraws(1832, [variable], [], 0, Sampler: sampler));
    }
}
