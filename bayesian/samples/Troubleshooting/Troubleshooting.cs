#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

double[] observations = [5.5, 4.5, 5.25, 4.75];
var centered = Hierarchy(true);
var noncentered = Hierarchy(false);

// A log scale of -1000 makes the standard deviation round to zero. Keep this failed start.
var failed = NutsSampler.SampleRecorded(centered, new NutsOptions(70) { Chains = 1 }, [[-1000, 0, 0, 0, 0]]);
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Centered start with seed 70: {failed.Record.Chains[0].Attempts[0].Status}. Retained draws: {failed.Sample?.Options.Draws ?? 0}.");

Run("centered pilot", centered, 71, 150, 400);

// Simplify to a fixed group standard deviation of 0.5. Conditional normal shrinkage is exact here.
page.WriteLine($"First effect mean with fixed scale: {(observations[0] - 5) * 0.25 / 4.25:F5}");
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

page.WriteLine($"Laplace approximation without transitions, log scale mean: {mode:F5}");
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

void Run(string label, CompiledModel model, ulong seed, int warmup, int draws)
{
    double[][] starts = [[-2, 0, 0, 0, 0], [-1.5, 0, 0, 0, 0], [-0.5, 0, 0, 0, 0], [0, 0, 0, 0, 0]];
    var options = new NutsOptions(seed) { Chains = starts.Length, Warmup = warmup, Draws = draws };
    var run = NutsSampler.SampleRecorded(model, options, starts);
    page.WriteHeading(1, $"Attempt: {label}");
    page.WriteLine($"Seed {seed}, {warmup} warm-up steps and {draws} draws per chain.");
    if (!run.Succeeded)
    {
        page.WriteLine($"Failed: {run.Failure.GetType().Name}");
        return;
    }

    var tuning = run.Record.Chains.Sum(chain => chain.Warmup!.Divergences);
    page.WriteLine($"Warm-up divergences: {tuning}");
    var fit = run.Sample.ToPosterior();
    var predictions = model.PredictExpectedResponse(fit);
    var first = predictions.Quantities.First(q => q.Variable.Name == "y");
    var trace = fit.Trace(first);
    page.WriteLine($"Retained divergences: {fit.Divergences}");
    page.Write(trace.Check);

    // Inspect the first divergence in each chain, or its first transition if none diverged.
    var retained = trace.Rows.GroupBy(row => row.Chain).Select(chain => chain.FirstOrDefault(item => item.Diverged, chain.First()));
    page.WriteTable(retained,
        new("Chain", row => row.Chain),
        new("Draw", row => row.Draw),
        new("Effect", row => fit.GetDraw(row.Chain, row.Draw)["effect", 0]) { Format = "F5" },
        new("Response", row => row.Value) { Format = "F5" },
        new("Termination", row => row.Termination));

    var summary = fit["effect"].Summary(0);
    var precision = summary.MeetsMeanTolerance(0.03) ? "met" : "unmet";
    page.WriteLine($"First effect mean: {summary.Mean:F5}");
    page.WriteLine($"Mean MCSE: {summary.MonteCarloStandardError:F5}");
    page.WriteLine($"Tolerance 0.03 {precision}.");
}
