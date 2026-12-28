#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
double[] observations = [5.5, 4.5, 5.25, 4.75];
var centered = Hierarchy(true);
var noncentered = Hierarchy(false);

// A log scale of -1000 makes the standard deviation round to zero. Keep this failed start.
var failed = NutsSampler.SampleRecorded(centered, new NutsOptions(70) { Chains = 1 }, [[-1000, 0, 0, 0, 0]]);
Console.WriteLine($"Start | centered | 70 | {failed.Record.Chains[0].Attempts[0].Status} | retained {failed.Sample?.Options.Draws ?? 0}");

Run("centered pilot", centered, 71, 150, 400);

// Simplify to a fixed group standard deviation of 0.5. Conditional normal shrinkage is exact here.
Console.WriteLine($"Fixed scale | first effect mean {(observations[0] - 5) * 0.25 / 4.25:F5}");
// Integrate the effects out for a separate, local approximation to the log scale.
var mode = -1.0;
var squares = observations.Sum(x => (x - 5) * (x - 5));
for (var i = 0; i < 6; i++)
{
    var t = Math.Exp(2 * mode);
    var v = 4 + t;
    var slope = -(mode + 1) - observations.Length * t / v + squares * t / (v * v);
    var curvature = -1 - 8 * observations.Length * t / (v * v) + 2 * squares * t * (4 - t) / (v * v * v);
    mode -= slope / curvature;
}

Console.WriteLine($"Laplace approximation | log scale mean {mode:F5} | no transitions");
Run("noncentered pilot", noncentered, 72, 150, 400);
Run("noncentered reporting", noncentered, 73, 500, 1500);

CompiledModel Hierarchy(bool centeredForm)
{
    var model = new Model();
    var scale = Functions.Exp(model.Parameter("logScale", new Normal(-1, 1)));
    var sites = new Dimension("site", observations.Length);
    var effect = centeredForm
        ? model.Parameter("effect", new Normal(0, scale), sites)
        : model.Deterministic("effect", scale * model.Parameter("z", new Normal(0, 1), sites));
    model.Observe("y", new Normal(5 + effect, 2), observations);
    return model.Compile();
}

static void Run(string label, CompiledModel model, ulong seed, int warmup, int draws)
{
    double[][] starts = [[-2, 0, 0, 0, 0], [-1.5, 0, 0, 0, 0], [-0.5, 0, 0, 0, 0], [0, 0, 0, 0, 0]];
    var options = new NutsOptions(seed) { Chains = starts.Length, Warmup = warmup, Draws = draws };
    var run = NutsSampler.SampleRecorded(model, options, starts);
    Console.WriteLine($"Attempt | {label} | {seed} | warm-up {warmup} | draws {draws}");
    if (!run.Succeeded)
    {
        Console.WriteLine($"Failed | {run.Failure.GetType().Name}");
        return;
    }

    var tuning = run.Record.Chains.Sum(chain => chain.Warmup!.Divergences);
    Console.WriteLine($"Warm-up | divergences {tuning}");
    var fit = run.Sample.ToPosterior();
    var predictions = model.PredictExpectedResponse(fit);
    var first = predictions.Quantities.First(q => q.Variable.Name == "y");
    var trace = fit.Trace(first);
    var status = trace.Check.Passed ? "passed" : "failed";
    Console.WriteLine($"Sampling | {status} | divergences {fit.Divergences}");
    foreach (var finding in trace.Check.Findings)
    {
        Console.WriteLine($"Finding | {finding.Diagnostic} | {finding.Quantity?.Name ?? $"chain {finding.Chain}"}");
    }

    foreach (var missing in trace.Check.Unavailable)
    {
        Console.WriteLine($"Unavailable | {missing}");
    }

    // Inspect the first divergence in each chain, or its first transition if none diverged.
    foreach (var chain in trace.Rows.GroupBy(row => row.Chain))
    {
        var row = chain.FirstOrDefault(item => item.Diverged, chain.First());
        var effect = fit.GetDraw(row.Chain, row.Draw)["effect", 0];
        Console.WriteLine($"Retained | {row.Chain} | {row.Draw} | {effect:F5} | {row.Value:F5} | {row.Termination}");
    }

    var summary = fit["effect"].Summary(0);
    var precision = summary.MeetsMeanTolerance(0.03) ? "met" : "unmet";
    Console.WriteLine($"First effect | {summary.Mean:F5} | mean MCSE {summary.MonteCarloStandardError:F5} | tolerance 0.03 {precision}");
}
