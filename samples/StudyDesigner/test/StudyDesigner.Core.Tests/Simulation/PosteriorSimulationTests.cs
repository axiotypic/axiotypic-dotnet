// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace StudyDesigner.Core.Simulation;

public class PosteriorSimulationTests
{
    private static readonly StudyInputs s_small = Examples.Simulation with { Studies = 20 };

    [Fact]
    public void Result_DependsOnlyOnTheInputsAndTheSize()
    {
        var progress = new SimulationProgress();
        var first = PosteriorSimulation.Run(s_small, 12, progress, Environment.ProcessorCount, TestContext.Current.CancellationToken);
        var second = PosteriorSimulation.Run(s_small, 12, new(), 1, TestContext.Current.CancellationToken);

        Assert.Equal(second, first);
        Assert.Equal(60, PosteriorSimulation.StudiesPerSize(s_small));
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
            inputs, 20, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);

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

        Assert.ThrowsAny<OperationCanceledException>(() => PosteriorSimulation.Run(s_small, 12, new(), 1, source.Token));
    }

    [Fact]
    public void IncompleteInputs_AreRefused() => Assert.Throws<ArgumentException>(() =>
        PosteriorSimulation.Run(Examples.Plan, 12, new(), 1, TestContext.Current.CancellationToken));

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
        // That sample has its own model and 2,000 studies. Its shares at 70 per group are 1.6%, 80.1%, 78.5%, 97.4%, 67.0% and
        // 65.3%. Here the 95% interval of each share is wider than its own, so six shares rarely miss. The seed is fixed.
        var result = PosteriorSimulation.Run(
            Examples.Simulation, 70, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);

        Check(0.016, result.FalseClaims);
        Check(0.801, result.Claims);
        Check(0.785, result.NarrowClaims);
        Check(0.974, result.Narrow);
        Check(0.670, result.Success!);
        Check(0.653, result.UncertainNarrowClaims!);

        static void Check(double expected, SimulatedShare share) => Assert.InRange(expected, share.Lower, share.Upper);
    }
}
