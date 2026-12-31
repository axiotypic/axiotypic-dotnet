// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.TuningReuse;

/// <summary>What one fit passes to another: a step size and one inverse mass for each coordinate.</summary>
internal sealed record Tuning(double StepSize, double[] InverseMass)
{
    // Both are scales, so average their logarithms.
    internal static Tuning Average(IReadOnlyList<NutsChain> chains) => new(
        Math.Exp(chains.Average(chain => Math.Log(chain.StepSize))),
        [.. Enumerable.Range(0, chains[0].InverseMass.Length)
            .Select(j => Math.Exp(chains.Average(chain => Math.Log(chain.InverseMass[j]))))]);
}

/// <summary>A fit with its cost in gradients, counting starts and step searches, and the checks that a refit must pass.</summary>
internal sealed record Fit(long WarmupGradients, long DrawGradients, NutsSample Sample, Posterior Posterior, SamplingCheck Check)
{
    /// <summary>Samples as the library does with one worker, but can start from the tuning and the positions of another fit.</summary>
    internal static Fit Run(CompiledModel model, NutsOptions options, Tuning? tuning = null, double[][]? starts = null)
    {
        var counter = new Counter(model);
        var integrator = tuning is null ? new LeapfrogIntegrator(counter) : new LeapfrogIntegrator(counter, tuning.InverseMass);
        var size = model.CoordinateCount;
        var chains = new NutsChain[options.Chains];
        long warmup = 0;
        for (var c = 0; c < chains.Length; c++)
        {
            var before = counter.Calls;
            var random = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, c);
            var start = starts is null ? NutsSampler.DrawStart(counter, integrator, random, c, null, default)
                : integrator.CreateState(starts[c], new double[size]);
            var warm = NutsWarmup.RunChain(start, random, options, MassAdaptationMode.Position, out _, default);
            warmup += counter.Calls - before;

            var state = warm.State;
            var values = new double[options.Draws * size];
            var diagnostics = new NutsDrawDiagnostics[options.Draws];
            var workspace = new NutsWorkspace(warm.Trajectory.Integrator, options.MaxDepth);
            for (var draw = 0; draw < options.Draws; draw++)
            {
                var next = warm.Trajectory.Transition(state, random, workspace, default);
                state = next.State;
                state.Position.CopyTo(values.AsSpan(draw * size));
                diagnostics[draw] = new(state.LogDensity, state.Hamiltonian, next.Termination, next.Depth,
                    next.LeapfrogSteps, next.MeanAcceptance, next.MaximumEnergyIncrease);
            }

            chains[c] = new NutsChain(c, values, diagnostics, warm);
        }

        var sample = new NutsSample(options, size, chains, model);
        var posterior = sample.ToPosterior();
        return new(warmup, counter.Calls - warmup, sample, posterior, posterior.CheckSampling());
    }

    /// <summary>One letter for each kind of finding, or nothing if the fit passed.</summary>
    internal string Problems => string.Concat(Check.Findings.Select(finding => finding.Diagnostic).Distinct().Order()
        .Select(diagnostic => diagnostic switch
        {
            SamplingDiagnostic.Divergences => 'D',
            SamplingDiagnostic.MaximumDepthHits => 'M',
            SamplingDiagnostic.RankNormalizedRHat => 'R',
            SamplingDiagnostic.BulkEffectiveSampleSize => 'B',
            SamplingDiagnostic.TailEffectiveSampleSize => 'T',
            _ => 'E',
        })) + (Check.Unavailable.Count > 0 ? "U" : "");

    /// <summary>The smallest bulk effective sample size over the quantities that the check covers.</summary>
    internal double LowestBulk()
    {
        var workspace = new RankWorkspace(Posterior.Chains, Posterior.Draws);
        var values = new System.Numerics.Tensors.TensorSpan<double>(workspace.Values, [Posterior.Chains, Posterior.Draws]);
        var lowest = double.PositiveInfinity;
        foreach (var quantity in Posterior.Quantities)
        {
            quantity.Variable.CopyDrawsTo(quantity.Element, values);
            lowest = Math.Min(lowest, ChainDiagnostics.EvaluateRanks(values, workspace).BulkEffectiveSampleSize);
        }

        return lowest;
    }
}
