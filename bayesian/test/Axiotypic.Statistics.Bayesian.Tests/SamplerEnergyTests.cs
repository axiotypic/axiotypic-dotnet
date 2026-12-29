// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks the energy of each draw, and the fraction of missing information that comes from it.</summary>
public sealed class SamplerEnergyTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("energy/energy_fraction.json").GetProperty("cases");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Fact]
    public void EachEnergyBelongsToTheSelectedStateWithItsOwnMomentum()
    {
        var options = new NutsOptions(273) { Chains = 2, Warmup = 200, Draws = 100 };
        double[][] starts = [[0.5, -1], [-0.2, 2]];
        var run = NutsSampler.Sample(new Sheared(), options, starts, Token);
        var moved = 0;
        for (var i = 0; i < options.Chains; i++)
        {
            // Repeat the chain, because a sample does not keep the momentum.
            var chain = run.Chains[i];
            var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i);
            var start = new LeapfrogIntegrator(new Sheared()).CreateState(starts[i], [0, 0]);
            var warm = NutsWarmup.RunAdaptive(start, rng, options.Warmup, cancellationToken: Token);
            var state = warm.State;
            Assert.NotEqual([1, 1], chain.InverseMass.ToArray());
            for (var draw = 0; draw < options.Draws; draw++)
            {
                var pushed = warm.Trajectory.RefreshMomentum(state, rng);
                state = warm.Trajectory.Build(pushed, rng).State;
                var (x, y) = (chain.Positions[draw, 0], chain.Positions[draw, 1]);
                Assert.Equal([x, y], state.Position.ToArray());

                // Every term is below about 100 and has a few rounding errors, so 1e-12 is generous.
                var expected = Kinetic(chain, state) + ((100 * x * x) + ((y - (3 * x)) * (y - (3 * x)))) / 2;
                Assert.Equal(expected, chain.Diagnostics[draw].Energy, 1e-12);

                // The momentum at the start of the trajectory would give another energy.
                moved += Math.Abs(Kinetic(chain, pushed) - Kinetic(chain, state)) > 1e-3 ? 1 : 0;
            }
        }

        Assert.True(moved > 100, $"Only {moved} of 200 draws can tell the two momenta apart.");

        static double Kinetic(NutsChain chain, LeapfrogState state) =>
            ((chain.InverseMass[0] * state.Momentum[0] * state.Momentum[0]) +
            (chain.InverseMass[1] * state.Momentum[1] * state.Momentum[1])) / 2;
    }

    [Fact]
    public void AFixedSeedStillGivesTheRecordedDraws()
    {
        // These are draws of this library, so they do not show that the sampler is right. They show whether it still
        // takes the same random numbers. One number more or fewer changes the first digits. The sampler uses logarithms
        // and exponentials, which another platform can round differently, and the tolerance allows for that.
        double[][] expected =
        [
            [-0.0611623313969816, -0.0998963035299687, 0.2541592541909829, 0.9351593133877938],
            [-0.07095593966402014, -0.8057001594966214, -0.0803059963197262, -1.0344939346971094],
        ];
        // Keep the target used to record these draws, independent of the library default.
        var options = new NutsOptions(273) { Chains = 2, Warmup = 30, Draws = 10, TargetAcceptance = 0.8 };
        var run = NutsSampler.Sample(new Sheared(), options, cancellationToken: Token);
        for (var i = 0; i < options.Chains; i++)
        {
            var positions = run.Chains[i].Positions;
            double[] actual = [positions[0, 0], positions[0, 1], positions[9, 0], positions[9, 1]];
            Assert.All(expected[i].Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheFractionMatchesArviZ(string name)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var energies = ReferenceFile.Doubles(test.GetProperty("energies"));
        var expected = test.GetProperty("ebfmi").GetDouble();

        // Another chain must not affect the result. The README of the reference values explains the tolerance.
        var sampler = Diagnostics(new double[energies.Length], energies);
        Assert.Equal(expected, sampler.Ebfmi(1), 1e-12 * expected);

        // Squares of these would overflow or round to zero. A power of two changes no digit.
        foreach (var power in new[] { 950, -950 })
        {
            Assert.Equal(sampler.Ebfmi(1), Diagnostics(Array.ConvertAll(energies, x => Math.ScaleB(x, power))).Ebfmi(0));
        }
    }

    [Fact]
    public void TheFractionCoversEveryFiniteEnergy()
    {
        // The difference of these two is larger than a double can hold.
        Assert.Equal(2, Diagnostics([double.MaxValue, -double.MaxValue]).Ebfmi(0));
        Assert.Equal(2, Diagnostics([0, double.Epsilon]).Ebfmi(0));
    }

    [Fact]
    public void ComputingTheFractionAllocatesNothing()
    {
        var sampler = Diagnostics(Enumerable.Range(0, 4096).Select(i => (double)i).ToArray());
        var expected = sampler.Ebfmi(0);
        var before = AllocationCounter.Start();
        var actual = sampler.Ebfmi(0);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(expected, actual);
        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData(4.5)]
    [InlineData(0.0, 0.0, 0.0)]
    // The sum of these three rounds, so their mean is not 0.1.
    [InlineData(0.1, 0.1, 0.1)]
    public void AChainWithoutChangesHasNoFraction(params double[] energies)
    {
        Assert.Equal(double.NaN, Diagnostics(energies).Ebfmi(0));
    }

    private static SamplerDiagnostics Diagnostics(params double[][] chains) =>
        new(new NutsOptions(1) { Chains = chains.Length, Draws = chains[0].Length }, Array.ConvertAll(chains, energies =>
            new ReadOnlyMemory<NutsDrawDiagnostics>(Array.ConvertAll(energies, energy =>
                new NutsDrawDiagnostics(0, energy, NutsTermination.Turning, 1, 1, 1, 0)))));

    /// <summary>A normal density with two scales and a correlation. It uses only arithmetic.</summary>
    private sealed class Sheared : ILogDensity
    {
        public int CoordinateCount => 2;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            var (x, difference) = (position[0], position[1] - (3 * position[0]));
            gradient[0] = (3 * difference) - (100 * x);
            gradient[1] = -difference;
            return -((100 * x * x) + (difference * difference)) / 2;
        }
    }
}
