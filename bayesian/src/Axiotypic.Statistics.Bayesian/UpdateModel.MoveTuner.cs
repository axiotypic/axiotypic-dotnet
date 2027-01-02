// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class UpdateModel
{
    /// <summary>Tunes the step size and the scales for the recorded moves, on runs that are then discarded.</summary>
    /// <remarks>
    /// Several runs take their transitions in turn with one shared step size. Each run keeps its fitted row, as the
    /// NUTS part of a recorded move does. The step size follows the search and the dual averaging of
    /// <see cref="NutsWarmup"/>, with the mean acceptance of all runs for each update. As in its warm-up, the first
    /// rounds adapt the step size alone, then growing windows estimate a diagonal inverse mass, and the last rounds
    /// adapt the step size to the final mass.
    /// </remarks>
    private sealed class MoveTuner(ConditionalTarget target, ModelParameter[] parameters, int maxDepth, Philox rng,
        CancellationToken token)
    {
        private const int Rounds = 100;
        private const int FirstWindow = 15;
        private const double TargetAcceptance = 0.8;

        // The rounds after which the scales change. A window starts where the one before it ends.
        private static readonly int[] s_windowEnds = [35, 75];

        private int _transitions;
        private int _divergences;
        private double _acceptance;

        internal (NutsTrajectory Trajectory, MoveTuning Tuning) Tune((int Parent, double[] Position)[] starts,
            RunningVariance proposals, int distinctStarts)
        {
            // The new parameters of the proposals come from their priors, which already differ in scale.
            var initial = new double[target.CoordinateCount];
            for (var j = 0; j < initial.Length; j++)
            {
                var variance = proposals.SumSquares(j) / (proposals.Count - 1);
                initial[j] = IsUsable(variance) ? variance : 1;
            }

            var (tuned, moved) = Run(starts, new LeapfrogIntegrator(target, initial));

            // A run that never moves has an acceptance of zero. With too many of them the mean cannot reach the target, so
            // the step size only shrinks, until it moves no other run either. Settings for the others need runs of their own.
            var succeeded = tuned is not null && moved.Count(all => all) >= TargetAcceptance * moved.Length;
            if (!succeeded && moved.Contains(true) && moved.Contains(false))
            {
                (tuned, _) = Run(starts.Where((_, i) => moved[i]).ToArray(), new LeapfrogIntegrator(target, initial));
            }

            // After a failure the moves still have to be valid, and any fixed setting is.
            var trajectory = tuned ?? new NutsTrajectory(new LeapfrogIntegrator(target, initial), 1, maxDepth);
            var scales = new List<MoveScale>(initial.Length);
            foreach (var block in parameters)
            {
                for (var element = 0; element < block.Length; element++)
                {
                    scales.Add(new(block.Name, element, Math.Sqrt(trajectory.Integrator.InverseMass[scales.Count])));
                }
            }

            return (trajectory, new MoveTuning(succeeded, _transitions, _divergences,
                _transitions == 0 ? 0 : _acceptance / _transitions, distinctStarts, scales.AsReadOnly()));
        }

        // Also says which runs moved every element since the last search for a step size.
        private (NutsTrajectory? Trajectory, bool[] Moved) Run((int Parent, double[] Position)[] starts, LeapfrogIntegrator integrator)
        {
            // Each run borrows its state until its next transition, so no other run can use the same workspace.
            var states = new LeapfrogState[starts.Length];
            var workspaces = Array.ConvertAll(starts, _ => new NutsWorkspace(integrator, maxDepth));
            var moments = Array.ConvertAll(starts, _ => new RunningVariance(target.CoordinateCount));
            for (var i = 0; i < states.Length; i++)
            {
                target.SelectParent(starts[i].Parent);
                states[i] = integrator.CreateState(starts[i].Position, new double[integrator.CoordinateCount]);
            }

            var before = new double[target.CoordinateCount];
            var moved = Array.ConvertAll(starts, _ => new bool[target.CoordinateCount]);
            if (Search(starts, states) is not { } first)
            {
                return (null, Moved());
            }

            var step = first;
            var adaptation = new DualAveraging(step, TargetAcceptance);
            for (var round = 1; round <= Rounds; round++)
            {
                var trajectory = new NutsTrajectory(integrator, step, maxDepth);
                var acceptance = 0.0;
                for (var i = 0; i < states.Length; i++)
                {
                    target.SelectParent(starts[i].Parent);

                    // The transition can overwrite the state that it starts from.
                    states[i].Position.CopyTo(before);
                    var transition = trajectory.Transition(states[i], rng, workspaces[i], token);
                    MarkMoved(before, transition.State.Position, moved[i]);
                    states[i] = transition.State;
                    acceptance += transition.MeanAcceptance;
                    _divergences += transition.Termination == NutsTermination.Divergence ? 1 : 0;
                    _transitions++;
                    if (round > FirstWindow && round <= s_windowEnds[^1])
                    {
                        moments[i].Add(transition.State.Position);
                    }
                }

                _acceptance += acceptance;
                if (s_windowEnds.Contains(round))
                {
                    if (InverseMass(moments) is not { } mass)
                    {
                        return (null, Moved());
                    }

                    integrator = integrator.WithInverseMass(mass);
                    for (var i = 0; i < states.Length; i++)
                    {
                        target.SelectParent(starts[i].Parent);
                        states[i] = integrator.CreateState(states[i].Position, new double[integrator.CoordinateCount]);
                        workspaces[i] = new NutsWorkspace(integrator, maxDepth);
                        moments[i] = new RunningVariance(target.CoordinateCount);
                    }

                    if (Search(starts, states) is not { } next)
                    {
                        return (null, Moved());
                    }

                    Array.ForEach(moved, elements => elements.AsSpan().Clear());
                    step = next;
                    adaptation = new DualAveraging(step, TargetAcceptance);
                    continue;
                }

                adaptation.Update(acceptance / states.Length);
                step = round == Rounds ? adaptation.SmoothedStepSize : adaptation.StepSize;
                if (!double.IsFinite(step) || 0.5 * step == 0)
                {
                    return (null, Moved());
                }
            }

            return (new NutsTrajectory(integrator, step, maxDepth), Moved());

            bool[] Moved() => Array.ConvertAll(moved, elements => !elements.Contains(false));
        }

        private static void MarkMoved(ReadOnlySpan<double> before, ReadOnlySpan<double> after, bool[] moved)
        {
            for (var j = 0; j < moved.Length; j++)
            {
                moved[j] |= before[j] != after[j];
            }
        }

        // One run can sit where no step works. The others can still give a first step size. A step below the rounding of an
        // element keeps the energy, so the search accepts it, but it moves nothing.
        private double? Search((int Parent, double[] Position)[] starts, LeapfrogState[] states)
        {
            for (var i = 0; i < states.Length; i++)
            {
                target.SelectParent(starts[i].Parent);
                var trial = new NutsTrajectory(states[i].Integrator, 1, maxDepth).RefreshMomentum(states[i], rng);
                if (NutsWarmup.TryFindStepSize(trial, token) is not { } step)
                {
                    continue;
                }

                var end = trial.Copy();
                var moved = new bool[target.CoordinateCount];
                if (trial.Integrator.TryStep(end, step))
                {
                    MarkMoved(trial.Position, end.Position, moved);
                }

                if (!moved.Contains(false))
                {
                    return step;
                }
            }

            return null;
        }

        // Pool the variances inside the runs, because a recorded transition also keeps its fitted row. Differences between
        // the runs would add the spread between fitted rows and the distance to starts that have not settled.
        // The pool has enough values to need no shrinkage, and a variance of zero shows that nothing moved.
        private static double[]? InverseMass(RunningVariance[] runs)
        {
            var mass = new double[runs[0].Length];
            for (var j = 0; j < mass.Length; j++)
            {
                mass[j] = runs.Sum(run => run.SumSquares(j)) / runs.Sum(run => run.Count - 1);
                if (!IsUsable(mass[j]))
                {
                    return null;
                }
            }

            return mass;
        }

        private static bool IsUsable(double variance) => double.IsFinite(variance) && variance > 0;
    }

    // Welford (1962), https://doi.org/10.1080/00401706.1962.10490022.
    private sealed class RunningVariance(int length)
    {
        private readonly double[] _mean = new double[length];
        private readonly double[] _sumSquares = new double[length];

        internal int Length => length;
        internal int Count { get; private set; }

        internal double SumSquares(int coordinate) => _sumSquares[coordinate];

        internal void Add(ReadOnlySpan<double> values)
        {
            Count++;
            for (var j = 0; j < _mean.Length; j++)
            {
                var delta = values[j] - _mean[j];
                _mean[j] += delta / Count;
                _sumSquares[j] += delta * (values[j] - _mean[j]);
            }
        }
    }
}
