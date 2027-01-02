// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class NutsWarmupTests
{
    [Fact]
    public void LogStepsMatchTheFirstTwoDualAveragingUpdates()
    {
        // With initial step 0.1, log(10 ε₀) is zero. The first error is 0.3.
        var adaptation = new DualAveraging(0.1, 0.8);
        adaptation.Update(0.5);
        var first = -6.0 / 11;
        Assert.Equal(Math.Exp(first), adaptation.StepSize, 13);
        Assert.Equal(adaptation.StepSize, adaptation.SmoothedStepSize);
        // The second error is -0.2. H-bar is now (0.3 - 0.2) / 12.
        adaptation.Update(1);
        var second = -Math.Sqrt(2) / 6;
        var weight = Math.Pow(2, -0.75);
        Assert.Equal(Math.Exp(second), adaptation.StepSize, 13);
        Assert.Equal(Math.Exp((weight * second) + ((1 - weight) * first)), adaptation.SmoothedStepSize, 13);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(4, 8)]
    [InlineData(0.125, 0.125)]
    public void SearchBracketsHalfAcceptanceInBothDirections(double sigma, double expected)
    {
        // From q = 0 and p = 1, a single step increases H by (step/sigma)^4 / 8.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity((-0.5 / (sigma * sigma)) * x * x);
        var start = new LeapfrogIntegrator(model.Compile()).CreateState([0], [1]);
        Assert.Equal(expected, NutsWarmup.FindStepSize(start, TestContext.Current.CancellationToken));
        Assert.Equal(0, start.Position[0]);
        Assert.Equal(1, start.Momentum[0]);
        Assert.Equal(0.5, start.Hamiltonian);
    }

    [Theory]
    [InlineData(0.3, 0.25, 4)]
    [InlineData(3, 2, 4)]
    public void SearchRestartsFromTheSamePointAndAvoidsNonfiniteEndpoints(double boundary, double step, int calls)
    {
        var target = new Flat(boundary);
        var start = new LeapfrogIntegrator(target).CreateState([0], [1]);
        Assert.Equal(step, NutsWarmup.FindStepSize(start, TestContext.Current.CancellationToken));
        Assert.Equal(calls, target.Calls);
        Assert.Equal(0, start.Position[0]);
        Assert.Equal(0, start.Gradient[0]);
    }

    [Fact]
    public void TheStepSearchCanSeeAnEnergyChangeBelowThePrecisionOfTheHamiltonian()
    {
        // Starting at (0, 4) the energy increases by 2h^4. The search must halve the first step, even
        // though the constant rounds both total energies at h = 1 to the same value.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-0.5 * x * x - Math.ScaleB(1, 55));
        var start = new LeapfrogIntegrator(model.Compile()).CreateState([0], [4]);
        Assert.Equal(0.5, NutsWarmup.FindStepSize(start, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AnUnboundedSearchFailsClearly()
    {
        var start = new LeapfrogIntegrator(new Flat()).CreateState([0], [1]);
        Assert.Throws<InvalidOperationException>(() => NutsWarmup.FindStepSize(start, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ExplicitStepSkipsSearchAndTheFirstSamplingStepIsAlreadySmoothed()
    {
        var target = new Flat();
        var integrator = new LeapfrogIntegrator(target, [0.25]);
        var start = integrator.CreateState([1], [0]);
        var rng = new Philox(17);
        var result = NutsWarmup.Run(start, rng, 2, initialStepSize: 0.1,
            maxDepth: 1, maxEnergyIncrease: 12,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, target.Calls);
        Assert.Equal(2, result.Iterations);
        Assert.Equal(2, result.LeapfrogSteps);
        Assert.Equal(2, result.MaximumDepthHits);
        Assert.Equal(1, result.MeanAcceptance);
        Assert.Equal(0, result.Divergences);
        Assert.Equal(0.1, result.InitialStepSize);
        Assert.Same(integrator, result.Trajectory.Integrator);
        Assert.Equal(1, result.Trajectory.MaxDepth);
        Assert.Equal(12, result.Trajectory.MaxEnergyIncrease);
        var first = 2.0 / 11;
        var second = Math.Sqrt(2) / 3;
        var frozen = Math.Exp(first + (Math.Pow(2, -0.75) * (second - first)));
        Assert.Equal(frozen, result.Trajectory.StepSize, 13);

        var replay = new Philox(17);
        var a = new NutsTrajectory(integrator, 0.1, 1).Transition(start, replay, TestContext.Current.CancellationToken);
        var b = new NutsTrajectory(integrator, Math.Exp(first), 1).Transition(a.State, replay, TestContext.Current.CancellationToken);
        Assert.Equal(b.State.Position[0], result.State.Position[0], 13);
        var expected = new NutsTrajectory(integrator, frozen, 1).Transition(b.State, replay, TestContext.Current.CancellationToken);
        var actual = result.Trajectory.Transition(result.State, rng, TestContext.Current.CancellationToken);
        Assert.Equal(expected.State.Position[0], actual.State.Position[0], 13);
        Assert.Equal(frozen, result.Trajectory.StepSize, 13);
        Assert.Equal(1, start.Position[0]);
        Assert.Equal(0, start.Momentum[0]);
    }

    [Fact]
    public void DivergencesContributeToUpdatesWithoutRetryingOrMutatingTheInitialState()
    {
        var target = new Flat(0);
        var start = new LeapfrogIntegrator(target).CreateState([0], [0]);
        var result = NutsWarmup.Run(start, new Philox(12), 3, initialStepSize: 1,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, result.Divergences);
        Assert.Equal(3, result.LeapfrogSteps);
        Assert.Equal(0, result.MeanAcceptance);
        Assert.Equal(4, target.Calls);
        Assert.True(result.Trajectory.StepSize < 1);
        Assert.NotSame(start, result.State);
        Assert.Equal(0, result.State.Position[0]);
        Assert.Equal(0, start.Hamiltonian);
    }

    // Each leapfrog step evaluates the target once, because no position overflows here. Only the start and the searches
    // evaluate it as well.
    [Theory]
    [InlineData(MassAdaptationMode.Position, 4)]
    [InlineData(MassAdaptationMode.LowRankFisher, 4)]
    [InlineData(MassAdaptationMode.SmoothFisher, 351)]
    internal void AMassUpdateNeverEvaluatesTheTarget(MassAdaptationMode mode, int updates)
    {
        var target = new Counter(Target.Gaussian(rotated: true).Model);
        var start = new LeapfrogIntegrator(target).CreateState([0.1, 0.5], [0, 0]);
        var audit = new SearchAudit(target);
        var metrics = new List<MetricSetup>();
        var warm = NutsWarmup.RunChain(start, new Philox(2512), new NutsOptions(2512) { Warmup = 500 }, mode, out _,
            TestContext.Current.CancellationToken, report: metrics.Add, searches: audit);
        Assert.Equal(updates, warm.MassUpdates);
        Assert.Equal(mode == MassAdaptationMode.LowRankFisher, metrics.Exists(metric => metric.Rank > 0));
        Assert.Equal(1 + warm.LeapfrogSteps + audit.Calls, target.Calls);
    }

    [Fact]
    public void InvalidSettingsAndCancellationLeaveTheGeneratorAlone()
    {
        var rng = new Philox(15);
        var start = new LeapfrogIntegrator(new Flat()).CreateState([0], [0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => NutsWarmup.Run(start, rng, 0,
            cancellationToken: TestContext.Current.CancellationToken));
        foreach (var target in new[] { 0, 1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => NutsWarmup.Run(start, rng, 10, target,
                cancellationToken: TestContext.Current.CancellationToken));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => NutsWarmup.Run(start, rng, 10, initialStepSize: 0,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => NutsWarmup.Run(start, rng, 10, maxDepth: 31,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => NutsWarmup.Run(start, rng, 10, maxEnergyIncrease: double.NaN,
            cancellationToken: TestContext.Current.CancellationToken));
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => NutsWarmup.Run(start, rng, 10, cancellationToken: canceled));
        Assert.Equal(new Philox(15).NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void WarmupAndSubsequentTransitionsReplayIncludingTheAutomaticSearch()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-0.5 * x * x);
        var start = new LeapfrogIntegrator(model.Compile(), [4]).CreateState([1], [0]);
        var first = new Philox(317);
        var second = new Philox(317);
        var warm = NutsWarmup.Run(start, first, 500,
            cancellationToken: TestContext.Current.CancellationToken);
        var replay = NutsWarmup.Run(start, second, 500,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(warm.InitialStepSize, replay.InitialStepSize);
        Assert.Equal(warm.Trajectory.StepSize, replay.Trajectory.StepSize);
        Assert.Equal(warm.MeanAcceptance, replay.MeanAcceptance);
        Assert.Equal(warm.Divergences, replay.Divergences);
        Assert.Equal(warm.LeapfrogSteps, replay.LeapfrogSteps);
        Assert.Equal(warm.State.Position[0], replay.State.Position[0]);
        Assert.Equal(warm.Trajectory.Transition(warm.State, first, TestContext.Current.CancellationToken).State.Position[0],
            replay.Trajectory.Transition(replay.State, second, TestContext.Current.CancellationToken).State.Position[0]);
        Assert.Equal(1, start.Position[0]);
        Assert.Equal(-1, start.Gradient[0]);
    }

    [Fact]
    public void WarmedChainsRecoverTheGaussianPosteriorAndPrediction()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity), beta, 1);
        var integrator = new LeapfrogIntegrator(model.Compile(), [0.25, 1.0 / 3]);
        var start = integrator.CreateState([-3, 5], [0, 0]);
        CheckMoments(start, state =>
        {
            var a = state.Position[0];
            var b = state.Position[1];
            var u = a - GaussianExample.PosteriorMean[0];
            var v = b - GaussianExample.PosteriorMean[1];
            var prediction = a + (2 * b);
            return [a, b, u * u, v * v, u * v, prediction, Math.Pow(prediction - GaussianExample.MeanAtTwo, 2)];
        }, [2.25, 1, 0.25, 1.0 / 3, 0, GaussianExample.MeanAtTwo, GaussianExample.MeanVarianceAtTwo],
        [0.25, 1.0 / 3, 2 * 0.25 * 0.25, 2.0 / 9, 0.25 / 3, GaussianExample.MeanVarianceAtTwo,
            2 * GaussianExample.MeanVarianceAtTwo * GaussianExample.MeanVarianceAtTwo]);
    }

    [Fact]
    public void WarmedChainsRecoverTheTransformedBetaMoments()
    {
        var model = new Model();
        var x = model.FreeParameter("logit");
        model.AddLogDensity((2 * Functions.LogLogistic(x)) + (3 * Functions.Log1mLogistic(x)));
        var start = new LeapfrogIntegrator(model.Compile()).CreateState([-4], [0]);
        CheckMoments(start, state =>
        {
            var p = 1 / (1 + Math.Exp(-state.Position[0]));
            return [p, p * p];
        }, [0.4, 0.2], [0.04, (1.0 / 14) - 0.04]);
    }

    private static void CheckMoments(LeapfrogState start, Func<LeapfrogState, double[]> evaluate, double[] expected,
        double[] variances)
    {
        const int Chains = 32, Draws = 1000;
        var averages = new double[Chains][];
        for (var chain = 0; chain < Chains; chain++)
        {
            var rng = InferenceStreams.Create(412, InferenceOperation.Fit, 0, chain);
            var warm = NutsWarmup.Run(start, rng, 500,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.InRange(warm.MeanAcceptance, 0.85, 0.95);
            var state = warm.State;
            var block = new double[expected.Length];
            for (var i = 0; i < Draws; i++)
            {
                var draw = warm.Trajectory.Transition(state, rng, TestContext.Current.CancellationToken);
                state = draw.State;
                var values = evaluate(state);
                for (var j = 0; j < block.Length; j++)
                {
                    block[j] += values[j] / Draws;
                }
            }

            averages[chain] = block;
        }

        for (var j = 0; j < expected.Length; j++)
        {
            CheckMean([.. averages.Select(block => block[j])], Draws, expected[j], variances[j]);
        }
    }

    /// <summary>Compares the averages of independent chains with an exact mean.</summary>
    /// <remarks>
    /// The averages include the dependence within each chain. Chains that disagree would widen their own limit, so their
    /// standard error must also be no larger than that of a tenth as many independent draws.
    /// </remarks>
    internal static void CheckMean(double[] averages, int draws, double expected, double variance)
    {
        var standardError = Stats.StandardDeviation<double>(averages) / Math.Sqrt(averages.Length);
        Assert.InRange(standardError, 0, Math.Sqrt(variance / (0.1 * averages.Length * draws)));
        Assert.InRange(Math.Abs(averages.Average() - expected), 0, 6 * standardError);
    }

    private sealed class Flat(double boundary = double.PositiveInfinity) : ILogDensity
    {
        public int CoordinateCount => 1;
        internal int Calls { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Calls++;
            gradient[0] = 0;
            return Math.Abs(position[0]) <= boundary ? 0 : double.NegativeInfinity;
        }
    }
}
