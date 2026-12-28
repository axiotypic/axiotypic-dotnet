// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using Axiotypic.Bayesian.Comparison;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian.Sampling;

public sealed class WalnutsTrajectoryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void EnumeratedSubdivisionChoicesBalanceOnlyWithTheReverseProbability(int sign)
    {
        // Direct scalar leapfrog from (-1/2, 1) over h=1.5 gives energy ranges 0.61633, 0.06850
        // and 0.01692 for 1, 2 and 4 steps. Both refined endpoints need just one step in reverse
        // (ranges 0.10042 and 0.01853). Reverse support is therefore {1, 2}, forward is {2, 4}.
        var target = new Oscillator();
        var integrator = new LeapfrogIntegrator(target);
        var start = integrator.CreateState([-0.5], [sign]);
        var kernel = new WalnutsTrajectory(new(integrator, 1.5, maxDepth: 1), 0.2, 2);
        var direction = sign > 0 ? 0.25 : 0.75;
        var work = new OrbitWork();
        var two = kernel.Advance(new(start, 0), sign > 0, new Sequence(0.25), work, Token)!.Value;
        Assert.Equal(1.0615234375, two.State.Position[0]);
        Assert.Equal(sign * 0.4964599609375, two.State.Momentum[0]);
        Assert.Equal(1, work.UnequalProbabilities);
        Assert.Equal(1, work.RejectedTrials);
        Assert.Equal(1, work.ReverseChecks);
        Assert.Equal(1, work.ReverseSteps);
        Assert.Equal(4, work.Microsteps);
        Assert.Equal(work.Microsteps + 1, target.Calls);

        var back = kernel.Advance(new(two.State, 0), sign < 0, new Sequence(0.9), work, Token)!.Value;
        Assert.Equal(start.Position[0], back.State.Position[0], 12);
        Assert.Equal(start.Momentum[0], back.State.Momentum[0], 12);
        Assert.Equal(-two.LogWeight, back.LogWeight, 12);
        var four = kernel.Advance(new(start, 0), sign > 0, new Sequence(0.9), work, Token)!.Value;
        Assert.Equal(0.9851951450109482, four.State.Position[0], 12);
        Assert.Equal(double.NegativeInfinity, four.LogWeight);
        Assert.Equal(1, work.ZeroWeights);

        // Enumerate three equally likely subdivision choices, then integrate the two possible
        // selections exactly. The four-step proposal cannot return, so all its weight stays put.
        var ratio = Math.Exp(start.Hamiltonian - two.State.Hamiltonian);
        var forwardFlow = 2.0 / 3 * Math.Min(1, Math.Exp(two.LogWeight));
        var reverseFlow = ratio / 3 * Math.Min(1, Math.Exp(back.LogWeight));
        Assert.Equal(reverseFlow, forwardFlow, 12);
        Assert.True(Math.Abs(2.0 / 3 * Math.Min(1, ratio) - reverseFlow) > 0.25);

        var accepted = 0;
        foreach (var choice in new[] { 1.0 / 6, 0.5, 5.0 / 6 })
        {
            foreach (var u in new[] { ratio * 0.5 - 1e-6, ratio * 0.5 + 1e-6 })
            {
                var draw = kernel.Build(start, new Sequence(direction, choice, u), new OrbitWork(), Token);
                if (draw.State.Position[0] != start.Position[0])
                {
                    Assert.Equal(two.State.Position[0], draw.State.Position[0]);
                    accepted++;
                }
            }
        }

        Assert.Equal(2, accepted);
    }

    [Fact]
    public void ThreeEdgesAccumulateTheRatiosBeforeCategoricalAndProgressiveSelection()
    {
        // The same initial state as above. Enumerating the critical counts for the three
        // intervals gives (2, 2, 2) outward and (1, 2, 1) inward. The new half does not turn.
        var integrator = new LeapfrogIntegrator(new Oscillator());
        var start = integrator.CreateState([-0.5], [1]);
        var kernel = new WalnutsTrajectory(new(integrator, 1.5, 2), 0.2, 2);
        double[] q = [1.0615234375, 0.5704917907714844, -1.0236392170190811];
        double[] p = [0.4964599609375, -0.9670319557189941, -0.5606769267469645];
        double Weight(int i, double ratio) =>
            ratio * Math.Exp(start.Hamiltonian - (q[i] * q[i] + p[i] * p[i]) / 2);

        var first = Weight(0, 0.5);
        var near = Weight(1, 0.5);
        var far = Weight(2, 0.25);
        var categorical = far / (near + far);
        var progressive = (near + far) / (1 + first);
        Assert.InRange(progressive, 0.49, 0.51);
        foreach (var pickFar in new[] { true, false })
        {
            foreach (var adopt in new[] { true, false })
            {
                var pick = categorical + (pickFar ? -1e-6 : 1e-6);
                var accept = progressive + (adopt ? -1e-6 : 1e-6);
                var rng = new Sequence(0, 0, 0.99, 0, 0, 0, pick, accept);
                var draw = kernel.Build(start, rng, new OrbitWork(), Token);
                Assert.Equal(2, draw.Depth);
                Assert.Equal(adopt ? q[pickFar ? 2 : 1] : -0.5, draw.State.Position[0], 12);
            }
        }
    }

    [Fact]
    public void CriticalCountAtTheCapHasUnitForwardProbability()
    {
        var integrator = new LeapfrogIntegrator(new Oscillator());
        var start = integrator.CreateState([-0.5], [1]);
        var kernel = new WalnutsTrajectory(new(integrator, 1.5), 0.2, 1);
        var work = new OrbitWork();
        var step = kernel.Advance(new(start, 0), true, new Sequence(), work, Token)!.Value;
        Assert.Equal(start.Hamiltonian - step.State.Hamiltonian - Math.Log(3), step.LogWeight, 12);
        Assert.Equal(1, work.UnequalProbabilities);
    }

    [Theory]
    [InlineData(0.25, 0.49, 3)]
    [InlineData(0.25, 0.51, 2)]
    [InlineData(0.75, 0.49, -3)]
    [InlineData(0.75, 0.51, -2)]
    public void EqualStepsSelectBothLeavesOfEitherExtension(double direction, double pick, int expected)
    {
        var integrator = new LeapfrogIntegrator(new Flat());
        var start = integrator.CreateState([0], [1]);
        var fixedStep = new NutsTrajectory(integrator, 1, maxDepth: 2);
        var kernel = new WalnutsTrajectory(fixedStep, 0.25, 0);
        Sequence Stream() => new(direction, 0.9, direction, pick, 0.9);
        var work = new OrbitWork();
        var draw = kernel.Build(start, Stream(), work, Token);
        Assert.Equal(OrbitStop.MaximumDepth, draw.Stop);
        Assert.Equal(expected, draw.State.Position[0]);
        Assert.Equal(fixedStep.Build(start, Stream()).State.Position[0], draw.State.Position[0]);
        Assert.Equal(3, work.ReverseChecks);
        Assert.Equal(6, work.Microsteps);
        Assert.Equal(0, start.Position[0]);
    }

    [Fact]
    public void TurningInsideTheExtensionDiscardsItsEligibleFirstLeaf()
    {
        var integrator = new LeapfrogIntegrator(new Oscillator());
        var kernel = new WalnutsTrajectory(new(integrator, 0.6, 3), 1, 0);
        var start = integrator.CreateState([0], [1]);
        var draw = kernel.Build(start, new Sequence(0, 0, 0), new OrbitWork(), Token);
        Assert.Equal(OrbitStop.Subtree, draw.Stop);
        Assert.Equal(1, draw.Depth);
        Assert.Equal(0.6, draw.State.Position[0]);
    }

    [Fact]
    public void NonfiniteTrialsAtEveryLevelPreserveThePreviousSelection()
    {
        var integrator = new LeapfrogIntegrator(new Flat(boundary: 2));
        var start = integrator.CreateState([0], [1]);
        var kernel = new WalnutsTrajectory(new(integrator, 1, 3), 0.1, 2);
        var work = new OrbitWork();
        var draw = kernel.Build(start, new Sequence(0, 0, 0, 0), work, Token);
        Assert.Equal(OrbitStop.InvalidInterval, draw.Stop);
        Assert.Equal(1, draw.Depth);
        Assert.Equal(1, draw.State.Position[0]);
        Assert.Equal(1, draw.State.Momentum[0]);
        Assert.Equal(0, draw.State.Gradient[0]);
        Assert.Equal(1, work.LimitFailures);
        Assert.Equal(3, work.NonfiniteTrials);
        Assert.Equal(3, work.RejectedTrials);
        Assert.Equal(9, work.Microsteps);
        Assert.Equal(0, start.Position[0]);
    }

    [Fact]
    public void FailedFinerChoiceCannotSilentlySubstituteTheCoarserEndpoint()
    {
        var integrator = new LeapfrogIntegrator(new Flat(forbidHalf: true));
        var kernel = new WalnutsTrajectory(new(integrator, 1), 0.1, 2);
        var start = integrator.CreateState([0], [1]);
        var work = new OrbitWork();
        var draw = kernel.Build(start, new Sequence(0, 0.9), work, Token);
        Assert.Same(start, draw.State);
        Assert.Equal(OrbitStop.InvalidInterval, draw.Stop);
        Assert.Equal(1, work.FinerFailures);
        Assert.Equal(0, work.LimitFailures);
        Assert.Equal(0, work.ReverseChecks);
        Assert.Equal(2, work.Microsteps);
    }

    [Fact]
    public void ExhaustionAndCancellationStopBetweenAttempts()
    {
        var integrator = new LeapfrogIntegrator(new Oscillator());
        var start = integrator.CreateState([-0.5], [1]);
        var kernel = new WalnutsTrajectory(new(integrator, 1.5), 0.001, 2);
        var work = new OrbitWork();
        var draw = kernel.Build(start, new Sequence(0), work, Token);
        Assert.Equal(OrbitStop.InvalidInterval, draw.Stop);
        Assert.Equal(0, draw.Depth);
        Assert.Equal(3, work.RejectedTrials);
        Assert.Equal(0, work.ReverseChecks);
        Assert.Same(start, draw.State);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var flat = new LeapfrogIntegrator(new Flat(cancel: stop));
        var canceling = new WalnutsTrajectory(new(flat, 1), 0.2, 2);
        var initial = flat.CreateState([0], [1]);
        var counts = new OrbitWork();
        Assert.Throws<OperationCanceledException>(() =>
            canceling.Build(initial, new Sequence(0, 0.99), counts, stop.Token));
        Assert.Equal(2, counts.Microsteps);
        Assert.Equal(0, initial.Position[0]);
    }

    [Fact]
    public void TransitionRejectsAnotherIntegratorsStateBeforeDrawingMomentum()
    {
        var previous = new LeapfrogIntegrator(new Oscillator()).CreateState([1], [0]);
        var integrator = new LeapfrogIntegrator(new Flat());
        var kernel = new WalnutsTrajectory(new(integrator, 1, maxDepth: 1), 0.2, 0);
        var rng = new Philox(303);
        var work = new OrbitWork();

        Assert.Throws<ArgumentException>(() => kernel.Transition(previous, rng, work, Token));
        Assert.Equal(new Philox(303).NextUInt64(), rng.NextUInt64());
        Assert.Equal(0, work.Microsteps);
    }

    [Fact]
    public void ATransitionPreservesIndependentStandardNormalInputs()
    {
        const int Count = 12000;
        var integrator = new LeapfrogIntegrator(new Oscillator());
        var kernel = new WalnutsTrajectory(new(integrator, 1.5, 5), 0.2, 5);
        var inputs = NormalDistribution.Standard.Sample(Count, new Philox(301));
        var rng = new Philox(302);
        var work = new OrbitWork();
        var sum = 0.0;
        var squares = 0.0;
        foreach (var q in inputs)
        {
            var start = integrator.CreateState([q], [0]);
            var next = kernel.Transition(start, rng, work, Token);
            var value = next.State.Position[0];
            sum += value;
            squares += value * value;
        }

        Assert.True(work.UnequalProbabilities > 0 && work.ZeroWeights > 0);
        Assert.InRange(Math.Abs(sum / Count), 0, 5 / Math.Sqrt(Count));
        Assert.InRange(Math.Abs(squares / Count - 1), 0, 5 * Math.Sqrt(2.0 / Count));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BudgetedChainsReplayWithOneAndFourWorkers(bool adaptive)
    {
        var target = Target.Gaussian(true);
        var options = Fit.Options(84) with { Warmup = 125 };
        var counted = OrbitTrial.Run(target, options, adaptive, 18000, Token);
        var draws = counted[0].Positions.Count;
        Assert.True(draws > 0);
        Assert.True(counted.Sum(c => c.Calls) >= 18000);
        var parallel = options with { MaxDegreeOfParallelism = 4, Draws = draws };
        var replay = OrbitTrial.Run(target, parallel, adaptive, null, Token);
        for (var i = 0; i < counted.Length; i++)
        {
            Assert.True(counted[i].SamePath(replay[i]));
            var chain = counted[i];
            var steps = adaptive ? chain.Work.Microsteps : chain.FixedSteps;
            Assert.Equal(chain.Calls, chain.Starts + chain.WarmupCalls + steps);
        }

        if (!adaptive)
        {
            var sample = NutsSampler.Sample(target.Model, parallel, cancellationToken: Token);
            var posterior = sample.ToPosterior(Token);
            foreach (var chain in sample.Chains)
            {
                var measured = counted[chain.Index];
                Assert.Equal(posterior.Ebfmi(chain.Index), measured.EnergyDiagnostic(), 10);
                for (var j = 0; j < draws; j++)
                {
                    Assert.True(chain.Position(j).SequenceEqual(measured.Positions[j]));
                    Assert.Equal(chain.Diagnostics[j].Energy, measured.Energies[j]);
                }
            }
        }
    }

    private sealed class Sequence(params double[] values) : IRandomSource
    {
        private int _index;
        public ulong NextUInt64() => (ulong)(values[_index++] * (1UL << 53)) << 11;
        public uint NextUInt32() => throw new NotSupportedException();
    }

    private sealed class Oscillator : ILogDensity
    {
        public int CoordinateCount => 1;
        internal long Calls { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Calls++;
            gradient[0] = -position[0];
            return -0.5 * position[0] * position[0];
        }
    }

    private sealed class Flat(double boundary = double.PositiveInfinity, CancellationTokenSource? cancel = null,
        bool forbidHalf = false)
        : ILogDensity
    {
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (position[0] == 0.5)
            {
                cancel?.Cancel();
            }

            gradient[0] = 0;
            return position[0] >= boundary || (forbidHalf && position[0] == 0.5) ? double.NegativeInfinity : 0;
        }
    }
}
