// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Sampling;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Bayesian.SamplingDiagnostic;

namespace Axiotypic.Bayesian;

public sealed class SamplingCheckTests
{
    [Fact]
    public void IndependentNormalsPass()
    {
        var check = Fit().CheckSampling();
        Assert.Empty(check.Findings);
        Assert.Empty(check.Unavailable);
        Assert.True(check.Passed);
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
        var result = fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 0));
        var finding = Only(result, RankNormalizedRHat);
        Assert.Same(fit.Quantities[1], finding.Quantity);
        Assert.Null(finding.Chain);
        Assert.Equal(fit["theta"].Summary(1).RankNormalizedRHat, finding.Value);
        Assert.True(finding.Value > 1.01);
        Assert.Equal(1.01, finding.Limit);
        Assert.Contains("Run longer", finding.Advice, StringComparison.Ordinal);
        Assert.Contains("theta[B]", finding.ToString(), StringComparison.Ordinal);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(maxRHat: finding.Value, minEssPerChain: 0)).Passed);
        Assert.False(fit.CheckSampling().Passed);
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

        var finding = Only(fit.CheckSampling(), diagnostic);
        Assert.Same(fit.Quantities[1], finding.Quantity);
        var summary = fit["theta"].Summary(1);
        Assert.Equal(diagnostic == BulkEffectiveSampleSize ? summary.BulkEffectiveSampleSize : summary.TailEffectiveSampleSize,
            finding.Value);
        Assert.Equal(200, finding.Limit);
        Assert.True(finding.Value < finding.Limit);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 0)).Passed);
    }

    [Theory]
    [InlineData(NutsTermination.Divergence, Divergences)]
    [InlineData(NutsTermination.MaximumDepth, MaximumDepthHits)]
    public void OneTransitionNamesItsChain(NutsTermination termination, SamplingDiagnostic diagnostic)
    {
        var fit = Fit(termination: termination);
        var finding = Only(fit.CheckSampling(), diagnostic);
        Assert.Equal(2, finding.Chain);
        Assert.Null(finding.Quantity);
        Assert.Equal(1, finding.Value);
        Assert.Equal(0, finding.Limit);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(maxDivergencesPerChain: 1, maxDepthHitsPerChain: 1)).Passed);
    }

    [Fact]
    public void SlowlyChangingEnergyWarnsEvenWhenTheRanksLookGood()
    {
        var fit = Fit(energy: draw => draw);
        var finding = Only(fit.CheckSampling(), Ebfmi);
        Assert.Equal(2, finding.Chain);
        Assert.Equal(fit.Ebfmi(2), finding.Value);
        Assert.Equal(0.3, finding.Limit);
        Assert.True(fit.CheckSampling(new SamplingCheckOptions(minEbfmi: finding.Value)).Passed);
    }

    [Fact]
    public void AConstantEnergyIsUndefinedEvenAtAZeroLimit()
    {
        var finding = Only(Fit(energy: _ => 1).CheckSampling(new SamplingCheckOptions(minEbfmi: 0)), Ebfmi);
        Assert.Equal(2, finding.Chain);
        Assert.True(double.IsNaN(finding.Value));
        Assert.Contains("undefined", finding.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AConstantQuantityCannotPass()
    {
        var fit = Fit(constant: true);
        var result = fit.CheckSampling();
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
        var result = Fit(draws: draws).CheckSampling();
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
        foreach (var fit in new[] { imported, SavedPosteriorTests.Reload(imported) })
        {
            var result = fit.CheckSampling(new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, maxDivergencesPerChain: 100));
            Assert.Empty(result.Findings);
            Assert.False(result.Passed);
            Assert.Equal([MaximumDepthHits, Ebfmi], result.Unavailable.Select(item => item.Diagnostic));
            Assert.Contains("energy", result.Unavailable[1].Reason, StringComparison.Ordinal);
            Assert.Contains("E-BFMI", result.Unavailable[1].ToString(), StringComparison.Ordinal);
            Assert.Contains(fit.CheckSampling().Findings, item => item.Diagnostic == BulkEffectiveSampleSize);
        }
    }

    [Theory]
    [InlineData("weighted", "weights")]
    [InlineData("moved", "selection")]
    public void ImportanceDrawsExplainWhyTheChecksCannotRun(string file, string reason)
    {
        var result = NetMCImportTests.Import(file).CheckSampling();
        Assert.False(result.Passed);
        Assert.Empty(result.Findings);
        Assert.Equal(Enum.GetValues<SamplingDiagnostic>(), result.Unavailable.Select(item => item.Diagnostic));
        Assert.All(result.Unavailable, item => Assert.Contains(reason, item.Reason, StringComparison.Ordinal));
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

    // Alter one chain of the second element independently of the transition records in chain 2.
    private static Posterior Fit(Action<double[]>? change = null, Func<int, double>? energy = null,
        NutsTermination termination = NutsTermination.Turning, bool constant = false, int draws = 1000, int chains = 4)
    {
        var options = new NutsOptions(682) { Draws = draws, Chains = chains };
        var random = new Philox(682);
        var variable = new VariableDraws(options.Chains, draws, "theta", 2, new Dimension("site", ["A", "B"]), null, false);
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
