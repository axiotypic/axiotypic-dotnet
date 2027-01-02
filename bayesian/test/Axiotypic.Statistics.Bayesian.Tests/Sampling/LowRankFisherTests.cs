// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class LowRankFisherTests
{
    // U rotates by cos = 3/5 and sin = 4/5. With S = diag(2, 1/2) and Λ = diag(4, 1/4),
    // W = [[6.4, 1.8], [1.8, 0.6625]]. Its determinant is one.
    private static LeapfrogIntegrator Rotated()
    {
        double[] diagonal = [4, 0.25];
        var metric = new LowRankMetric(diagonal, [0.6, 0.8, -0.8, 0.6], [4, 0.25]);
        return new LeapfrogIntegrator(new StandardNormalDensity(2)).WithInverseMass(diagonal, metric);
    }

    [Fact]
    public void VelocityEnergyAndRefreshUseTheSameRotatedMetric()
    {
        var integrator = Rotated();
        Assert.Equal(6.4, integrator.InverseMass[0], 12);
        Assert.Equal(0.6625, integrator.InverseMass[1], 12);
        double[] p = [0.75, -1.25];
        var v = new double[2];
        integrator.Velocity(p, v);
        Assert.Equal(6.4 * p[0] + 1.8 * p[1], v[0], 12);
        Assert.Equal(1.8 * p[0] + 0.6625 * p[1], v[1], 12);
        var state = integrator.CreateState([0, 0], p);
        Assert.Equal(0.5 * (v[0] * p[0] + v[1] * p[1]), state.KineticEnergy, 12);

        // Apply the refresh map to the two basis vectors. Their outer products sum to the exact covariance.
        double[] a = [1, 0];
        double[] b = [0, 1];
        integrator.ScaleMomentum(a);
        integrator.ScaleMomentum(b);
        Assert.Equal(0.6625, a[0] * a[0] + b[0] * b[0], 12);
        Assert.Equal(-1.8, a[0] * a[1] + b[0] * b[1], 12);
        Assert.Equal(6.4, a[1] * a[1] + b[1] * b[1], 12);
        var normal = NormalDistribution.Standard.Sample(2, new Philox(49));
        var fresh = new NutsTrajectory(integrator, 0.1).RefreshMomentum(state, new Philox(49));
        for (var j = 0; j < 2; j++)
        {
            Assert.Equal(a[j] * normal[0] + b[j] * normal[1], fresh.Momentum[j], 12);
        }
    }

    [Fact]
    public void ANewCorrectionKeepsTheEvaluationAndUsesTheFullMetric()
    {
        var target = new StandardNormalDensity(2);
        var start = new LeapfrogIntegrator(target).CreateState([1, -2], [0.5, 1]);
        var rotated = Rotated();
        var integrator = start.Integrator.WithInverseMass([4, 0.25], rotated.Correction);
        var next = integrator.Adopt(start);
        Assert.Equal(1, target.Calls);
        Assert.Same(integrator, next.Integrator);
        var fresh = integrator.CreateState([1, -2], [0, 0]);
        Assert.Equal(fresh.Position.ToArray(), next.Position.ToArray());
        Assert.Equal(fresh.Momentum.ToArray(), next.Momentum.ToArray());
        Assert.Equal(fresh.Gradient.ToArray(), next.Gradient.ToArray());
        Assert.Equal(fresh.LogDensity, next.LogDensity);
        Assert.Equal(0, next.KineticEnergy);
        Assert.Equal(2.5, next.Hamiltonian);

        // W = [[6.4, 1.8], [1.8, 0.6625]], so p = [1, 2] has kinetic energy (6.4 + 2 × 3.6 + 2.65) / 2 = 8.125.
        // The diagonal alone would give 4.525.
        var pushed = next.Copy([1, 2]);
        Assert.Equal(8.125, pushed.KineticEnergy, 12);
        Assert.Equal(10.625, pushed.Hamiltonian, 12);

        // Removing the correction again also needs no evaluation.
        var diagonal = integrator.WithInverseMass([4, 0.25]).Adopt(pushed).Copy([1, 2]);
        Assert.Equal(2.5, diagonal.KineticEnergy);
        Assert.Equal(2, target.Calls);
    }

    [Fact]
    public void AnOverflowingVelocityStillUsesTheFullMetric()
    {
        // W = d × [[0.91, -0.12], [-0.12, 0.84]]. The first velocity overflows but h d = 3.
        var d = Math.ScaleB(1.5, 1023);
        double[] diagonal = [d, d];
        var metric = new LowRankMetric(diagonal, [0.6, 0.8], [0.75]);
        var integrator = new LeapfrogIntegrator(new StandardNormalDensity(2)).WithInverseMass(diagonal, metric);
        var state = integrator.CreateState([0, 0], [1.5, -0.25]);
        Assert.True(integrator.TryStep(state, Math.ScaleB(1, -1022)));
        Assert.Equal(4.185, state.Position[0], 12);
        Assert.Equal(-1.17, state.Position[1], 12);
    }

    [Fact]
    public void FixedStepMatchesDenseDriftAndReverses()
    {
        var integrator = Rotated();
        double[] q = [1.2, -0.35];
        double[] p = [-0.4, 0.71];
        var state = integrator.CreateState(q, p);
        const double Step = 0.125;
        var x = p[0] - Step * q[0] / 2;
        var y = p[1] - Step * q[1] / 2;
        Assert.True(integrator.TryStep(state, Step));
        Assert.Equal(q[0] + Step * (6.4 * x + 1.8 * y), state.Position[0], 12);
        Assert.Equal(q[1] + Step * (1.8 * x + 0.6625 * y), state.Position[1], 12);
        Assert.Equal(x - Step * state.Position[0] / 2, state.Momentum[0], 12);
        Assert.Equal(y - Step * state.Position[1] / 2, state.Momentum[1], 12);
        Assert.True(integrator.TryStep(state, -Step));
        for (var j = 0; j < 2; j++)
        {
            Assert.Equal(q[j], state.Position[j], 12);
            Assert.Equal(p[j], state.Momentum[j], 12);
        }
    }

    [Fact]
    public void WhitenedEndpointTestCancelsBothMetricFactors()
    {
        var integrator = Rotated();
        // The displacement has positive dot product with p but negative dot product with Wp.
        var left = integrator.CreateState([0, 0], [1, -4]);
        var right = integrator.CreateState([1, 0], [1, -4]);
        Assert.False(NutsTrajectory.Turns(left, right));
        Assert.True(NutsTrajectory.Turns(left, right.Copy([-1, 4])));
        Assert.True(NutsTrajectory.Turns(left.Copy([-1, 4]), right));
    }

    [Fact]
    public void RepeatedApplicationsDoNotAllocate()
    {
        var integrator = Rotated();
        double[] z = [1, 2];
        var p = new double[2];
        var v = new double[2];
        var sum = 0.0;
        var before = AllocationCounter.Start();
        for (var i = 0; i < 1000; i++)
        {
            z.CopyTo(p, 0);
            integrator.ScaleMomentum(p);
            integrator.Velocity(p, v);
            sum += integrator.Kinetic(p);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(2500, sum, 8);
    }

    [Fact]
    public void ReducedSolutionSatisfiesTheDenseEquationForNoncommutingCovariances()
    {
        var window = new FisherWindow(2);
        window.Add([8, 0], [0.6, 0.8]);
        window.Add([-8, 0], [-0.6, -0.8]);
        window.Add([0, 0.25], [-1.6, 1.2]);
        window.Add([0, -0.25], [1.6, -1.2]);
        var fit = window.Finish([1, 1]);
        var metric = Assert.IsType<LowRankMetric>(fit.Metric);
        Assert.Equal(2, metric.Rank);
        var a = new double[2];
        var b = new double[2];
        metric.Velocity([1, 0], a);
        metric.Velocity([0, 1], b);
        Assert.Equal(a[1], b[0], 12);
        Assert.True(a[0] > 0 && a[0] * b[1] > a[1] * b[0]);
        const double Ridge = FisherWindow.Ridge;
        const double XX = 2 * (0.36 + 2.56) / 3 + Ridge;
        const double XY = 2 * (0.48 - 1.92) / 3;
        const double YY = 2 * (0.64 + 1.44) / 3 + Ridge;
        static double Product(double[] u, double[] v) =>
            u[0] * (XX * v[0] + XY * v[1]) + u[1] * (XY * v[0] + YY * v[1]);

        Assert.Equal(128.0 / 3 + Ridge, Product(a, a), 9);
        Assert.Equal(0, Product(a, b), 9);
        Assert.Equal(0.125 / 3 + Ridge, Product(b, b), 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e-14)]
    public void DependentDirectionsWithMoreCoordinatesThanDrawsHaveOneAxis(double noise)
    {
        var window = new FisherWindow(23);
        var unit = Enumerable.Repeat(1.0, 23).ToArray();
        foreach (var sign in new[] { -1.0, -1.0, 1.0, 1.0 })
        {
            var q = new double[23];
            var g = new double[23];
            q[0] = 5 * sign;
            g[0] = -sign;
            g[1] = noise * sign;
            window.Add(q, g);
        }

        var fit = window.Finish(unit);
        Assert.Equal(1, fit.BasisSize);
        var metric = Assert.IsType<LowRankMetric>(fit.Metric);
        Assert.Equal(1, metric.Rank);
        var v = new double[23];
        metric.Velocity(unit, v);
        Assert.InRange(v[0], 4.99, 5);
        Assert.All(v[1..], value => Assert.Equal(1, value, 11));
    }

    [Fact]
    public void RankAndObservationStorageAreBounded()
    {
        const int D = 20;
        var window = new FisherWindow(D);
        var unit = Enumerable.Repeat(1.0, D).ToArray();
        for (var i = 0; i < D; i++)
        {
            foreach (var sign in new[] { -1.0, 1.0 })
            {
                var q = new double[D];
                var g = new double[D];
                q[i] = 8 * sign;
                g[i] = -sign;
                window.Add(q, g);
            }
        }

        var fit = window.Finish(unit);
        Assert.Equal(FisherWindow.MaxBasis, fit.BasisSize);
        Assert.Equal(LowRankMetric.MaxRank, Assert.IsType<LowRankMetric>(fit.Metric).Rank);
        var bytes = window.BufferBytes;
        for (var i = 0; i <= FisherWindow.MaxDraws; i++)
        {
            window.Add(unit, unit);
        }

        Assert.Equal(RankStatus.Capacity, window.Finish(unit).Status);
        Assert.Equal(bytes, window.BufferBytes);
        Assert.Equal(0, new FisherWindow(FisherWindow.MaxDimensions + 1).BufferBytes);
    }

    [Fact]
    public void RankZeroWeakSignalsAndFailuresReturnToTheDiagonal()
    {
        var window = new FisherWindow(2);
        window.Add([1, 1], [1, 1]);
        window.Add([1, 1], [1, 1]);
        Assert.Equal(RankStatus.NoVariation, window.Finish([1, 1]).Status);
        window.Add([1, 1], [1, 1.001]);
        window.Add([-1, -1], [-1, -1.001]);
        Assert.Equal(RankStatus.BelowCutoff, window.Finish([1, 1]).Status);
        window.Add([1e200, 2], [1, 1]);
        window.Add([-1e200, 2], [-1, -1]);
        Assert.Equal(RankStatus.NumericalFailure, window.Finish([1, 1]).Status);
        window.Add([10, 1], [1, 1]);
        window.Add([-10, -1], [-1, -1]);
        var zero = window.Finish([1, 1], rank: 0);
        Assert.Null(zero.Metric);
        Assert.Equal(RankStatus.Diagonal, zero.Status);
        Assert.Throws<InvalidOperationException>(() =>
            new LowRankMetric([1, 1], [1, 0, 1, 0], [2, 3]));
    }

    [Fact]
    public void WindowedAndCorrectedEstimatesShareEverySelectedPair()
    {
        var reference = new MassAdaptation(2, 200, MassAdaptationMode.WindowedFisher);
        var trial = new MassAdaptation(2, 200, MassAdaptationMode.LowRankFisher);
        for (var i = 1; i <= 200; i++)
        {
            var a = i % 2 == 0 ? 1 : -1;
            var b = i % 4 < 2 ? 1 : -1;
            double[] q = [4 * a + 0.25 * b, 4 * a - 0.25 * b];
            double[] g = [-0.25 * a - 4 * b, -0.25 * a + 4 * b];
            Assert.Equal(reference.Observe(i, q, g), trial.Observe(i, q, g));
            if (i is 100 or 150)
            {
                Assert.NotNull(trial.Correction);
            }
        }

        Assert.Equal(reference.Updates, trial.Updates);
    }

    [Fact]
    public void RetainedTransitionsKeepTheFinalMetricAndStepSize()
    {
        var target = Target.Gaussian(true);
        var options = Fit.Options(91) with { Warmup = 200 };
        var token = TestContext.Current.CancellationToken;
        var rng = new Philox(91);
        var start = new LeapfrogIntegrator(target.Model).CreateState(RankTrial.DifficultStarts()[0], [0, 0]);
        var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.LowRankFisher, out _, token);
        var state = warm.State;
        var step = warm.Trajectory.StepSize;
        var correction = Assert.IsType<LowRankMetric>(state.Integrator.Correction);
        var diagonal = state.Integrator.InverseMass.ToArray();
        for (var i = 0; i < 12; i++)
        {
            state = warm.Trajectory.Transition(state, rng, token).State;
            Assert.Same(correction, state.Integrator.Correction);
            Assert.True(state.Integrator.InverseMass.SequenceEqual(diagonal));
            Assert.Equal(step, warm.Trajectory.StepSize);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SamplingReplaysWithTheSameStreams(bool rotated)
    {
        var target = Target.Gaussian(rotated);
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(91) with { Warmup = 200, Draws = 80 };
        var starts = rotated ? RankTrial.DifficultStarts() : null;
        const MassAdaptationMode Mode = MassAdaptationMode.LowRankFisher;
        var serial = NutsSampler.SampleRecordedCore(target.Model, options, starts, Mode, token);
        var parallel = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
            starts, Mode, token);
        Assert.True(serial.Succeeded);
        Assert.True(parallel.Succeeded);
        Assert.True(Fit.SameChains(serial.Sample, parallel.Sample));
        var trial = RankTrial.Measure(target, options, Mode, starts, token);
        var work = Assert.IsType<Assessment>(trial.Fit.Results).Work;
        Assert.Equal(8, work.MetricRefreshes);
        Assert.Equal(12, work.Searches);
        Assert.Equal(8, trial.Windows.Length);
        Assert.Equal(trial.Fit.CountedCalls, trial.Fit.StartAttempts + work.WarmupCalls + work.SamplingCalls);
        if (rotated)
        {
            Assert.All(serial.Sample.Chains, c => Assert.NotNull(c.Correction));
        }
        else
        {
            var diagonal = NutsSampler.SampleRecordedCore(target.Model, options, starts,
                MassAdaptationMode.WindowedFisher, token);
            Assert.True(diagonal.Succeeded);
            Assert.True(Fit.SameChains(diagonal.Sample, serial.Sample));
        }
    }
}
