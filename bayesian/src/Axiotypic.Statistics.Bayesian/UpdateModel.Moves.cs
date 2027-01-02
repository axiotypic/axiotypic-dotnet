// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class UpdateModel
{
    /// <summary>Resamples a completed batch and moves its new parameters and fitted draw indices.</summary>
    /// <remarks>
    /// Use the same batch and retain every new parameter. Each sweep applies a NUTS transition with a
    /// fixed step size, then an independence Metropolis step for the parent.
    /// The fitted values remain restricted to the empirical support of the source draws.
    /// See Chopin (2002), https://doi.org/10.1093/biomet/89.3.539.
    /// Without <paramref name="stepSize"/>, the call first tunes one step size and a scale for each new
    /// parameter on separate runs, which it discards. Neither changes during the recorded moves.
    /// <see cref="MoveDiagnostics.Tuning"/> reports them, and <see cref="MoveTuning.Warning"/> says when tuning failed.
    /// Each chain selects from its own weighted draws and takes fitted rows only from its own source draws, so that
    /// R-hat can compare the chains. See <see cref="ResampledPosterior.HasSeparateChains"/>.
    /// The same seed gives the same draws. The call uses one thread.
    /// </remarks>
    /// <param name="updated">The weighted draws that this batch made.</param>
    /// <param name="moves">The number of recorded sweeps for each draw.</param>
    /// <param name="stepSize">A step size to use as given with the same scale for every parameter, or null to tune both.</param>
    /// <param name="maxDepth">The limit on doublings of a trajectory, from 1 to 30. It also applies during tuning.</param>
    /// <param name="seed">The seed for selection, tuning and moves, or null to use the seed of the update.</param>
    /// <param name="cancellationToken">Stops the call before its next leapfrog step.</param>
    /// <exception cref="InvalidOperationException">
    /// The batch has no new parameter, or a chain has no valid draw to start from. The message then names the chain.
    /// </exception>
    public ResampledPosterior ResampleAndMove(UpdatedPosterior updated, int moves, double? stepSize = null,
        int maxDepth = 8, ulong? seed = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(updated);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(moves);
        cancellationToken.ThrowIfCancellationRequested();
        var plan = Prepare();
        if (updated.UpdateId != plan.DensityId)
        {
            throw new ArgumentException("Use an update from this batch with unchanged evidence.", nameof(updated));
        }

        if (plan.Parameters.Length == 0)
        {
            throw new InvalidOperationException("Add a new parameter to move, or use Resample for selection alone.");
        }

        var draws = updated.UpdateDiagnostics.OriginalDraws;
        var destination = updated.Variables.ToDictionary(v => v.Name, v => v.EmptyCopy(draws), StringComparer.Ordinal);
        var retained = plan.Retained.Where(v => destination.ContainsKey(v.Name)).ToArray();
        var fresh = new VariableDraws[plan.Parameters.Length];
        for (var j = 0; j < fresh.Length; j++)
        {
            var name = plan.Parameters[j].Name;
            fresh[j] = updated.FindVariable(name)
                ?? throw new ArgumentException($"Keep '{name}' to initialize the moves.", nameof(updated));
        }

        var outputs = plan.Outputs.Where(o => destination.ContainsKey(o.Name)).ToArray();
        var derived = outputs.Select(o => destination[o.Name]).ToArray();
        var graph = new CompiledModel(plan with { Outputs = outputs });
        var target = new ConditionalTarget(graph, plan, _source.Draws);
        var integrator = new LeapfrogIntegrator(target);
        var trajectory = new NutsTrajectory(integrator, stepSize ?? 1, maxDepth);
        var key = seed ?? updated.UpdateDiagnostics.Seed;
        var copies = updated.Draws / _source.Draws;
        var position = new double[target.CoordinateCount];
        var gradient = new double[target.CoordinateCount];

        int Restore(int index)
        {
            var (chain, row) = Math.DivRem(index, updated.Draws);
            var offset = 0;
            foreach (var variable in fresh)
            {
                variable.RestorePosition(chain, row, position.AsSpan(offset, variable.CoordinateCount));
                offset += variable.CoordinateCount;
            }

            var parent = index / copies;
            target.SelectParent(parent);
            return parent;
        }

        // Importance sampling needs only the final increment. A finite increment can
        // hide a non-finite intermediate or gradient in the continuous target.
        var raw = updated.Importance!.Raw;
        double[]? eligible = null;
        var rejected = 0;

        // Each chain selects on its own scale, so mass that a light chain loses counts as much as in a heavy one.
        var maxima = Enumerable.Range(0, updated.Chains).Select(c => raw.Skip(c * updated.Draws).Take(updated.Draws).Max()).ToArray();
        var removed = new double[updated.Chains];
        var total = new double[updated.Chains];
        var proposals = stepSize is null ? new RunningVariance(target.CoordinateCount) : null;
        for (var i = 0; i < raw.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (double.IsNegativeInfinity(raw[i]))
            {
                continue;
            }

            var owner = i / updated.Draws;
            var mass = Math.Exp(raw[i] - maxima[owner]);
            total[owner] += mass;
            Restore(i);
            if (!double.IsFinite(target.Evaluate(position, gradient)))
            {
                eligible ??= raw.ToArray();
                eligible[i] = double.NegativeInfinity;
                removed[owner] += mass;
                rejected++;
                continue;
            }

            proposals?.Add(position);
        }

        // One pool would let a heavy draw fill several chains, and a swap of the fitted row would mix the chains.
        // They could then agree on a wrong result.
        var ancestors = updated.SelectAncestorsByChain(key, eligible, cancellationToken);
        MoveTuning? tuning = null;
        if (proposals is not null)
        {
            // Recorded moves use one stream per chain. The next child index is free, so tuning takes nothing from them.
            var stream = InferenceStreams.Create(key, InferenceOperation.Move, updated.UpdateCount, updated.Chains);
            var offset = stream.NextDouble();

            // Even spacing gives every chain its share of the runs, whatever its weight.
            var rows = Enumerable.Range(0, MoveTuning.Runs)
                .Select(i => ancestors[MoveTuning.StartIndex(i, offset, ancestors.Length)]).ToArray();
            var starts = Array.ConvertAll(rows, row => (Restore(row), position.ToArray()));
            (trajectory, tuning) = new MoveTuner(target, plan.Parameters, maxDepth, stream, cancellationToken)
                .Tune(starts, proposals, rows.Select(updated.RowId).Distinct().Count());
            integrator = trajectory.Integrator;
        }

        // The sweeps share these buffers, so copy what must outlast a transition before the next one.
        var start = new LeapfrogState(integrator);
        var workspace = new NutsWorkspace(integrator, maxDepth);
        var selected = new HashSet<int>(SeededEqualityComparer<int>.Instance);
        var finalSources = new int[ancestors.Length];
        var zero = new double[target.CoordinateCount];
        var scratch = new double[graph.OutputWorkspaceLength];
        var acceptance = 0.0;
        long accepted = 0, divergences = 0, depthHits = 0;
        var origin = new double[target.CoordinateCount];
        var unmoved = new int[updated.Chains];

        for (var c = 0; c < updated.Chains; c++)
        {
            var rng = InferenceStreams.Create(key, InferenceOperation.Move, updated.UpdateCount, c);
            var proposal = new ParticleDistribution(_source, chain: c);
            for (var d = 0; d < draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ancestor = ancestors[c * draws + d];
                var parent = Restore(ancestor);
                position.CopyTo(origin, 0);
                for (var sweep = 0; sweep < moves; sweep++)
                {
                    // A changed parent changes the gradient even at the same continuous position.
                    var state = integrator.CreateState(position, zero, start);
                    var transition = trajectory.Transition(state, rng, workspace, cancellationToken);
                    transition.State.Position.CopyTo(position);
                    acceptance += transition.MeanAcceptance;
                    divergences += transition.Termination == NutsTermination.Divergence ? 1 : 0;
                    depthHits += transition.Termination == NutsTermination.MaximumDepth ? 1 : 0;

                    // The source weights cancel against the independence proposal. The new
                    // conditional priors do not cancel here: their parameters can depend on i.
                    var candidate = proposal.Sample(rng);
                    target.SelectParent(candidate);
                    var logDensity = target.Evaluate(position, gradient);
                    if (double.IsFinite(logDensity) && Math.Log(rng.NextDouble()) < logDensity - transition.State.LogDensity)
                    {
                        parent = candidate;
                        accepted++;
                    }
                    else
                    {
                        target.SelectParent(parent);
                    }
                }

                for (var j = 0; j < origin.Length; j++)
                {
                    if (position[j] == origin[j])
                    {
                        unmoved[c]++;
                        break;
                    }
                }

                selected.Add(_source.RowId(parent));
                finalSources[c * draws + d] = _source.SourceId(parent);
                foreach (var variable in retained)
                {
                    destination[variable.Name].CopyRowFrom(variable, parent, c, d);
                }

                foreach (var block in plan.Parameters)
                {
                    var values = target.Position.Slice(block.Offset, block.Length);
                    destination[block.Name].Store(c, d, values, block.Transform, block.Bounds);
                }

                graph.EvaluateOutputs(target.Position, scratch, derived, c, d, 0);
            }
        }

        // The tuning runs can settle where the density is much flatter than at the starts. A step size that suits them can
        // then reject every recorded transition. One such chain is enough to make the summaries wrong.
        if (tuning is not null && unmoved.Max() > MoveTuning.UnmovedLimit * draws)
        {
            tuning = tuning with { Succeeded = false };
        }

        var transitions = (long)moves * ancestors.Length;
        var diagnostics = new MoveDiagnostics(moves, trajectory.StepSize, maxDepth, transitions, divergences, depthHits,
            acceptance / transitions, (double)accepted / transitions, selected.Count)
        {
            RejectedStarts = rejected,
            RejectedMass = removed.Zip(total, (lost, all) => lost / all).Average(),
            Tuning = tuning,
        };
        return new ResampledPosterior(updated, updated.Variables.Select(v => destination[v.Name]).ToArray(),
            key, ancestors, diagnostics, finalSources, separateChains: updated.Chains > 1 && _source.Order != RowOrder.SelectedAcrossChains);
    }

    // The update graph interleaves fitted inputs and new parameters on unconstrained scales.
    // Only the latter belong in the continuous Hamiltonian state.
    private sealed class ConditionalTarget(CompiledModel graph, UpdatePlan plan, int draws) : ILogDensity
    {
        private readonly double[] _position = new double[graph.CoordinateCount];
        private readonly double[] _gradient = new double[graph.CoordinateCount];
        private readonly double[] _workspace = new double[graph.WorkspaceLength];

        internal ReadOnlySpan<double> Position => _position;
        public int CoordinateCount { get; } = plan.Parameters.Sum(p => p.Length);

        internal void SelectParent(int index)
        {
            var (chain, row) = Math.DivRem(index, draws);
            foreach (var (variable, offset) in plan.Inputs)
            {
                variable.CopyFittedInput(chain, row, _position.AsSpan(offset, variable.CoordinateCount));
            }
        }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            var offset = 0;
            foreach (var block in plan.Parameters)
            {
                position.Slice(offset, block.Length).CopyTo(_position.AsSpan(block.Offset));
                offset += block.Length;
            }

            // Fitted slots have no adjoint. Clear any rejection markers from the previous evaluation.
            _gradient.AsSpan().Clear();
            var density = graph.Evaluate(_position, _gradient, _workspace);
            offset = 0;
            foreach (var block in plan.Parameters)
            {
                _gradient.AsSpan(block.Offset, block.Length).CopyTo(gradient[offset..]);
                offset += block.Length;
            }

            return density;
        }
    }
}
