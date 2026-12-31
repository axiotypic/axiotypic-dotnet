// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// The gradients of one chain's warm-up. A stage ends where the sampler changes the mass.
internal sealed record WarmupRow(string Kind, string Model, string Form, int Coordinates, string FirstMass, ulong Seed, int Chain,
    int[] StageEnds, long[] Gradients, double Step);

// Repeats a fit with a counter around the target, so that each gradient belongs to a warm-up stage. The control starts from
// unit mass, as the library does, and must take the same steps as the recorded fit. The other arm changes the first mass alone.
internal static class WarmupTrial
{
    internal static void Run(string output, Problem problem, bool fromGradient, ulong seed, int warmup, int draws)
    {
        var options = new NutsOptions(seed)
        {
            Chains = Fits.Chains,
            Warmup = warmup,
            Draws = draws,
            TargetAcceptance = Fits.TargetAcceptance,
        };
        var name = fromGradient ? "gradient" : "unit";
        var coordinates = problem.Target.CoordinateCount;
        var rows = new WarmupRow[options.Chains];
        var values = new double[options.Chains][];
        var chains = new ChainRow[options.Chains];
        var warmupSteps = new long[options.Chains];
        var clock = Stopwatch.GetTimestamp();
        Parallel.For(0, options.Chains, i =>
        {
            var counter = new Counter(problem.Target);
            var integrator = new LeapfrogIntegrator(counter);
            var rng = InferenceStreams.Create(seed, InferenceOperation.Fit, 0, i);
            var start = NutsSampler.DrawStart(counter, integrator, rng, i, null, CancellationToken.None);
            if (fromGradient)
            {
                // A coordinate with a normal density of variance v has a gradient near 1/v at a distance of 1 from its center.
                var mass = new double[coordinates];
                for (var j = 0; j < mass.Length; j++)
                {
                    mass[j] = Math.Min(1, 1 / Math.Abs(start.Gradient[j]));
                }

                start = integrator.WithInverseMass(mass).CreateState(start.Position, new double[coordinates]);
            }

            var ends = new List<int>();
            var counts = new List<long>();
            var before = counter.Calls;
            var iteration = 0;
            var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.Position, out _, CancellationToken.None,
                observe: step =>
                {
                    iteration++;
                    // The library reports no smoothed step for a transition that ends a stage.
                    if (step.SmoothedStepSize is null || iteration == warmup)
                    {
                        ends.Add(iteration);
                        counts.Add(counter.Calls - before);
                        before = counter.Calls;
                    }
                });
            rows[i] = new("warmup", problem.Name, problem.Form, coordinates, name, seed, i, [.. ends], [.. counts], warm.Trajectory.StepSize);
            warmupSteps[i] = warm.LeapfrogSteps;
            var state = warm.State;
            var workspace = new NutsWorkspace(warm.Trajectory.Integrator, options.MaxDepth);
            var kept = new NutsDrawDiagnostics[draws];
            values[i] = new double[draws * coordinates];
            for (var draw = 0; draw < draws; draw++)
            {
                var next = warm.Trajectory.Transition(state, rng, workspace, CancellationToken.None);
                state = next.State;
                state.Position.CopyTo(values[i].AsSpan(draw * coordinates));
                kept[draw] = new(state.LogDensity, state.Hamiltonian, next.Termination, next.Depth, next.LeapfrogSteps,
                    next.MeanAcceptance, next.MaximumEnergyIncrease);
            }

            chains[i] = new(warm.Trajectory.StepSize, kept.Average(d => d.MeanAcceptance), kept.Average(d => d.LeapfrogSteps), null, null,
                kept.Count(d => d.Termination == NutsTermination.Divergence),
                kept.Count(d => d.Termination == NutsTermination.MaximumDepth), Fits.Bfmi([.. kept.Select(d => d.Energy)]));
        });
        var seconds = Stopwatch.GetElapsedTime(clock).TotalSeconds;
        foreach (var row in rows)
        {
            Fits.Append(output, row);
        }

        Fits.Append(output, Fits.Row("Axiotypic", problem, $"Position, first mass: {name}", seed, warmup, draws, seconds, warmupSteps.Sum(),
            chains, coordinates, j => Fits.Series(draws, (chain, draw) => values[chain][(draw * coordinates) + j])));
    }
}
