// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Modeling.Reference;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian.Sampling;

public sealed class NutsTrajectoryTests
{
    [Theory]
    [InlineData(0.25, 1)]
    [InlineData(0.75, -1)]
    public void EachDoublingExtendsTheRequestedEnd(double direction, int sign)
    {
        var target = new Flat();
        var integrator = new LeapfrogIntegrator(target, [0.5]);
        var start = integrator.CreateState([0], [2]);
        var nuts = new NutsTrajectory(integrator, stepSize: 1, maxDepth: 3);
        // For equal weights every doubling selects the new half. Zero always picks the later leaf.
        var random = new Sequence(direction, 0, direction, 0, 0, direction, 0, 0, 0, 0);
        var result = nuts.Build(start, random);
        Assert.Equal(NutsTermination.MaximumDepth, result.Termination);
        Assert.Equal(3, result.Depth);
        Assert.Equal(7, result.LeapfrogSteps);
        Assert.Equal(8, target.Calls);
        Assert.Equal(7 * sign, result.State.Position[0]);
        Assert.Equal(0, start.Position[0]);
        Assert.Equal(1, result.MeanAcceptance);
        Assert.Equal(0, result.MaximumEnergyIncrease);
    }

    [Fact]
    public void SwitchingDirectionStartsAtTheOppositeBoundary()
    {
        var integrator = new LeapfrogIntegrator(new Flat());
        var start = integrator.CreateState([0], [1]);
        var nuts = new NutsTrajectory(integrator, 1, maxDepth: 2);
        // Visit 1, then -1 and -2. The internal draw of 0.75 keeps the first new point.
        var result = nuts.Build(start, new Sequence(0, 0, 0.75, 0.75, 0));
        Assert.Equal(-1, result.State.Position[0]);
    }

    [Fact]
    public void ProgressiveReplacementUsesTheHamiltonianDifference()
    {
        var integrator = Oscillator();
        var nuts = new NutsTrajectory(integrator, 1, maxDepth: 1);
        var start = integrator.CreateState([0], [1]);
        // H rises from 1/2 to 5/8, so the new point is chosen with probability exp(-1/8).
        var accept = nuts.Build(start, new Sequence(0, 0.875));
        var stay = nuts.Build(start, new Sequence(0, 0.9));
        Assert.Equal(1, accept.State.Position[0]);
        Assert.Equal(0, stay.State.Position[0]);
        Assert.NotSame(start, stay.State);
        Assert.Equal(Math.Exp(-0.125), stay.MeanAcceptance);
        Assert.Equal(0.125, stay.MaximumEnergyIncrease);
    }

    [Fact]
    public void ALargeConstantInTheLogDensityCannotHideAnEnergyIncrease()
    {
        // With h = 1, (q, p) goes from (0, 4) to (4, 2). The log density falls by 8 and kinetic energy
        // falls by 6. Both changes are exact, but adding 2^55 to each Hamiltonian rounds them to the same value.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-0.5 * x * x - Math.ScaleB(1, 55));
        var integrator = new LeapfrogIntegrator(model.Compile());
        var start = integrator.CreateState([0], [4]);
        var result = new NutsTrajectory(integrator, 1, maxDepth: 1).Build(start, new Sequence(0, 0.5));
        Assert.Equal(2, result.MaximumEnergyIncrease);
        Assert.Equal(Math.Exp(-2), result.MeanAcceptance);
        Assert.Equal(0, result.State.Position[0]);
    }

    [Fact]
    public void TwoLargeChangesCannotHideASmallEnergyIncrease()
    {
        // The cubic s has value 0 at q = 0, value 1 at q = 2 and zero slope at both.
        // A unit step takes (q,p) from (0,2) to (2,2^29). The Hamiltonian rises from
        // 2 - 4 to 2^57 - 2^57. Both changes in its components round to 2^57.
        var model = new Model();
        var q = model.FreeParameter("q");
        var s = 1 - (q - 2) * (q - 2) * (q + 1) / 4;
        model.AddLogDensity(4 * (1 - s) + s * (Math.ScaleB(1, 57) + (Math.ScaleB(1, 30) - 4) * (q - 2)));
        var integrator = new LeapfrogIntegrator(model.Compile());
        var start = integrator.CreateState([0], [2]);
        var result = new NutsTrajectory(integrator, 1, maxDepth: 1).Build(start, new Sequence(0, 0.5));
        Assert.Equal(2, result.MaximumEnergyIncrease);
        Assert.Equal(Math.Exp(-2), result.MeanAcceptance);
        Assert.Equal(0, result.State.Position[0]);
    }

    [Fact]
    public void OppositeLogDensitiesCanGiveAFiniteEnergyIncrease()
    {
        // The step takes (0, 2^512) to (2^512, 0). The log density drops by 2^1024, which overflows,
        // but the kinetic energy drops by half that much.
        var offset = Math.ScaleB(1, 1023);
        var model = new Model();
        var x = model.FreeParameter("x");
        var halfSquare = 0.5 * x * x;
        model.AddLogDensity(offset - halfSquare - halfSquare);
        var integrator = new LeapfrogIntegrator(model.Compile());
        var start = integrator.CreateState([0], [Math.ScaleB(1, 512)]);
        var result = new NutsTrajectory(integrator, 1).Build(start, new Sequence(0));
        Assert.Equal(NutsTermination.Divergence, result.Termination);
        Assert.Equal(offset, result.MaximumEnergyIncrease);
    }

    [Fact]
    public void AFullTurnKeepsTheCompletedDoubling()
    {
        var integrator = Oscillator();
        var start = integrator.CreateState([1], [0.25]);
        var result = new NutsTrajectory(integrator, 1).Build(start, new Sequence(0, 0));
        Assert.Equal(NutsTermination.Turning, result.Termination);
        Assert.Equal(1, result.Depth);
        Assert.Equal(1, result.LeapfrogSteps);
        Assert.Equal(0.75, result.State.Position[0]);
        Assert.Equal(-0.625, result.State.Momentum[0]);
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(0.75, -0.5)]
    public void ATurnInsideTheNewHalfDiscardsBothLeaves(double direction, double momentum)
    {
        var integrator = Oscillator();
        var start = integrator.CreateState([-1], [momentum]);
        // The first step reaches q = 0. The new pair has equal positions and opposing momenta.
        var result = new NutsTrajectory(integrator, 1).Build(start, new Sequence(direction, 0, direction, 0));
        Assert.Equal(NutsTermination.Turning, result.Termination);
        Assert.Equal(3, result.LeapfrogSteps);
        Assert.Equal(1, result.Depth);
        Assert.Equal(0, result.State.Position[0]);
    }

    [Fact]
    public void AFailedLastLeafCannotLeakTheFirstLeafIntoTheResult()
    {
        var target = new Flat(3);
        var integrator = new LeapfrogIntegrator(target);
        var start = integrator.CreateState([0], [1]);
        var result = new NutsTrajectory(integrator, 1).Build(start, new Sequence(0, 0, 0));
        Assert.Equal(NutsTermination.Divergence, result.Termination);
        Assert.Equal(1, result.Depth);
        Assert.Equal(3, result.LeapfrogSteps);
        Assert.Equal(4, target.Calls);
        Assert.Equal(1, result.State.Position[0]);
        Assert.Equal(2.0 / 3, result.MeanAcceptance);
        Assert.Equal(double.PositiveInfinity, result.MaximumEnergyIncrease);
    }

    [Fact]
    public void ExcessEnergyStopsBeforeSelection()
    {
        var integrator = Oscillator();
        var start = integrator.CreateState([0], [1]);
        var result = new NutsTrajectory(integrator, 1, maxEnergyIncrease: 0.1).Build(start, new Sequence(0));
        Assert.Equal(NutsTermination.Divergence, result.Termination);
        Assert.Equal(0, result.Depth);
        Assert.Equal(0.125, result.MaximumEnergyIncrease);
        Assert.Equal(0, result.State.Position[0]);
        Assert.Equal(1, result.State.Momentum[0]);
    }

    [Fact]
    public void TransitionScalesMomentumAndReusesThePreviousGradient()
    {
        var target = new Flat();
        var integrator = new LeapfrogIntegrator(target, [0.25]);
        var start = integrator.CreateState([1], [0]);
        var result = new NutsTrajectory(integrator, 1, maxDepth: 1).Transition(start, new Sequence(0.75, 0, 0), TestContext.Current.CancellationToken);
        var expected = 2 * NormalDistribution.Standard.Quantile(0.75);
        Assert.Equal(expected, result.State.Momentum[0]);
        Assert.Equal(1 + (expected / 4), result.State.Position[0]);
        Assert.Equal(2, target.Calls);
        Assert.Equal(0, start.Momentum[0]);
    }

    [Theory]
    [InlineData(1, 1, 4)]
    [InlineData(1, 4, 13)]
    [InlineData(1, 30, 16)]
    [InlineData(4096, 10, 16)]
    [InlineData(21845, 10, 16)]
    [InlineData(21846, 10, 15)]
    [InlineData(32768, 10, 10)]
    [InlineData(349525, 10, 1)]
    [InlineData(349526, 10, 0)]
    [InlineData(int.MaxValue, 10, 0)]
    public void CapacityRespectsTheTreeDepthStateCountAndByteLimit(int dimensions, int depth, int slots)
        => Assert.Equal(slots, NutsWorkspace.Capacity(dimensions, depth));

    [Theory]
    [InlineData(1, 16)]
    [InlineData(4096, 16)]
    [InlineData(21846, 15)]
    public void WorkspaceRetainsOnlyStatesWithinItsAllowance(int dimensions, int slots)
    {
        var integrator = new LeapfrogIntegrator(new Flat(dimensions: dimensions));
        var workspace = new NutsWorkspace(integrator, 10);
        Assert.Same(workspace.Get(slots - 1), workspace.Get(slots - 1));
        Assert.NotSame(workspace.Get(slots), workspace.Get(slots));
    }

    [Theory]
    [InlineData(4096, 4)]
    [InlineData(4, 10)] // A full depth-ten tree needs more than 16 states.
    public void SuccessiveTreesReplayIndependentTransitionsEvenWhenTheWorkspaceFills(int dimensions, int depth)
    {
        var integrator = new LeapfrogIntegrator(new Flat(dimensions: dimensions));
        var workspace = new NutsWorkspace(integrator, depth);
        var nuts = new NutsTrajectory(integrator, 0.25, maxDepth: depth);
        var original = integrator.CreateState(new double[dimensions], new double[dimensions]);
        var expected = original;
        var actual = original;
        var reference = new Philox(923);
        var rng = new Philox(923);
        for (var i = 0; i < 4; i++)
        {
            var momentum = NormalDistribution.Standard.Sample(dimensions, reference);
            var independent = nuts.Build(expected.Copy(momentum), reference);
            var result = nuts.Transition(actual, rng, workspace, TestContext.Current.CancellationToken);
            Assert.Equal(NutsTermination.MaximumDepth, result.Termination);
            Assert.Equal(independent with { State = result.State }, result);
            Assert.Equal(independent.State.Position.ToArray(), result.State.Position.ToArray());
            Assert.Equal(independent.State.Momentum.ToArray(), result.State.Momentum.ToArray());
            Assert.Empty(workspace.Available);
            expected = independent.State;
            actual = result.State;
        }

        Assert.Equal(reference.NextUInt64(), rng.NextUInt64());
        Assert.Equal(new double[dimensions], original.Position.ToArray());
    }

    [Fact]
    public void RefreshingTheStartingSlotAfterADivergencePreservesTheSelectedGradient()
    {
        var integrator = Oscillator();
        var workspace = new NutsWorkspace(integrator, 6);
        var start = integrator.CreateState([1], [0]);
        var token = TestContext.Current.CancellationToken;
        var failed = new NutsTrajectory(integrator, 50).Transition(start, new Philox(7), workspace, token);
        Assert.Equal(NutsTermination.Divergence, failed.Termination);
        Assert.Same(workspace.Get(0), failed.State);
        var nuts = new NutsTrajectory(integrator, 0.2, maxDepth: 6);
        var expected = nuts.Transition(start, new Philox(8), token);
        var saved = expected.State.Copy();
        var actual = nuts.Transition(failed.State, new Philox(8), workspace, token);
        Assert.Equal(expected with { State = actual.State }, actual);
        Assert.Equal(saved.Position.ToArray(), actual.State.Position.ToArray());
        Assert.Equal(saved.Gradient.ToArray(), actual.State.Gradient.ToArray());
        _ = nuts.Transition(expected.State, new Philox(9), token);
        Assert.Equal(saved.Position.ToArray(), expected.State.Position.ToArray());
        Assert.Equal(saved.Momentum.ToArray(), expected.State.Momentum.ToArray());
        Assert.Equal(saved.Gradient.ToArray(), expected.State.Gradient.ToArray());
    }

    [Fact]
    public void WorkspaceFromAnEarlierMassIsRejectedBeforeDrawingMomentum()
    {
        var integrator = Oscillator();
        var workspace = new NutsWorkspace(integrator, 10);
        var updated = integrator.WithInverseMass([0.5]);
        var nuts = new NutsTrajectory(updated, 1);
        var start = updated.CreateState([1], [0]);
        Assert.Throws<ArgumentException>("workspace",
            () => nuts.Transition(start, new Sequence(), workspace, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(128)]
    [InlineData(4096)] // The 1 MiB workspace could retain only five states at this width.
    public void ARepeatedTreeAllocatesLessThanOneMomentumVector(int dimensions)
    {
        var integrator = new LeapfrogIntegrator(new Flat(dimensions: dimensions));
        var nuts = new NutsTrajectory(integrator, 0.25, maxDepth: 5);
        var workspace = new NutsWorkspace(integrator, nuts.MaxDepth);
        var start = integrator.CreateState(new double[dimensions], new double[dimensions]);
        var rng = new Philox(500);
        var token = TestContext.Current.CancellationToken;
        _ = nuts.Transition(start, rng, workspace, token);
        var bytes = AllocationCounter.Allocated(() => nuts.Transition(start, rng, workspace, token));
        Assert.InRange(bytes, 0, dimensions * sizeof(double) - 1);
    }

    [Fact]
    public void CancellationClearsSpareStatesBeforeTheNextTree()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        // The initial evaluation and seven steps complete the third doubling.
        var target = new Flat(onEvaluation: count =>
        {
            if (count == 8)
            {
                stop.Cancel();
            }
        });
        var integrator = new LeapfrogIntegrator(target);
        var start = integrator.CreateState([0], [0]);
        var nuts = new NutsTrajectory(integrator, 0.25, maxDepth: 5);
        var workspace = new NutsWorkspace(integrator, nuts.MaxDepth);
        Assert.Throws<OperationCanceledException>(() => nuts.Transition(start, new Philox(17), workspace, stop.Token));
        Assert.Equal(8, target.Calls);
        Assert.Empty(workspace.Available);

        var token = TestContext.Current.CancellationToken;
        var expected = nuts.Transition(start, new Philox(18), token);
        var actual = nuts.Transition(start, new Philox(18), workspace, token);
        Assert.Equal(expected.State.Position[0], actual.State.Position[0]);
        Assert.Equal(expected with { State = actual.State }, actual);
    }

    [Fact]
    public void ConfigurationAndStateOwnershipAreCheckedBeforeDrawing()
    {
        var integrator = Oscillator();
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsTrajectory(integrator, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsTrajectory(integrator, double.Epsilon));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsTrajectory(integrator, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsTrajectory(integrator, 1, 31));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsTrajectory(integrator, 1, maxEnergyIncrease: 0));
        var nuts = new NutsTrajectory(integrator, 0.2);
        var other = Oscillator().CreateState([1], [1]);
        Assert.Throws<ArgumentException>(() => nuts.Build(other, new Sequence()));
        Assert.Throws<ArgumentException>(() => nuts.Transition(other, new Sequence(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void OneTransitionPreservesTheKnownGaussianPosterior()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity), beta, 1);
        var integrator = new LeapfrogIntegrator(model.Compile(), [0.25, 1.0 / 3]);
        var nuts = new NutsTrajectory(integrator, 0.6);
        var rng = InferenceStreams.Create(412, InferenceOperation.Fit, 0, 0);
        var initial = InferenceStreams.Create(412, InferenceOperation.Fit, 0, 1);
        var mean = GaussianExample.PosteriorMean;
        const int Count = 20000;
        double a = 0, b = 0, aa = 0, ab = 0, bb = 0;
        for (var i = 0; i < Count; i++)
        {
            // Independent exact draws make each output independent too. No warm-up is needed.
            var x = mean[0] + (NormalDistribution.Standard.Sample(initial) / 2);
            var y = mean[1] + (NormalDistribution.Standard.Sample(initial) / Math.Sqrt(3));
            var result = nuts.Transition(integrator.CreateState([x, y], [0, 0]), rng, TestContext.Current.CancellationToken);
            Assert.Equal(NutsTermination.Turning, result.Termination);
            var u = (result.State.Position[0] - mean[0]) * 2;
            var v = (result.State.Position[1] - mean[1]) * Math.Sqrt(3);
            a += u;
            b += v;
            aa += u * u;
            ab += u * v;
            bb += v * v;
        }

        // Six standard errors for each moment of independent standard normal coordinates.
        var limit = 6 / Math.Sqrt(Count);
        Assert.InRange(Math.Abs(a / Count), 0, limit);
        Assert.InRange(Math.Abs(b / Count), 0, limit);
        Assert.InRange(Math.Abs(ab / Count), 0, limit);
        Assert.InRange(Math.Abs((aa / Count) - 1), 0, Math.Sqrt(2) * limit);
        Assert.InRange(Math.Abs((bb / Count) - 1), 0, Math.Sqrt(2) * limit);
    }

    [Fact]
    public void ManyDimensionsStopWithinOnePeriodAndKeepTheTarget()
    {
        // Each step rotates this target by 2 asin(0.21) in phase space, so half a turn takes 7.4 steps.
        // Eight states span seven steps, just short of a turn. The ends of sixteen lie a whole period
        // apart and move away from each other again, so only the checks across the join see the turn.
        // In 100 dimensions the random spread is too small to hide it.
        const int CoordinateCount = 100;
        const int Count = 2000;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("coordinate", CoordinateCount));
        var integrator = new LeapfrogIntegrator(model.Compile());
        var nuts = new NutsTrajectory(integrator, 0.42);
        var rng = new Philox(51);
        var initial = new Philox(52);
        var momentum = new double[CoordinateCount];
        double sum = 0, squares = 0;
        for (var i = 0; i < Count; i++)
        {
            // Independent exact draws make each output independent and exact too.
            var position = NormalDistribution.Standard.Sample(CoordinateCount, initial);
            var draw = nuts.Transition(integrator.CreateState(position, momentum), rng, TestContext.Current.CancellationToken);
            Assert.Equal(NutsTermination.Turning, draw.Termination);
            Assert.InRange(draw.LeapfrogSteps, 1, 15);
            foreach (var x in draw.State.Position)
            {
                sum += x;
                squares += x * x;
            }
        }

        // Six standard errors for the mean and the second moment.
        const double Values = (double)Count * CoordinateCount;
        Assert.InRange(Math.Abs(sum / Values), 0, 6 / Math.Sqrt(Values));
        Assert.InRange(Math.Abs((squares / Values) - 1), 0, 6 * Math.Sqrt(2 / Values));
    }

    [Theory]
    [InlineData(0.49, 1.03125)]
    [InlineData(0.5, 0.875)]
    public void ASubtreeUsesRelativeWeightsBeforeTheOuterReplacement(double draw, double expected)
    {
        var integrator = Oscillator();
        var start = integrator.CreateState([0], [1]);
        var nuts = new NutsTrajectory(integrator, 0.5, maxDepth: 2);
        // The second and third positions are 7/8 and 33/32. Their relative Hamiltonians
        // are q²/32, giving the third point probability 0.49767 within its fresh subtree.
        var result = nuts.Build(start, new Sequence(0, 0, 0, draw, 0.9));
        Assert.Equal(NutsTermination.MaximumDepth, result.Termination);
        Assert.Equal(expected, result.State.Position[0]);
    }

    [Fact]
    public void DeepTreesReplayAndNeverOverwriteAnEarlierDraw()
    {
        var integrator = Oscillator();
        var nuts = new NutsTrajectory(integrator, 0.01);
        var rng = new Philox(17);
        var replay = new Philox(17);
        var current = integrator.CreateState([0], [0]);
        var first = current;
        var workspace = new NutsWorkspace(integrator, nuts.MaxDepth);
        var borrowed = current;
        for (var i = 0; i < 100; i++)
        {
            var q = current.Position[0];
            var draw = nuts.Transition(current, rng, TestContext.Current.CancellationToken);
            var again = nuts.Transition(borrowed, replay, workspace, TestContext.Current.CancellationToken);
            borrowed = again.State;
            Assert.Equal(q, current.Position[0]);
            Assert.Equal(draw.LeapfrogSteps, again.LeapfrogSteps);
            Assert.Equal(draw.State.Position[0], again.State.Position[0]);
            Assert.Equal(draw.State.Hamiltonian, again.State.Hamiltonian);
            Assert.Equal(NutsTermination.Turning, draw.Termination);
            current = draw.State;
            Assert.Equal(-current.Position[0], current.Gradient[0]);
            Assert.Equal(-0.5 * current.Position[0] * current.Position[0], current.LogDensity);
        }

        Assert.Equal(0, first.Position[0]);
    }

    [Fact]
    public void LogitTransformedBetaRetainsItsFirstTwoMoments()
    {
        // The second order statistic of four uniforms is exactly Beta(2, 3).
        // The logit Jacobian contributes one extra power of each probability.
        var model = new Model();
        var x = model.FreeParameter("logit");
        model.AddLogDensity((2 * Functions.LogLogistic(x)) + (3 * Functions.Log1mLogistic(x)));
        var integrator = new LeapfrogIntegrator(model.Compile());
        var nuts = new NutsTrajectory(integrator, 0.75);
        var rng = new Philox(284);
        var initial = new Philox(122);
        const int Count = 16000;
        double sum = 0, squares = 0;
        var uniforms = new double[4];
        for (var i = 0; i < Count; i++)
        {
            for (var j = 0; j < uniforms.Length; j++)
            {
                uniforms[j] = initial.NextDouble();
            }

            Array.Sort(uniforms);
            var p = uniforms[1];
            var start = integrator.CreateState([Math.Log(p / (1 - p))], [0]);
            var draw = nuts.Transition(start, rng, TestContext.Current.CancellationToken);
            Assert.NotEqual(NutsTermination.Divergence, draw.Termination);
            var probability = 1 / (1 + Math.Exp(-draw.State.Position[0]));
            sum += probability;
            squares += probability * probability;
        }

        // E[p] = 2/5, E[p²] = 1/5, E[p⁴] = 1/14. Allow six standard errors.
        Assert.InRange(Math.Abs((sum / Count) - 0.4), 0, 6 * Math.Sqrt(0.04 / Count));
        Assert.InRange(Math.Abs((squares / Count) - 0.2), 0, 6 * Math.Sqrt(((1.0 / 14) - 0.04) / Count));
    }

    private static LeapfrogIntegrator Oscillator()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-0.5 * x * x);
        return new LeapfrogIntegrator(model.Compile());
    }

    private sealed class Sequence(params double[] values) : IRandomSource
    {
        private int _index;

        public ulong NextUInt64() => (ulong)(values[_index++] * (1UL << 53)) << 11;
        public uint NextUInt32() => throw new NotSupportedException();
    }

    private sealed class Flat(double boundary = double.PositiveInfinity, int dimensions = 1,
        Action<int>? onEvaluation = null) : ILogDensity
    {
        public int CoordinateCount => dimensions;
        internal int Calls { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Calls++;
            onEvaluation?.Invoke(Calls);
            if (position[0] >= boundary)
            {
                gradient[0] = double.NaN;
                return double.NegativeInfinity;
            }

            gradient.Clear();
            return 0;
        }
    }
}
