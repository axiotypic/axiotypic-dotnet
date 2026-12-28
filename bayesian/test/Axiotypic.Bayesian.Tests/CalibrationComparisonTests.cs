// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Comparison;
using Axiotypic.Bayesian.Sampling;
using Axiotypic.Modeling;
using static Axiotypic.Bayesian.CalibrationFixture;

namespace Axiotypic.Bayesian;

public sealed class CalibrationComparisonTests
{
    [Fact]
    public void OnlyTheFrozenStepChangesAfterTheSameWarmup()
    {
        var problem = Generate(Family.Poisson, Short, Seed, 17, new());
        var options = problem.Options with { Draws = 12 };
        var expected = NutsSampler.Sample(problem.Target, options,
            cancellationToken: TestContext.Current.CancellationToken).Chains[0];
        var baseline = Study.Sample(new Counter(problem.Target), options, Study.Arm.Main).Chains[0];
        Assert.Equal(expected.Values, baseline.Values);
        Assert.Equal(expected.Diagnostics, baseline.Diagnostics);

        var shorter = Study.Sample(new Counter(problem.Target), options, Study.Arm.Step80).Chains[0];
        Assert.Equal(baseline.InverseMass, shorter.InverseMass);
        Assert.Equal(baseline.WarmupMeanAcceptance, shorter.WarmupMeanAcceptance);
        Assert.Equal(baseline.WarmupDivergences, shorter.WarmupDivergences);
        Assert.Equal(baseline.WarmupMaximumDepthHits, shorter.WarmupMaximumDepthHits);
        Assert.Equal(0.8 * baseline.StepSize, shorter.StepSize);
    }

    [Theory]
    [InlineData(Family.Poisson)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Gaussian)]
    public void TheIndependentDensityAgreesUpToAConstant(Family family)
    {
        var problem = Generate(family, Short, Seed, 17, new());
        var x = new double[problem.Target.CoordinateCount];
        var gradient = new double[x.Length];
        var constant = Difference();
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < x.Length; j++)
            {
                x[j] = Math.Sin(1 + 3 * i + j);
            }

            Assert.Equal(constant, Difference(), 1e-8);
        }

        double Difference() => problem.Target.Evaluate(x, gradient) - TailStudy.LogDensity(problem, x);
    }

    [Fact]
    public void TheCurvatureUsesTheInverseMass()
    {
        var target = new StandardNormal();
        var integrator = new LeapfrogIntegrator(target, [4.0]);
        var start = integrator.CreateState([1.0], [0.5]);
        Assert.Equal(9, TrajectoryStudy.Curvature(target, start, 1.5), 1e-8);
    }

    [Fact]
    public void ReplayFindsTheBackwardStepEvenWhenBothDirectionsHaveTheSameEnergy()
    {
        var target = new TrajectoryStudy.EndpointRecorder(new StandardNormal());
        var integrator = new LeapfrogIntegrator(target, [4.0]);
        var start = integrator.CreateState([0.0], [0.5]);
        var trajectory = new NutsTrajectory(integrator, 10);
        var transition = trajectory.Build(start, new Backward());
        Assert.Equal(NutsTermination.Divergence, transition.Termination);
        var (before, after, signed) = TrajectoryStudy.Replay(start, trajectory, transition, target);
        Assert.Equal(start.Position, before.Position);
        Assert.Equal(-10, signed);
        Assert.Equal(-20, after.Position[0]);
        Assert.Equal(transition.MaximumEnergyIncrease, after.EnergyChange(start.Energy));
    }

    private sealed class Backward : Numerics.RandomNumbers.IRandomSource
    {
        public ulong NextUInt64() => ulong.MaxValue;
        public uint NextUInt32() => uint.MaxValue;
    }

    private sealed class StandardNormal : ILogDensity
    {
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            gradient[0] = -position[0];
            return -0.5 * position[0] * position[0];
        }
    }
}
