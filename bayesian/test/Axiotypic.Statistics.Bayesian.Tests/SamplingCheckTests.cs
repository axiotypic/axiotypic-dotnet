// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using static Axiotypic.Statistics.Bayesian.SamplingDiagnostic;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SamplingCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void IndependentNormalsPass()
    {
        var check = Fit().CheckSampling(null, Token);
        Assert.Empty(check.Findings);
        Assert.Empty(check.Unavailable);
        Assert.True(check.Passed);
    }

    // The trial in docs/bayesian-diagnosis compares these changes. A higher target acceptance or depth limit repaired fewer fits
    // than a change to the model, so it comes last.
    [Theory]
    [InlineData(Divergences, "noncentered form", "raise target acceptance")]
    [InlineData(MaximumDepthHits, "Center predictors", "raise the depth limit")]
    [InlineData(Ebfmi, "noncentered form", null)]
    [InlineData(BulkEffectiveSampleSize, "Run longer", "try their other form")]
    [InlineData(TailEffectiveSampleSize, "Run longer", "try their other form")]
    [InlineData(RankNormalizedRHat, "Run longer first", "compare the chains")]
    [InlineData(WarmupSteps, "Raise Warmup", "set AdaptMass to false")]
    public void AdviceNamesAChangeAndThenTheNextOneToTry(SamplingDiagnostic diagnostic, string first, string? next)
    {
        var advice = new SamplingFinding(diagnostic, 1, 1, null, 0).Advice;
        var start = advice.IndexOf(first, StringComparison.Ordinal);
        Assert.True(start >= 0, advice);
        Assert.True(next is null || advice.IndexOf(next, StringComparison.Ordinal) > start, advice);
    }

    [Fact]
    public void AnUndefinedValueHasItsOwnAdvice()
    {
        foreach (var diagnostic in new[] { Ebfmi, RankNormalizedRHat, BulkEffectiveSampleSize, TailEffectiveSampleSize })
        {
            var advice = new SamplingFinding(diagnostic, double.NaN, 1, null, 0).Advice;
            Assert.StartsWith("Check", advice, StringComparison.Ordinal);
            Assert.NotEqual(new SamplingFinding(diagnostic, 1, 1, null, 0).Advice, advice);
        }
    }

    [Fact]
    public void AShiftedChainRaisesRankRHat()
    {
        var fit = Fit(change: values =>
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] += 1;
            }
        });
        // A shift can also lower the pooled ESS. Isolate the R-hat warning.
        var result = fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 0), Token);
        var finding = Only(result, RankNormalizedRHat);
        Assert.Same(fit.Quantities[1], finding.Quantity);
        Assert.Null(finding.Chain);
        Assert.Equal(fit["theta"].Summary(1, 0.9, Token).RankNormalizedRHat, finding.Value);
        Assert.True(finding.Value > 1.01);
        Assert.Equal(1.01, finding.Limit);
        Assert.Contains("Run longer", finding.Advice, StringComparison.Ordinal);
        Assert.Contains("theta[B]", finding.ToString(), StringComparison.Ordinal);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(maxRHat: finding.Value, minEssPerChain: 0), Token).Passed);
        Assert.False(fit.CheckSampling(null, Token).Passed);
    }

    [Theory]
    [InlineData(BulkEffectiveSampleSize)]
    [InlineData(TailEffectiveSampleSize)]
    public void OneChainCanMoveSlowlyInTheBulkOrInTheTails(SamplingDiagnostic diagnostic)
    {
        // Preserve the marginal distribution of each half so R-hat still agrees.
        var fit = Fit(change: values =>
        {
            var half = values.Length / 2;
            for (var start = 0; start < values.Length; start += half)
            {
                var part = values[start..(start + half)];
                if (diagnostic == BulkEffectiveSampleSize)
                {
                    // Move slowly through the middle, leaving visits to the tails in place.
                    var middle = part.Where(x => Math.Abs(x) < 1.5).Order().ToArray();
                    var next = 0;
                    for (var i = 0; i < part.Length; i++)
                    {
                        if (Math.Abs(part[i]) < 1.5)
                        {
                            part[i] = middle[next++];
                        }
                    }
                }
                else
                {
                    // Cluster the extremes together without sorting the signs.
                    part = [.. part.OrderByDescending(x => Math.Abs(x))];
                }

                part.CopyTo(values, start);
            }
        }, chains: 2);

        var finding = Only(fit.CheckSampling(null, Token), diagnostic);
        Assert.Same(fit.Quantities[1], finding.Quantity);
        var summary = fit["theta"].Summary(1, 0.9, Token);
        Assert.Equal(diagnostic == BulkEffectiveSampleSize ? summary.BulkEffectiveSampleSize : summary.TailEffectiveSampleSize,
            finding.Value);
        Assert.Equal(200, finding.Limit);
        Assert.True(finding.Value < finding.Limit);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 0), Token).Passed);
    }

    [Theory]
    [InlineData(NutsTermination.Divergence, Divergences)]
    [InlineData(NutsTermination.MaximumDepth, MaximumDepthHits)]
    public void OneTransitionNamesItsChain(NutsTermination termination, SamplingDiagnostic diagnostic)
    {
        var fit = Fit(termination: termination);
        var finding = Only(fit.CheckSampling(null, Token), diagnostic);
        Assert.Equal(2, finding.Chain);
        Assert.Null(finding.Quantity);
        Assert.Equal(1, finding.Value);
        Assert.Equal(0, finding.Limit);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(maxDivergencesPerChain: 1, maxDepthHitsPerChain: 1), Token).Passed);
    }

    [Fact]
    public void SlowlyChangingEnergyWarnsEvenWhenTheRanksLookGood()
    {
        var fit = Fit(energy: draw => draw);
        var finding = Only(fit.CheckSampling(null, Token), Ebfmi);
        Assert.Equal(2, finding.Chain);
        Assert.Equal(fit.Ebfmi(2), finding.Value);
        Assert.Equal(0.3, finding.Limit);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(minEbfmi: finding.Value), Token).Passed);
    }

    [Fact]
    public void AConstantEnergyIsUndefinedEvenAtAZeroLimit()
    {
        var finding = Only(Fit(energy: _ => 1).CheckSampling(new SamplingCheckOptions(minEbfmi: 0), Token), Ebfmi);
        Assert.Equal(2, finding.Chain);
        Assert.True(double.IsNaN(finding.Value));
        Assert.Contains("undefined", finding.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AConstantQuantityCannotPass()
    {
        var fit = Fit(constant: true);
        var result = fit.CheckSampling(null, Token);
        Assert.False(result.Passed);
        Assert.Empty(result.Unavailable);
        Assert.Equal([RankNormalizedRHat, BulkEffectiveSampleSize, TailEffectiveSampleSize],
            result.Findings.Select(item => item.Diagnostic));
        Assert.All(result.Findings, item =>
        {
            Assert.Same(fit.Quantities[1], item.Quantity);
            Assert.True(double.IsNaN(item.Value));
        });
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(3, 3)]
    [InlineData(5, 2)]
    public void ShortChainsListEachMeasureThatNeedsMoreDraws(int draws, int count)
    {
        var result = Fit(draws: draws).CheckSampling(null, Token);
        Assert.False(result.Passed);
        Assert.Equal(count, result.Unavailable.Count);
        Assert.Contains(result.Unavailable, item => item.Diagnostic == BulkEffectiveSampleSize);
        Assert.Contains(result.Unavailable, item => item.Diagnostic == TailEffectiveSampleSize);
        Assert.Equal(draws < 4, result.Unavailable.Any(item => item.Diagnostic == RankNormalizedRHat));
        Assert.Equal(draws < 2, result.Unavailable.Any(item => item.Diagnostic == Ebfmi));
    }

    [Fact]
    public void MissingEnergyAndDepthPreventAPassEvenAfterReloading()
    {
        var imported = NetMCImportTests.Import("original");
        foreach (var fit in new[] { imported, SavedPosteriorFiles.Reload(imported) })
        {
            var result = fit.CheckSampling(new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, maxDivergencesPerChain: 100), Token);
            Assert.Empty(result.Findings);
            Assert.False(result.Passed);
            Assert.Equal([MaximumDepthHits, Ebfmi], result.Unavailable.Select(item => item.Diagnostic));
            Assert.Contains("energy", result.Unavailable[1].Reason, StringComparison.Ordinal);
            Assert.Contains("E-BFMI", result.Unavailable[1].ToString(), StringComparison.Ordinal);
            Assert.Contains(fit.CheckSampling(null, Token).Findings, item => item.Diagnostic == BulkEffectiveSampleSize);
        }
    }

    // Before a check knew what Keep had dropped, it passed without b.
    [Fact]
    public void DroppingAParameterThatFailedCannotGiveAPass()
    {
        var fit = TwoPeaks();
        Assert.Contains(fit.CheckSampling(null, Token).Findings, item => item.Diagnostic == RankNormalizedRHat && item.Quantity!.Name == "b");

        var kept = fit.Keep("a");
        foreach (var draws in new[] { kept, SavedPosteriorFiles.Reload(kept), SavedPosteriorFiles.Reload(fit).Keep("a") })
        {
            AssertOmits(draws.CheckSampling(null, Token), "The draws omit the parameter 'b'. Check the fit before calling Keep.");
        }

        AssertOmits(kept.Trace(kept.Quantities[0]).Check, "The draws omit the parameter 'b'. Check the fit before calling Keep.");
    }

    // The checks ran for b and found its problems, so the report must not say that they could not run.
    [Fact]
    public void DroppingAnotherParameterKeepsTheFindingsOfTheOneThatFailed()
    {
        var fit = TwoPeaks();
        var check = fit.Keep("b").CheckSampling(null, Token);
        AssertOmits(check, "The draws omit the parameter 'a'. Check the fit before calling Keep.");
        var problems = fit.CheckSampling(null, Token).Findings.Where(item => item.Quantity?.Name == "b").ToArray();
        Assert.Contains(problems, item => item.Diagnostic == RankNormalizedRHat);
        Assert.Equal(problems.Select(item => (item.Diagnostic, item.Value)), check.Findings.Select(item => (item.Diagnostic, item.Value)));
        Assert.StartsWith($"The sampling check did not pass. It found {problems.Length} problems, and 3 checks were incomplete.\n",
            check.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("could not run", check.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyADroppedParameterPreventsAPass()
    {
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1));
        var b = model.Parameter("b", new Normal(0, 1), new Dimension("site", 2));
        model.Deterministic("sum", a + b);
        var fit = model.Sample(new NutsOptions(2) { Warmup = 100, Draws = 100 }, cancellationToken: Token);
        Assert.True(fit.CheckSampling(s_loose, Token).Passed);

        // The parameters determine the output, so a check of them all can still pass without it, in any order.
        Assert.True(fit.Keep("b", "a").CheckSampling(s_loose, Token).Passed);
        Assert.True(SavedPosteriorFiles.Reload(fit.Keep("b", "a")).CheckSampling(s_loose, Token).Passed);
        Assert.False(fit.Keep("b", "sum").CheckSampling(s_loose, Token).Passed);
        Assert.False(fit.Keep("b", "a").Keep("a").CheckSampling(s_loose, Token).Passed);
        AssertOmits(fit.Keep("sum").CheckSampling(s_loose, Token), "The draws omit the parameters 'a', 'b'. Check the fit before calling Keep.");
    }

    [Fact]
    public void ALongListOfDroppedParametersIsCutAndEachNameIsEscaped()
    {
        var model = new Model();
        foreach (var name in new[] { "kept", "a|b\n\u202E", "c", "d", "e", "f", "g", "h" })
        {
            model.Parameter(name, new Normal(0, 1));
        }

        var fit = model.Sample(new NutsOptions(3) { Warmup = 50, Draws = 50 }, cancellationToken: Token);
        const string Reason = @"The draws omit the parameters 'a|b\u000A\u202E', 'c', 'd', 'e', 'f' and 2 more. Check the fit before calling Keep.";
        var check = fit.Keep("kept").CheckSampling(s_loose, Token);
        AssertOmits(check, Reason);
        Assert.Equal(3, check.ToString().Split(Reason).Length - 1);
    }

    // Too few draws rule out a diagnostic for every variable. A longer run would still lack b, so each reason names it.
    [Theory]
    [InlineData(3, "It found no problem, and 3 checks could not run.")]
    [InlineData(5, "It found no problem, 2 checks could not run, and 1 check was incomplete.")]
    public void ShortChainsListADiagnosticOnceAndNameTheDroppedParameter(int draws, string summary)
    {
        var model = new Model();
        model.Parameter("a", new Normal(0, 1));
        model.Parameter("b", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(4) { Warmup = 50, Draws = draws }, cancellationToken: Token);
        var check = fit.Keep("a").CheckSampling(s_loose, Token);
        Assert.Equal([RankNormalizedRHat, BulkEffectiveSampleSize, TailEffectiveSampleSize], check.Unavailable.Select(item => item.Diagnostic));
        const string Omission = "The draws omit the parameter 'b'. Check the fit before calling Keep.";
        Assert.Equal(draws < 4 ? $"Rank R-hat needs at least four draws per chain. {Omission}" : Omission, check.Unavailable[0].Reason);
        Assert.All(check.Unavailable.Skip(1), item => Assert.Equal($"Rank ESS needs at least six draws per chain. {Omission}", item.Reason));
        Assert.StartsWith($"The sampling check did not pass. {summary}\n", check.ToString(), StringComparison.Ordinal);
    }

    // A NetMC file does not say which variables are parameters. The records that it lacks prevent a pass in any case.
    [Fact]
    public void AnImportCannotPassAfterDroppingAVariable()
    {
        var imported = Assert.IsType<ImportedPosterior>(NetMCImportTests.Import("original"));
        Assert.True(imported.Variables.Count > 1);
        var kept = imported.Keep(imported.Variables[0].Name);
        foreach (var fit in new[] { kept, SavedPosteriorFiles.Reload(kept) })
        {
            var result = fit.CheckSampling(s_loose, Token);
            Assert.False(result.Passed);
            Assert.Equal([MaximumDepthHits, Ebfmi], result.Unavailable.Select(item => item.Diagnostic));
        }
    }

    [Theory]
    [InlineData("weighted", "weights")]
    [InlineData("moved", "selection")]
    public void ImportanceDrawsExplainWhyTheChecksCannotRun(string file, string reason)
    {
        var result = NetMCImportTests.Import(file).CheckSampling(null, Token);
        Assert.False(result.Passed);
        Assert.Empty(result.Findings);
        // Weights and selection do not change the number of warm-up steps, and these files do not give it.
        Assert.Equal(Enum.GetValues<SamplingDiagnostic>().Except([WarmupSteps]), result.Unavailable.Select(item => item.Diagnostic));
        Assert.All(result.Unavailable, item => Assert.Contains(reason, item.Reason, StringComparison.Ordinal));
    }

    [Fact]
    public void APassSaysThatEveryCheckRan()
    {
        const string Pass = "Every sampling check ran and found no problem. This does not prove that the sampler reached every region.\n";
        Assert.Equal(Pass, Fit().CheckSampling(null, Token).ToString());
        Assert.Throws<ArgumentNullException>("options", () => Fit().CheckSampling(null, Token).ToContent(null!));
    }

    [Fact]
    public void OnlyACheckThatDidNotPassThrows()
    {
        Fit().CheckSampling(null, Token).ThrowIfFailed();

        // The first has a finding. In the second, no check could run.
        var found = Fit(termination: NutsTermination.Divergence).CheckSampling(null, Token);
        var unavailable = NetMCImportTests.Import("weighted").CheckSampling(null, Token);
        Assert.Empty(found.Unavailable);
        Assert.Empty(unavailable.Findings);
        foreach (var (check, reason) in new[] { (found, "Chain 2: divergences 1 (maximum 0)."), (unavailable, "could not run.") })
        {
            var exception = Assert.Throws<SamplingCheckException>(check.ThrowIfFailed);
            Assert.StartsWith("The sampling check did not pass.", exception.Message, StringComparison.Ordinal);
            Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
            Assert.Equal(check.ToString(), exception.Message + "\n");
        }
    }

    [Fact]
    public void TheContentHoldsEachFindingAndEachMissingCheck()
    {
        SamplingCheck[] results =
        [
            Fit(constant: true, termination: NutsTermination.Divergence, energy: draw => draw).CheckSampling(null, Token),
            Fit(termination: NutsTermination.MaximumDepth, draws: 5).CheckSampling(null, Token),
            Fit(draws: 3).CheckSampling(new SamplingCheckOptions(maxRHat: 100), Token),
            Fit(draws: 1).CheckSampling(null, Token),
            Fit(warmup: 19).CheckSampling(null, Token),
            NetMCImportTests.Import("original").CheckSampling(null, Token),
            // Every diagnostic that has a record is fine here, so only the missing ones keep this from a pass.
            NetMCImportTests.Import("original").CheckSampling(
                new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, maxDivergencesPerChain: 100), Token),
            NetMCImportTests.Import("weighted").CheckSampling(null, Token),
            NetMCImportTests.Import("moved").CheckSampling(null, Token),
        ];
        Assert.Equal(Enum.GetValues<SamplingDiagnostic>(),
            results.SelectMany(result => result.Unavailable).Select(item => item.Diagnostic)
                .Concat(results.SelectMany(result => result.Findings).Select(item => item.Diagnostic)).Distinct().Order());
        foreach (var result in results)
        {
            Assert.False(result.Passed);
            var blocks = result.ToContent(new() { MaxRows = null }).Blocks;
            var summary = Assert.Single(Assert.IsType<ParagraphBlock>(blocks[0]).Lines).ToString();
            Assert.StartsWith("The sampling check did not pass.", summary, StringComparison.Ordinal);
            Assert.Equal(result.Unavailable.Count > 0, summary.EndsWith("could not run.", StringComparison.Ordinal));
            var callouts = blocks.Skip(1).Select(block => Assert.IsType<CalloutBlock>(block)).ToArray();
            Assert.All(callouts, callout => Assert.Equal(CalloutKind.Warning, callout.Kind));
            Assert.Equal(result.Findings.Count + result.Unavailable.Count, callouts.Length);
            foreach (var (finding, callout) in result.Findings.Zip(callouts))
            {
                var text = callout.Text.ToString();
                var subject = finding.Quantity?.Name ?? (finding.Diagnostic == WarmupSteps ? "Each chain" : $"Chain {finding.Chain}");
                Assert.StartsWith($"{subject}: {Name(finding.Diagnostic)} ", text, StringComparison.Ordinal);
                // The two differ only in the mark after the subject, so both show the same value.
                Assert.Equal(finding.ToString(), $"{subject}  {text[(subject.Length + 2)..]}");
                Assert.Contains($" {finding.Limit.ToString(CultureInfo.InvariantCulture)}). ", text, StringComparison.Ordinal);
                Assert.EndsWith(finding.Advice, text, StringComparison.Ordinal);
            }

            Assert.Equal(result.Unavailable.Select(item => $"The check of {Name(item.Diagnostic)} could not run. {item.Reason}"),
                callouts.Skip(result.Findings.Count).Select(callout => callout.Text.ToString()));
        }

        static string Name(SamplingDiagnostic diagnostic) => diagnostic switch
        {
            Divergences => "divergences",
            MaximumDepthHits => "depth limit hits",
            Ebfmi => "E-BFMI",
            RankNormalizedRHat => "rank R-hat",
            BulkEffectiveSampleSize => "bulk ESS",
            WarmupSteps => "warm-up steps",
            _ => "tail ESS",
        };
    }

    [Theory]
    [InlineData(Divergences, 3, 0, "divergences 3 (maximum 0)")]
    [InlineData(MaximumDepthHits, 12, 10, "depth limit hits 12 (maximum 10)")]
    [InlineData(RankNormalizedRHat, 1.0311768477190715, 1.01, "rank R-hat 1.031 (maximum 1.01)")]
    [InlineData(BulkEffectiveSampleSize, 230.03689685044873, 400, "bulk ESS 230 (minimum 400)")]
    [InlineData(TailEffectiveSampleSize, 143.27944979060794, 400, "tail ESS 143 (minimum 400)")]
    [InlineData(Ebfmi, 0.21739130434782608, 0.3, "E-BFMI 0.22 (minimum 0.3)")]
    public void AFindingRoundsItsValue(SamplingDiagnostic diagnostic, double value, double limit, string expected) =>
        AssertShows(expected, diagnostic, value, limit);

    [Theory]
    [InlineData(RankNormalizedRHat, 1.0101, 1.01, "rank R-hat 1.0101 (maximum 1.01)")]
    [InlineData(RankNormalizedRHat, 1.0004, 1, "rank R-hat 1.0004 (maximum 1)")]
    [InlineData(BulkEffectiveSampleSize, 399.7, 400, "bulk ESS 399.7 (minimum 400)")]
    [InlineData(TailEffectiveSampleSize, 399.96, 400, "tail ESS 399.96 (minimum 400)")]
    [InlineData(Ebfmi, 0.2996, 0.3, "E-BFMI 0.2996 (minimum 0.3)")]
    // The usual digits would differ from the limit but look like a pass: 1.010 against 1.0103, and 0.30 against 0.296.
    [InlineData(RankNormalizedRHat, 1.0104, 1.0103, "rank R-hat 1.0104 (maximum 1.0103)")]
    [InlineData(Ebfmi, 0.2954, 0.296, "E-BFMI 0.295 (minimum 0.296)")]
    // The nearest double on the wrong side of each limit. The one below 400 is 5.7e-14 away, so 13 decimals show it.
    [InlineData(RankNormalizedRHat, 1.0100000000000002, 1.01, "rank R-hat 1.0100000000000002 (maximum 1.01)")]
    [InlineData(BulkEffectiveSampleSize, 399.99999999999994, 400, "bulk ESS 399.9999999999999 (minimum 400)")]
    [InlineData(Ebfmi, 0.29999999999999993, 0.3, "E-BFMI 0.29999999999999993 (minimum 0.3)")]
    public void AValueJustPastItsLimitKeepsEnoughDigitsToShowIt(SamplingDiagnostic diagnostic, double value, double limit, string expected) =>
        AssertShows(expected, diagnostic, value, limit);

    [Theory]
    [InlineData(RankNormalizedRHat, double.NaN, 1.01, "rank R-hat undefined (maximum 1.01)")]
    [InlineData(BulkEffectiveSampleSize, double.NaN, 400, "bulk ESS undefined (minimum 400)")]
    [InlineData(TailEffectiveSampleSize, double.NaN, 400, "tail ESS undefined (minimum 400)")]
    [InlineData(Ebfmi, double.NaN, 0.3, "E-BFMI undefined (minimum 0.3)")]
    [InlineData(RankNormalizedRHat, double.PositiveInfinity, 1.01, "rank R-hat Infinity (maximum 1.01)")]
    public void AValueWithNoDigitsIsNamed(SamplingDiagnostic diagnostic, double value, double limit, string expected) =>
        AssertShows(expected, diagnostic, value, limit);

    [Fact]
    public void ARoundedValueFollowsTheCultureOfTheContentOnly()
    {
        var finding = new SamplingFinding(RankNormalizedRHat, 1.0101, 1.01, Fit(draws: 1).Quantities[1], null);
        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.StartsWith("theta[B]: rank R-hat 1,0101 (maximum 1,01). ",
            finding.Describe(new() { FormatProvider = german }).ToString(), StringComparison.Ordinal);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = german;
            Assert.StartsWith("theta[B]  rank R-hat 1.0101 (maximum 1.01). ", finding.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void AShortListCountsTheOtherFindingsAndStillNamesEachMissingCheck()
    {
        var result = Fit(constant: true, draws: 5, termination: NutsTermination.Divergence).CheckSampling(new SamplingCheckOptions(maxRHat: 1), Token);
        Assert.True(result.Findings.Count >= 2);
        Assert.Equal(2, result.Unavailable.Count);
        var texts = result.ToContent(new() { MaxRows = 1 }).Blocks.OfType<CalloutBlock>().Select(callout => callout.Text.ToString()).ToArray();
        Assert.Equal(4, texts.Length);
        Assert.StartsWith("Chain 2: divergences 1 (maximum 0).", texts[0], StringComparison.Ordinal);
        var hidden = result.Findings.Count - 1;
        Assert.Equal(hidden == 1 ? "1 more problem is not shown." : $"{hidden} more problems are not shown.", texts[1]);
        Assert.Contains("bulk ESS could not run", texts[2], StringComparison.Ordinal);
        Assert.Contains("tail ESS could not run", texts[3], StringComparison.Ordinal);
    }

    [Fact]
    public void ANameFromDataIsEscapedOnceInEachReport()
    {
        const string Name = "a|b\n\u202E";
        const string Escaped = @"a|b\n\u202E";
        var score = new PredictiveScore(new ScoringTarget("y", LikelihoodKind.Density, [0, 1], null, null),
            PredictiveCriterion.PsisLoo, [new(0, -1, 0, 0.9, true), new(1, -2, 0, 0.1, false)], null);
        (IContentSource Report, int Uses)[] reports =
        [
            (new SummaryTable([new ElementSummary(Name, 0, 1, -1, 1, 100, 1)], new SummaryOptions()), 1),
            // The name is in the table, the warning and the list of close models.
            (ModelRanking.Create([KeyValuePair.Create("best", score), KeyValuePair.Create(Name, score)]), 3),
            (Fit(constant: true, name: Name).CheckSampling(null, Token), 3),
        ];
        foreach (var (report, uses) in reports)
        {
            var text = report.ToString()!;
            Assert.Equal(uses, text.Split(Escaped).Length - 1);
            Assert.DoesNotContain('\u202E', text);
            Assert.DoesNotContain(@"\u000A", text, StringComparison.Ordinal);
            Assert.DoesNotContain(@"\\", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void InvalidLimitsAreRefusedWhenSettingTheOptions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SamplingCheckOptions(maxRHat: 0.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SamplingCheckOptions(maxRHat: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SamplingCheckOptions(minEbfmi: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SamplingCheckOptions(minEssPerChain: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SamplingCheckOptions(maxDivergencesPerChain: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SamplingCheckOptions(maxDepthHitsPerChain: -1));
    }

    // Only a missing record or a missing parameter can fail a check with these limits.
    private static readonly SamplingCheckOptions s_loose =
        new(maxRHat: 100, minEssPerChain: 0, minEbfmi: 0, maxDivergencesPerChain: int.MaxValue, maxDepthHitsPerChain: int.MaxValue);

    private static void AssertOmits(SamplingCheck result, string reason)
    {
        Assert.False(result.Passed);
        Assert.Equal([RankNormalizedRHat, BulkEffectiveSampleSize, TailEffectiveSampleSize], result.Unavailable.Select(item => item.Diagnostic));
        Assert.All(result.Unavailable, item => Assert.Equal(reason, item.Reason));
        Assert.Contains($"The check of rank R-hat is incomplete. {reason}", result.ToString(), StringComparison.Ordinal);
        Assert.Equal($"rank R-hat incomplete. {reason}", result.Unavailable[0].ToString());
    }

    // The chains cannot cross between the two peaks of b, and a does not depend on b.
    private static Posterior TwoPeaks()
    {
        var model = new Model();
        model.Parameter("a", new Normal(0, 1));
        var b = model.Parameter("b", new Normal(0, 100));
        model.AddLogDensity(Functions.LogAddExp(-0.5 * (b + 10) * (b + 10), -0.5 * (b - 10) * (b - 10)));
        return model.Sample(new NutsOptions(1), cancellationToken: Token);
    }

    private static SamplingFinding Only(SamplingCheck result, SamplingDiagnostic diagnostic)
    {
        Assert.False(result.Passed);
        Assert.Empty(result.Unavailable);
        var finding = Assert.Single(result.Findings);
        Assert.Equal(diagnostic, finding.Diagnostic);
        Assert.NotEmpty(finding.Advice);
        Assert.Contains(finding.Advice, finding.ToString(), StringComparison.Ordinal);
        return finding;
    }

    private static void AssertShows(string expected, SamplingDiagnostic diagnostic, double value, double limit)
    {
        var ofChain = diagnostic is Divergences or MaximumDepthHits or Ebfmi;
        var finding = new SamplingFinding(diagnostic, value, limit, ofChain ? null : Fit(draws: 1).Quantities[1], ofChain ? 2 : null);
        var subject = ofChain ? "Chain 2" : "theta[B]";
        Assert.Equal($"{subject}  {expected}. {finding.Advice}", finding.ToString());
        Assert.Equal($"{subject}: {expected}. {finding.Advice}", finding.Describe(ContentOptions.Default).ToString());
        Assert.Equal(value, finding.Value);
    }

    // Alter one chain of the second element independently of the transition records in chain 2.
    private static Posterior Fit(Action<double[]>? change = null, Func<int, double>? energy = null,
        NutsTermination termination = NutsTermination.Turning, bool constant = false, int draws = 1000, int chains = 4,
        string name = "theta", int warmup = 500)
    {
        var options = new NutsOptions(682) { Draws = draws, Chains = chains, Warmup = warmup };
        var random = new Philox(682);
        var variable = new VariableDraws(options.Chains, draws, name, 2, new Dimension("site", ["A", "B"]), null, false);
        var records = new ReadOnlyMemory<NutsDrawDiagnostics>[options.Chains];
        for (var chain = 0; chain < options.Chains; chain++)
        {
            var values = NormalDistribution.Standard.Sample(draws, random);
            if (chain == 1)
            {
                change?.Invoke(values);
            }

            var transitions = new NutsDrawDiagnostics[draws];
            for (var draw = 0; draw < draws; draw++)
            {
                variable.Store(chain, draw, [NormalDistribution.Standard.Sample(random), constant ? 1 : values[draw]],
                    ParameterTransform.Identity);
                var e = chain == 2 && energy is not null ? energy(draw) : draw % 2;
                var stop = chain == 2 && draw == 0 ? termination : NutsTermination.Turning;
                transitions[draw] = new NutsDrawDiagnostics(-1, e, stop, stop == NutsTermination.MaximumDepth ? options.MaxDepth : 1,
                    1, 0.9, 0);
            }

            records[chain] = transitions;
        }

        var sampler = new SamplerDiagnostics(options, records);
        return new Posterior(new SavedDraws(options.Seed, [variable], [], 0, Sampler: sampler));
    }
}
