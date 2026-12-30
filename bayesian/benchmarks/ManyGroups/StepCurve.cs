// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record CurvePoint(double Step, double Acceptance, double Error, double StepsPerDraw, int Divergences);

// The step that would meet the target, for one chain with its final mass. The longer windows run the library's own rule from
// a fresh search and give its smoothed step after more updates than the 50 of a warm-up.
internal sealed record CurveRow(string Kind, string Model, string Form, int Coordinates, string Mode, ulong Seed, int Chain,
    double Step, double TargetStep, CurvePoint[] Points, CurvePoint AtTarget, Dictionary<int, double> LongerWindows);

internal static class StepCurve
{
    internal const int Transitions = 100;
    private const double Ratio = 1.2;
    private static readonly int[] s_windows = [50, 100, 200, 400];

    internal static CurveRow[] Measure(Problem problem, NutsSample sample, ulong seed)
    {
        var rows = new CurveRow[sample.Chains.Count];
        Parallel.For(0, rows.Length, i =>
        {
            var chain = sample.Chains[i];
            var integrator = new LeapfrogIntegrator(problem.Target).WithInverseMass(chain.InverseMass, chain.Correction);
            // Draws spread over every chain stand for the posterior. Each step size gets the same starts and random numbers.
            var draws = chain.Diagnostics.Length;
            var starts = Enumerable.Range(0, Transitions).Select(t => integrator.CreateState(
                sample.Chains[t % rows.Length].Position((int)((long)(t + 1) * draws / Transitions) - 1),
                new double[integrator.CoordinateCount])).ToArray();
            var points = new SortedDictionary<double, CurvePoint>();
            // Move away from the frozen step until two neighbors lie on both sides of the target.
            var step = chain.StepSize;
            var direction = Add(step).Acceptance >= Fits.TargetAcceptance ? Ratio : 1 / Ratio;
            CurvePoint inside, outside;
            do
            {
                inside = points[step];
                step *= direction;
                outside = Add(step);
            }
            while (points.Count < 12 && outside.Acceptance >= Fits.TargetAcceptance == direction > 1);

            var weight = (inside.Acceptance - Fits.TargetAcceptance) / (inside.Acceptance - outside.Acceptance);
            var target = inside.Step * Math.Exp(Math.Clamp(weight, 0, 1) * Math.Log(outside.Step / inside.Step));
            rows[i] = new("curve", problem.Name, problem.Form, integrator.CoordinateCount, "", seed, i, chain.StepSize, target,
                [.. points.Values], Run(target), Longer());

            CurvePoint Add(double size) => points[size] = Run(size);

            CurvePoint Run(double size)
            {
                var trajectory = new NutsTrajectory(integrator, size);
                var workspace = new NutsWorkspace(integrator, trajectory.MaxDepth);
                var acceptance = new double[Transitions];
                long steps = 0;
                var divergences = 0;
                for (var t = 0; t < Transitions; t++)
                {
                    var next = trajectory.Transition(starts[t], Stream(t), workspace, CancellationToken.None);
                    acceptance[t] = next.MeanAcceptance;
                    steps += next.LeapfrogSteps;
                    divergences += next.Termination == NutsTermination.Divergence ? 1 : 0;
                }

                return new(size, acceptance.Average(), Fits.Deviation(acceptance) / Math.Sqrt(Transitions),
                    (double)steps / Transitions, divergences);
            }

            // The library searches for a first step and then updates it. Its window has 50 updates.
            Dictionary<int, double> Longer()
            {
                var result = new Dictionary<int, double>();
                if (integrator.CoordinateCount > 2_000)
                {
                    return result;
                }

                var rng = Stream(1_000);
                var search = new NutsTrajectory(integrator, 1);
                var rule = new DualAveraging(NutsWarmup.FindStepSize(search.RefreshMomentum(starts[^1], rng), CancellationToken.None),
                    Fits.TargetAcceptance);
                var workspace = new NutsWorkspace(integrator, search.MaxDepth);
                var state = starts[^1];
                for (var t = 1; t <= s_windows[^1]; t++)
                {
                    var next = new NutsTrajectory(integrator, rule.StepSize).Transition(state, rng, workspace, CancellationToken.None);
                    state = next.State;
                    rule.Update(next.MeanAcceptance);
                    if (s_windows.Contains(t))
                    {
                        result[t] = rule.SmoothedStepSize;
                    }
                }

                return result;
            }

            Philox Stream(int number) => new((int)seed, (uint)((i * 10_000) + number));
        });
        return rows;
    }

    // Samples again from the last draw of each chain, with its mass and the step that meets the target.
    internal static (double[][] Values, ChainRow[] Chains) SampleAtTarget(Problem problem, NutsSample sample, CurveRow[] curves,
        ulong seed)
    {
        var values = new double[sample.Chains.Count][];
        var chains = new ChainRow[values.Length];
        Parallel.For(0, values.Length, i =>
        {
            var chain = sample.Chains[i];
            var draws = chain.Diagnostics.Length;
            var integrator = new LeapfrogIntegrator(problem.Target).WithInverseMass(chain.InverseMass, chain.Correction);
            var trajectory = new NutsTrajectory(integrator, curves[i].TargetStep);
            var workspace = new NutsWorkspace(integrator, trajectory.MaxDepth);
            var rng = new Philox((int)seed, (uint)((i * 10_000) + 2_000));
            var state = integrator.CreateState(chain.Position(draws - 1), new double[integrator.CoordinateCount]);
            var starting = state;
            var transitions = new NutsTransition[draws];
            var energy = new double[draws];
            values[i] = new double[draws * integrator.CoordinateCount];
            for (var draw = 0; draw < draws; draw++)
            {
                // Keep the numbers only. The state belongs to the workspace.
                var next = trajectory.Transition(state, rng, workspace, CancellationToken.None);
                state = next.State;
                energy[draw] = state.Hamiltonian;
                state.Position.CopyTo(values[i].AsSpan(draw * integrator.CoordinateCount));
                transitions[draw] = next with { State = starting };
            }

            chains[i] = new(trajectory.StepSize, transitions.Average(t => t.MeanAcceptance),
                transitions.Average(t => t.LeapfrogSteps), null, null,
                transitions.Count(t => t.Termination == NutsTermination.Divergence),
                transitions.Count(t => t.Termination == NutsTermination.MaximumDepth), Fits.Bfmi(energy));
        });
        return (values, chains);
    }
}
