// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using static Axiotypic.Statistics.Bayesian.SamplingDiagnostic;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks that a warm-up too short to learn the scales never gives a clean sampling check, and that nothing which needs one accepts it.</summary>
public sealed class ShortWarmupTests
{
    private const string Advice = "With so few steps, the sampler cannot learn a scale for each parameter and uses the same one for all. " +
        "Raise Warmup, preferably to its default of 500. If you want equal scales, set AdaptMass to false.";

    // Only the number of warm-up steps can fail a check with these limits.
    private static readonly SamplingCheckOptions s_loose =
        new(maxRHat: 100, minEssPerChain: 0, minEbfmi: 0, maxDivergencesPerChain: int.MaxValue, maxDepthHitsPerChain: int.MaxValue);

    private static readonly ObservationTarget s_observations = new("y", ["a", "b", "c", "d"], "measurement", "common mean");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, true, false)]
    [InlineData(19, true, false)]
    [InlineData(20, true, true)]
    [InlineData(1, false, true)]
    [InlineData(19, false, true)]
    public void AFitNeedsTwentyStepsToLearnTheScales(int warmup, bool adaptMass, bool passes)
    {
        var fit = TwoScales().Sample(new NutsOptions(1008) { Warmup = warmup, AdaptMass = adaptMass, Draws = 50 }, cancellationToken: Token);
        foreach (var draws in new[] { fit, SavedPosteriorFiles.Reload(fit) })
        {
            foreach (var check in new[] { draws.CheckSampling(s_loose, Token), draws.Trace(draws.Quantities[0], s_loose).Check })
            {
                Assert.Equal(passes, check.Passed);
                Assert.Empty(check.Unavailable);
                if (!passes)
                {
                    AssertOnlyTheWarmupIsShort(check, warmup);
                }
            }
        }
    }

    [Fact]
    public void TheWarningGivesTheStepsAndSaysWhatToChange()
    {
        var check = TwoScales().Sample(new NutsOptions(1008) { Warmup = 19, Draws = 50 }, cancellationToken: Token).CheckSampling(s_loose, Token);
        Assert.Equal($"Each chain  warm-up steps 19 (minimum 20). {Advice}", Assert.Single(check.Findings).ToString());
        Assert.Equal($"The sampling check did not pass. It found 1 problem.\n\nWarning: Each chain: warm-up steps 19 (minimum 20). {Advice}\n", check.ToString());
        var french = TextContentWriter.Render(check, new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("fr-FR") });
        Assert.Contains("Each chain: warm-up steps 19 (minimum 20).", french, StringComparison.Ordinal);
    }

    // The short warm-up can cause the others, and a report can show only the first finding.
    [Fact]
    public void TheWarmupComesBeforeTheOtherFindings()
    {
        var fit = TwoScales().Sample(new NutsOptions(1008) { Warmup = 19, Draws = 50 }, cancellationToken: Token);
        var check = fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 100_000), Token);
        Assert.True(check.Findings.Count > 4);
        Assert.Equal(WarmupSteps, check.Findings[0].Diagnostic);
        Assert.Single(check.Findings, finding => finding.Diagnostic == WarmupSteps);
    }

    // The guide says this, so a caller who wants equal scales can keep the earlier result.
    [Fact]
    public void TurningTheScalesOffGivesTheSameDraws()
    {
        var model = TwoScales();
        var options = new NutsOptions(1008) { Warmup = 19, Draws = 50 };
        var learned = model.Sample(options, cancellationToken: Token);
        var off = model.Sample(options with { AdaptMass = false }, cancellationToken: Token);
        Assert.Equal(learned.Quantities.Select(quantity => quantity.Draws()), off.Quantities.Select(quantity => quantity.Draws()));
    }

    // The file does not give the number of steps.
    [Theory]
    [InlineData("original")]
    [InlineData("moved")]
    [InlineData("weighted")]
    public void AnImportHasNoResultForItsWarmup(string file)
    {
        var check = NetMCImportTests.Import(file).CheckSampling(s_loose, Token);
        Assert.DoesNotContain(check.Findings, finding => finding.Diagnostic == WarmupSteps);
        Assert.DoesNotContain(check.Unavailable, missing => missing.Diagnostic == WarmupSteps);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(20)]
    public void RefitsOfFlaggedRowsNeedTwentySteps(int warmup)
    {
        var model = Observed();
        // Three draws are too few to fit a tail, so each row has a warning.
        var fit = model.Sample(new NutsOptions(17) { Warmup = 30, Draws = 3 }, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "y", Token).Loo(Token);
        var report = model.RefitFlagged(score, Brief(warmup), checks: s_loose, cancellationToken: Token);
        Assert.Equal(4, report.Attempts.Count);
        Assert.Equal(warmup >= 20, report.IsComplete);
        Assert.All(report.Attempts, attempt => AssertGate(warmup, attempt.Status, attempt.Check, attempt.Elpd));
        AssertReportNamesTheCause(warmup, report);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(19)]
    [InlineData(20)]
    public void CrossValidationNeedsTwentySteps(int warmup)
    {
        var report = Observed().CrossValidate("y", [0, 0, 1, 1], Brief(warmup), checks: s_loose, cancellationToken: Token);
        Assert.Equal(warmup >= 20, report.Elpd is not null);
        Assert.Equal(2, report.Attempts.Count);
        Assert.All(report.Attempts, attempt => Assert.All(attempt.Units, unit => AssertGate(warmup, attempt.Status, attempt.Check, unit.Elpd)));
        AssertReportNamesTheCause(warmup, report);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(20)]
    public void ForecastsNeedTwentySteps(int warmup)
    {
        var report = Observed().ValidateForecasts("y", 1, 2, Brief(warmup), refitEveryOrigin: true, checks: s_loose, cancellationToken: Token);
        Assert.Equal(warmup >= 20, report.Elpd is not null);
        Assert.Equal(2, report.Attempts.Count);
        Assert.All(report.Attempts, attempt => AssertGate(warmup, attempt.Status, attempt.Check, attempt.Elpd));
        AssertReportNamesTheCause(warmup, report);
    }

    [Fact]
    public void InfluenceNeedsTwentyStepsInTheFullFitAndInEachRefit()
    {
        var model = Observed();
        var target = new InfluenceTarget(s_observations, "mu", "mean");
        var brief = model.Sample(Brief(19), cancellationToken: Token);
        var error = Assert.Throws<InvalidOperationException>(() => model.LogLikelihood(brief, "y", Token).Loo(Token)
            .Influence(brief, target, ["a"], Brief(20) with { Seed = 200 }, model.LeaveOut, checks: s_loose, cancellationToken: Token));
        Assert.Equal($"The full fit failed its sampling check. Each chain  warm-up steps 19 (minimum 20). {Advice}", error.Message);

        var full = model.Sample(Brief(20), cancellationToken: Token);
        foreach (var warmup in new[] { 19, 20 })
        {
            var report = model.LogLikelihood(full, "y", Token).Loo(Token)
                .Influence(full, target, ["a", "b"], Brief(warmup) with { Seed = 200 }, model.LeaveOut, checks: s_loose, cancellationToken: Token);
            Assert.All(report.Rows, row => AssertGate(warmup, row.Attempt.Status, row.Attempt.Check, row.Change));
            AssertReportNamesTheCause(warmup, report);
        }
    }

    // One step can leave a chain in one place, so these fits have other findings too.
    [Fact]
    public void AReportCountsOneStepInTheSingular()
    {
        var report = Observed().CrossValidate("y", [0, 0, 1, 1], Brief(1), checks: s_loose, cancellationToken: Token);
        Assert.Null(report.Elpd);
        Assert.Contains("A fit with 1 warm-up step cannot pass its sampling check", report.ToString(), StringComparison.Ordinal);
    }

    // Equal scales are then the caller's choice, and the refits give their scores.
    [Fact]
    public void RefitsWithTheScalesOffCanPass()
    {
        var report = Observed().CrossValidate("y", [0, 0, 1, 1], Brief(19) with { AdaptMass = false }, checks: s_loose, cancellationToken: Token);
        Assert.NotNull(report.Elpd);
        AssertReportNamesTheCause(20, report);
    }

    private static void AssertGate(int warmup, RefitStatus status, SamplingCheck? check, double? result)
    {
        Assert.Equal(warmup < 20 ? RefitStatus.CheckFailed : RefitStatus.Succeeded, status);
        Assert.Equal(warmup >= 20, result is not null);
        if (warmup < 20)
        {
            AssertOnlyTheWarmupIsShort(check!, warmup);
        }
        else
        {
            Assert.True(check!.Passed);
        }
    }

    // The table of a report shows only the status of each fit, so the report says once what to change.
    private static void AssertReportNamesTheCause(int warmup, IContentSource report)
    {
        foreach (var options in new[] { ContentOptions.Default, new ContentOptions { MaxRows = 1 } })
        {
            var text = TextContentWriter.Render(report, options);
            Assert.Equal(warmup < 20 ? 2 : 1, text.Split("Raise Warmup, preferably to its default of 500.").Length);
            Assert.Equal(warmup < 20, text.Contains($"A fit with {warmup} warm-up steps cannot pass its sampling check", StringComparison.Ordinal));
            Assert.DoesNotContain("one chain", text, StringComparison.Ordinal);
        }
    }

    private static void AssertOnlyTheWarmupIsShort(SamplingCheck check, int warmup)
    {
        Assert.False(check.Passed);
        Assert.Empty(check.Unavailable);
        var finding = Assert.Single(check.Findings);
        Assert.Equal((WarmupSteps, (double)warmup, 20.0), (finding.Diagnostic, finding.Value, finding.Limit));
        Assert.Null(finding.Quantity);
        Assert.Null(finding.Chain);
    }

    private static NutsOptions Brief(int warmup) => new(100) { Chains = 2, Warmup = warmup, Draws = 60 };

    // The model of issue 2142.
    private static Model TwoScales()
    {
        var model = new Model();
        model.Parameter("narrow", new Normal(0, 1));
        model.Parameter("wide", new Normal(0, 100));
        return model;
    }

    private static Model Observed()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [-0.5, 0.1, 0.6, 1.2]);
        model.IdentifyObservations(s_observations);
        return model;
    }
}
