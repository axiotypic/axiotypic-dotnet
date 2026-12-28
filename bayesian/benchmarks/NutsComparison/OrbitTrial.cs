// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record OrbitReport(double Step, double[] InverseMass, long Starts, long WarmupCalls,
    int WarmupDivergences, int WarmupDepthHits, long SamplingCalls, long NonfiniteCalls, long FixedSteps,
    int Divergences, int FailedIntervals, int RejectedSubtrees, int DepthHits, double Ebfmi, OrbitWork? Refinement);

internal sealed record OrbitTrial(string Model, string Method, ulong Seed, int Budget, int DrawsPerChain,
    long Calls, OrbitReport[] Chains, double[] Milliseconds, Score[] Scores, Efficiency? Rates, string[] Failures)
{
    public bool Passed => Failures.Length == 0;
    internal const double Range = 0.5;
    internal const int Refinements = 6;

    internal static Target StandardNormal()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Parameter("y", new Normal(0, 1));
        return new("standard", model.Compile(), [new("x", 0, 1), new("y", 0, 1)]);
    }

    internal static Target Regression()
    {
        // Unit residual scale, unit normal priors, x = (-1, 0, 1), y = (0, 1, 2).
        // Posterior precision is diag(4, 3), with precision times mean equal to (3, 2).
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 1));
        var slope = model.Parameter("slope", new Normal(0, 1));
        for (var x = -1; x <= 1; x++)
        {
            var residual = intercept + slope * x - (x + 1);
            model.AddLogDensity(-0.5 * residual * residual);
        }

        return new("regression", model.Compile(), [new("intercept", 0.75, 0.8125), new("slope", 2.0 / 3, 7.0 / 9)]);
    }

    // Count complete rounds through all chains. For timing replay that draw count on the unwrapped model.
    internal static OrbitChain[] Run(Target target, NutsOptions options, bool adaptive, int? budget,
        CancellationToken token)
    {
        var chains = new OrbitChain[options.Chains];
        var workers = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
            CancellationToken = token,
        };
        void Each(Action<int> action)
        {
            if (workers.MaxDegreeOfParallelism == 1)
            {
                for (var i = 0; i < chains.Length; i++)
                {
                    action(i);
                }
            }
            else
            {
                Parallel.For(0, chains.Length, workers, action);
            }
        }

        Each(i => chains[i] = new(target, options, i, adaptive, budget.HasValue, token));
        var draws = 0;
        while (budget is int limit ? chains.Sum(c => c.Calls) < limit : draws < options.Draws)
        {
            if (budget.HasValue && draws >= budget.Value)
            {
                throw new InvalidOperationException("The gradient budget cannot advance.");
            }

            Each(i => chains[i].Draw(token));
            draws++;
        }

        return chains;
    }

    internal static OrbitTrial Measure(Target target, ulong seed, int budget, bool adaptive, CancellationToken token)
    {
        var options = Fit.Options(seed);
        var name = adaptive ? "WALNUTS" : "NUTS";
        var audit = Run(target, options, adaptive, budget, token);
        var draws = audit[0].Positions.Count;
        var calls = audit.Sum(c => c.Calls);
        var reports = Array.ConvertAll(audit, c => new OrbitReport(c.Warm.Trajectory.StepSize,
            c.Warm.Trajectory.Integrator.InverseMass.ToArray(), c.Starts, c.WarmupCalls, c.Warm.Divergences,
            c.Warm.MaximumDepthHits, c.Calls - c.WarmupCalls - c.Starts, c.Nonfinite, c.FixedSteps, c.Divergences,
            c.FailedIntervals, c.RejectedSubtrees, c.DepthHits, c.EnergyDiagnostic(), adaptive ? c.Work : null));
        if (draws < 8)
        {
            return new(target.Name, name, seed, budget, draws, calls, reports, [], [], null, ["Budget exhausted"]);
        }

        var times = new double[3];
        var replay = options with { Draws = draws };
        for (var i = 0; i < times.Length; i++)
        {
            var start = Stopwatch.GetTimestamp();
            var repeated = Run(target, replay, adaptive, null, token);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            for (var j = 0; j < audit.Length; j++)
            {
                if (!audit[j].SamePath(repeated[j]))
                {
                    throw new InvalidOperationException("Uncounted replay changed the path.");
                }
            }
        }

        var scores = Project(target, audit, draws, token);
        var failures = scores.SelectMany(s => s.Failures()).ToList();
        if (reports.Any(r => r.Divergences > 0))
        {
            failures.Add("Divergences");
        }

        if (reports.Any(r => r.FailedIntervals > 0))
        {
            failures.Add("Failed interval");
        }

        if (reports.Any(r => r.DepthHits > 0))
        {
            failures.Add("Depth limit");
        }

        if (reports.Any(r => !double.IsFinite(r.Ebfmi) || r.Ebfmi < 0.3))
        {
            failures.Add("E-BFMI");
        }

        if (calls > 1.02 * budget)
        {
            failures.Add("Budget overshoot");
        }

        var bulk = scores.Min(s => s.Ranks.BulkEffectiveSampleSize);
        var tail = scores.Min(s => s.Ranks.TailEffectiveSampleSize);
        var seconds = times.Order().ElementAt(1) / 1000;
        var rates = new Efficiency(bulk / seconds, tail / seconds, bulk / calls, tail / calls);
        return new(target.Name, name, seed, budget, draws, calls, reports, times, scores, rates, [.. failures]);
    }

    // Project only positions. Adaptive counters never become public NUTS diagnostics or a sampling record.
    private static Score[] Project(Target target, OrbitChain[] chains, int draws, CancellationToken token)
    {
        var model = target.Model;
        var count = model.Parameters.Count;
        var variables = new VariableDraws[count + model.Outputs.Count];
        for (var j = 0; j < count; j++)
        {
            variables[j] = new(chains.Length, draws, model.Parameters[j]);
        }

        CompiledModel.AllocateOutputs(model.Outputs, variables, count, chains.Length, draws);
        var scratch = new double[model.OutputWorkspaceLength];
        for (var chain = 0; chain < chains.Length; chain++)
        {
            for (var i = 0; i < draws; i++)
            {
                token.ThrowIfCancellationRequested();
                var position = chains[chain].Positions[i];
                for (var j = 0; j < count; j++)
                {
                    var block = model.Parameters[j];
                    variables[j].Store(chain, i, position.AsSpan(block.Offset, block.Length),
                        block.Transform, block.Bounds);
                }

                model.EvaluateOutputs(position, scratch, variables, chain, i, count);
            }
        }

        return Array.ConvertAll(target.Quantities,
            q => Score.Measure(q, variables.Single(v => v.Name == q.Name).ByChain()));
    }
}
