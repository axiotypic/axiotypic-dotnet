#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// A growth formula misses something. Does a smooth gap beside it find the true growth settings? README.md explains the results.
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

const ulong FirstSeed = 2_826_000;
const int Chains = 4, Datasets = 20, Inside = 5;
const double Final = 100, Midpoint = 30, Scale = 8, Noise = 2;

// Two readings on every fourth day. The first five days to predict are between readings and the last three after them.
double[] days = [.. Enumerable.Range(0, 32).Select(i => 4.0 * (i / 2))];
double[] ahead = [10, 22, 34, 46, 58, 65, 75, 90];
(string Name, double Size)[] models = [("No gap", 0), ("Larger gap", 5), ("Smaller gap", 1.5)];
string[] settings = ["final", "midpoint", "scale", "noise"];
double[] truth = [Final, Midpoint, Scale, Noise, .. ahead.Select(TrueHeight)];
string[] labels = ["Final height", "Midpoint", "Time scale", "Noise", .. ahead.Select(day => $"Day {day}")];
(string Heading, Range Rows)[] groups =
    [("Settings", ..settings.Length), ("Heights between the readings", settings.Length..(settings.Length + Inside)),
        ("Heights after the last reading", (settings.Length + Inside)..)];
using var page = new ConsoleContentWriter(Console.Out);

page.WriteHeading(1, "One dataset");
page.WriteLine($"Data seed {FirstSeed}. The next three seeds are for the fits.");
var one = models.Select((_, m) => FitOnce(0, m, warmup: 1000, draws: 4000)).ToArray();
for (var m = 0; m < models.Length; m++)
{
    Report(models[m].Name, [one[m]]);
}

foreach (var (heading, rows) in groups)
{
    page.WriteHeading(2, heading);
    page.WriteTable(
        from m in Enumerable.Range(0, models.Length)
        where one[m].Rows.Length > 0
        from i in Enumerable.Range(0, labels.Length).Take(rows)
        select (Model: models[m].Name, Label: labels[i], Truth: truth[i], Fit: one[m].Rows[i]),
        new("Model", row => row.Model),
        new("Quantity", row => row.Label),
        new("Truth", row => row.Truth) { Format = "F2" },
        new("Mean", row => row.Fit.Mean) { Format = "F2" },
        new("SD", row => row.Fit.StandardDeviation) { Format = "F2" },
        new("5%", row => row.Fit.Lower) { Format = "F2" },
        new("95%", row => row.Fit.Upper) { Format = "F2" },
        new("Contains truth", row => Contains(row.Fit, row.Truth)));
}

page.WriteHeading(1, $"{Datasets} more datasets");
page.WriteLine($"Data seeds are {FirstSeed} plus ten times the dataset number, from 1 to {Datasets}. The next three are for the fits.");
var runs = new Attempt[Datasets][];
Parallel.For(0, Datasets, i => runs[i] = [.. models.Select((_, m) => FitOnce(i + 1, m, warmup: 500, draws: 1000))]);
bool[] complete = [.. models.Select((model, m) => Report(model.Name, [.. runs.Select(run => run[m])]))];
foreach (var (heading, rows) in groups)
{
    page.WriteHeading(2, heading);
    page.WriteTable(
        from m in Enumerable.Range(0, models.Length)
        where complete[m]
        from i in Enumerable.Range(0, labels.Length).Take(rows)
        let fits = runs.Select(run => run[m].Rows[i]).ToArray()
        select (Model: models[m].Name, Label: labels[i], Truth: truth[i], Fits: fits),
        new("Model", row => row.Model),
        new("Quantity", row => row.Label),
        new("Truth", row => row.Truth) { Format = "F2" },
        new("Average mean", row => row.Fits.Average(fit => fit.Mean)) { Format = "F2" },
        new("Average SD", row => row.Fits.Average(fit => fit.StandardDeviation)) { Format = "F2" },
        new("Contain truth", row => row.Fits.Count(fit => Contains(fit, row.Truth))));
}

// The plants lose ten centimeters in a dry spell around day 20 and never make them up. The formula does not know this.
static double TrueHeight(double day) => (Final / (1 + Math.Exp((Midpoint - day) / Scale))) - (10 / (1 + Math.Exp((20 - day) / 3)));

static bool Contains(ElementSummary fit, double truth) => fit.Lower <= truth && truth <= fit.Upper;

// Keep every attempt. A fit fails if the sampler stops or if any sampling check fails or cannot run.
Attempt FitOnce(int dataset, int m, int warmup, int draws)
{
    var seed = FirstSeed + (10 * (ulong)dataset);
    var random = new Philox(seed);
    double[] heights = [.. days.Select(day => TrueHeight(day) + (Noise * Normal(random)))];
    var (model, formula) = Growth(heights, models[m].Size);
    var options = new NutsOptions(seed + 1 + (ulong)m)
    {
        Chains = Chains,
        Warmup = warmup,
        Draws = draws,
        TargetAcceptance = 0.98,
        MaxDegreeOfParallelism = dataset == 0 ? Chains : 1,
    };
    var run = NutsSampler.SampleRecorded(model.Compile(), options);
    if (!run.Succeeded)
    {
        return new(dataset, [], run.Failure!.GetBaseException().Message, 0);
    }

    // Without a gap the curve is the formula. With one, draw the gap at the new days given the readings.
    var fit = run.Sample!.ToPosterior();
    var curve = m == 0 ? fit["formula"] : model.PredictGaussianProcess("height", fit, ahead, formula, seed + 3 + (ulong)m)["latent"];
    var check = fit.CheckSampling();
    ElementSummary[] rows = [.. settings.Select(name => fit[name].Summary()), .. ahead.Select((_, i) => curve.Summary(i))];
    var problems = check.Findings.Select(x => x.Diagnostic).Concat(check.Unavailable.Select(x => x.Diagnostic)).Distinct();
    return new(dataset, rows, string.Join(", ", problems), rows.Min(row => row.BulkEffectiveSampleSize));
}

// Logistic growth to a final height, with or without a smooth gap of unknown size and length.
(Model Model, Expr Ahead) Growth(double[] heights, double size)
{
    var model = new Model();

    // Sample these two in standard units, so that every chain starts at a plausible curve and not near zero.
    var final = model.Deterministic("final", 110 + (30 * model.Parameter("finalUnits", new Normal(0, 1))));
    var midpoint = model.Deterministic("midpoint", 35 + (10 * model.Parameter("midpointUnits", new Normal(0, 1))));
    var scale = model.Parameter("scale", new LogNormal(Math.Log(10), 0.5));
    var noise = model.Parameter("noise", new HalfNormal(5));
    Expr Formula(double[] at) => final * Functions.Logistic((Expr.Constant(at) - midpoint) / scale);
    var formula = model.Deterministic("formula", Formula(ahead));
    if (size == 0)
    {
        model.Observe("height", new Normal(Formula(days), noise), heights);
    }
    else
    {
        var gap = model.Parameter("gap", new LogNormal(Math.Log(size), 0.5));
        var length = model.Parameter("length", new LogNormal(Math.Log(15), 0.5));
        model.ObserveGaussianProcess("height", days, heights, length, gap * gap, noise * noise, Formula(days));
    }

    return (model, formula);
}

static double Normal(Philox random)
{
    var radius = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble()));
    return radius * Math.Cos(2 * Math.PI * random.NextDouble());
}

// Returns false if a fit has no draws, because an average over the rest would describe different datasets.
bool Report(string label, Attempt[] attempts)
{
    var stopped = attempts.Count(fit => fit.Rows.Length == 0);
    Attempt[] failed = [.. attempts.Where(fit => fit.Problem.Length > 0)];
    page.WriteLine($"{label}: {attempts.Length} attempted, {stopped} stopped, {failed.Length - stopped} failed a sampling check. Lowest bulk ESS: {attempts.Min(fit => fit.Ess):F0}");
    foreach (var group in failed.GroupBy(fit => fit.Problem))
    {
        page.WriteLine($"{label}, datasets {string.Join(" ", group.Select(fit => fit.Dataset))}: {group.Key}");
    }

    return stopped == 0;
}

internal sealed record Attempt(int Dataset, ElementSummary[] Rows, string Problem, double Ess);
