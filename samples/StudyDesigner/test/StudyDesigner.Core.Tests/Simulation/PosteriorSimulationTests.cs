// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace StudyDesigner.Core.Simulation;

public class PosteriorSimulationTests
{
    private static readonly StudyExample s_small = Examples.Simulation with { Studies = 20 };

    [Fact]
    public void Result_DependsOnlyOnTheInputsAndTheSize()
    {
        var progress = new SimulationProgress();
        var first = PosteriorSimulation.Run(s_small.ToMeans(), 12, progress, Environment.ProcessorCount, TestContext.Current.CancellationToken);
        var second = PosteriorSimulation.Run(s_small.ToMeans(), 12, new(), 1, TestContext.Current.CancellationToken);

        Assert.Equal(second, first);
        Assert.Equal(60, PosteriorSimulation.StudiesPerSize(s_small.ToMeans()));
        Assert.Equal(60, progress.Finished);
        Assert.Equal(60, first.Studies);
    }

    [Theory]
    [InlineData(StudyDesign.Paired)]
    [InlineData(StudyDesign.OneGroup)]
    public void LargeGain_IsFound_AndNoGainIsNot(StudyDesign design)
    {
        // The gain is five standard deviations, so a study that misses it means that the model or the data are wrong.
        var inputs = s_small with
        {
            Design = design,
            Gain = 50,
            GainIsUncertain = false,
            PriorStandardDeviation = 100,
            ClaimAbove = 0.999,
        };
        var result = PosteriorSimulation.Run(
            inputs.ToMeans(), 20, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Claims.Highest);
        Assert.InRange(result.FalseClaims.Lowest, 0, 0.1);
        Assert.Null(result.Success);
        Assert.Null(result.UncertainNarrowClaims);
    }

    [Fact]
    public void CanceledSimulation_HasNoResult()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => PosteriorSimulation.Run(s_small.ToMeans(), 12, new(), 1, source.Token));
    }

    [Fact]
    public void IncompleteInputs_AreRefused() => Assert.Throws<ArgumentException>(() =>
        PosteriorSimulation.Run(Examples.Plan.ToMeans(), 12, new(), 1, TestContext.Current.CancellationToken));

    [Fact]
    public void OnlyAnUnsoundFit_IsAStudyWithoutAnAnswer()
    {
        PosteriorSimulation.ThrowIfBroken(Run(new UnsoundFitException()));
        var fault = new BadImageFormatException("A library is broken.");

        var error = Assert.Throws<InvalidOperationException>(() => PosteriorSimulation.ThrowIfBroken(Run(fault)));

        Assert.Same(fault, error.InnerException);

        static StudySimulationReport<StudyAnswer> Run(Exception failure) => StudySimulation.Run<double, StudyAnswer>(
            [10], 3, 1, (_, _) => new SimulatedStudy<double>(0, 0), (_, _, _) => throw failure)[0];
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void Shares_AgreeWithTheStudyPlanningSample()
    {
        // That sample has its own model and more studies. The seed is fixed, but processors with different vector instructions
        // round differently and draw other samples. A 95% interval for each share would then fail for about three seeds in ten,
        // so the limit is four standard errors.
        var reference = SharedCases.Load().ReferenceRates;
        var inputs = reference.Inputs.ToStudyInputs(reference.ComparisonStudies, reference.ComparisonSeed);
        var result = PosteriorSimulation.Run(
            inputs, reference.Inputs.Size, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);

        // Equal seeds would repeat some of the studies, and the rule is for independent runs.
        Assert.Equal(1702UL, reference.ReferenceSeed);
        Assert.NotEqual(reference.ReferenceSeed, reference.ComparisonSeed);
        Assert.Equal(2000, reference.ReferenceStudies);
        Assert.Equal(200, reference.ComparisonStudies);
        Assert.Equal(4, reference.StandardErrors);
        Check(reference.Rates.FalseClaims, result.FalseClaims);
        Check(reference.Rates.Claims, result.Claims);
        Check(reference.Rates.NarrowClaims, result.NarrowClaims);
        Check(reference.Rates.Narrow, result.Narrow);
        Check(reference.Rates.Success, result.Success!);
        Check(reference.Rates.UncertainNarrowClaims, result.UncertainNarrowClaims!);

        void Check(double expected, SimulatedShare share)
        {
            var standardError = Math.Sqrt(expected * (1 - expected)
                * ((1.0 / reference.ComparisonStudies) + (1.0 / reference.ReferenceStudies)));
            var limit = reference.StandardErrors * standardError;
            Assert.InRange(share.Middle, expected - limit, expected + limit);
        }
    }
}
