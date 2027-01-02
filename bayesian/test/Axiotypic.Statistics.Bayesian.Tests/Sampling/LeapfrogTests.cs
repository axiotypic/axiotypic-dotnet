// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class LeapfrogTests
{
    // An example in proofs/Axiotypic/Bayesian/Leapfrog.lean checks the model in the proof against the first step here.
    // Change both together.
    [Fact]
    public void OneStepUsesTwoHalfMomentumUpdatesAndOneNewTargetEvaluation()
    {
        var target = new StandardNormalDensity(2);
        double[] weights = [0.5, 2];
        double[] q = [1, -2];
        double[] p = [0.5, 1];
        var integrator = new LeapfrogIntegrator(target, weights);
        var state = integrator.CreateState(q, p);
        Array.Clear(q);
        Array.Clear(p);
        Array.Clear(weights);
        Assert.Equal(1, target.Calls);
        Assert.Equal(-2.5, state.LogDensity);
        Assert.Equal(1.0625, state.KineticEnergy);
        Assert.Equal(3.5625, state.Hamiltonian);
        var start = state.Copy();

        // With h = 1/4 the first half step gives momentum [3/8, 5/4].
        Assert.True(integrator.TryStep(state, 0.25));
        Assert.Equal(2, target.Calls);
        Assert.Equal([1.046875, -1.375], state.Position.ToArray());
        Assert.Equal([0.244140625, 1.421875], state.Momentum.ToArray());
        Assert.Equal([-1.046875, 1.375], state.Gradient.ToArray());
        Assert.Equal([1, -2], start.Position.ToArray());
        Assert.Equal([0.5, 1], start.Momentum.ToArray());
        Assert.True(integrator.TryStep(state, -0.25));
        Assert.Equal(3, target.Calls);
        AssertSame(start, state);
    }

    [Fact]
    public void AFiniteStepAndKineticEnergyCanHaveAnOverflowingVelocity()
    {
        // With p = 3/2 and inverse mass (3/2) × 2^1023, the velocity overflows.
        // The kinetic energy is (27/16) × 2^1023 and the displacement at h = 2^-1022 is 9/2.
        var integrator = new LeapfrogIntegrator(new StandardNormalDensity(1), [Math.ScaleB(1.5, 1023)]);
        var state = integrator.CreateState([0], [1.5]);
        Assert.Equal(Math.ScaleB(27.0 / 16, 1023), state.KineticEnergy);
        var start = state.Copy();
        var step = Math.ScaleB(1, -1022);
        Assert.True(integrator.TryStep(state, step));
        Assert.Equal(4.5, state.Position[0]);
        Assert.True(integrator.TryStep(state, -step));
        AssertSame(start, state);
    }

    [Fact]
    public void RefreshingMomentumReusesTheEndpointAndRecomputesOnlyTheEnergies()
    {
        var target = new StandardNormalDensity(2);
        var integrator = new LeapfrogIntegrator(target, [0.5, 2]);
        var start = integrator.CreateState([1, -2], [0.5, 1]);
        var saved = start.Copy();
        double[] momentum = [2, -3];
        var next = start.Copy(momentum);
        Array.Clear(momentum);
        Assert.Equal(1, target.Calls);
        Assert.Equal([2, -3], next.Momentum.ToArray());
        Assert.Equal(start.Position.ToArray(), next.Position.ToArray());
        Assert.Equal(start.Gradient.ToArray(), next.Gradient.ToArray());
        Assert.Equal(start.LogDensity, next.LogDensity);
        Assert.Equal(10, next.KineticEnergy);
        Assert.Equal(12.5, next.Hamiltonian);
        Assert.Throws<ArgumentException>("momentum", () => start.Copy([1]));
        Assert.Throws<ArgumentException>("momentum", () => start.Copy([1, double.NaN]));
        Assert.Throws<ArgumentException>("momentum", () => start.Copy([1, double.MaxValue]));
        Assert.True(integrator.TryStep(next, 0.1));
        Assert.Equal(2, target.Calls);
        AssertSame(saved, start);
    }

    [Fact]
    public void ANewMassKeepsTheEvaluationAndRecomputesOnlyTheEnergies()
    {
        var target = new StandardNormalDensity(2);
        var start = new LeapfrogIntegrator(target, [0.5, 2]).CreateState([1, -2], [0.5, 1]);
        var saved = start.Copy();
        var integrator = start.Integrator.WithInverseMass([3, 0.25]);
        var next = integrator.Adopt(start);
        Assert.Equal(1, target.Calls);
        Assert.Same(integrator, next.Integrator);
        Assert.Equal([0, 0], next.Momentum.ToArray());
        Assert.Equal(0, next.KineticEnergy);
        Assert.Equal(2.5, next.Hamiltonian);
        AssertSame(integrator.CreateState([1, -2], [0, 0]), next);

        // With the new mass, momentum [2, -4] has kinetic energy (3 × 4 + 0.25 × 16) / 2 = 8.
        var pushed = next.Copy([2, -4]);
        Assert.Equal(8, pushed.KineticEnergy);
        Assert.Equal(10.5, pushed.Hamiltonian);
        Assert.Equal(2, target.Calls);

        // The two states share no buffer.
        Assert.True(integrator.TryStep(pushed, 0.1));
        Assert.True(integrator.TryStep(next, 0.1));
        AssertSame(saved, start);
    }

    [Fact]
    public void AStateOfAnotherTargetIsNeverReused()
    {
        var target = new StandardNormalDensity(2);
        var other = new StandardNormalDensity(2);
        var state = new LeapfrogIntegrator(other).CreateState([1, -2], [0, 0]);
        var integrator = new LeapfrogIntegrator(target).WithInverseMass([3, 0.25]);
        Assert.Throws<ArgumentException>("source", () => integrator.Adopt(state));
        Assert.Throws<ArgumentNullException>("source", () => integrator.Adopt(null!));
        Assert.Equal(0, target.Calls);
        Assert.Equal(1, other.Calls);

        // The source keeps its owner, so each integrator still refuses the state of the other.
        var source = new LeapfrogIntegrator(target).CreateState([1, -2], [0, 0]);
        var adopted = integrator.Adopt(source);
        Assert.Throws<ArgumentException>("state", () => integrator.TryStep(source, 0.1));
        Assert.Throws<ArgumentException>("state", () => source.Integrator.TryStep(adopted, 0.1));
    }

    [Fact]
    public void HalvingTheStepAtFixedTimeReducesGlobalErrorByFour()
    {
        var integrator = new LeapfrogIntegrator(new StandardNormalDensity(1));
        var coarse = ErrorAtOne(8);
        var fine = ErrorAtOne(16);
        Assert.InRange(coarse / fine, 3.95, 4.05);
        Assert.InRange(fine, 0, 0.0005);

        double ErrorAtOne(int steps)
        {
            var state = integrator.CreateState([1], [0]);
            for (var i = 0; i < steps; i++)
            {
                Assert.True(integrator.TryStep(state, 1.0 / steps));
            }

            return double.Hypot(state.Position[0] - Math.Cos(1), state.Momentum[0] + Math.Sin(1));
        }
    }

    [Fact]
    public void CompiledGaussianTrajectoryIsReversibleAndKeepsEnergyBounded()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([2d, 3, 6]), Link.Identity, Offset.Fixed([1d, -1, 2]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta, standardDeviation: 1);
        var integrator = new LeapfrogIntegrator(model.Compile(), [0.25, 1.0 / 3]);
        var start = integrator.CreateState([1, 2], [0.5, -1]);
        Assert.Equal([5, -3], start.Gradient.ToArray());
        var state = start.Copy();

        // This inverse mass gives unit angular frequencies for both independent posterior axes.
        const double Step = 0.05;
        for (var i = 0; i < 200; i++)
        {
            Assert.True(integrator.TryStep(state, Step));
            Assert.InRange(Math.Abs(state.Hamiltonian - start.Hamiltonian), 0, 0.004);
        }

        var reverse = state.Copy([-state.Momentum[0], -state.Momentum[1]]);
        for (var i = 0; i < 200; i++)
        {
            Assert.True(integrator.TryStep(state, -Step));
            Assert.True(integrator.TryStep(reverse, Step));
        }

        for (var j = 0; j < 2; j++)
        {
            Assert.Equal(start.Position[j], state.Position[j], 11);
            Assert.Equal(start.Momentum[j], state.Momentum[j], 11);
            Assert.Equal(start.Gradient[j], state.Gradient[j], 11);
            Assert.Equal(start.Position[j], reverse.Position[j], 11);
            Assert.Equal(-start.Momentum[j], reverse.Momentum[j], 11);
        }

        Assert.Equal(start.Hamiltonian, state.Hamiltonian, 11);
    }

    [Fact]
    public void WarmupStepSizeSearchCanRestartAfterDomainFailure()
    {
        var model = new Model();
        model.AddLogDensity(Functions.Log(model.FreeParameter("x")));
        var integrator = new LeapfrogIntegrator(model.Compile());
        var state = integrator.CreateState([1], [-2]);
        var before = state.Copy();
        Assert.False(integrator.TryStep(state, 1));
        AssertSame(before, state);
        Assert.True(integrator.TryStep(state, 0.1));
        Assert.Equal(0.805, state.Position[0], 13);
        Assert.Equal(1 / 0.805, state.Gradient[0], 13);
        Assert.Throws<ArgumentException>(() => integrator.CreateState([-1], [0]));
    }

    [Fact]
    public void NonFiniteValuesOrIncompleteGradientsNeverCommit()
    {
        var target = new BrokenEndpoint();
        var integrator = new LeapfrogIntegrator(target);
        var state = integrator.CreateState([0], [1]);
        var before = state.Copy();
        foreach (var step in new[] { 1d, 2, 3, 4 })
        {
            Assert.False(integrator.TryStep(state, step));
            AssertSame(before, state);
        }

        Assert.Throws<InvalidOperationException>(() => integrator.TryStep(state, 5));
        AssertSame(before, state);
        Assert.True(integrator.TryStep(state, 0.5));
    }

    [Fact]
    public void InvalidInputsAndOverflowCannotDamageTheState()
    {
        var target = new StandardNormalDensity(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LeapfrogIntegrator(new StandardNormalDensity(0)));
        Assert.Throws<ArgumentException>(() => new LeapfrogIntegrator(target, [1, 2]));
        var integrator = new LeapfrogIntegrator(target);
        var state = integrator.CreateState([1], [2]);
        var before = state.Copy();
        foreach (var bad in new[] { 0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LeapfrogIntegrator(target, [bad]));
            Assert.Throws<ArgumentOutOfRangeException>(() => integrator.TryStep(state, bad));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new LeapfrogIntegrator(target, [-1]));
        Assert.Throws<ArgumentException>(() => new LeapfrogIntegrator(target).TryStep(state, 0.1));
        Assert.Throws<ArgumentException>(() => integrator.CreateState([0, 0], [1]));
        Assert.Throws<ArgumentException>(() => integrator.CreateState([0], []));
        Assert.Throws<ArgumentException>(() => integrator.CreateState([double.NaN], [0]));
        Assert.Throws<ArgumentException>(() => integrator.CreateState([0], [double.PositiveInfinity]));
        Assert.Throws<ArgumentException>(() => integrator.CreateState([0], [double.MaxValue]));
        Assert.False(integrator.TryStep(state, double.MaxValue));
        AssertSame(before, state);
    }

    private static void AssertSame(LeapfrogState expected, LeapfrogState actual)
    {
        Assert.Equal(expected.Position.ToArray(), actual.Position.ToArray());
        Assert.Equal(expected.Momentum.ToArray(), actual.Momentum.ToArray());
        Assert.Equal(expected.Gradient.ToArray(), actual.Gradient.ToArray());
        Assert.Equal(expected.LogDensity, actual.LogDensity);
        Assert.Equal(expected.KineticEnergy, actual.KineticEnergy);
        Assert.Equal(expected.Hamiltonian, actual.Hamiltonian);
    }

    private sealed class BrokenEndpoint : ILogDensity
    {
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (position[0] == 1)
            {
                return 0; // Fails to write the gradient.
            }

            gradient[0] = position[0] switch
            {
                2 => double.PositiveInfinity,
                3 => 1e200, // Finite final momentum, but its kinetic energy overflows.
                5 => throw new InvalidOperationException("Target failed."),
                _ => 0,
            };
            return position[0] == 4 ? double.NaN : 0;
        }
    }
}
