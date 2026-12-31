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
        // 65.3%. The seed is fixed, but processors with different vector instructions round differently and draw other samples.
        // A 95% interval for each share would then fail for about three seeds in ten, so the limit is four standard errors.
        var result = PosteriorSimulation.Run(
            Examples.Simulation, 70, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);

        Check(0.016, result.FalseClaims);
        Check(0.801, result.Claims);
        Check(0.785, result.NarrowClaims);
        Check(0.974, result.Narrow);
        Check(0.670, result.Success!);
        Check(0.653, result.UncertainNarrowClaims!);

        static void Check(double expected, SimulatedShare share)
        {
            var standardError = Math.Sqrt(expected * (1 - expected) * ((1 / Examples.Simulation.Studies) + (1.0 / 2000)));
            Assert.InRange(share.Middle, expected - (4 * standardError), expected + (4 * standardError));
        }
    }
}
