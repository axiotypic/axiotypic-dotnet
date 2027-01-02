// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Warnings;

internal sealed record ChainWork(double[] Start, long InitialCalls, long WarmCalls, long RetainedCalls,
    long Nonfinite, double InitialMs, double WarmMs, double RetainedMs, int WarmDivergences, int WarmDepth);

internal sealed record Trajectories(ChainWork[] Work, int Divergences, int Depth, double[] Energy,
    string[] Unavailable, double? BelowMinus3, double? BelowMinus6)
{
    public bool Problem => Divergences > 0 || Depth > 0 || Energy.Any(e => !(e >= 0.3));
    public bool LowerMiss => Math.Abs(BelowMinus3.GetValueOrDefault(0.158655253931457) - 0.158655253931457) > 0.04
        || Math.Abs(BelowMinus6.GetValueOrDefault(0.022750131948179) - 0.022750131948179) > 0.015;
}

internal static class NutsStudy
{
    internal static Fit Run(Trial t, BinaryWriter? export)
    {
        var target = t.Name switch
        {
            "independent" or "rotated" => Target.Gaussian(t.Name == "rotated"),
            "centered" or "noncentered" => Target.Funnel(t.Name == "centered"),
            _ => throw new InvalidDataException(t.Name)
        };
        var model = target.Model;
        var options = new NutsOptions((ulong)t.Seed)
        {
            Chains = t.Chains,
            Draws = t.Draws,
            Warmup = t.Warmup,
            TargetAcceptance = 0.9,
            MaxDepth = 10,
            MaxEnergyIncrease = 1000
        };
        var chains = new NutsChain[t.Chains];
        var work = new ChainWork[t.Chains];
        for (var i = 0; i < t.Chains; i++)
        {
            (chains[i], work[i]) = Sample(model, options, i);
        }

        var posterior = new NutsSample(options, model.CoordinateCount, chains, model).ToPosterior();
        var check = posterior.CheckSampling();
        var results = new List<Quantity>();
        double? below3 = null, below6 = null;
        foreach (var q in posterior.Quantities)
        {
            var values = q.Draws();
            var name = q.Name;
            var axis = target.Quantities.SingleOrDefault(item => item.Name == name);
            var truth = axis is not null ? Truth.Normal(Math.Sqrt(axis.MeanSquare))
                : t.Name == "centered" ? Truth.Funnel : Truth.Gaussian;
            if (name == "omega")
            {
                below3 = (double)values.Count(x => x < -3) / values.Length;
                below6 = (double)values.Count(x => x < -6) / values.Length;
            }

            results.Add(Quantity.Measure(name, values, t.Chains, truth, export));
        }

        var diagnostics = new Trajectories(work, posterior.Divergences, posterior.MaximumDepthHits,
            Enumerable.Range(0, t.Chains).Select(posterior.Ebfmi).ToArray(),
            check.Unavailable.Select(x => x.ToString()!).ToArray(), below3, below6);
        var fit = new Fit(t, results.ToArray(), diagnostics);
        // The check also warns if warm-up was too short to learn the scales. This study compares warnings about the draws, so it leaves that out.
        var clean = check.Unavailable.Count == 0 && check.Findings.All(finding => finding.Diagnostic == SamplingDiagnostic.WarmupSteps);
        if (clean == fit.Warning || !fit.Complete)
        {
            throw new InvalidDataException($"CheckSampling or quantity count disagrees for {t}.");
        }

        return fit;
    }

    // Follow NutsSampler.SampleChain so we can time and count each phase, including the no-adaptation case.
    private static (NutsChain, ChainWork) Sample(CompiledModel model, NutsOptions options, int chain)
    {
        var clock = Stopwatch.StartNew();
        var counter = new Counter(model);
        var integrator = new LeapfrogIntegrator(counter);
        var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, chain);
        var initial = NutsSampler.DrawStart(counter, integrator, rng, chain, null, CancellationToken.None);
        var start = initial.Position.ToArray();
        var initialCalls = counter.Calls;
        var initialMs = clock.Elapsed.TotalMilliseconds;

        clock.Restart();
        NutsWarmupResult warm;
        if (options.Warmup == 0)
        {
            var search = new NutsTrajectory(integrator, 1, options.MaxDepth, options.MaxEnergyIncrease);
            var step = NutsWarmup.FindStepSize(search.RefreshMomentum(initial, rng), CancellationToken.None);
            var trajectory = new NutsTrajectory(integrator, step, options.MaxDepth, options.MaxEnergyIncrease);
            warm = new(initial, trajectory, step, 0, 0, 0, 0, 0);
        }
        else
        {
            warm = NutsWarmup.RunAdaptive(initial, rng, options.Warmup, options.TargetAcceptance,
                maxDepth: options.MaxDepth, maxEnergyIncrease: options.MaxEnergyIncrease);
        }

        var warmCalls = counter.Calls - initialCalls;
        var warmMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var state = warm.State;
        var values = new double[model.CoordinateCount * options.Draws];
        var diagnostics = new NutsDrawDiagnostics[options.Draws];
        var workspace = new NutsWorkspace(warm.Trajectory.Integrator, options.MaxDepth);
        for (var draw = 0; draw < options.Draws; draw++)
        {
            var next = warm.Trajectory.Transition(state, rng, workspace, CancellationToken.None);
            state = next.State;
            state.Position.CopyTo(values.AsSpan(draw * model.CoordinateCount));
            diagnostics[draw] = new(state.LogDensity, state.Hamiltonian, next.Termination, next.Depth,
                next.LeapfrogSteps, next.MeanAcceptance, next.MaximumEnergyIncrease);
        }

        return (new NutsChain(chain, values, diagnostics, warm),
            new ChainWork(start, initialCalls, warmCalls, counter.Calls - initialCalls - warmCalls, counter.NonfiniteCalls,
                initialMs, warmMs, clock.Elapsed.TotalMilliseconds, warm.Divergences, warm.MaximumDepthHits));
    }
}
